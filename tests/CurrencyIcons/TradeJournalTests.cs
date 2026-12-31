using System.IO;
using Poe2Pricer.Core.Market;

// File-backed tests use only synthetic events and a private directory.
internal static class TradeJournalTests
{
    public static void Run(Action<string, bool> check)
    {
        using var folder = new Folder();
        var journal = new TradeJournal(folder.Path, new Clock());
        long first = journal.Start(TradeSource.Tooltip, TradeStep.Search, 1);
        long second = journal.Start(TradeSource.Exact, TradeStep.Fetch, 2);
        journal.Finish(second, -1, TimeSpan.FromMilliseconds(7));
        journal.Finish(first, 429, TimeSpan.FromMilliseconds(12.5));
        long third = journal.Start(TradeSource.Other, TradeStep.Static, 1);
        journal.Finish(third, -2, TimeSpan.Zero);
        var lines = File.ReadAllLines(folder.Current);
        var session = lines[0].Split(' ')[1];
        check("P8 §1 A session joins out-of-order results to their attempts",
            first != second && second != third && first != third && lines.SequenceEqual(new[]
            {
                $"2026-12-30T18:43:01.0000000Z {session} id={first} event=start source=Tooltip step=Search attempt=1",
                $"2026-12-30T18:43:01.0000000Z {session} id={second} event=start source=Exact step=Fetch attempt=2",
                $"2026-12-30T18:43:01.0000000Z {session} id={second} event=finish source=Exact step=Fetch attempt=2 status=-1 elapsed_ms=7",
                $"2026-12-30T18:43:01.0000000Z {session} id={first} event=finish source=Tooltip step=Search attempt=1 status=429 elapsed_ms=12.5",
                $"2026-12-30T18:43:01.0000000Z {session} id={third} event=start source=Other step=Static attempt=1",
                $"2026-12-30T18:43:01.0000000Z {session} id={third} event=finish source=Other step=Static attempt=1 status=-2 elapsed_ms=0"
            }));
        check("P8 §1 Only an anonymous session key identifies the run",
            session.StartsWith("session=", StringComparison.Ordinal) && Guid.TryParseExact(session[8..], "N", out _));
        journal.Finish(first, 200, TimeSpan.Zero);
        check("P8 §1 A duplicate result cannot become a second attempt", File.ReadAllLines(folder.Current).Length == 6);
        var reopened = new TradeJournal(folder.Path, new Clock());
        reopened.Start(TradeSource.FindTabs, TradeStep.Search, 1);
        check("P8 §1 A restart separates new attempts from old ones",
            File.ReadAllLines(folder.Current)[^1].Split(' ')[1] != session);

        Rotate(check);
        Retention(check);
        Failure(check);
        Concurrent(check);
    }

    private static void Rotate(Action<string, bool> check)
    {
        using var folder = new Folder();
        var journal = new TradeJournal(folder.Path, new Clock());
        journal.Start(TradeSource.Gem, TradeStep.Search, 1);
        long size = new FileInfo(folder.Current).Length;
        using (var file = File.OpenWrite(folder.Current))
            file.SetLength(524288 - size);
        var reopened = new TradeJournal(folder.Path, new Clock());
        long id = reopened.Start(TradeSource.Gem, TradeStep.Search, 1);
        check("P8 §2 An exact fit stays in the current file",
            new FileInfo(folder.Current).Length == 524288 && !File.Exists(folder.Previous));
        reopened.Finish(id, 200, TimeSpan.Zero);
        check("P8 §2 A result crossing the boundary rotates before writing",
            new FileInfo(folder.Previous).Length == 524288 && File.ReadAllLines(folder.Current).Single().Contains("event=finish"));
        var prior = File.ReadAllBytes(folder.Current);
        using (var file = File.OpenWrite(folder.Current))
            file.SetLength(524287);
        new TradeJournal(folder.Path, new Clock()).Start(TradeSource.Profile, TradeStep.Search, 1);
        check("P8 §2 The second rotation replaces the old generation",
            new FileInfo(folder.Previous).Length == 524287 && File.ReadAllBytes(folder.Previous).Take(prior.Length).SequenceEqual(prior) &&
            Directory.GetFiles(folder.Path).Length == 2 && new FileInfo(folder.Current).Length < 524288);
        foreach (var path in new[] { folder.Current, folder.Previous })
            using (var file = File.OpenWrite(path))
                file.SetLength(524289);
        new TradeJournal(folder.Path, new Clock()).Start(TradeSource.Wider, TradeStep.Search, 1);
        check("P8 §2 Oversized inputs dont survive restart",
            Directory.GetFiles(folder.Path).All(path => new FileInfo(path).Length <= 524288) &&
            File.ReadAllLines(folder.Current).Single().Contains("source=Wider"));
    }

    private static void Retention(Action<string, bool> check)
    {
        using var folder = new Folder();
        var journal = new TradeJournal(folder.Path, new Clock());
        for (int attempt = 1; attempt <= 6000; attempt++)
        {
            long id = journal.Start(TradeSource.FindTabs, TradeStep.Search, attempt);
            journal.Finish(id, 429, TimeSpan.FromMilliseconds(17));
        }
        var files = Directory.GetFiles(folder.Path);
        var lines = File.ReadLines(folder.Previous).Concat(File.ReadLines(folder.Current)).ToArray();
        check("P8 §2 Repeated rotations retain only the newest complete lines",
            files.Length == 2 && files.All(path => new FileInfo(path).Length <= 524288) &&
            lines.Length < 12000 && lines.All(line => line.StartsWith("2026-", StringComparison.Ordinal)) &&
            !lines.Any(line => line.Contains(" id=1 ")) && lines[^1].Contains("id=6000 event=finish"));
    }

    private static void Failure(Action<string, bool> check)
    {
        using var folder = new Folder();
        var journal = new TradeJournal(folder.Path, new Clock());
        using (var locked = File.Open(folder.Current, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            long id = journal.Start(TradeSource.Gem, TradeStep.Search, 1);
            journal.Finish(id, -2, TimeSpan.Zero);
            check("P8 §2 A locked current file cannot interrupt the caller", locked.Length == 0);
            locked.SetLength(524288);
        }
        using (var locked = File.Open(folder.Previous, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            long id = journal.Start(TradeSource.Gem, TradeStep.Search, 1);
            journal.Finish(id, 429, TimeSpan.Zero);
            check("P8 §2 A blocked rotation cannot grow the full file",
                new FileInfo(folder.Current).Length == 524288 && locked.Length == 0);
        }
        journal.Start(TradeSource.FindTabs, TradeStep.Search, 1);
        check("P8 §2 Writing resumes after the lock is released", File.ReadAllLines(folder.Current).Single().Contains("event=start"));
        var unavailable = new TradeJournal(folder.Current, new Clock());
        long denied = unavailable.Start(TradeSource.Other, TradeStep.Static, 1);
        unavailable.Finish(denied, -1, TimeSpan.Zero);
        check("P8 §2 A file in place of a directory cannot break execution", File.ReadAllLines(folder.Current).Length == 1);
        File.SetAttributes(folder.Current, FileAttributes.ReadOnly);
        try
        {
            long id = journal.Start(TradeSource.Profile, TradeStep.Search, 1);
            journal.Finish(id, 200, TimeSpan.Zero);
            check("P8 §2 Read-only access leaves the journal intact", File.ReadAllLines(folder.Current).Length == 1);
        }
        finally
        {
            File.SetAttributes(folder.Current, FileAttributes.Normal);
        }
    }

    private static void Concurrent(Action<string, bool> check)
    {
        using var folder = new Folder();
        var journals = new[] { new TradeJournal(folder.Path, new Clock()), new TradeJournal(folder.Path, new Clock()) };
        Parallel.For(0, 257, new ParallelOptions { MaxDegreeOfParallelism = 2 }, index =>
        {
            var journal = journals[index % 2];
            long id = journal.Start(TradeSource.Gem, TradeStep.Fetch, index + 1);
            journal.Finish(id, 200, TimeSpan.FromMilliseconds(index));
        });
        var groups = File.ReadAllLines(folder.Current).GroupBy(line => string.Join(" ", line.Split(' ')[1..3])).ToArray();
        check("P8 §§1–2 Concurrent writers keep complete unique pairs",
            groups.Length == 257 && groups.All(group => group.Count() == 2 && group.First().Contains("event=start") &&
                group.Last().Contains("event=finish") && group.Last().Contains("status=200")));
    }

    // Fixed UTC time makes the journal independent of the host locale.
    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 30, 18, 43, 1, TimeSpan.Zero);
    }

    // Each case owns its temporary files.
    private sealed class Folder : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory();
        public string Path => directory.FullName;
        public string Current => System.IO.Path.Combine(Path, "trade-requests.log");
        public string Previous => System.IO.Path.Combine(Path, "trade-requests.previous.log");
        public void Dispose() => directory.Delete(true);
    }
}

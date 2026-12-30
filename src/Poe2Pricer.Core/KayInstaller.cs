using System.Text.Json;

namespace Poe2Pricer.Core;

// Report the version, verified sound count and any preserved personal copies.
public sealed record KayResult(string Key, string Detail = "", int Sounds = 0, string? Backup = null);

// Stage changes together and put previous files back when a replacement fails.
public static class KayInstaller
{
    private const string State = ".exile-lens-kay.json";
    private sealed record Receipt(Version Version, Dictionary<string, string> Hashes);
    private sealed record Change(string File, byte[] Bytes, string? Before, bool Keep = false);

    public static KayResult Inspect(string folder) => Process(folder, null);

    // An explicit offline reinstall can restore changed sounds. Network updates stay conservative.
    public static KayResult Install(string folder) => Process(folder, KayRelease.Bundled(), replace: true);

    public static KayResult Apply(string folder, KayRelease release) => Process(folder, release);

    private static KayResult Process(string folder, KayRelease? release, bool replace = false)
    {
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            return new("KayFolderError");
        if (new DirectoryInfo(Path.Combine(folder, "Kay")).LinkTarget != null)
            return new("KayConflict", "Kay");
        string path = Path.Combine(folder, State);
        byte[]? saved = Existing(path);
        Receipt? receipt = null;
        if (saved != null)
        {
            try
            {
                receipt = JsonSerializer.Deserialize<Receipt>(saved);
            }
            catch (JsonException)
            {
                return new("KayConflict", State);
            }
            if (receipt?.Version == null || receipt.Hashes == null || receipt.Hashes.Count is 0 or > KayRelease.MaximumFiles)
                return new("KayConflict", State);
        }
        if (release == null)
            return Status(folder, receipt);
        if (receipt?.Version > release.Version)
            return new("KayNewer", receipt.Version.ToString());

        var changes = new List<Change>();
        var hashes = new Dictionary<string, string>();
        foreach (var (name, contents) in release.Files)
        {
            string file = Path.Combine(folder, name);
            hashes[name] = KayRelease.Digest(contents);
            var prior = Existing(file);
            if (prior != null && contents.AsSpan().SequenceEqual(prior))
                continue;
            string? before = prior == null ? null : KayRelease.Digest(prior);
            bool keep = before != null && receipt?.Hashes.GetValueOrDefault(name) != before;
            if (keep && !replace)
                return new("KayConflict", name);
            changes.Add(new(file, contents, before, keep));
        }
        byte[] next = JsonSerializer.SerializeToUtf8Bytes(new Receipt(release.Version, hashes));
        if (saved == null || !next.AsSpan().SequenceEqual(saved))
            changes.Add(new(path, next, saved == null ? null : KayRelease.Digest(saved)));
        if (changes.Count == 0)
            return new("KayCurrent", release.Version.ToString(), hashes.Count);
        Directory.CreateDirectory(Path.Combine(folder, "Kay"));
        string? backup = Commit(folder, changes);
        return new("KaySuccess", release.Version.ToString(), hashes.Count, backup);
    }

    // 2.2.0 receipts also list local filters. Neither read nor manage those files.
    private static KayResult Status(string folder, Receipt? receipt)
    {
        if (receipt == null)
            return new("KayReady");
        int count = 0;
        foreach (var (name, hash) in receipt.Hashes)
        {
            if (name is "Kay Endgame.filter" or "Kay Endgame Strict.filter")
                continue;
            if (!KayRelease.Sound(name))
                return new("KayConflict", State);
            var contents = Existing(Path.Combine(folder, name));
            if (contents == null)
                return new("KayIncomplete", name);
            if (KayRelease.Digest(contents) != hash)
                return new("KayConflict", name);
            count++;
        }
        if (count == 0)
            return new("KayConflict", State);
        return new(receipt.Version < KayRelease.BundledVersion ? "KayOlder" : "KayCurrent", receipt.Version.ToString(), count);
    }

    private static byte[]? Existing(string file)
    {
        var info = new FileInfo(file);
        if (info.LinkTarget != null || Directory.Exists(file) || (info.Exists && info.Length > 16 * 1024 * 1024))
            throw new IOException();
        return info.Exists ? File.ReadAllBytes(file) : null;
    }

    private static string? Commit(string folder, List<Change> changes)
    {
        string id = Guid.NewGuid().ToString("N");
        var stage = Directory.CreateDirectory(Path.Combine(folder, ".kay-" + id));
        string copies = Path.Combine(stage.FullName, "originals");
        string Temp(int index) => Path.Combine(stage.FullName, index.ToString());
        string Backup(int index) => changes[index].Keep
            ? Path.Combine(copies, Path.GetFileName(changes[index].File))
            : Temp(index) + ".old";
        int done = 0;
        bool clean = true;
        try
        {
            bool preserve = changes.Any(change => change.Keep);
            if (preserve)
                Directory.CreateDirectory(copies);
            for (int i = 0; i < changes.Count; i++)
                File.WriteAllBytes(Temp(i), changes[i].Bytes);
            for (; done < changes.Count; done++)
            {
                var change = changes[done];
                if (change.Before == null)
                    File.Move(Temp(done), change.File);
                else
                {
                    if (Existing(change.File) is not { } current || KayRelease.Digest(current) != change.Before)
                        throw new IOException();
                    File.Replace(Temp(done), change.File, Backup(done));
                }
            }
            if (!preserve)
                return null;
            // Keep the rollback files available until the entire install, including the receipt, succeeds.
            string destination = Path.Combine(folder, "Kay-backup-" + id);
            Directory.Move(copies, destination);
            return destination;
        }
        catch
        {
            // Keep the staging folder for recovery if the rollback itself is blocked.
            clean = false;
            while (done > 0)
            {
                var change = changes[--done];
                if (change.Before == null)
                    File.Delete(change.File);
                else
                    File.Move(Backup(done), change.File, true);
            }
            clean = true;
            throw;
        }
        finally
        {
            if (clean)
                stage.Delete(true);
        }
    }
}

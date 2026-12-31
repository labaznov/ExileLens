using System.IO;
using System.Text;

namespace Poe2Pricer.Core.Market;

public enum TradeSource { Tooltip, Profile, Gem, FindTabs, Exact, Wider, Other, WaystoneKey, TabletKey }
public enum TradeStep { Search, Fetch, Static }

// Pairs attempts with bounded, sanitised responses. A session separates IDs across restarts.
public sealed class TradeJournal(string folder, TimeProvider clock)
{
    private const int Limit = 512 * 1024;
    private static readonly Lock gate = new();
    private readonly Guid session = Guid.NewGuid();
    private readonly Dictionary<long, (TradeSource Source, TradeStep Step, int Attempt)> active = [];
    private long sequence;

    internal DateTimeOffset Now => clock.GetUtcNow();

    public long Start(TradeSource source, TradeStep step, int attempt, DateTimeOffset? at = null)
    {
        lock (gate)
        {
            long id = ++sequence;
            if (!Write(id, "start", source, step, attempt, at: at))
                return 0;
            active.Add(id, (source, step, attempt));
            return id;
        }
    }

    public void Finish(long id, int status, TimeSpan elapsed) => Finish(id, status, elapsed, "");

    internal void Finish(long id, int status, TimeSpan elapsed, string detail)
    {
        lock (gate)
        {
            if (active.Remove(id, out var entry))
                Write(id, "finish", entry.Source, entry.Step, entry.Attempt,
                    FormattableString.Invariant($" status={status} elapsed_ms={elapsed.TotalMilliseconds}") + detail);
        }
    }

    private bool Write(long id, string kind, TradeSource source, TradeStep step, int attempt, string result = "", DateTimeOffset? at = null)
    {
        try
        {
            var time = (at ?? Now).UtcDateTime;
            string line = FormattableString.Invariant(
                $"{time:O} session={session:N} id={id} event={kind} source={source} step={step} attempt={attempt}{result}\n");
            byte[] bytes = Encoding.UTF8.GetBytes(line);
            Directory.CreateDirectory(folder);
            // Hold the same byte as the catalogue tools across rotation and append.
            using var lease = new FileStream(Path.Combine(folder, "trade-requests.lock"), FileMode.OpenOrCreate,
                FileAccess.ReadWrite, FileShare.ReadWrite, 1, FileOptions.DeleteOnClose);
            lease.Lock(0, 1);
            string current = Path.Combine(folder, "trade-requests.log");
            string previous = Path.Combine(folder, "trade-requests.previous.log");
            var old = new FileInfo(previous);
            if (old.Exists && old.Length > Limit)
                old.Delete();
            var file = new FileInfo(current);
            if (file.Exists && file.Length > Limit)
                file.Delete();
            else if (file.Exists && file.Length > Limit - bytes.Length)
                File.Move(current, previous, overwrite: true);
            using var stream = new FileStream(current, FileMode.Append, FileAccess.Write, FileShare.Read);
            if (stream.Length > Limit - bytes.Length)
                return false;
            stream.Write(bytes);
            stream.Flush(flushToDisk: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }
}

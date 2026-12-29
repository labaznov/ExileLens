using System.Text.Json;

namespace Poe2Pricer.Core;

// Only a matching receipt permits replacing files that differ from the requested pack.
public sealed record KayResult(string Key, string Detail = "");

// Stage changes together and put previous files back when a replacement fails.
public static class KayInstaller
{
    private const string State = ".exile-lens-kay.json";
    private sealed record Receipt(Version Version, Dictionary<string, string> Hashes);
    private sealed record Change(string File, byte[] Bytes, string? Before);

    public static KayResult Apply(string folder, KayRelease release)
    {
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder))
            return new("KayFolderError");
        if (new DirectoryInfo(Path.Combine(folder, "Kay")).LinkTarget != null)
            return new("KayConflict", "Kay");
        string path = Path.Combine(folder, State);
        byte[]? saved = Existing(path);
        var receipt = saved == null ? null : JsonSerializer.Deserialize<Receipt>(saved);
        if (saved != null && (receipt?.Version == null || receipt.Hashes == null))
            return new("KayConflict", State);
        if (receipt?.Version > release.Version)
            return new("KayNewer", receipt.Version.ToString());

        var changes = new List<Change>();
        var hashes = new Dictionary<string, string>();
        foreach (var (name, contents) in release.Files.OrderBy(p => p.Key.EndsWith(".filter")))
        {
            string file = Path.Combine(folder, name);
            hashes[name] = KayRelease.Digest(contents);
            var prior = Existing(file);
            if (prior != null && contents.AsSpan().SequenceEqual(prior))
                continue;
            string? before = prior == null ? null : KayRelease.Digest(prior);
            if (before != null && receipt?.Hashes.GetValueOrDefault(name) != before)
                return new("KayConflict", name);
            changes.Add(new(file, contents, before));
        }
        byte[] next = JsonSerializer.SerializeToUtf8Bytes(new Receipt(release.Version, hashes));
        if (saved == null || !next.AsSpan().SequenceEqual(saved))
            changes.Add(new(path, next, saved == null ? null : KayRelease.Digest(saved)));
        if (changes.Count == 0)
            return new("KayCurrent", release.Version.ToString());
        Directory.CreateDirectory(Path.Combine(folder, "Kay"));
        Commit(folder, changes);
        return new("KaySuccess", release.Version.ToString());
    }

    private static byte[]? Existing(string file)
    {
        var info = new FileInfo(file);
        if (info.LinkTarget != null || Directory.Exists(file) || (info.Exists && info.Length > 16 * 1024 * 1024))
            throw new IOException();
        return info.Exists ? File.ReadAllBytes(file) : null;
    }

    private static void Commit(string folder, List<Change> changes)
    {
        var stage = Directory.CreateDirectory(Path.Combine(folder, ".kay-" + Guid.NewGuid().ToString("N")));
        string Temp(int index) => Path.Combine(stage.FullName, index.ToString());
        string Backup(int index) => Temp(index) + ".old";
        int done = 0;
        bool clean = true;
        try
        {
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

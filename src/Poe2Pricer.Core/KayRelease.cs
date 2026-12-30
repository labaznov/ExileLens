using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2Pricer.Core;

// A Kay release has two profiles and a shared set of voices, whether shipped or fetched.
public sealed record KayRelease(Version Version, Dictionary<string, byte[]> Files)
{
    private const string Repository = "labaznov/poe2-kay-filters";
    private const string Name = "Kay-Filters.zip";
    private const int Limit = 16 * 1024 * 1024;
    private static readonly string[] Profiles = ["Kay Endgame.filter", "Kay Endgame Strict.filter"];

    public static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    public static KayRelease Bundled()
    {
        using var stream = typeof(KayRelease).Assembly.GetManifestResourceStream("Kay.Filters.zip") ?? throw new InvalidDataException();
        return Read(new Version(2, 1, 0), stream);
    }

    public static async Task<KayRelease> DownloadAsync(HttpClient client)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        using var document = JsonDocument.Parse(await GetAsync(client, $"https://api.github.com/repos/{Repository}/releases/latest", 1024 * 1024, token));
        var release = document.RootElement;
        string? tag = release.GetProperty("tag_name").GetString();
        if (tag == null || !Regex.IsMatch(tag, @"^v[0-9]+\.[0-9]+(?:\.[0-9]+)?\z") || !Version.TryParse(tag[1..], out var version))
            throw new InvalidDataException();
        // Compare vX.Y like vX.Y.0 but keep the exact tag for the download.
        if (version.Build < 0)
            version = new Version(version.Major, version.Minor, 0);
        var asset = release.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == Name);
        if (!asset.GetProperty("size").TryGetInt32(out int size) || size is < 1 or > Limit)
            throw new InvalidDataException();
        var bytes = await GetAsync(client, $"https://github.com/{Repository}/releases/download/{tag}/{Name}", size, token);
        if (bytes.Length != size || asset.GetProperty("digest").GetString() != "sha256:" + Digest(bytes))
            throw new InvalidDataException();
        using var stream = new MemoryStream(bytes);
        return Read(version, stream);
    }

    private static async Task<byte[]> GetAsync(HttpClient client, string url, int limit, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd(AppInfo.UserAgent);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        response.EnsureSuccessStatusCode();
        await response.Content.LoadIntoBufferAsync(limit, token);
        return await response.Content.ReadAsByteArrayAsync(token);
    }

    private static KayRelease Read(Version version, Stream input)
    {
        using var zip = new ZipArchive(input);
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        int remaining = Limit;
        foreach (var entry in zip.Entries)
        {
            string path = entry.FullName;
            if (path is "LICENSE-NeverSink.txt" or "README.md" or "Kay/")
                continue;
            if (!Profiles.Contains(path) && !(path == "Kay/" + entry.Name &&
                Regex.IsMatch(entry.Name, @"^[\p{L}\d][\p{L}\d ._()'-]*\.mp3\z") &&
                !Regex.IsMatch(entry.Name, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)\.", RegexOptions.IgnoreCase)))
                throw new InvalidDataException();
            if (entry.Length < 1 || entry.Length > remaining || files.Count >= 256)
                throw new InvalidDataException();
            var bytes = new byte[entry.Length];
            using var stream = entry.Open();
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || !files.TryAdd(path, bytes))
                throw new InvalidDataException();
            remaining -= bytes.Length;
        }
        foreach (string profile in Profiles)
        {
            if (!files.TryGetValue(profile, out var bytes))
                throw new InvalidDataException();
            var voices = Regex.Matches(new UTF8Encoding(false, true).GetString(bytes), @"(?m)^[ \t]*CustomAlertSound\w* ""([^""]+)""");
            if (voices.Count == 0 || voices.Any(m => !files.ContainsKey(m.Groups[1].Value.Replace('\\', '/'))))
                throw new InvalidDataException();
        }
        return new(version, files);
    }
}

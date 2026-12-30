using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Poe2Pricer.Core;

// Both the embedded pack and GitHub downloads go through the same sound-only reader.
public sealed class KayRelease
{
    private KayRelease(Version version, Dictionary<string, byte[]> files) =>
        (Version, Files) = (version, files.AsReadOnly());

    public Version Version { get; }
    public IReadOnlyDictionary<string, byte[]> Files { get; }

    private const string Repository = "labaznov/poe2-kay-filters";
    private const string Name = "Kay-Sounds.zip";
    private const int Limit = 16 * 1024 * 1024;
    internal const int MaximumFiles = 256;

    // Match the entire relative path, including the folder and one Windows-safe file name.
    internal static bool Sound(string path) =>
        path.Length <= 259 &&
        Regex.IsMatch(path, @"\AKay/[\p{L}\d][\p{L}\d ._()'-]*\.mp3\z") &&
        !Regex.IsMatch(path, @"\AKay/(CON|PRN|AUX|NUL|COM\d|LPT\d) *\.", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static bool Audio(ReadOnlySpan<byte> bytes) =>
        bytes.StartsWith("ID3"u8) || (bytes.Length >= 4 && bytes[0] == 0xff && (bytes[1] & 0xe6) == 0xe2);

    public static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    internal static Version BundledVersion { get; } = new(2, 1, 3);

    public static KayRelease Bundled()
    {
        using var stream = typeof(KayRelease).Assembly.GetManifestResourceStream("Kay.Sounds.zip") ?? throw new InvalidDataException();
        return Read(BundledVersion, stream);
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
        var update = Read(version, stream);
        // Subscription rules may still refer to local voices omitted from the public package.
        var sounds = new Dictionary<string, byte[]>(Bundled().Files, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, contents) in update.Files)
            sounds[name] = contents;
        if (sounds.Count > MaximumFiles || sounds.Values.Sum(v => v.Length) > Limit)
            throw new InvalidDataException();
        return new(version, sounds);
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
            int kind = (entry.ExternalAttributes >> 16) & 0xf000;
            if (!Sound(path) || kind is not (0 or 0x8000) ||
                ((FileAttributes)entry.ExternalAttributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException();
            if (entry.Length < 1 || entry.Length > remaining || files.Count >= MaximumFiles)
                throw new InvalidDataException();
            var bytes = new byte[entry.Length];
            using var stream = entry.Open();
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1 || !Audio(bytes) || !files.TryAdd(path, bytes))
                throw new InvalidDataException();
            remaining -= bytes.Length;
        }
        if (files.Count == 0)
            throw new InvalidDataException();
        return new(version, files);
    }
}

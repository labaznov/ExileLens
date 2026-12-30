using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Poe2Pricer.Core;
using Poe2Pricer.Ui.ViewModels;

// Exercise the real update command against a local release, without a network or an installed game.
internal static class KayReleaseTests
{
    public static void Run(Action<string, bool> check, string source)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string first = Path.Combine(root.FullName, "Kay", "Chaaaaos.mp3");
            string second = Path.Combine(root.FullName, "Kay", "Shiny.mp3");
            string config = Path.Combine(root.FullName, "poe2_production_Config.ini");
            var server = new Releases();
            using var client = new HttpClient(server);
            var view = new KayViewModel(config, client);
            void Install() => view.Install.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
            void Update() => view.Update.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
            Install();
            view.Use(config);
            check("K2 §1 Opening and installing never contacts GitHub", server.Requests.Count == 0 && File.Exists(first));
            byte[] original = File.ReadAllBytes(first);
            bool Unchanged() => File.ReadAllBytes(first).SequenceEqual(original);
            server.Tag = "v2.2";
            var malformed = Path.Combine(root.FullName, ".exile-lens-kay.json");
            var saved = File.ReadAllBytes(malformed);
            File.WriteAllText(malformed, "{broken");
            Install();
            check("K2 §3 A broken receipt is reported as a local conflict without replacing it",
                File.ReadAllText(malformed) == "{broken" && view.Message.Contains(".exile-lens-kay.json"));
            File.WriteAllBytes(malformed, saved);
            server.Archive = Archive(source, 71);
            server.Invalid = true;
            Update();
            check("K2 §4 A bad digest keeps the original sounds", server.Requests.Count == 2 && Unchanged() && view.Message == Texts.Get("KayInvalid"));
            server.Invalid = false;
            server.Size = server.Archive.Length + 1;
            Update();
            check("K2 §4 A bad size leaves the old pack", Unchanged() && view.Message == Texts.Get("KayInvalid"));
            server.Size = 16777217;
            int calls = server.Requests.Count;
            Update();
            check("K2 §4 Too large to download", server.Requests.Count == calls + 1 && Unchanged());
            server.Size = null;
            server.Archive = [1, 2, 3];
            Update();
            check("K2 §4 A broken ZIP leaves the original sounds", Unchanged() && view.Message == Texts.Get("KayInvalid"));
            foreach (string entry in new[] { "../outside.filter", "Kay Endgame.filter", "README.md", "Kay/", "Kay/sub/name.mp3",
                "Kay/../name.mp3", @"Kay\file.mp3", "Kay/CON.mp3", "Kay/SHINY.mp3", "Kay/empty.mp3", "Kay/link.mp3", "Kay/fake.mp3" })
            {
                server.Archive = Archive(source, 72, entry);
                Update();
                check($"K2 §4 Reject {entry} before writing", Unchanged() && view.Message == Texts.Get("KayInvalid"));
            }
            server.Archive = Archive(source, 74, missing: true);
            Update();
            check("K2 §4 Missing voices reject the whole archive", Unchanged() && view.Message == Texts.Get("KayInvalid"));
            server.Archive = Archive(source, 75);
            server.OnlyLegacy = true;
            calls = server.Requests.Count;
            Update();
            check("K2 §4 Never substitute the compatibility asset", server.Requests.Count == calls + 1 && Unchanged());
            server.OnlyLegacy = false;
            string extra = Path.Combine(root.FullName, "Kay", "Oppa gandam style Heeeeyyyy sexy baby.mp3");
            File.Delete(extra);
            Update();
            check("K2 §2 A sound missing from the downloaded pack is supplied offline",
                File.Exists(extra) && File.ReadAllBytes(extra).SequenceEqual(File.ReadAllBytes(Path.Combine(source, "Kay", Path.GetFileName(extra)))));
            check("K2 §2 The receipt tracks local sounds alongside the remote ones",
                File.ReadAllText(malformed).Contains(Path.GetFileName(extra)));
            check("F4 §1 Kay requests identify the running version", server.Agent == Poe2Pricer.Core.AppInfo.UserAgent);
            check("K2 §4 Short tags keep the original URL and select only the sound asset", server.Requests.TakeLast(2).SequenceEqual(new[]
            {
                "https://api.github.com/repos/labaznov/poe2-kay-filters/releases/latest",
                "https://github.com/labaznov/poe2-kay-filters/releases/download/v2.2/Kay-Sounds.zip"
            }));
            bool Pair(int marker) => File.ReadAllBytes(first)[^1] == marker && File.ReadAllBytes(second)[^1] == marker;
            check("K2 §4 A pack with a different file count updates both sounds and displays its version",
                Pair(75) && view.Message.Contains("2.2.0") && !Directory.EnumerateFiles(root.FullName, "*.filter").Any());
            server.Tag = "v2.1.9";
            server.Archive = Archive(source, 76);
            Update();
            check("K2 §3 A short tag protects against older patch releases", Pair(75) && view.Message == Texts.Get("KayNewer", "2.2.0"));
            foreach (string tag in new[] { "v2", "v2.2-beta", "v2.1.2.3", "v2.1/other" })
            {
                int count = server.Requests.Count;
                server.Tag = tag;
                Update();
                check($"F6 §3 Invalid tag {tag} stops before the asset request", server.Requests.Count == count + 1
                    && view.Message == Texts.Get("KayInvalid") && Pair(75));
            }
            view = new KayViewModel(config, client);
            Install();
            check("K2 §3 Reinstall after restarting cannot downgrade a new release", Pair(75));
            server.Tag = "v2.2.1";
            server.Archive = Archive(source, 77);
            using (var locked = File.Open(second, FileMode.Open, FileAccess.Read, FileShare.Read))
                Update();
            check("K2 §4 A locked second sound rolls back the first", Pair(75) && view.Message == Texts.Get("KayWriteError"));
            Update();
            check("K2 §4 Another update works after unlocking", Pair(77) && view.Message.Contains("2.2.1"));
            server.Tag = "v2.2.2";
            server.Archive = Archive(source, 78);
            File.WriteAllText(second, "mine");
            Update();
            check("K2 §3 Modified sound blocks the entire update", File.ReadAllText(second) == "mine" && File.ReadAllBytes(first)[^1] == 77 &&
                view.Message.Contains("Shiny"));
            server.Offline = true;
            Update();
            check("K2 §4 Offline update reports failure without changing the last good release",
                File.ReadAllBytes(first)[^1] == 77 && view.Message == Texts.Get("KayOffline"));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static byte[] Archive(string source, byte marker, string? extra = null, bool missing = false)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            if (!missing)
                foreach (string name in new[] { "Kay/Chaaaaos.mp3", "Kay/Shiny.mp3" })
                {
                    using var output = zip.CreateEntry(name).Open();
                    output.Write(File.ReadAllBytes(Path.Combine(source, name)));
                    output.WriteByte(marker);
                }
            if (extra != null)
            {
                var entry = zip.CreateEntry(extra);
                if (extra == "Kay/link.mp3")
                    entry.ExternalAttributes = 0xA000 << 16;
                using var output = entry.Open();
                if (extra == "Kay/fake.mp3")
                    output.Write("not audio"u8);
                else if (extra != "Kay/empty.mp3")
                    output.Write(File.ReadAllBytes(Path.Combine(source, "Kay/Shiny.mp3")));
            }
        }
        return buffer.ToArray();
    }

    // Only the two public GitHub calls are expected.
    private sealed class Releases : HttpMessageHandler
    {
        public string Agent { get; private set; } = "";
        public List<string> Requests { get; } = [];
        public string Tag { get; set; } = "v2.1.1";
        public byte[] Archive { get; set; } = [];
        public bool Offline { get; set; }
        public bool Invalid { get; set; }
        public bool OnlyLegacy { get; set; }
        public int? Size { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Offline)
                throw new HttpRequestException();
            Agent = request.Headers.UserAgent.ToString();
            Requests.Add(request.RequestUri!.AbsoluteUri);
            string hash = Invalid ? new string('0', 64) : Convert.ToHexStringLower(SHA256.HashData(Archive));
            var assets = new List<object> { new { name = "Kay-Filters.zip", digest = "sha256:" + hash, size = Archive.Length } };
            if (!OnlyLegacy)
                assets.Add(new { name = "Kay-Sounds.zip", digest = "sha256:" + hash, size = Size ?? Archive.Length });
            return Task.FromResult(new HttpResponseMessage
            {
                Content = request.RequestUri.Host == "api.github.com"
                    ? new StringContent(JsonSerializer.Serialize(new
                    {
                        tag_name = Tag,
                        assets
                    }))
                    : new ByteArrayContent(Archive)
            });
        }
    }
}

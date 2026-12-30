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
            string normal = Path.Combine(root.FullName, "Kay Endgame.filter");
            string strict = Path.Combine(root.FullName, "Kay Endgame Strict.filter");
            string config = Path.Combine(root.FullName, "poe2_production_Config.ini");
            string sound = Path.Combine(root.FullName, "Kay", "Chaaaaos.mp3");
            var server = new Releases();
            using var client = new HttpClient(server);
            var view = new KayViewModel(config, client);
            void Install() => view.Install.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
            void Update() => view.Update.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(8)).GetAwaiter().GetResult();
            // Start with a managed older installation, as on a machine upgraded from Lens 2.1.0.
            KayInstaller.Apply(root.FullName, new KayRelease(new Version(2, 0, 3), new() { ["Kay Endgame.filter"] = [42] }));
            server.Tag = "v2.1";
            server.Archive = Archive(source, "short");
            Update();
            check("F6 §3 Short Kay tags update an older pack using the original URL",
                server.Requests.Last().EndsWith("/download/v2.1/Kay-Filters.zip") && File.ReadAllText(normal).EndsWith("short")
                && view.Message.Contains("2.1.0"));
            server.Tag = "v2.0.9";
            server.Archive = Archive(source, "older");
            Update();
            check("F6 §3 A short tag protects against older patch releases", File.ReadAllText(normal).EndsWith("short"));
            foreach (string tag in new[] { "v2", "v2.2-beta", "v2.1.2.3", "v2.1/other" })
            {
                int count = server.Requests.Count;
                server.Tag = tag;
                Update();
                check($"F6 §3 Invalid tag {tag} stops before the asset request", server.Requests.Count == count + 1
                    && view.Message == Texts.Get("KayInvalid") && File.ReadAllText(normal).EndsWith("short"));
            }
            server.Requests.Clear();
            server.Tag = "v2.1.1";
            Install();
            view.Use(config);
            check("K1 §1 Opening and installing never contacts GitHub", server.Requests.Count == 0 && File.Exists(normal));
            server.Archive = Archive(source, "second");
            server.Invalid = true;
            Update();
            check("K1 §4 A bad digest keeps the original filter", server.Requests.Count == 2 && !File.ReadAllText(normal).EndsWith("second"));
            server.Invalid = false;
            server.Archive = Archive(source, "second", "../outside.filter");
            Update();
            check("K1 §4 A foreign entry rejects the whole archive", server.Requests.Count == 4 && !File.ReadAllText(normal).EndsWith("second"));
            server.Archive = Archive(source, "second", missing: true);
            Update();
            check("K1 §4 Missing voice rejects the whole archive", server.Requests.Count == 6 && !File.ReadAllText(normal).EndsWith("second"));
            server.Archive = Archive(source, "second");
            Update();
            check("F4 §1 Kay requests identify the running version", server.Agent == Poe2Pricer.Core.AppInfo.UserAgent);
            check("K1 §3 Only the fixed public release is used", server.Requests.TakeLast(2).SequenceEqual(new[]
            {
                "https://api.github.com/repos/labaznov/poe2-kay-filters/releases/latest",
                "https://github.com/labaznov/poe2-kay-filters/releases/download/v2.1.1/Kay-Filters.zip"
            }));
            check("K1 §3 Update replaces both filters and shows the release", File.ReadAllText(normal).EndsWith("second") &&
                File.ReadAllText(strict).EndsWith("second") && view.Message.Contains("2.1.1"));
            check("K1 §3 A release also updates its voice files", File.ReadAllBytes(sound)[^1] == 98);
            view = new KayViewModel(config, client);
            Install();
            check("K1 §3 Reinstall after restarting cannot downgrade a new release", File.ReadAllText(normal).EndsWith("second"));
            server.Tag = "v2.1.2";
            server.Archive = Archive(source, "third");
            using (var locked = File.Open(strict, FileMode.Open, FileAccess.Read, FileShare.Read))
                Update();
            check("K1 §4 A locked second filter leaves the first one intact", File.ReadAllText(normal).EndsWith("second") && File.ReadAllText(strict).EndsWith("second"));
            Update();
            check("K1 §3 Another update works after unlocking", File.ReadAllText(strict).EndsWith("third"));
            server.Tag = "v2.1.3";
            server.Archive = Archive(source, "fourth");
            File.WriteAllText(sound, "mine");
            Update();
            check("K1 §4 Modified sound blocks the entire update", File.ReadAllText(sound) == "mine" && File.ReadAllText(normal).EndsWith("third") &&
                view.Message.Contains("Chaaaaos"));
            server.Offline = true;
            Update();
            check("K1 §4 Offline update reports failure without changing the last good release",
                File.ReadAllText(strict).EndsWith("third") && view.Message == Poe2Pricer.Core.Texts.Get("KayOffline"));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static byte[] Archive(string source, string marker, string? extra = null, bool missing = false)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            foreach (string file in Directory.GetFiles(source, "*.filter").Concat(Directory.GetFiles(Path.Combine(source, "Kay"), "*.mp3")))
            {
                if (missing && file.EndsWith("Shiny.mp3"))
                    continue;
                using var output = zip.CreateEntry(Path.GetRelativePath(source, file).Replace('\\', '/')).Open();
                output.Write(File.ReadAllBytes(file));
                if (file.EndsWith(".filter"))
                    output.Write(System.Text.Encoding.UTF8.GetBytes("\n# " + marker));
                if (file.EndsWith("Chaaaaos.mp3"))
                    output.WriteByte(98);
            }
            if (extra != null)
                zip.CreateEntry(extra);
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

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (Offline)
                throw new HttpRequestException();
            Agent = request.Headers.UserAgent.ToString();
            Requests.Add(request.RequestUri!.AbsoluteUri);
            string hash = Invalid ? new string('0', 64) : Convert.ToHexStringLower(SHA256.HashData(Archive));
            return Task.FromResult(new HttpResponseMessage
            {
                Content = request.RequestUri.Host == "api.github.com"
                    ? new StringContent(JsonSerializer.Serialize(new
                    {
                        tag_name = Tag,
                        assets = new[] { new { name = "Kay-Filters.zip", digest = "sha256:" + hash, size = Archive.Length } }
                    }))
                    : new ByteArrayContent(Archive)
            });
        }
    }
}

using System.IO;
using System.Text.Json;
using System.Windows.Documents;
using System.Windows.Controls;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.Input;
using Poe2Pricer.Core;
using Poe2Pricer.Ui.ViewModels;
using Poe2Pricer.Ui.Views;

// The controls run against real files in a private game folder. No installed filter is opened for writing.
internal static class KayTests
{
    public static void Run(Action<string, bool> check)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            string game = root.FullName;
            string audio = Path.Combine(game, "Kay");
            string shiny = Path.Combine(audio, "Shiny.mp3");
            string state = Path.Combine(game, ".exile-lens-kay.json");
            var profile = new Settings { GameConfigFile = Path.Combine(game, "poe2_production_Config.ini") };
            var model = new MainViewModel(profile, ["League"], RumourBook.LoadCached(game), store: _ => { }, storeLanguage: _ => { });
            var window = new MainWindow(model, "");
            WindowPicture.Of(window, 6);
            void Click(string name)
            {
                var frame = new DispatcherFrame();
                Exception? failure = null;
                window.Dispatcher.BeginInvoke(async () =>
                {
                    try
                    {
                        if (window.FindName(name) is Button { Command: IAsyncRelayCommand command })
                            await command.ExecuteAsync(null).WaitAsync(TimeSpan.FromSeconds(8));
                    }
                    catch (Exception error) { failure = error; }
                    finally { frame.Continue = false; }
                });
                Dispatcher.PushFrame(frame);
                if (failure != null)
                    throw failure;
            }
            check("K2 §1 Kay offers distinct install and GitHub buttons",
                window.FindName("kayInstall") is Button && window.FindName("kayUpdate") is Button);
            check("K2 §1 Both website links point to the assigned filters",
                window.FindName("kayEndgame") is Hyperlink a && window.FindName("kayStrict") is Hyperlink b &&
                a.NavigateUri.AbsoluteUri == "https://pathofexile2.com/ru/item-filter/pdQR2XSQ" &&
                b.NavigateUri.AbsoluteUri == "https://pathofexile2.com/ru/item-filter/4DoRmJhJ");
            check("F10 §1 Uber Strict opens the third GGG subscription",
                window.FindName("kayUberStrict") is Hyperlink uber &&
                uber.NavigateUri.AbsoluteUri == "https://pathofexile2.com/ru/item-filter/g3Y97yHE");
            check("F10 §2 All languages explain the level 20 threshold beside the subscription",
                Texts.Languages.All(l => Texts.In(l, "KaySubscribeUberStrict").Contains("Kay Endgame Uber Strict") &&
                    Texts.In(l, "KayUberStrict").Contains("20")));
            check("K2 §1 Install and subscribe are separate actions in Russian",
                Texts.In("ru", "KayInstall") == "Установить звуки Kay" &&
                Texts.In("ru", "KaySubscribe") == "Подписаться на Kay Endgame" &&
                Texts.In("ru", "KaySubscribeStrict") == "Подписаться на Kay Endgame Strict");
            check("K2 §1 Each language explains selection and reload",
                Texts.Languages.All(l => Texts.In(l, "KayHelp").Contains("PoE 2") && Texts.In(l, "KayHelp").Contains('↻')));
            check("K2 §1 Opening the window waits for a click", !Directory.EnumerateFileSystemEntries(game).Any());
            var pack = KayRelease.Bundled();
            check("F7 §1 The complete pack matches v2.1.3", pack.Version == new Version(2, 1, 3) && pack.Files.Count == 81);
            Click("kayInstall");
            check("K2 §1 Install shows the actual sound count", model.Kay.Message.Contains("81"));
            check("K2 §2 Only the receipt and Kay folder appear in a clean folder",
                Directory.GetFileSystemEntries(game).Length == 2 && File.Exists(state) && Directory.Exists(audio));
            check("K2 §2 Every sound is directly under Kay and matches the pack",
                Directory.GetFileSystemEntries(audio).Length == 81 && File.Exists(shiny) &&
                pack.Files.All(p => p.Key.StartsWith("Kay/") && p.Key.EndsWith(".mp3") &&
                    File.ReadAllBytes(Path.Combine(game, p.Key)).SequenceEqual(p.Value)));
            File.SetLastWriteTimeUtc(shiny, DateTime.UnixEpoch);
            File.SetLastWriteTimeUtc(state, DateTime.UnixEpoch);
            Click("kayInstall");
            check("K2 §3 Identical reinstall does not rewrite files or the receipt",
                File.GetLastWriteTimeUtc(shiny) == DateTime.UnixEpoch && File.GetLastWriteTimeUtc(state) == DateTime.UnixEpoch);
            check("K2 §1 Reopening Kay shows the verified version", Status(model, "KayCurrent", "2.1.3", 81));
            if (Environment.GetEnvironmentVariable("EXILE_KAY_PREVIEW") is { Length: > 0 } path)
            {
                var language = model.Language;
                foreach (string locale in Texts.Languages)
                {
                    model.Language = model.Languages.Single(l => l.Code == locale);
                    WindowPicture.Save(WindowPicture.Of(new MainWindow(model, ""), 6), Path.ChangeExtension(path, locale + ".png"));
                }
                model.Language = language;
            }
            File.Delete(shiny);
            check("K2 §3 A missing sound is visible on the next visit", Status(model, "KayIncomplete", "Kay/Shiny.mp3"));
            Click("kayInstall");
            check("K2 §3 Reinstall restores a missing sound", File.Exists(shiny));
            File.WriteAllText(shiny, "mine");
            check("K2 §3 Edited sound is visible on the next visit", Status(model, "KayConflict", "Kay/Shiny.mp3"));
            Click("kayInstall");
            check("K2 §3 Install replaces an edited sound and reports its preserved copy",
                File.ReadAllBytes(shiny).SequenceEqual(pack.Files["Kay/Shiny.mp3"]) && Preserved(game, "Shiny.mp3", "mine", model));
            Click("kayInstall");
            check("K2 §3 Repeated install does not duplicate a backup", Directory.GetDirectories(game, "Kay-backup-*").Length == 1);
            File.SetLastWriteTimeUtc(shiny, DateTime.UnixEpoch);
            // The public 2.1.1 update has one fewer voice than 2.1.2.
            string missing = "Kay/Oppa gandam style Heeeeyyyy sexy baby.mp3";
            var hashes = pack.Files.Where(p => p.Key != missing).ToDictionary(p => p.Key, p => KayRelease.Digest(p.Value));
            File.Delete(Path.Combine(game, missing));
            File.WriteAllBytes(state, JsonSerializer.SerializeToUtf8Bytes(new { Version = "2.1.1", Hashes = hashes }));
            check("K2 §1 Offer the full pack over 2.1.1",
                Status(model, "KayOlder", "2.1.1", 80) && model.Kay.Message.Contains("80"));
            Click("kayInstall");
            check("K2 §3 Add the missing voice without rewriting the other 80", File.Exists(Path.Combine(game, missing)) &&
                File.GetLastWriteTimeUtc(shiny) == DateTime.UnixEpoch);
            Migration(check, game, pack, model, () => Click("kayInstall"));
            Task.Run(() => KayReleaseTests.Run(check, game)).WaitAsync(TimeSpan.FromSeconds(35)).GetAwaiter().GetResult();
        }
        finally
        {
            root.Delete(true);
        }
    }

    private static bool Preserved(string game, string name, string expected, MainViewModel model) =>
        Directory.GetDirectories(game, "Kay-backup-*").Any(folder =>
            model.Kay.Message.Contains(Path.GetFileName(folder)) && File.Exists(Path.Combine(folder, name)) &&
            File.ReadAllText(Path.Combine(folder, name)) == expected);

    private static bool Status(MainViewModel model, string key, string detail, int count = 0)
    {
        var reopened = new MainWindow(model, "");
        WindowPicture.Of(reopened, 6);
        string expected = Texts.Get(key, detail, count);
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(20) };
        var deadline = DateTime.UtcNow.AddSeconds(2);
        timer.Tick += (_, _) => frame.Continue = model.Kay.Message != expected && DateTime.UtcNow < deadline;
        timer.Start();
        Dispatcher.PushFrame(frame);
        timer.Stop();
        return reopened.FindName("kayStatus") is TextBlock status && status.Text == expected;
    }

    private static void Migration(Action<string, bool> check, string game, KayRelease pack, MainViewModel model, Action install)
    {
        // Names from the 2.2.0 receipt. K2 preserves every matching byte and drops filter ownership.
        string[] legacy = [
            "Kay/Amogus.mp3", "Kay/Ara Ara - exalted orb.mp3", "Kay/Arigato.mp3",
            "Kay/Ayaya.mp3", "Kay/Blink.mp3", "Kay/Boom.mp3",
            "Kay/Chaaaaos.mp3", "Kay/Cool.mp3", "Kay/Everything Dies.mp3",
            "Kay/Exalted Yumm.mp3", "Kay/Get It.mp3", "Kay/Good Job Exile.mp3",
            "Kay/Honk.mp3", "Kay/Jealous.mp3", "Kay/Kyuuu - chaos orb.mp3",
            "Kay/Laugh.mp3", "Kay/Loot.mp3", "Kay/Meh.mp3",
            "Kay/Minions.mp3", "Kay/More.mp3", "Kay/Moshi Moshi.mp3",
            "Kay/Nani Nani.mp3", "Kay/Nani.mp3", "Kay/Omae wa mou shindeiru.mp3",
            "Kay/Omedetou.mp3", "Kay/OMG.mp3", "Kay/Ooo.mp3",
            "Kay/Pop Pop Pop.mp3", "Kay/Pop.mp3", "Kay/Ready.mp3",
            "Kay/Shiny.mp3", "Kay/Shushpunchik.mp3", "Kay/Stack.mp3",
            "Kay/Star.mp3", "Kay/Still Sane Exile.mp3", "Kay/Upgrade.mp3",
            "Kay/Woohoo.mp3", "Kay/Wow.mp3", "Kay/Yattah.mp3",
            "Kay/Yay.mp3", "Kay/Yoink.mp3", "Kay/You have to corrupt this.mp3"
        ];
        string receipt = Path.Combine(game, ".exile-lens-kay.json");
        var hashes = legacy.ToDictionary(name => name, name => KayRelease.Digest(pack.Files[name]));
        foreach (string file in Directory.GetFiles(Path.Combine(game, "Kay"), "*.mp3"))
            if (!hashes.ContainsKey("Kay/" + Path.GetFileName(file)))
                File.Delete(file);
        foreach (string name in new[] { "Kay Endgame.filter", "Kay Endgame Strict.filter" })
        {
            hashes[name] = KayRelease.Digest([42]);
            File.WriteAllText(Path.Combine(game, name), "custom");
        }
        var original = JsonSerializer.SerializeToUtf8Bytes(new { Version = "2.1.0", Hashes = hashes });
        File.WriteAllBytes(receipt, original);
        Directory.CreateDirectory(Path.Combine(game, "OnlineFilters"));
        string[] untouched = ["OnlineFilters/keep.filter", "Kay/Personal.mp3", "poe2_production_Config.ini"];
        foreach (string name in untouched)
            File.WriteAllText(Path.Combine(game, name), "private");
        check("K2 §1 Older sounds are verified separately from the filters and offer offline upgrade",
            Status(model, "KayOlder", "2.1.0", 42) && model.Kay.Message.Contains("2.1.0"));
        string added = Path.Combine(game, "Kay", "Whistle.mp3");
        File.WriteAllText(added, "custom");
        string old = Path.Combine(game, "Kay", "Cool.mp3");
        File.WriteAllText(old, "edited");
        using (File.Open(added, FileMode.Open, FileAccess.Read, FileShare.Read))
            install();
        check("K2 §3 A locked later file rolls back the manual replacement and the receipt",
            File.ReadAllText(old) == "edited" && File.ReadAllText(added) == "custom" &&
            File.ReadAllBytes(receipt).SequenceEqual(original) && Directory.GetFiles(Path.Combine(game, "Kay")).Length == 44 &&
            model.Kay.Message == Texts.Get("KayWriteError"));
        install();
        check("K2 §3 Replace old and manually copied sounds in one click and retain both originals",
            File.ReadAllBytes(added).SequenceEqual(pack.Files["Kay/Whistle.mp3"]) &&
            File.ReadAllBytes(old).SequenceEqual(pack.Files["Kay/Cool.mp3"]) &&
            Preserved(game, "Whistle.mp3", "custom", model) && Preserved(game, "Cool.mp3", "edited", model));
        var result = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(receipt))!;
        var keys = result["Hashes"].EnumerateObject().Select(p => p.Name).ToArray();
        check("K2 §3 Migration keeps the 42 old sounds and adds all 39 new ones",
            File.Exists(added) && keys.Length == 81 && legacy.All(keys.Contains) && keys.All(k => k.EndsWith(".mp3")) &&
            File.GetLastWriteTimeUtc(Path.Combine(game, "Kay/Shiny.mp3")) == DateTime.UnixEpoch);
        check("K2 §3 Legacy filters keep their edits", Directory.GetFiles(game, "*.filter").Length == 2 &&
            Directory.GetFiles(game, "*.filter").All(f => File.ReadAllText(f) == "custom"));
        check("K2 §3 Config, personal audio and subscriptions remain intact",
            untouched.All(f => File.ReadAllText(Path.Combine(game, f)) == "private"));
    }
}

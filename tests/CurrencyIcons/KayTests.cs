using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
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
            string normal = Path.Combine(game, "Kay Endgame.filter");
            string strict = Path.Combine(game, "Kay Endgame Strict.filter");
            string audio = Path.Combine(game, "Kay");
            string personal = Path.Combine(Directory.CreateDirectory(Path.Combine(game, "OnlineFilters")).FullName, "mine");
            File.WriteAllText(personal, "Keep");
            static string Digest(string file) => File.Exists(file) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) : "";
            var profile = new Settings { GameConfigFile = Path.Combine(game, "poe2_production_Config.ini") };
            var model = new MainViewModel(profile, ["League"], RumourBook.LoadCached(game), store: _ => { });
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
            check("K1 §1 Kay offers distinct install and GitHub buttons",
                window.FindName("kayInstall") is Button && window.FindName("kayUpdate") is Button);
            check("K1 §1 Each language explains selection and reload",
                Texts.Languages.All(l => Texts.In(l, "KayHelp").Contains("PoE 2")));
            check("K1 §1 Opening the window waits for a click", !File.Exists(normal) && !Directory.Exists(audio));
            check("F6 §2 The bundled Kay version matches the current pack", KayRelease.Bundled().Version == new Version(2, 1, 0)
                && Texts.Languages.All(l => !Texts.In(l, "KayReady").Contains("2.0.3")));
            Click("kayInstall");
            check("K1 §2 F6 §2 Install ships the exact Endgame filter", Digest(normal) == "d19b61bd58c8e01a86408a33e1893069019a9be8ef0eccfd5af831c9345bab7f");
            check("K1 §2 F6 §2 Install ships the exact Strict filter", Digest(strict) == "71bed84161428852cc9a15c40c044e75949f662ea9c498df6915b1df8d0dd2f0");
            check("K1 §2 Both filters have all their sounds",
                File.Exists(strict) && File.Exists(normal) && Directory.Exists(audio) && Directory.GetFiles(audio, "*.mp3").Length == 42 &&
                new[] { normal, strict }.All(file => Regex.Matches(File.ReadAllText(file), @"CustomAlertSound\w* ""([^""]+)""")
                    .All(m => File.Exists(Path.Combine(game, m.Groups[1].Value)))));
            check("K1 §2 Only the two filters are installed alongside existing subscriptions",
                Directory.GetFiles(game, "*.filter").Length == 2 && File.ReadAllText(personal) == "Keep" && !File.Exists(profile.GameConfigFile));
            if (File.Exists(normal))
                File.SetLastWriteTimeUtc(normal, DateTime.UnixEpoch);
            Click("kayInstall");
            check("K1 §2 Reinstallation leaves matching files alone", File.GetLastWriteTimeUtc(normal) == DateTime.UnixEpoch);
            if (File.Exists(strict) && File.Exists(normal))
                Task.Run(() => KayReleaseTests.Run(check, game)).WaitAsync(TimeSpan.FromSeconds(35)).GetAwaiter().GetResult();
            if (Environment.GetEnvironmentVariable("EXILE_KAY_PREVIEW") is { Length: > 0 } path && window.FindName("kayInstall") is Button)
            {
                string language = Texts.Language;
                Texts.Language = "ru";
                WindowPicture.Save(WindowPicture.Of(new MainWindow(model, ""), 6), path);
                Texts.Language = language;
            }
            File.WriteAllText(strict, "My changes");
            File.Delete(normal);
            Click("kayInstall");
            check("K1 §4 Conflicts stop installation before any writes",
                !File.Exists(normal) && File.ReadAllText(strict) == "My changes" && window.FindName("kayStatus") is TextBlock status && status.Text.Contains("Strict"));
        }
        finally
        {
            root.Delete(true);
        }
    }
}

using System.IO;
using System.Net.Http;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Poe2Pricer.Core;

namespace Poe2Pricer.Ui.ViewModels;

// Installation is offline. Only the explicit update command can request a release.
public sealed class KayViewModel : ObservableObject
{
    private static readonly HttpClient Client = new();
    private readonly HttpClient client;
    private bool busy;
    private int revision;
    private KayResult result = new("KayReady");

    public KayViewModel(string? config, HttpClient? client = null)
    {
        this.client = client ?? Client;
        Install = new AsyncRelayCommand(() => ApplyAsync(false), () => !busy);
        Update = new AsyncRelayCommand(() => ApplyAsync(true), () => !busy);
        Use(config);
        Texts.Changed += () => OnPropertyChanged(nameof(Message));
    }

    public string Folder { get; private set => SetProperty(ref field, value); } = "";
    public string Message => Texts.Get(result.Key, result.Detail, result.Sounds) +
        (result.Backup == null ? "" : Environment.NewLine + Texts.Get("KayBackup", result.Backup));
    public IAsyncRelayCommand Install { get; }
    public IAsyncRelayCommand Update { get; }

    public void Use(string? config)
    {
        string folder = Path.GetDirectoryName(new GameConfig(config).File) ?? "";
        if (folder == Folder)
            return;
        revision++;
        Folder = folder;
        OnPropertyChanged(nameof(SoundFolder));
        Report(new("KayReady"));
    }

    public string SoundFolder => Folder.Length == 0 ? "" : Path.Combine(Folder, "Kay");

    // Recheck local edits on every visit, without delaying startup or replacing a newer action.
    public async Task InspectAsync()
    {
        if (busy)
            return;
        int current = ++revision;
        string folder = Folder;
        KayResult outcome;
        try
        {
            outcome = await Task.Run(() => KayInstaller.Inspect(folder));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            outcome = new("KayReadError");
        }
        if (revision == current)
            Report(outcome);
    }

    private void Report(KayResult value)
    {
        result = value;
        OnPropertyChanged(nameof(Message));
    }

    private void Busy(bool value)
    {
        busy = value;
        Install.NotifyCanExecuteChanged();
        Update.NotifyCanExecuteChanged();
    }

    private async Task ApplyAsync(bool update)
    {
        if (busy)
            return;
        int current = ++revision;
        string folder = Folder;
        Busy(true);
        Report(new(update ? "KayChecking" : "KayInstalling"));
        KayResult outcome;
        try
        {
            outcome = await Task.Run(async () => update
                ? KayInstaller.Apply(folder, await KayRelease.DownloadAsync(client))
                : KayInstaller.Install(folder));
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            outcome = new("KayOffline");
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or InvalidOperationException
            or KeyNotFoundException or ArgumentException or EndOfStreamException or FormatException)
        {
            outcome = new("KayInvalid");
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            outcome = new("KayWriteError");
        }
        finally
        {
            Busy(false);
        }
        if (revision == current)
            Report(outcome);
    }
}

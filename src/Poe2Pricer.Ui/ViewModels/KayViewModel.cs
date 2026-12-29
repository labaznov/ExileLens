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
    public string Message => Texts.Get(result.Key, result.Detail);
    public IAsyncRelayCommand Install { get; }
    public IAsyncRelayCommand Update { get; }

    public void Use(string? config)
    {
        string folder = Path.GetDirectoryName(new GameConfig(config).File) ?? "";
        if (folder == Folder)
            return;
        Folder = folder;
        Report(new("KayReady"));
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
        string folder = Folder;
        Busy(true);
        Report(new(update ? "KayChecking" : "KayInstalling"));
        try
        {
            var outcome = await Task.Run(async () => KayInstaller.Apply(folder,
                update ? await KayRelease.DownloadAsync(client) : KayRelease.Bundled()));
            if (Folder == folder)
                Report(outcome);
        }
        catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
        {
            Report(new("KayOffline"));
        }
        catch (Exception error) when (error is JsonException or InvalidDataException or InvalidOperationException
            or KeyNotFoundException or ArgumentException or EndOfStreamException or FormatException)
        {
            Report(new("KayInvalid"));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Report(new("KayWriteError"));
        }
        finally
        {
            Busy(false);
        }
    }
}

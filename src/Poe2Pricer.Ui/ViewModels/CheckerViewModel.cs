using System.Collections.ObjectModel;
using System.Text.Json.Nodes;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Poe2Pricer.Core;
using Poe2Pricer.Core.Market;

namespace Poe2Pricer.Ui.ViewModels;

// A tab name is copied exactly, including price notes automatically set by the game.
public sealed record CheckerTab(string Name, int Count)
{
    public override string ToString() => $"{Name}  ·  {Count}";
}

// One result covers the full item footprint and can be reworded without another lookup.
public sealed class CheckerTile(CheckerItem item, int cell) : ObservableObject
{
    public int Left => item.X * cell;
    public int Top => item.Y * cell;
    public int Width => item.Width * cell;
    public int Height => item.Height * cell;
    public string Name => item.Name;
    public ImageSource? Image { get; set => SetProperty(ref field, value); }
    public CheckerQuote? Quote { get; set; }
    public string Price { get; private set => SetProperty(ref field, value); } = "…";
    public string Count { get; private set => SetProperty(ref field, value); } = "";
    public string Detail { get; private set => SetProperty(ref field, value); } = item.Name;
    public CheckerFrame Frame { get; private set; }
    public string Colour { get; private set => SetProperty(ref field, value); } = "Transparent";

    public void Unavailable()
    {
        if (Quote is null && Price == "…")
        {
            Price = "?";
            Detail = Name + Environment.NewLine + Texts.Get("CheckerFailed");
        }
    }

    public void Show(string unit, CheckerSettings settings, IReadOnlyList<CheckerLimitViewModel> bands)
    {
        if (Quote is null)
            return;
        string text = Quote.Text(unit);
        Price = text.Split(' ')[0];
        Count = Quote.Sellers is > 0 and < 5 ? Quote.Sellers.ToString() : "";
        Frame = Quote.Frame(settings);
        Colour = Frame == CheckerFrame.None ? "Transparent" : bands[(int)Frame - 1].Colour;
        if (Quote.Source == CheckerSource.Ninja)
        {
            Detail = $"{Name}\n{text}  ·  {Texts.Get("CheckerNinja")}";
            return;
        }
        string source = Quote.Source == CheckerSource.Cache ? Texts.Get("CheckerCached") : "Ange";
        string reason = Quote.Expanded ? Environment.NewLine + Texts.Get("CheckerExpanded") : "";
        Detail = $"{Name}\n{text}  ·  {source}  ·  {Texts.Get("CheckerSellers", Quote.Sellers)}{reason}";
    }
}

// One explicit account lookup supplies the list. Only the chosen tab triggers comparisons.
public sealed class CheckerViewModel : ObservableObject
{
    private readonly CheckerSettingsViewModel editor;
    private CheckerSettings settings = new();
    private CheckerTabs? snapshot;
    private CancellationTokenSource? active;
    private string? running;
    public TimeProvider? Schedule { get; set; }
    public Func<Task>? Prepare { get; set; }
    public Func<string?> League { get; set; } = () => null;
    public Func<IEnumerable<string>> Exclusions { get; set; } = () => [];
    public Func<string, string, CancellationToken, Task<CheckerTabs>>? Discover { get; set; }
    public Func<string, string, JsonObject, decimal, CheckerQuote?>? Preview { get; set; }
    public Func<string, string, JsonObject, decimal, CancellationToken, Task<CheckerQuote>>? Evaluate { get; set; }
    public Func<string, CancellationToken, Task<ImageSource?>>? Art { get; set; }
    public IAsyncRelayCommand LoadCommand { get; }
    public IAsyncRelayCommand CheckCommand { get; }
    public IRelayCommand StopCommand { get; }
    public IReadOnlyList<int> Sizes { get; } = [12, 24];
    public ObservableCollection<CheckerTile> Tiles { get; } = [];
    public IReadOnlyList<CheckerTab> Tabs { get; private set => SetProperty(ref field, value); } = [];
    public string Status { get; private set => SetProperty(ref field, value); } = "";
    public string Timer { get; private set => SetProperty(ref field, value); } = "";
    public bool Enlarged { get; set => SetProperty(ref field, value); }
    public int Cell => 52;
    public int Side => (Size ?? 0) * Cell;
    public bool Idle => active is null;

    public CheckerViewModel(CheckerSettingsViewModel editor)
    {
        this.editor = editor;
        LoadCommand = new AsyncRelayCommand(() => RunAsync(true), () => Idle && !string.IsNullOrWhiteSpace(Account));
        CheckCommand = new AsyncRelayCommand(() => RunAsync(false), () => Idle && Selected is not null && Size is 12 or 24);
        StopCommand = new RelayCommand(() => active?.Cancel(), () => !Idle);
        Texts.Changed += Refresh;
    }

    public string Account
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Clear();
        }
    } = "";

    public CheckerTab? Selected
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                Tiles.Clear();
                CheckCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public int? Size
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
            {
                Tiles.Clear();
                OnPropertyChanged(nameof(Side));
                CheckCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string Unit
    {
        get;
        set
        {
            if (SetProperty(ref field, value))
                Refresh();
        }
    } = "ex";

    public void Refresh()
    {
        if ((snapshot?.League ?? running) is { } league && League() != league)
        {
            Clear();
            return;
        }
        settings = editor.Read() ?? settings;
        foreach (var tile in Tiles)
            tile.Show(Unit, settings, editor.Bands);
    }

    private void Clear()
    {
        active?.Cancel();
        snapshot = null;
        Selected = null;
        Tabs = [];
        Tiles.Clear();
        Status = "";
        LoadCommand.NotifyCanExecuteChanged();
    }

    private void Busy(CancellationTokenSource? source)
    {
        active = source;
        OnPropertyChanged(nameof(Idle));
        LoadCommand.NotifyCanExecuteChanged();
        CheckCommand.NotifyCanExecuteChanged();
        StopCommand.NotifyCanExecuteChanged();
    }

    private async Task RunAsync(bool discover)
    {
        if (!Idle)
            return;
        if (discover)
            Clear();
        if (League() is not { Length: > 0 } league || Discover is null || Evaluate is null)
        {
            Status = Texts.Get("TradeNoRates");
            return;
        }
        if (!discover && snapshot?.League != league)
        {
            Clear();
            Status = Texts.Get("CheckerReload");
            return;
        }
        using var source = new CancellationTokenSource();
        running = league;
        Busy(source);
        try
        {
            // NinjaPrices immediately serves a ready book and refreshes it in the background.
            if (Prepare is not null)
                await Prepare().WaitAsync(source.Token);
            source.Token.ThrowIfCancellationRequested();
            if (discover)
            {
                Status = Texts.Get("CheckerLoading");
                var found = await Discover(league, Account.Trim(), source.Token);
                source.Token.ThrowIfCancellationRequested();
                if (League() != found.League)
                {
                    Status = Texts.Get("CheckerReload");
                    return;
                }
                snapshot = found;
                Tabs = found.Tabs.Select(t => new CheckerTab(t.Key, t.Value.Count)).OrderBy(t => t.Name).ToArray();
                Status = Tabs.Count == 0 ? Texts.Get("CheckerEmpty") : Summary(league);
            }
            else if (snapshot is not null && Selected is not null && Size is { } size)
                await CheckAsync(snapshot, Selected.Name, size, source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested)
        {
            Status = Texts.Get(League() == league ? "CheckerStopped" : "CheckerReload");
        }
        catch (TradeNotAskedException e)
        {
            Status = e.Message;
        }
        catch (Exception e) when (TradeClient.IsFault(e) || e is ArgumentException or System.IO.IOException or NotSupportedException)
        {
            Status = Texts.Get("CheckerFailed");
        }
        finally
        {
            foreach (var tile in Tiles)
                tile.Unavailable();
            running = null;
            Busy(null);
        }
    }

    private string Summary(string league) => snapshot?.Partial == true ? league + " · " + Texts.Get("CheckerPartial") : league;

    private async Task CheckAsync(CheckerTabs found, string tab, int size, CancellationToken token)
    {
        if (editor.Read() is not { } options)
        {
            Status = Texts.Get("InvalidChecker");
            return;
        }
        settings = options;
        var grid = new CheckerGrid(found.Owner, tab, size, Exclusions());
        var items = grid.Read(found.Tabs[tab]).OrderBy(i => i.Y).ThenBy(i => i.X).ToArray();
        Tiles.Clear();
        foreach (var item in items)
        {
            var tile = new CheckerTile(item, Cell) { Quote = Preview?.Invoke(found.League, found.Owner, item.Item, options.Tolerance) };
            tile.Show(Unit, settings, editor.Bands);
            Tiles.Add(tile);
        }
        var pending = Enumerable.Range(0, items.Length)
            .Where(i => Tiles[i].Quote?.Source != CheckerSource.Cache)
            .OrderBy(i => Tiles[i].Quote is not null).ToArray();
        int done = items.Length - pending.Length;
        Status = Summary(found.League) + $"  ·  {done} / {items.Length}";
        await Task.WhenAll(ImagesAsync(items, token), CompareAsync(found, items, pending, options, token));
    }

    private async Task ImagesAsync(CheckerItem[] items, CancellationToken token)
    {
        if (Art is null)
            return;
        for (int i = 0; i < items.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var image = await Art(items[i].Icon, token);
            token.ThrowIfCancellationRequested();
            Tiles[i].Image = image;
        }
    }

    private async Task CompareAsync(CheckerTabs found, CheckerItem[] items, int[] pending, CheckerSettings options, CancellationToken token)
    {
        int done = items.Length - pending.Length;
        var groups = pending.GroupBy(i => new CheckerMatch(items[i].Item, options.Tolerance).Key(found.League, found.Owner)).ToArray();
        // Wait after each completed comparison. A long rate limit must never cause a catch-up burst.
        foreach (var group in groups)
        {
            token.ThrowIfCancellationRequested();
            if (group != groups[0] && Schedule is not null)
                await CountdownAsync(null, token);
            token.ThrowIfCancellationRequested();
            if (League() != found.League)
            {
                Clear();
                Status = Texts.Get("CheckerReload");
                return;
            }
            try
            {
                var quote = await Evaluate!(found.League, found.Owner, items[group.First()].Item, options.Tolerance, token);
                token.ThrowIfCancellationRequested();
                foreach (int i in group)
                {
                    if (quote.Divine > 0 || Tiles[i].Quote is null)
                    {
                        Tiles[i].Quote = quote;
                        Tiles[i].Show(Unit, settings, editor.Bands);
                    }
                }
            }
            catch (System.Net.Http.HttpRequestException e) when (e.StatusCode == System.Net.HttpStatusCode.BadRequest)
            {
                token.ThrowIfCancellationRequested();
                foreach (int i in group)
                    Tiles[i].Unavailable();
            }
            done += group.Count();
            Status = Summary(found.League) + $"  ·  {done} / {items.Length}";
        }
    }

    public Task LimitAsync(TimeSpan wait, CancellationToken token) => CountdownAsync(wait, token);

    // Only the gap between items listens for edits. Never interrupt a trade deadline or
    // restart the elapsed time when the player changes the interval.
    private async Task CountdownAsync(TimeSpan? limit, CancellationToken token)
    {
        var clock = Schedule ?? TimeProvider.System;
        long start = clock.GetTimestamp();
        string message = limit.HasValue ? "CheckerResume" : "CheckerNext";
        CancellationTokenSource? tick = null;
        void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(editor.IntervalSeconds))
                tick?.Cancel();
        }

        if (limit is null)
            editor.PropertyChanged += Changed;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                var left = (limit ?? TimeSpan.FromSeconds(editor.IntervalSeconds)) - clock.GetElapsedTime(start);
                if (left <= TimeSpan.Zero)
                    return;
                if (limit is null && tick is null)
                    tick = CancellationTokenSource.CreateLinkedTokenSource(token);
                long seconds = (long)Math.Ceiling(left.TotalSeconds);
                Timer = Texts.Get(message, $"{seconds / 60:00}:{seconds % 60:00}");
                try
                {
                    await Task.Delay(left > TimeSpan.FromSeconds(1) ? TimeSpan.FromSeconds(1) : left, clock, tick?.Token ?? token);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested && tick?.IsCancellationRequested == true)
                {
                    tick.Dispose();
                    tick = null;
                }
            }
        }
        finally
        {
            editor.PropertyChanged -= Changed;
            tick?.Dispose();
            Timer = "";
        }
    }
}

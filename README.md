<p align="center"><img src="assets/ExileLens.svg" width="136" height="136" alt=""></p>
<h1 align="center">Exile Lens</h1>
<p align="center">Price overlay for Path of Exile 2 · Windows x64 · English / Deutsch / Русский</p>
<p align="center"><a href="https://github.com/labaznov/ExileLens/releases/latest"><strong>Download Exile Lens</strong></a> · <a href="#download-and-install">Verify &amp; install</a> · <a href="CHANGELOG.md">Changelog</a> · <a href="https://github.com/labaznov/ExileLens/actions/workflows/release.yml">Build checks</a></p>

Exile Lens shows prices next to rewards as you play. In Ritual, **red** marks a valuable item you haven't deferred, **green** marks a deferred item, and **dashed red** warns that a deferred reward may disappear. Choose the value threshold in Settings.

**Установка** · Скачайте [ZIP со встроенной .NET](https://github.com/labaznov/ExileLens/releases/latest), закройте прежний оверлей, распакуйте весь архив в новую папку и запустите `ExileLens.exe`. Сборки до 2.1.0 включительно проверяют обновления в старом репозитории. Для перехода на 2.4.1 один раз скачайте архив вручную по ссылке выше. Exile Lens сохраняет настройки Ritual Fix. Программа без подписи издателя Windows. Для Trade нужен Microsoft Edge WebView2 Runtime. На вкладке «Прайсчекер» выберите «Войти в Trade», войдите на официальном сайте и подтвердите «Использовать эту сессию».

<details>
<summary>Preview the settings · Посмотреть настройки</summary>

![Exile Lens settings](data/guide/window-settings.png)
![Настройки Exile Lens](data/guide/window-settings-ru.png)

</details>

An independent community project based on [saxe78/poe2pricer 1.6.1](https://github.com/saxe78/poe2pricer) under the [MIT license](LICENSE). See [third-party notices](THIRD_PARTY_NOTICES.md).

The overlay reads the Path of Exile 2 window and displays market prices. Exile Lens improves Ritual
recognition and rerolls, restores missing idol prices, and adds configurable currency icons, a red
Divine border, and Ritual outlines based on defer status (above 20 ex by default). English Expedition
gem rewards can use cached trade listings when you enable Trade for Expedition. See [Trust](#trust) for network requests and local data. The gameplay examples below come from the upstream guide.

| Ritual (Favours) | Stash tabs |
|---|---|
| <img src="data/guide/ritual.png" width="440" alt="Ritual window with a price at every item"> | <img src="data/guide/stash.png" width="440" alt="Orbs tab with a price at every slot, Divine values with the Divine icon"> |

| Expedition remnants | Island Rumours |
|---|---|
| <img src="data/guide/remnant-runes.png" width="440" alt="Remnant list with a price at every reward row, a class dot under the rune each row passes on and a ✗ where the rune chain carries it already"> | <img src="data/guide/rumours.png" width="440" alt="Rumour panel with the card beside it: expedition tier, rolls, the rumours with their tiers, a new one marked, a rotated one under the line"> |

| Waystone tooltip | Tablet tooltip |
|---|---|
| <img src="data/guide/waystone.png" width="440" alt="Waystone tooltip with its exact price at the right end of the title bar"> | <img src="data/guide/tablet.png" width="440" alt="Overseer Tablet tooltip with its exact price at the right end of the title bar"> |

## New in 2.4.1

The **Kay** tab now links to [Kay Endgame Uber Strict](https://pathofexile2.com/ru/item-filter/g3Y97yHE). In filter version 2.1.7, the only change from Strict is the cutoff for Uncut Skill Gems and Uncut Spirit Gems. Level 19 and below are hidden. Level 20 is visible. Support gems are unchanged. If all 81 Kay sounds are installed, you can switch filters without reinstalling them.

## New in 2.4.0

**Stash totals.** Look in the bottom right corner of a supported special tab, including the redesigned Currency tab. The first amount covers all recognised stacks with known prices. The second covers stacks whose price **per item** is strictly above your cutoff (5 ex by default). Change it in **Settings → Prices and display**. Both totals use the local price book and round once to two decimal places in div. A partial total means some stacks could not be counted or priced.

**Trade sign-in.** In **Price check**, choose **Sign in to Trade** and sign in on the official website. After returning to the site, select **Use this session**. All in-app Trade requests use this separate Microsoft Edge WebView2 profile. If the session expires, a red warning gives you a way to sign in again. Restart the interrupted search manually. **Sign out** clears the local browser profile. Prices from poe.ninja and local caches remain available independently.

**Trade in the overlay.** Enable the shared Trade switch in **Settings → Prices and display**. On **Waystones**, **Tablets** or **Expedition** (formerly Rumours), tick **Allow Trade for the overlay** for each feature you want. Click **Save**. All three permissions start off, even if an older settings file enabled live prices. **Refresh price** for a profile and **Price check** work independently of these switches.

Hovering over a waystone or tablet sends no Trade request, including in the stash. With its tooltip open, press the assigned exact-price key (default **Alt+D**) for one estimate of the recognised item. An empty result, HTTP 429, changed values or a new frame never triggers another request. A diagnostic capture sends no Trade request. Only Expedition can automatically look up gems, and only with both the shared switch and its own permission enabled.

**Rate limits.** The client shares the server pause across requests. It waits for Retry-After or 60 seconds when there is no future deadline. Find tabs and Check each allow two retries across the entire command, including pages and comparisons. Only the interrupted step is retried. After three consecutive HTTP 429 replies for one step, automatic gem lookups pause. Once the wait ends, a successful manual request for that same step lets them resume. Use Refresh price or the permitted exact-price key. A cached result does not lift the pause. Restarting the process clears these in-memory limits.

The local request log in `%LOCALAPPDATA%\poe2pricer\trade-requests.log` rotates to `trade-requests.previous.log` at 512 KiB per file. Every Trade attempt requires a successful start record before dispatch. Match results by session and id. A result of -3 marks a cancelled preparation with no dispatch. A lone start means the outcome is unknown. The log shows UTC time, source, step, attempt, duration and HTTP status (-1 for caller cancellation, -2 for timeout or transport failure). For Price check, attempts belong to one search or page. For automatic prices they track refusals of the same step across items. Each completed HTTP exchange includes a local response preview of up to 1024 UTF-8 bytes. Short errors show the service code and explanation. Identifiers and sensitive fields are masked. A delayed or unreadable body can be unavailable. No request bodies are stored.

### Recent searches

Price check remembers the five most recent searches in `checker-accounts.json` beside your settings. Select a name from the list or enter a new one. The × button clears the history. Only **Find tabs** starts a tab search.

### Kay sounds

Open **Kay** to install all 81 sounds offline, then follow Endgame, Strict or Uber Strict on the official PoE 2 website. All three subscriptions use the same sounds. You can keep your existing local filters. To use the subscription, select it in the game and reload it.

If you have 2.1.0 or earlier, download this release manually once to switch to the new update source. If you use 2.2.0, update Exile Lens before updating Kay. Its old installer expects a retired filter archive.

### Price check

1. Sign in to Trade as described above. List items in a public trade tab and allow time for indexing. Enter your **public account name** including its discriminator. Choose **Find tabs**, select a tab by name and set its size to **12×12** or **24×24**.
2. Select **Check prices**. The grid uses the coordinates returned by Trade 2. Unlisted or missing results leave empty cells. Currency Exchange items are skipped. Price check never moves items or sets asking prices.
3. Switch between Exalted, Chaos and Divine Orbs without repeating the search. Border thresholds and the default 10% roll tolerance are adjustable. Hover an estimate to see the comparison.

Exile Lens starts with cached estimates from the last **15 minutes** and approximate poe.ninja values where available. It then compares instant buyouts at Ange, favouring items without a price. The estimate is the median of the five cheapest comparable offers from distinct sellers, excluding your account. Fewer sellers or broader matches get an ≈ mark. These estimates reflect asking prices. Actual sales may differ.

The first comparison starts immediately. The default pause between comparisons is 30 seconds. Use the arrows to adjust it by one second, or type 1–600 seconds and press Enter. Changes count time already spent waiting. Click **Save** to keep the interval for future sessions. Cached results and identical items need no extra pause. A GGG rate limit takes priority. The check resumes after the wait if a retry remains. A third HTTP 429 in the same command stops the check and keeps completed estimates. You can minimize to the tray or stop the check.

### Kay

1. Click **Install Kay sounds** to install all 81 sounds. The offline [Kay Sounds v2.1.3 pack](https://github.com/labaznov/poe2-kay-filters/releases/tag/v2.1.3) includes both Meh recordings and “You have to corrupt this!” Each time you open the tab, Exile Lens verifies the files and shows the number of sounds installed.
2. Follow [Kay Endgame](https://pathofexile2.com/ru/item-filter/pdQR2XSQ), [Kay Endgame Strict](https://pathofexile2.com/ru/item-filter/4DoRmJhJ) or [Kay Endgame Uber Strict](https://pathofexile2.com/ru/item-filter/g3Y97yHE). Sign in and confirm your subscription on the PoE 2 website. Exile Lens cannot see your subscriptions.
3. In PoE 2 settings, choose the subscribed filter and click ↻ next to it. Restart the game if needed.

**Update from GitHub** checks for a new `Kay-Sounds.zip` only when clicked. The bundled pack supplies any missing voices. The update stops if a sound has personal edits. **Install Kay sounds** replaces older files with matching names in one click. It keeps a copy of modified or untracked originals in a `Kay-backup-…` folder beside `Kay` and shows the path. Identical files, unrelated sounds and existing filters stay untouched.

**По-русски** · Во вкладке «Прайсчекер» укажите публичное имя аккаунта, найдите торговую вкладку, выберите размер и запустите оценку. Во вкладке Kay нажмите «Установить звуки Kay», чтобы установить полный набор из 81 записи. Старые звуки заменятся, а копии изменённых файлов останутся рядом с папкой Kay. Выберите Endgame, Strict или Uber Strict, войдите на сайт PoE 2 и подтвердите подписку. В игре выберите фильтр из подписок, нажмите ↻ и при необходимости перезапустите игру. Кнопка «Обновить с GitHub» обновляет только звуки. Локальные фильтры сохраняются.

## Features

### In the game

- **Ritual window** (Favours): a price at every item in the grid, the best one marked. Items
  under a tooltip or a notification are left alone until it is gone.
  Chaos Orb stacks use the whole stack value when the count is readable.
  All three outlines use the same threshold in Settings. The unrounded value in Exalted
  Orbs must exceed that threshold. Confirm ambiguous rewards before rerolling.
- **Expedition remnant list** (Runeshape Combinations): a price at every reward row, with the
  stack ("3x Exalted Orb" is priced as three), and an arrow to the best reward when it is
  scrolled out of view. With the shared Trade switch and the Expedition permission enabled,
  English Skill and Support rows use the trade site. A stated gem level must match exactly.
  Without a level, ≈ marks an estimate by name.
  Searches are for uncorrupted gems of zero quality. New prices arrive one by one. Each
  result is cached locally for six hours per league, seller mode, gem and level.
- **Rune chain** of the remnants: the rune a row passes on to the later packs of the explosive
  chain gets a dot in the colour of its class (gold: good for the loot) and a ✗ when the chain
  carries it already; the chain, the runes your chosen remnants pass on in this map, stands at
  the top of the screen while the remnant list is open. The link is the row you click or
  confirm; Esc or the cancel button closes the list without one. With a controller, the name
  and effect of the row's rune stand above the list; the mouse on a chain tile shows the
  same. A map with several expeditions
  gets a row per expedition: once the game's explosives counter says all of one are placed,
  its row goes faint with a green check, and the next remnant starts a new row (the counter
  is read at window heights 1080, 1440 and 2160; a logbook is one expedition, one row). The
  classes are yours to set in the Runes tab.
- **Special stash tabs** (orbs, essences, breach, delirium, expedition, ritual, abyss, tablets,
  socketables): a price at every filled slot.
- **Island Rumours** panel of the Atlas: the community rating of each rumour next to its line,
  with your own ratings and notes on top. The panel shows three rumours at a time and rolls
  them anew when you move an item in the inventory; Exile Lens recognises the island by the sea
  chart around it and collects the rumours over the rolls: rumours seen before are listed
  under the table, new ones are marked, and an **expedition tier** sums the island up. Opening
  the panel again without moving anything shows the same three and counts as no roll; with
  three on the panel the card reminds you to move an item for more.
- **Exact price at the tooltip** of a waystone or tablet. With the shared switch and the
  matching tab permission enabled, press the exact-price key (default `Alt+D`). The price
  appears at the right of the title bar. The query uses the item's own values and mods.
  Instant Buyout listings count by default. With "incl. premium stash (online)" enabled,
  offers from online sellers also count. With four or more listings the second cheapest counts.

### In the program window

- **Waystones**: a tab in the program window. A profile names what a waystone must have:
  item rarity, pack size, monster rarity and effectiveness, drop chance, tier, revives,
  corrupted or not, and mods in groups as on the trade site ("and": every mod, "or": at least
  one, "not": none). From it come the search text for the game's stash search (copied with a
  click, it highlights the matching waystones) and the profile's price on the trade site
  ("Refresh price").
- **Tablets**: a tab like the Waystones tab, one profile per kind of tablet (Breach,
  Expedition, Delirium, Ritual, Irradiated, Overseer, Abyss, Temple): uses left at least this
  many, and the kind's mods in groups.

### How it runs

- **Automatic scan** detects supported windows and shows their labels. `Alt+F` shows or hides
  the overlay. A waystone or tablet needs a separate exact-price keypress.
- **Prices from poe.ninja**, refreshed every few minutes, in Exalted (or Chaos) and from one
  Divine on in Divine. Colours and marks: see "Numbers and marks" below.
- **Keyboard and controller UI** of the game, **English and German** game client (waystones
  and tablets too: their tooltips are read in both languages, the search text is written in
  the client's), any window height (measured from 1080 to 2160 pixels), every Popup Size
  setting of the game.
- **No calibration.** Every window is found by a piece of the game's own art.
- **Runs in the notification area.** A click on the tray icon opens the settings window; the
  program can start with Windows and tells you when a newer version is out.
- **Settings window in English, German or Russian.** The program language is separate from
  the game language: Russian translates the controls, tooltips, status messages and tray
  notifications; game recognition still supports English and German. Item/mod names and
  community-provided rumour data keep their existing language, as do logs and diagnostics.
  **Help** opens the guide in the selected program language, with Russian screenshots of the
  program when Russian is selected; the guide also has its own language switcher.

## Numbers and marks

The colour of a price is its band and follows the exchange rate: grey under 0.02 div, white
under 0.2 div, yellow under 1 div, orange from 1 div; the best item of a window is green.

| Mark | Meaning |
|---|---|
| `?` | Recognised, but poe.ninja lists no price for it. |
| `<` | Below the price floor you set. |
| red `!` | The icon could match several items. Hover to confirm the name. For Chaos Orb stacks the estimate uses the ordinary grade until the tooltip identifies Greater or Perfect. |
| solid red outline | Valuable reward without a defer badge. Check before rerolling. |
| green outline | Valuable reward already deferred. |
| dashed red outline | Valuable deferred reward at risk of disappearing. Check the in-game warning. |
| `▲` `▼` | Remnant list: the best reward is scrolled out of view in that direction. |
| `…` `–` `⏳` | Waystone, tablet or Expedition gem: waiting for trade, no matching offer, or temporarily unavailable. |
| dot under a rune | Remnant list: the rune the row passes on, in the colour of its class. Gold: good for the loot (more rarity or more rares). Green: more monsters. Red: harder monsters. White: neither. |
| red `✗` on a rune | Remnant list: the rune chain carries this rune already, choosing the row carries nothing new. Hollow while the link is provisional. |
| framed tiles at the top | While the remnant list is open, the rune chain of this map: one tile per rune in the order chosen, framed in the class colour, one row per expedition. A thin frame is a provisional link (neither Esc nor the gamepad could be read). A faint row with a green `✓` is an expedition whose explosives are all placed. The mouse on a tile shows its name and effect. |

## Download and install

1. Choose a ZIP from [Exile Lens releases](https://github.com/labaznov/ExileLens/releases).
   Most people should use `ExileLens-<version>-win-x64.zip`, which includes the runtime.
   The smaller `-framework-dependent.zip` requires the [x64 .NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0).
2. Before opening the ZIP, compare its hash with the release's `SHA256SUMS.txt` and the public
   build log. With [GitHub CLI](https://cli.github.com/) you can also verify the GitHub build
   attestation. For version 2.4.1, set the path to your download in PowerShell.

   ```powershell
   $zip = ".\ExileLens-2.4.1-win-x64.zip"
   Get-FileHash -Algorithm SHA256 $zip
   gh attestation verify $zip --repo labaznov/ExileLens --signer-workflow labaznov/ExileLens/.github/workflows/release.yml
   ```

   The four releases through 2.1.0 were copied byte for byte from the
   [original build repository](https://github.com/labaznov/poe2pricer/releases).
   Only for those older downloads, use the original signer.

   ```powershell
   $zip = ".\ExileLens-2.1.0-win-x64.zip"
   Get-FileHash -Algorithm SHA256 $zip
   gh attestation verify $zip --repo labaznov/poe2pricer --signer-workflow labaznov/poe2pricer/.github/workflows/release.yml
   ```

   If verification fails, stop. Otherwise extract the whole archive into a new folder, close other
   copies of Exile Lens or poe2pricer and run `ExileLens/ExileLens.exe`. Exile Lens shares settings with the original
   under `%LOCALAPPDATA%\poe2pricer`.

3. The first start begins with a notice: what the program does and does not do, and that
   GGG approves no third-party tool; "Run" goes on, "Quit" ends it. Then the program checks
   whether Windows has its **English (United States) text recognition**. If it is missing, the program offers to install it: Windows asks for
   administrator rights and downloads the language feature; that takes 3 to 10 minutes. If
   Windows has an update waiting for a restart, the program asks you to restart Windows first.

The first start opens the settings window. Every later start goes straight to the notification
area; a click on the tray icon brings the window back.

**Build security.** The [workflow](.github/workflows/release.yml) checks the source with CodeQL,
audits locked NuGet dependencies, runs public tests and scans the extracted files with ClamAV.
GitHub attestations link the download to its build. The Windows executable has no Authenticode
signature. SmartScreen can warn about an unknown publisher. Keep security software enabled and
investigate alerts before running the program. Automated checks cannot guarantee safety.


## Use

- `Alt+F` shows or hides the prices for the window that is open in the game.
- The automatic scan shows prices from poe.ninja when a supported window opens.
- `Ctrl+Alt+F` saves a diagnosis to `%LOCALAPPDATA%\poe2pricer\diagnostics`: a screenshot and
  what the program made of it. Useful when reporting a wrong price; the screenshot shows your
  game as it was at that moment.
- The exact-price key (default `Alt+D`) asks for the current waystone or tablet once.
  It requires both the shared Trade switch and the relevant tab permission.
- The settings window has seven tabs. **Settings** (league, keys, automatic scan and its
  windows, price floor, the unit prices are written in — Exalted or Chaos, Divine from one
  Divine on — the shared Trade switch and which listings count,
  start with Windows, language), **Expedition** (the community table of
  island rumours, your own ratings and notes, and the weight of each tier for the expedition
  tier), **Runes** (the runes of the remnant list and the class you give each, which colours
  the dot at the rune a row passes on), **Waystones** (profiles for the stash search and the trade site, and the
  tolerance), **Tablets** (the same per kind of tablet), **Price check** (one public tab),
  **Kay** (sounds and filter subscriptions).
- The profile's search text highlights matching items in the game's stash search. Use
  **Refresh price** to check the profile. The exact-price key uses the item under the cursor.
- In Settings you can enlarge the Exalted and Chaos icons together and the Divine icon
  separately. New profiles use 140% for Exalted and Chaos, and 175% for Divine with a red
  border. At 175% the icon covers a quarter of a regular slot. Small slots and list rows
  limit the size. To restore the original appearance, choose 100% for both sizes and
  turn off the red border. Save to apply the changes.
- "Refresh prices" and "Exit" are in the settings window.

All three keys can be changed in the settings window.

## Requirements

- Windows 10 version 2004 (build 19041) or later, 64-bit. Reading the game from its own window
  (prices in recordings) needs Windows 11; Windows 10 reads the screen.
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) for Trade in either ZIP.
- The Windows text recognition for English (United States); see above.
- Path of Exile 2 in **English or German**. In other game languages only the Ritual window and
  the stash tabs are read (they work on pictures, not on text).
- Game window with an aspect ratio of 16:10 or wider; any height (measured from 1080 to 2160
  pixels); any Popup Size setting of the game; any **UI Text Size** (large and extra large
  checked at 1080, 1440, 2160 and 3440, every window;
  [issue #1](https://github.com/saxe78/poe2pricer/issues/1)).

## Known limits

- The compare view of the game (Ctrl held, tooltips side by side) draws tooltips at about 85 %
  size; they are not recognised. Release Ctrl before you press the key.
- Waystone and tablet tooltips are read with the Windows text recognition through the
  half-transparent tooltip: what is bright behind it can cost a line or a number. The program
  reads the tooltip several times and joins what it found; a tooltip over a calm background
  reads best.
- Aspect ratios narrower than 16:10 are not supported.
- The gamepad is read for the rune chain. Read are Sony pads (tested with a DualSense) and
  Xbox-class pads (a different path through Windows, not yet confirmed in play). Pads of other
  makes are not read, their links stay provisional.
- In the Standard league poe.ninja lists no prices for most uniques; they show "?".
- Recognition relies on the game's current art and layout. A game update that changes a window
  may break it until the templates are updated. Each release names the game version it was
  tested with (CHANGELOG). The last verified game patch was Path of Exile 2 **1.0.1**. Waystone and
  tablet prices appear only while the inventory panel is on screen (inventory, stash, vendor,
  map device); loot on the ground is not priced. When the game
  runs another patch number (a hotfix letter does not count), the status line says so
  (closable; the log notes the version at every start).
- Island Rumours: the island is recognised by the sea chart around it. Dragging or zooming the
  Atlas between two openings of the panel, or switching between keyboard and controller (another
  zoom, another view), can leave too little of the chart in common: the Atlas is drawn in
  perspective, so a moved map shows the same island distorted differently, and the program then
  starts a new collection for the same island. Opening the panel without moving the Atlas (the
  usual rotation through the inventory) is always recognised.

## Troubleshooting

**No prices appear.** The window must be one of those above, the game in English or German
(the Ritual window and the stash tabs work in any language). For a waystone or tablet, enable
the shared Trade switch and the matching tab's **Allow Trade for the overlay** checkbox, then click
**Save**. Use the "Stash" scan or `Alt+F` to show the overlay. Press the exact-price key
(default `Alt+D`) with the tooltip open. The log in
`%LOCALAPPDATA%\poe2pricer\log.txt` says what the program saw ("hidden: …" lines name the
reason).

**A price is wrong or missing.** Press `Ctrl+Alt+F` while the problem is visible.
The screenshot and report in `%LOCALAPPDATA%\poe2pricer\diagnostics` are private. Check for personal information before sharing anything.

**A hotkey with Shift does not work in the game.** Since Path of Exile 2 1.0, Shift jumps into
the search field of the window that is open. Choose a combination without Shift in
Settings → Hotkeys; the standard key for a diagnosis is `Ctrl+Alt+F` since 1.6.0.

**"Exile Lens needs the English text recognition of Windows."** Let the program install it
(administrator rights, a few minutes), or install it yourself: Windows Settings → Time &
language → Language & region → Add a language → English (United States), with the optional
feature "Text recognition" ticked; or, as administrator,
`dism /Online /Add-Capability /CapabilityName:Language.OCR~~~en-US~0.0.1.0`. If Windows reports
that it needs a restart to finish, restart it through Settings → Windows Update → Restart now:
a restart from the Start menu may put the pending work off again.

**The game stutters while Exile Lens runs.** The automatic scan looks at the game a few times
a second. Raise the two scan intervals in Settings → Auto-scan, or untick the windows you do
not need there; `Alt+F` still works with all of them off. A look costs about 2 ms with
"Capture the game window only" on and 8 ms with it off.

**A recording shows no prices, or the NVIDIA app refuses to record the desktop.** With
"Capture the game window only" on (Windows 11), the price labels are part of every recording.
On Windows 10, or with the switch off, the labels are hidden from captures, which the NVIDIA
app treats like protected video: switch off its desktop capture (Alt+Z → settings → Video
capture) to record the game alone.

**The overlay stays while the game is gone.** The overlay hides when the game window is not in
front. If it stays, press `Alt+F`.

**Windows SmartScreen or a virus scanner blocks the program.** See "Download and install".

## Updates

Builds through 2.1.0 check the original repository. For the first update after the move,
download the next version from [Exile Lens releases](https://github.com/labaznov/ExileLens/releases).
Later builds check this repository when update notifications are enabled. ZIP copies do not install updates.
Extract updates into a fresh folder. Older Ritual Fix builds share the same profile.
Keep the `%LOCALAPPDATA%\poe2pricer` folder when upgrading.

## Trust

What the program does and does not do, for anyone weighing whether to run it. The source is
here. Network requests are implemented in the market clients, Rumours.cs, KayRelease.cs and the app's update code.

- It reads the game window (its client area, handed over by the desktop compositor through
  Windows.Graphics.Capture, which sends the game nothing; or, with "Capture the game window
  only" off or on Windows 10, the same area of the screen by GDI) and draws over it. It reads two game files: the
  game's own settings file, for the popup size, the text size and the client's language, and
  the game's `logs\Client.txt`, only for the lines that name the area you enter, so that the
  rune chain can start anew with each map, and the one that names the game's version; nothing else of that file is read, kept or sent.
- The overlay uses HTTPS for poe.ninja prices, web.poecdn.com artwork, poe.gnejs.app and Google Docs rumour ratings, GitHub releases and Trade 2 listings. The app can follow redirects to the providers' download hosts.
- **Find tabs** sends the public account name you enter and the selected league to www.pathofexile.com. **Check prices** sends search filters for comparable items. These requests use the session in the dedicated WebView2 profile. Keep the profile and request logs private. The local checker cache stores estimates under hashed keys. The shared Trade switch and the three overlay permissions apply only to in-game lookups.
- **Kay** writes MP3 files in the Kay folder, optional backup copies and a `.exile-lens-kay.json` receipt beside the game configuration file. For example, `Kay\Shiny.mp3`. It leaves local filters, OnlineFilters and the game configuration alone. A manual update reads GitHub release metadata and verifies the size and SHA-256 digest of `Kay-Sounds.zip`.

- It reads two inputs beside the picture, both only to tell a choice from a cancel in the
  remnant list: Esc through a low-level keyboard hook (the hook is also how Alt+F works while
  the game has the focus; it compares every key with the three bound ones and passes
  everything else on unchanged, Esc included) and the gamepad's confirm and cancel buttons
  through Windows.Gaming.Input, the way Windows presents controllers to any program (A and B,
  or Cross and Circle on a PlayStation pad; pads of other makes are not read). Presses count
  only while a remnant list is open; nothing is sent to the game or the pad, nothing is stored.
- Exile Lens distributes ZIPs only. The optional update notification can open the download page.
  Executables are unsigned. Verify each ZIP as described above.

- Downloaded item art
  is decoded by the Windows Imaging Component, the decoder of the Explorer and the browsers,
  patched with Windows, not by the one OpenCV ships; and only after the file's header has
  passed (a PNG with an alpha channel, at most 1024 pixels a side).
- The only step with administrator rights is installing the Windows text recognition with
  `dism.exe`, and it asks first.
- The app stores these files under `%LOCALAPPDATA%\poe2pricer`: your settings (with the waystone and
  tablet profiles), a log of its own
  doings, the price cache, the item art and the rumour table. No picture of your game is
  written unless you press the diagnostics key. A diagnosis is a picture of the game window and
  a JSON with your settings (without the file paths in them, which carry your Windows user
  name) and what was read. "Extended diagnostics" (off by default) adds a few pictures of
  windows the program had trouble with, and a line in the log every hundred glances, every
  hundred follows and every hundred drawn pictures with the time they took. Pictures are
  written only while they come from the game window itself ("Capture the game window only");
  read from the screen, a picture could show other windows over the game, so then the
  diagnosis keeps its JSON only and no evidence pictures are kept.

## Third-party tools and GGG

Exile Lens is an independent community tool. It reads the screen and displays prices without sending input to the game. Automatic scanning takes repeated captures while active. You can turn it off in Settings and trigger a scan manually. In-app Trade uses the website through a separate signed-in browser profile. The website can refuse or limit requests.

Review the [GGG developer guidelines](https://www.pathofexile.com/developer/docs) and [Terms of Use](https://www.pathofexile.com/legal/terms-of-use-and-privacy-policy) before using the overlay. Signing in does not imply GGG approval or guarantee account safety.

## Build from source

Needs the .NET 10 SDK on Windows 10 version 2004 or later.

```
dotnet build src/Poe2Pricer.App -c Release
```

The program is then in `src/Poe2Pricer.App/bin/Release/net10.0-windows10.0.22621.0/` under the
repository folder (the default output place of the build). Everything it needs lies beside the
executable (`data/`). For a folder to ship:

```
dotnet publish src/Poe2Pricer.App -c Release -r win-x64 --self-contained true -o <folder>
```

For both portable archives, start with a clean checkout. Use PowerShell 7 on Windows and Python 3.12 or newer.

```powershell
dotnet restore Poe2Pricer.sln --locked-mode -p:NuGetAuditMode=all -warnaserror
./tools/portable.ps1
python -B -X utf8 -m unittest discover -s tests/Release -v
```

The public workflow runs tests with catalog artwork and synthetic inputs. Full gameplay replay tests
in `tests/Ritual`, `tests/Stash` and `tests/Expedition` need user-supplied local fixtures. Those captures
and personal price caches are excluded from this repository and the release packages.

The inputs of a build are fixed: `global.json` names the SDK version, and each project's
`packages.lock.json` the package versions with their hashes. The release workflow restores in
locked mode (`-p:RestoreLockedMode=true`), so it fails rather than take another version.

`ExileLens.exe --render <picture> <output>` draws the overlay onto a screenshot (this is how
the pictures above were made).

## Translations

Program texts live in `src/Poe2Pricer.Core/Languages/Strings.resx` (English),
`Strings.de.resx` (German) and `Strings.ru.resx` (Russian). Keep resource keys and formatting
placeholders such as `{0:N0}` unchanged. Russian counted texts use `_one` (1, 21), `_few`
(2–4, 22–24) and `_other` (0, 5–20); English and German keep `_one` and `_other`.

## How the recognition works

Every window is found by a piece of the game's own art (an anchor) at a known place, so the
program needs no calibration. Items in the Ritual grid are recognised against the catalogue
pictures; stash slots against the poe.ninja item art; remnant rows, tooltip titles and the lines
of waystone and tablet tooltips are read with Windows OCR and matched against the known lines
from the game files; rumour lines are matched as pictures against the game's texts drawn in the
game's handwriting. Popups of the game (tooltips, notifications, the confirmation dialog) are
found by their art and whatever lies under them is not trusted.

All thresholds and measures are in `src/Poe2Pricer.Core/Tuning.cs`, each with the reason it
stands where it stands. They were measured on game pictures at window heights from 1080 to 2160
and at every Popup Size of the game.

## Tech

.NET 10, WPF (overlay and settings window), Windows Forms (tray icon), OpenCvSharp (template
matching), Windows.Media.Ocr (text recognition), the Windows Imaging Component (decoding the
item art), CommunityToolkit.Mvvm, Velopack (setup and self-update), the poe.ninja API, a Win32
keyboard hook of its own. Window capture by Windows.Graphics.Capture (Direct3D 11 through
its vtables, no interop package), screen capture by GDI.

## Data from the game

`data/catalog` (item names, slot sizes and pictures; `tools/catalog_update.py` builds it from
poe.ninja, the trade site's item list, the game's image service and poe2db.tw,
`tools/catalog_add_game.py` adds new uniques from the game files), `data/ui` (pieces of the game's interface used as
templates; `data/ui/glyphs` holds the digits, brackets and per cent sign of its tooltip
lettering, cut from screenshots, for a number the text recognition leaves out; `data/ui/counter`
the digits of its explosives counter, cut from screenshots at window heights 1080, 1440 and
2160, one set for the controller's line and one for the keyboard's button), `data/names`
(German item names), `data/waystones` and `data/tablets` (the mod lines
in English and German, with the trade site's ids; `tools/waystone_mods.py`,
`tools/tablet_mods.py`), `data/runes` (the 33 runes of Expedition remnants with their names,
effects and pictures; `tools/rune_data.py` builds it from the game files) and the rumour texts are material of Grinding Gear Games, taken from the game files, from poe.ninja and the trade site (names and slot sizes) and from web.poecdn.com and poe2db.tw (pictures). The pictures above are
cut-outs of the game with the overlay drawn on. See `THIRD_PARTY_NOTICES.md` for this and for
the licences of the libraries and fonts used.

## Acknowledgements

- [Dev-Jahn/poe2-ritual-checker](https://github.com/Dev-Jahn/poe2-ritual-checker) (MIT): the
  recognition of the Ritual window started from it.
- [poe.ninja](https://poe.ninja): the prices and the item art. Unofficial use of its API.
- [Gnejs PoE Tools](https://poe.gnejs.app/poe2/expedition/rumours) and the public "Expedition
  Cheatsheet" sheet: the community ratings of the island rumours, loaded at run time.
- [pedro-quiterio/PoeAncientsPriceHelper](https://github.com/pedro-quiterio/PoeAncientsPriceHelper),
  [Exiled Exchange 2](https://github.com/Kvan7/Exiled-Exchange-2) and Sidekick: looked at for
  how an overlay for this game behaves. No code was taken.
- Russian translation: generated by OpenAI Codex, reviewed and corrected by
  [OtShellNick](https://github.com/OtShellNick) ([#5](https://github.com/saxe78/poe2pricer/pull/5)).
- Libraries and fonts: see `THIRD_PARTY_NOTICES.md`.

## About the development

The original author developed poe2pricer with Claude by Anthropic. Exile Lens includes
changes developed with OpenAI Codex. Please include the Exile Lens version when reporting an issue and
keep private screenshots and diagnostics out of public reports.

## Licence

MIT, see `LICENSE`.

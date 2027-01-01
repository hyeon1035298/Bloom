<p align="center"><img src="promo/bloom-github.png" alt="The Bloom mark, the headline One key, one search line., the launcher asking AI, and pieces of the home floating behind"></p>

<p align="center">A launcher for Windows. Type what you need in the search line and press Enter to open it, or press Tab to ask AI.</p>

<p align="center">
  <a href="#download">Download</a> | <a href="#features">Features</a> | <a href="#add-ons">Add-ons</a> | <a href="#shortcuts">Shortcuts</a> | <a href="#about-the-ai-features">AI and privacy</a> | <a href="README.ko.md">한국어</a> | <a href="README.ja.md">日本語</a> | <a href="README.zh-CN.md">简体中文</a>
</p>

<p align="center">
  <img src="docs/media/en/loop.webp" alt="Bloom demo: AI chat, One search line, The home, Bloom Lens, Docked tools">
</p>

<p align="center"><sub>Native WPF on .NET 10, no WebView, in English, 한국어, 日本語 and 简体中文, MIT license</sub></p>

## Why Bloom

- Press the Win key to bring up a single search line where you can launch apps, run calculations, and find files.
- Use AI right away through the Claude Code or Codex account already signed in on this PC, or with your own API key.
- Turn off any feature you don't use and it disappears from menus and shortcuts without using any memory.

## Download

**[Get Bloom for Windows](https://github.com/hyeon1035298/Bloom/releases/latest)** Download and run `BloomLauncher-win-Setup.exe` from the latest release.

You can also download and run the same installer with PowerShell.

```powershell
irm https://raw.githubusercontent.com/hyeon1035298/Bloom/main/install.ps1 | iex
```

- Runs on 64-bit Windows 10 and 11. If the .NET 10 Desktop Runtime isn't installed yet, the installer will get it for you automatically.
- Installs to `%LOCALAPPDATA%\BloomLauncher` and adds a shortcut to the Start menu.
- Because the app isn't code-signed yet, Windows may show a "Windows protected your PC" prompt during setup—click More info › Run anyway to continue.
- After launch, Bloom checks once for a newer version and applies the update the next time you start it. You can turn this off in Settings › About.
- To remove the app, go to Settings › Data › Uninstall Bloom, where you can also choose whether to delete your saved data.
- AI features require a Claude Code, Codex, or omp sign-in, or an API key. For file search, [Everything](https://www.voidtools.com/) is already built into Bloom, so there is nothing extra to install.

## Features

### One search line

<img src="docs/media/en/search.webp" alt="The launcher converting 5.9 ft to cm next to the window layout list, with cards on initials, maths and units, reminders, emoji, paths, window layouts, dates and app installs">

- Quickly find installed apps, Windows settings, and Bloom commands. You can type just the initials (`gc`), and for Korean input it also recognizes initial consonants (`ㅁㅁㅈ`) or words typed without switching the keyboard layout (`초개ㅡㄷ`).
- Type math expressions, unit conversions, or currencies like `45000*1.1`, `5.9 ft to cm`, or `100 usd` to see the answer right away, then press Enter to copy it to the clipboard.
- Set timers and reminders in plain words, such as `timer 5m` or `laundry in 30 min`.
- Find emoji by name with `:heart`, or search websites directly with a prefix like `yt cats`.
- Find files by name right away. Bloom includes Everything from voidtools, so you don't need to install it separately. At first, it searches only your user folder. Click 'Fast Search on All Drives' and approve administrator access once to search all fixed NTFS drives on your PC. If you already have Everything installed and running, Bloom uses it.
- Press Ctrl+K on any search result to see all the actions you can take on it, or type `?` in an empty search line to see examples of what you can type.
- Type a folder path like `C:\Users` to browse its files and subfolders right inside the launcher without opening File Explorer.
- Type commands like `left half`, `maximize`, or `next screen` to snap the active window or move it to another monitor.
- Calculate dates and check world times by typing phrases like `in 100 days` or `tokyo 3pm`.
- Type `install vlc` to search winget and the Microsoft Store for an app and install it after confirming.
- Use Ctrl+K › Set a shortcut to assign your own global keyboard shortcut to any frequently used app, folder, website, or window layout.
- Drag an app or `.exe` file from search results to the Windows taskbar to pin it.

### AI chat

<img src="docs/media/en/link.webp" alt="Claude Code, Codex, omp and API keys run into Bloom, which hands work to PC tasks, notes, timers and calendar, AI actions and work notifications">

<img src="docs/media/en/ai.webp" alt="A chat asking Allow or Decline before it moves a PDF into Documents, and work notification cards for Claude Code and Codex">

- Type a question in the search line and press Tab to get an instant answer from quick AI. Press Shift+Tab to ask in a fresh chat without previous context.
- Open the dedicated AI chat window (Ctrl+Alt+C) when you want to continue a longer conversation or attach files and images.
- You can also ask AI to handle PC tasks like organizing files. With the default 'Auto' setting, everyday actions run right away, and it shows an approval card first only when running a newly downloaded or created file or reading the clipboard.
- Say something like "a meeting tomorrow at 3pm" and Bloom adds it to its calendar. You can save notes and start timers the same way.
- Select text in any app and press AI actions (Ctrl+Alt+A) to summarize, translate, or polish the writing and paste it right back in place.
- Work notifications pop up a card when a background Claude Code or Codex task finishes, needs your approval, or is running low on usage quota.
- Supports API keys for OpenAI, Anthropic, Gemini, OpenRouter, DeepSeek, xAI, and OpenCode Go, encrypted by Windows and stored only on this PC.
- The AI chat window opens at full size with a list of questions from the conversation on the right. The Claude model list follows the models shown in Claude Code for each signed-in account.

### Design Lab

Run design experiments with your AI subscription in the 'Lab' tab of the AI chat window. Each experiment is saved so you can reopen it from the list.

- 'Image to Prompt' turns a reference picture into a one-line prompt and a layered prompt, along with its color ratios. ChatGPT or Claude can also redraw the picture from that prompt.
- 'Type QA' measures spacing, size, and line alignment in a text image, two versions, or a font file, then measures again and compares the result after AI moves the text to fix it.
- 'Extract Taste' pulls colors, fonts, type scale, and rules from a web address, picture, or video into a single canvas.
- 'Device Frames' places a screenshot inside a device or browser window frame to save as PNG or copy. The background can also be transparent.
- Extract Taste and drawing with Claude need a Chromium browser such as Edge or Chrome, and Type QA downloads its measurement engine once on first use. For each experiment, choose the model, thinking level, and repeats.

### Board

<img src="docs/media/en/board.webp" alt="A Spring Campaign board showing a poster image, color tokens, and sticky notes alongside an AI-built shoot budget live card with a table and bar chart, with the prompt and AI reply in the right-hand chat.">

- Type `보드` or `board` in the search line, or open and create boards from the Board block on Home. You can also set a shortcut to open Board in Settings › Shortcuts.
- In Board view, freely arrange image, color, comparison, font sample, file, Markdown, and sticky note cards and connect them with lines. In Document view, read and edit the same board as text.
- Mark up the board or cards with a pen, highlighter, shapes, and stamps. Anything drawn on a card moves with it.
- Send results from Design Lab to a board, or start a new experiment from cards selected on a board.
- Ask AI in board chat to create live cards with checklists, inputs, buttons, tables, and charts for the chat or board. A draft appears in place while AI writes, and you can undo its changes in one step.
- Share a board with a single link. Guests can view it in their browser and leave comments, stamps, and sticky notes once you let them in from the waiting room.

### The home

<img src="docs/media/en/home.webp" alt="Home showing usage for four AI accounts, a timer, a player, a monthly token graph, and this week's schedule on one screen">

- When the search line is empty, the home view appears below it with your favorites, AI usage, this week's schedule, timers, notes, and media player.
- The AI usage block shows how much limit is left for each Claude, ChatGPT, and Gemini account. You can add several accounts and view them together.
- The token block counts your local Claude Code, Codex, and Antigravity usage logs on this PC and estimates what those tokens would cost at standard API rates. It is off by default and can be turned on whenever you need it.
- Press Ctrl+E to open Edit Home. Drag blocks from the panel beside the launcher, drag between blocks to resize them, or start from one of 6 ready-made Home layouts.
- Click the sidebar button on the left of the search line to open tools like Quick AI, Board, Calendar, and Notes right inside the launcher. You choose which items appear in the sidebar and in what order.
- Drop or paste a file onto the Design Lab block to start an experiment right away.

### Bloom Lens and the color picker

<img src="docs/media/en/lens.webp" alt="A Japanese message on the screen picked with Bloom Lens and translated into English on a card">

- Press Bloom Lens (Ctrl+Alt+L), drag to select a region of the screen, and press a number key to choose what to do, `1` ask, `2` translate, `3` copy text, `4` live translation, `5` pin on screen, `6` capture, `7` color palette, `8` screen recording, or `9` Google image search.
- Turn on 'Save captures right away' and choose a folder in Settings › Tools › Bloom Lens so one click of the Save button or Ctrl+S saves a capture straight to that folder.
- Frequently used actions—translate (Ctrl+Alt+T) and copy text (Ctrl+Alt+O)—also have their own direct shortcuts.
- Use the color picker to sample any pixel on screen and see its HEX, RGB, and HSL values along with text contrast ratios.
- The color palette extracts the dominant colors from the selected screen area, calculated locally on your PC without using AI.

### Docked tools

<img src="docs/media/en/tools.webp" alt="The pinned launcher with notes attached on its right and the calculator under it">

- Press Ctrl+J to open small tool windows for notes, timers, the calculator, clipboard history, and the shortcut guide.
- Place a tool window near the launcher and it snaps to the side like a magnet to move together; pull it away to float it as an independent window.
- Notes support Markdown, and you can also jot one down without opening the window by typing `note buy milk` in the search line.
- Clipboard history (Ctrl+Alt+V) keeps track of text, images, and files you've copied so you can reuse them anytime.
- Press Ctrl+P to keep the launcher pinned on top of other windows, and use Ctrl+= / Ctrl+- to scale the launcher size between 80% and 225%.

### Bloom Space Cleaner

<img src="docs/media/en/space.webp" alt="A map of a folder where videos, downloads, photos and projects are blocks as big as they are, with a list of the biggest files">

- Visualizes which files and folders take up the most space on a drive or folder as a proportional block map.
- Click blocks to drill down into subfolders, and pick large unneeded files from the list to send them straight to the Recycle Bin.
- To prevent accidental system damage, drive roots and the Windows folder cannot be selected for deletion, and anything you remove can be restored from the Recycle Bin.

### Settings

<img src="docs/media/en/settings.webp" alt="The Theme page for picking a style and accent color, and the Data page showing what Bloom stores along with its size">

<img src="docs/media/en/look.webp" alt="Launcher switching through Default, Glass, and Liquid Glass as accent color and window transparency change">

- You don't have to hunt through menus—just type a setting's name in the search line to jump straight to that page.
- Pick any accent color you like and preview how readable text looks against it in both dark and light themes.
- Pick Default, Glass, or Liquid Glass in Settings › Theme › Style. Window and card transparency can be set separately, both light and dark themes work, and add-ons follow the same look.
- Turning off a feature removes it cleanly from menus and shortcuts while keeping your existing saved data intact.
- On the Data page, you can see how much space each kind of saved data uses, delete specific items, or export them as a backup.
- With custom commands, you can bind frequently used scripts, text snippets, or chained commands (`notepad ; volume 30 ; yt lofi`) to a single keyword.
- Choose your interface language from English, 한국어, 日本語, and 简体中文.
- Problem report masks your username and email address in the log, copies it to the clipboard, and opens the GitHub issue page. Bloom never sends any data on its own.

## Add-ons

<img src="docs/media/en/addons.webp" alt="The Settings › Add-ons screen with 6 official add-ons turned on, and the pill taskbar below it">

Add-ons are separate programs that you can download, verify, and run from within Bloom. Their code is not built into Bloom itself, and the six official add-ons currently available are released under GPL-3.0 in their own source repositories.

### Taskbar (PillTaskbar)

<img src="docs/media/en/addon-taskbar.webp" alt="Pulling an app out of a taskbar folder and dragging a running app onto the screen to fill the left half and full screen">

- A translucent, pill-shaped taskbar floating in the middle of the screen. It runs as its own program without adding code to File Explorer, restarts on its own if it stops, and brings back the Windows taskbar if it keeps stopping.
- Drag one taskbar app icon onto another to group them into a folder, and drag apps straight from one folder to another. Edit folder names and items in Settings › Add-ons.
- Drag a running app's icon onto the screen to move its window there. Drop it in the middle to maximize the window, or near an edge to fill that half.
- Replaces the Start button with Bloom's flower button and displays the currently playing song in front of the system tray.
- Displays a remaining AI usage bar on the taskbar for each of your registered accounts.
- Turn on the auto-hide island option to hide the taskbar when idle and show a compact island bar at the top center of the screen.
- To style the Windows taskbar as before, choose Compatibility mode in Settings › Add-ons › Taskbar. The first time it turns on, it downloads symbol files (about 70 MB) once from the Microsoft symbol server.

### Alt+Tab per monitor

<img src="docs/media/en/addon-alttab.webp" alt="Alt+Tab opens on the monitor with the cursor and lists only its windows">

When you use multiple monitors, pressing Alt+Tab opens the window switcher on the monitor where your mouse cursor is and shows only the windows on that monitor.

### Memory Clean

<img src="docs/media/en/addon-memory.webp" alt="The RAM module next to the clock opens its window, and Clean now frees memory">

- A RAM module next to the taskbar clock shows memory use. Click it to open its window, and Clean now frees memory.
- The Programs tab lets you pick programs that use a lot of memory and end them.

### Monitor Brightness

<img src="docs/media/en/addon-brightness.webp" alt="The monitor next to the clock opens its window, one slider moves both monitors, and the wheel over it turns them down">

- The monitor icon next to the clock shows the brightness. One slider adjusts all monitors together, and on the standalone taskbar you can also scroll over the icon.
- Change the brightness with hotkeys, and dim the screen when you are away.

### Coffee

<img src="docs/media/en/addon-coffee.webp" alt="With the cup off, ten minutes without input turn the screen off; with the cup on for an hour, the same ten minutes leave it on">

- Turn on the coffee cup next to the clock and the PC and screen stay awake.
- Keep it on until you turn it off or for a set time. Right-click the cup to turn it on or off.

### Task Cards

<img src="docs/media/en/addon-runcard.webp" alt="Task Cards expanding with an approval prompt, where clicking 'Allow' answers Claude Code directly without switching to the terminal">

- While Claude Code, Codex, or omp is working, a small pill floats on the side of the screen for each session, showing what it is doing and how long it has been running. Hover over it to expand the card and see which step it is on along with recent steps.
- When Claude Code asks for approval or has a question, the card opens on its own. You can allow it or pick an answer right on the card without going back to the terminal.

### How add-ons are installed

- Download any add-on with a single button in Settings › Add-ons.
- Bloom installs the downloaded file only if it matches the SHA-256 value listed in its GitHub release.
- Newly downloaded add-ons start turned off, and turning one on first explains what the program does.
- Bloom checks for updates to your add-ons when you turn them on and whenever Bloom starts.
- On the Windows taskbar, the icons for Memory Clean, Monitor Brightness, and Coffee appear beside the clock on their own. If you move them into hidden icons, they stay hidden even after an update.
- If an add-on ever causes an issue, hold Shift while starting Bloom to skip all add-ons for that session.

### Your own add-ons

Place your own add-on in `%LOCALAPPDATA%\Bloom\user-addons` and restart Bloom to see it in Settings › Add-ons. It starts turned off, and Bloom verifies that its files haven't been altered against the SHA-256 hash in `addon.json` before running it.

## Shortcuts

| Keys | What it does |
| --- | --- |
| `Win` or `Alt+Space` | Open Bloom (`Win` over apps run as administrator needs Settings › Shortcuts › Use Win Key Over Admin Apps) |
| `Tab` / `Shift+Tab` | Ask AI what is in the search line, in the same chat or a new one |
| `Ctrl+K` | Everything you can do with the picked result |
| `Ctrl+1` … `Ctrl+9` | Favorites |
| `Ctrl+J` | Tools (notes, timers, calculator, clipboard history, shortcuts) |
| `Ctrl+P` | Keep the launcher on top |
| `Ctrl+E` | Edit the home |
| `Ctrl+,` | Settings |
| `Ctrl+W` | Close the window (the selected one when switching windows) |
| `Ctrl+Z` | Restore what was just deleted, or undo the last setting change |
| `?` | In an empty search line, what Bloom understands by kind |
| `Ctrl+=` / `Ctrl+-` / `Ctrl+0` | Bigger, smaller, 100 % |
| `Esc` | Back, then clear the text, then close (the quick AI's answer keeps going) |
| `Ctrl+.` | Stop an AI answer (quick AI, AI chat, boards) |
| `Ctrl+Alt+C` | AI chat window |
| `Ctrl+Alt+A` | AI actions |
| `Ctrl+Alt+L` | Bloom Lens |
| `1` … `9` | In Bloom Lens, ask AI, translate, copy text, live translation, pin, capture, color palette, screen recording, Google image search |
| `←` `→` / `−` `+` / `Enter` | In the color palette, pick a color, fewer or more colors, copy the HEX |
| `Ctrl+Alt+T` / `Ctrl+Alt+O` | Translate the screen, copy text from the screen |
| `Ctrl+Alt+V` | Clipboard history |

Change or switch off the global shortcuts on Settings › Shortcuts. Click one and press the keys, or press Backspace to turn it off. Window switching, emoji, the color picker, asking AI about the screen, live translation and capture can have one too, and they are off at first.

## About the AI features

Bloom's AI uses the official CLIs installed and signed in on this PC, or API keys you add. Sign-ins stay with those CLIs, and usage and terms are those of your own accounts. Without them only the AI features are off.

- Claude uses the [Claude Code](https://docs.anthropic.com/en/docs/claude-code) CLI (`claude`).
- ChatGPT uses the [Codex CLI](https://github.com/openai/codex) (`codex`).
- omp is optional and uses the [oh-my-pi](https://github.com/can1357/oh-my-pi) CLI (`omp`).
- API keys are encrypted by Windows, stay on this PC and go only to their own provider.

Only what you send reaches the AI, which means your question, attached files, the screen area picked with Bloom Lens, the text to translate and what the PC tool returns. Claude reads and writes files only inside that chat's folder (`%LOCALAPPDATA%\Bloom\ai\files\<chat>`). Codex and omp don't handle files themselves, so text attachments go in the message and files they make are saved from the answer.

If you choose Google Lens as the translation method, an image of the translation area is sent to Google instead of the AI, without signing in to any account. AI handles that translation if Google Lens is unavailable.

Board AI runs on Claude Code. Your prompt and selected cards are sent along, and AI uses Bloom's board tools to read the board and create cards. Agents like Claude Code can also use the same tools via `Bloom.exe --board-mcp`, over a local pipe only your Windows user on this PC can open.

For board sharing, choose between Cloudflare Quick Tunnel (random URL with no account needed), Tailscale Serve, or this PC only. Board contents are encrypted with a key after the `#` in the link, which browsers never send to the server. On first use, cloudflared is downloaded once from Cloudflare's official GitHub release and only runs if its SHA-256 matches the release.

<details>
<summary>PC actions, MCP servers, usage lookups, token logs and update checks</summary>

#### The pc tool

Bloom offers one tool, `pc`, through an MCP server that only this Windows user can open on this PC (`Bloom.exe --mcp`, a named pipe). Its five groups are switched on or off in Settings › PC actions and MCP.

- Look up apps, files (Everything), recent files, windows, timers and events, notes and custom commands. Look-ups run without asking.
- Open apps, files and sites, run a search line such as `volume 30`, and run custom commands.
- Write in Bloom's notes, start timers and put events on the calendar.
- Rename, move, copy and send files to the Recycle Bin.
- Read and write the clipboard.

Everything except look-ups follows Settings › PC actions and MCP › Permissions. The default, Auto, asks on a card in the chat only when running a newly downloaded or created file or reading the clipboard; when set to Ask each time, every action is decided with the Allow, Always allow in this chat, or Decline buttons. The result stays under the answer as ✓ or ✕. When Claude chat tools are set to Auto, Claude Code runs in its auto mode (`--permission-mode auto`), so only what Claude Code asks for appears in the chat through `--permission-prompt-tool stdio`. Bloom's PC tool is always decided by Bloom. Codex and omp can't ask by themselves, so Bloom's MCP server shows the same card right before acting.

The tool definition adds about 250 to 500 input tokens per request, and switching groups off lowers that. Codex gets the server per chat run through `-c mcp_servers.bloom…` only. omp gets it in the chat's own `.omp/mcp.json` under `%LOCALAPPDATA%\Bloom\ai\omp-work`, and nothing is written to omp's own settings.

#### Other MCP servers

MCP servers already set up for Claude Code, Claude Desktop, Cursor, VS Code, Windsurf or Codex, and in the `.mcp.json` of projects opened with Claude Code, show on the same page with one switch each. They are off at first, and only the ones switched on are loaded (`--strict-mcp-config`). Each of their actions asks on the same card, and for ChatGPT a Bloom relay (`Bloom.exe --mcp-proxy`) handles that. Their settings are read from the original files each time.

#### Usage lookups

AI usage comes from `claude -p /usage`, which makes no model call, and from the limit lookup of `codex app-server`, one account at a time. Added accounts keep their own folders under `%LOCALAPPDATA%\Bloom\accounts` (`CLAUDE_CONFIG_DIR` or `CODEX_HOME`). The optional lightweight ChatGPT mode sends one HTTPS request to the endpoint Codex's own status reads, with that account's Codex sign-in. It is not an official API, and Bloom refreshes tokens only in folders it made, never in `~/.codex`. Bloom never reads Claude sign-ins.

Settings › AI Accounts › Export Usage File (off at first) writes the percentages used, the reset times, the account names you gave and each account's taskbar choices to `%LOCALAPPDATA%\Bloom\export\ai-usage.json` for other programs on this PC, such as the taskbar add-on. No e-mail or sign-in is in it.

#### Logs and token counts

Work notifications read the local Claude Code and Codex logs (`~/.claude/sessions`, `~/.codex/sessions`), and the logs stay on this PC.

The token blocks read the Claude Code, Codex, and Antigravity logs of every account on this PC (for Antigravity, Bloom opens conversation files in folders starting with `antigravity` under `~\.gemini` read-only and reads only token counts, models, and timestamps). Bloom keeps only hourly sums per model, effort and session in `%LOCALAPPDATA%\Bloom\tokens`, with each session's title and the name of its last folder, never the messages or full paths. The first count reads all the logs once in the background, and later counts read only what was added. Claude Code deletes its logs after 30 days, so longer spans fill up from the day Bloom started counting. The cost is what the same tokens would cost at the providers' API prices, not what you paid, and Settings › AI Accounts › Edit Price Table opens `prices.json` to change them.

#### Update checks

Update checks ask GitHub's API (`api.github.com`) for this repository's latest release and download new versions from GitHub. The request carries repository information only. Switch checking off in Settings › About.

</details>

## Install and build

<details>
<summary>Build from source, data folders and releases</summary>

To use Bloom, take the setup from [Download](#download). To build it you need Windows 10 or 11 and the [.NET 10 SDK](https://dotnet.microsoft.com/download). `tools\package.ps1` also needs the C++ build tools (Visual Studio's "Desktop development with C++") for the Win key helper.

```powershell
dotnet build src\Bloom\Bloom.csproj -c Release
# or make an installed copy
powershell -File tools\package.ps1   # → dist\app
powershell -File tools\install.ps1   # → %LOCALAPPDATA%\Programs\Bloom, Start menu shortcut
```

Data lives in `%APPDATA%\Bloom` and `%LOCALAPPDATA%\Bloom`. For development, `Bloom.exe --data <folder>` uses another data folder, and `--lang ko|en` fixes the language. Automatic updates need the setup install, so update a copy made with `tools\install.ps1` by hand.

To make a release, raise `<Version>` in `src/Bloom/Bloom.csproj`, write what changed under `## <Version>` in `CHANGELOG.md`, push, then run Actions › Release › Run workflow on GitHub. It downloads and checks every add-on in `addons/catalog.json`, builds, packs the setup and update packages with [Velopack](https://velopack.io), and publishes them as `v<Version>`. If any add-on fails the check, it does not publish a release.

</details>

## Code structure

<details>
<summary>Folders, conventions, tests and lint</summary>

Under `src/Bloom`, one folder is one feature. Big classes are split into `partial` files by topic.

| Folder | What's in it |
| --- | --- |
| `App/` | `Host` (start, shortcuts, commands, Lens, timers, custom commands, file actions), work notifications (`Notices`), updates (`Updates`, Velopack), run options, tray, the Win key hook and its helper for admin apps (`src/WinKeyHelper`, NativeAOT) |
| `App/Engine/` | What the search line shows, from the root search and home blocks to each view (files, clipboard, calendar, timers, colors) |
| `App/Mcp/` | The MCP server, the relay and the `pc` tool |
| `App/Qa/` | Off-screen capture QA (`--capture <folder> --qa-set <set> --data <folder> --lang en`) |
| `Addons/` | Add-ons as separate programs. The pinned catalog and downloads (`AddonCatalog`, `AddonDownload`), `addon.json` checks (`AddonManifest`), the hash-checked run copy (`AddonStore`), starting and stopping the host process (`AddonRunner`) and the shared names (`AddonProtocol`). Bloom never loads add-on code |
| `Core/` | Saved data (settings, favorites, usage, learning, timers, notes, colors), JSON storage, Korean search, matching, the interface language (`Lang`) |
| `Search/` | App list, calculator (sums, units, currencies), Everything, open windows, recent files, emoji and symbols, system items, custom commands, result models |
| `Ai/` | Claude Code, Codex and omp CLI sessions and chats, one-shot asks, translation, AI actions, usage (`AiUsage`), work logs (`ClaudeWatch`, `CodexWatch`) |
| `Ai/Api/` | API key chats, their providers and the MCP client for other servers |
| `Ocr/` | Picking a screen area, Windows OCR, the translation window, picking colors |
| `Music/` | The mini player, playlists and songs playing in other apps |
| `Clip/`, `Space/`, `Browser/` | Clipboard history, the disk space map, handing off to the browser |
| `Lab/`, `Ui/Lab/` | Design Lab. Experiment history, AI calls, background browser, Type QA engine connection, Device Frames drawing, and screens for the four experiments |
| `Board/`, `Ui/Board/` | Board. Storage and history, design cards, live cards (OpenUI Lang parser and charts), Board AI, Board MCP server, sharing (host, tunnel, encryption) and web view, board window |
| `Native/` | Win32 calls (System32 DLLs only), WinRT calls, system toggles (`SystemControl`), Explorer-style file operations (`ShellFiles`) |
| `Ui/Launcher/` | The launcher window, with every view's chips, hints and results in `Launcher.ViewSpecs.cs` |
| `Ui/Chat/`, `Ui/Player/` | The AI chat window and the mini player window |
| `Ui/Settings/` | The settings window, including the add-on pages and the taskbar folders editor |
| `Ui/Tools/` | Tool windows, their placement, attaching and snapping (`ToolDock`), and notes, timers, calculator and clipboard |
| `Ui/Controls/`, `Ui/Theme/` | Shared controls (`SmoothBorder` for G2 corners, `Dropdown`, `PopupMenu`, `AccentPicker`) and the theme (`Motion` for animation) |

A new feature splits into `Engine.<feature>.cs` for results, one view line in `Launcher.ViewSpecs.cs` and `Core/<feature>.cs` for storage when needed.
Every piece of text on screen is written as `Tr("한국어", "English")`. Japanese and Simplified Chinese come from `src/Bloom/Assets/Lang/ja.tsv` and `zh.tsv`, keyed by the English text. `python tools/lang.py check` lists what they miss, and `todo ja` lists the texts still to translate. Search keywords and parser data keep Korean and English.
Screen text follows [docs/COPY.md](docs/COPY.md).
QA and development runs always use `--data <temporary folder>`, apart from the real data.

```powershell
# lint (analyzers and formatting), zero warnings
dotnet build src\Bloom\Bloom.csproj -c Debug --no-incremental -p:AnalysisLevel=latest-recommended -p:EnforceCodeStyleInBuild=true
dotnet format whitespace src\Bloom\Bloom.csproj --verify-no-changes
```

For a bounded responsiveness probe, run the Release build with `--data <isolated-folder> --no-hook --no-tray --qa-responsive 3`. It writes `responsiveness.json` and `responsiveness.txt`.

</details>

## License

Bloom is under the MIT license. See [LICENSE](LICENSE).

Exchange rates come from [Rates By Exchange Rate API](https://www.exchangerate-api.com).

The taskbar add-on PillTaskbar ([source](https://github.com/hyeon1035298/PillTaskbar_BloomAddon)) and the Alt+Tab per monitor add-on ([source](https://github.com/hyeon1035298/AltTabPerMonitor_BloomAddon)) are separate programs under GPL-3.0, and Bloom itself stays MIT.

The setup includes Everything 1.4 by voidtools ([voidtools.com](https://www.voidtools.com/)), unmodified and signed by voidtools. Bloom uses it to find files when your installed Everything is not running. Everything is a separate program by voidtools under the MIT license, and the PCRE library inside it is under BSD-3-Clause. The full text is in `Everything\License.txt` in Bloom's install folder and in [third_party/Everything](third_party/Everything).

Bloom Lens uses PaddlePaddle's PaddleOCR PP-OCRv5 model to read text. It includes the unmodified ONNX files converted by RapidOCR and runs them with Microsoft's ONNX Runtime. The model is under Apache-2.0, and ONNX Runtime is under the MIT license. Neither is covered by Bloom's MIT license. The full text is in `Ocr\License.txt` and `Ocr\OnnxRuntime` in Bloom's install folder, and in [third_party/RapidOCR](third_party/RapidOCR) and [third_party/OnnxRuntime](third_party/OnnxRuntime).

On a PC with an older or missing Microsoft Visual C++ runtime, Bloom Lens uses the files in `Ocr\Runtime` in Bloom's install folder. They are Microsoft's files, included unmodified under the Visual Studio license terms, and are not covered by Bloom's MIT license.

Google Lens translation sends an image of the translation area to the same address Chrome's Lens overlay uses. Bloom builds the request and reads the response itself, following the message formats in Chromium's lens_server_proto (BSD-3-Clause) and the request used in chrome-lens-py by Bropines (MIT). No code from either project is included, and both license texts are in [third_party/GoogleLens](third_party/GoogleLens). Google Lens is a Google service, and Bloom is not affiliated with Google. The access key sent with requests is not kept in Bloom's code, so Bloom reads it from the chrome-lens-py source on GitHub the first time you use Google Lens.

Design Lab's Extract Taste uses the page script and canvas template from Julien Thibeaut's extract-taste, and Device Frames draws using the dimensions from the same author's device-frames. Both are under the MIT license, and the full license texts are in [third_party/ExtractTaste](third_party/ExtractTaste) and [third_party/DeviceFrames](third_party/DeviceFrames).

The color picker suggests gradients from Indrashish Ghosh's uiGradients, which is under the MIT license. The full license text is in [third_party/uiGradients](third_party/uiGradients).

The launcher recognizes Tailwind CSS color names such as blue-500 using the default color palette from Tailwind Labs' Tailwind CSS, which is under the MIT license. The full license text is in [third_party/TailwindCSS](third_party/TailwindCSS).

Board's live cards follow Thesys's OpenUI Lang format and include OpenUI's unmodified conformance tests under the MIT license. The full license text is in [third_party/OpenUI](third_party/OpenUI).

The OpenAI and Anthropic logos in `src/Bloom/Assets/Logos` are trademarks of their owners and are not covered by the MIT license. Bloom shows them only to mark which service an AI usage account belongs to.

Bloom is an unofficial personal project, not affiliated with Anthropic, OpenAI, voidtools or Raycast.

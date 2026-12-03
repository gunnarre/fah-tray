# fah-tray

A small Windows tray app for the **local** Folding@home v8 client. At a glance it shows whether folding is progressing normally (PPD, progress, ETA) and flags errors. It also lets you Fold, Pause or Finish each resource group, or all of them. Anything deeper (logs, settings, diagnosis) is one click away in **Web Control** (http://127.0.0.1:7396).

![Status window](docs/main_window.png)

![Tray icon](docs/tray_icon.png)

![Tray menu](docs/tray_menu.png)

Tray badges, highest priority first: failed, offline, needs attention, paused, finishing, folding.

![Tray badges](docs/tray-badges.png)

## What it does

- **Tray icon** with a status badge. Badges differ in shape as well as colour. The hover tooltip shows the state, total PPD and how many work units are folding.
- **Left-click** opens the status window above the tray. It has a toolbar (Fold / Pause / Finish for all groups), a table of folding slots grouped by resource group (each group with its own buttons), the selected work unit's details and a link to Web Control. Click elsewhere or press Esc to close it.
- **Right-click** opens a menu with Show status, Open Web Control, Fold / Pause / Finish and stop (all groups), Start with Windows (when you log in), Notify on errors, Notify when Finish completes, and Quit. Quitting closes only the tray app; folding keeps running.
- **Notifications** (each a checkbox in the menu, both on by default): one when a red error first appears, naming the group or unit; and one after "Finish" on all groups, when the last unit is done and folding has stopped, for example before starting a game. There is no notification for each finished work unit.

The app talks to the client at `ws://127.0.0.1:7396/api/websocket` and reconnects on its own when the client restarts. It needs no account and ignores other machines linked in Web Control.

## Requirements

- Windows 10 or 11, x64.
- Folding@home client v8 running on the same machine.

## Build and run

Needs the .NET 10 SDK. The repo's `nuget.config` supplies nuget.org.

```powershell
dotnet build
dotnet test
dotnet run --project src/FahTray
```

Publish a single exe in one of two ways:

- **Self-contained** (about 50 MB): runs on any Windows x64 machine, no .NET install needed.

  ```powershell
  dotnet publish src/FahTray -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -o publish/self-contained
  ```

- **Framework-dependent** (about 260 KB): needs the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) on the machine. Compression only works for self-contained builds, so leave it out here.

  ```powershell
  dotnet publish src/FahTray -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish/framework-dependent
  ```

### Snapshots

`FahTray.exe --snapshot <folder> [state.json]` saves the status window and the tray badges as PNGs and exits, without opening the tray or sending any command. Without a file it reads the live client once; with one it renders a saved state message. [docs/sample-multi-gpu.json](docs/sample-multi-gpu.json) and [docs/sample-failed.json](docs/sample-failed.json) are examples. Their timestamps are fixed, so countdowns and timeouts show as past.

## Layout

| Path | What |
|---|---|
| `src/FahTray/Core/ClientState.cs` | Keeps the client's JSON state current: full state first, then `[keys..., value]` updates |
| `src/FahTray/Core/FahConnection.cs` | WebSocket with reconnect and a 30 s silence timeout; sends `state` commands |
| `src/FahTray/Core/ClientView.cs` | Turns the state into what's shown: status text, progress, ETA, PPD, group headings, tray badge, tooltip |
| `src/FahTray/UI/` | Tray icon drawing, menu, the classic status window |
| `tests/FahTray.Tests/` | xUnit tests for the update rules, formatting and the view model |

Design notes, the client protocol and the display rules are in [docs/DESIGN.md](docs/DESIGN.md).

## Disclaimer

fah-tray is an independent project. It is not made, endorsed or supported by Folding@home or foldingathome.org. It only talks to the Folding@home client's local API on your own machine; for help with the client itself, use Folding@home's own channels.

This program is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the GNU General Public License for more details.

## License

Copyright (C) 2026 Gunnar René Øie <gunnarre@nvg.ntnu.no>

This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. See [LICENSE](LICENSE).

fah-tray follows the protocol and much of the display logic of the Folding@home client and Web Control ([fah-client-bastet](https://github.com/FoldingAtHome/fah-client-bastet), [fah-web-client-bastet](https://github.com/FoldingAtHome/fah-web-client-bastet)), which are also licensed under the GPL, version 3 or later.

## Credits

Written by Gunnar René Øie together with Claude Opus 5.5, an AI model made by Anthropic, using Claude Code. Anthropic is not an author of this project and is not responsible for it.

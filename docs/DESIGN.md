# fah-tray design notes

How fah-tray talks to the Folding@home client, and the rules behind what it shows. Source references point into the client ([fah-client-bastet](https://github.com/FoldingAtHome/fah-client-bastet)) and Web Control ([fah-web-client-bastet](https://github.com/FoldingAtHome/fah-web-client-bastet)), which were read to learn the protocol; line numbers are approximate.

## Goals

- **At a glance:** is everything progressing normally (PPD, ETA), and are there errors? Troubleshooting (logs, causes, settings) belongs in Web Control: when something is wrong the tray says so and links there, it doesn't try to diagnose.
- **Local machine only.** Other machines linked in Web Control are ignored. No account sign-in, no machine list.
- **Classic look**, modelled on the old FAHControl (v7) window: light grey, grouped boxes with titles, monospace tables, bright status cells, steel-blue progress bars.
- **Controls:** Fold / Pause / Finish per resource group, plus for all groups. Nothing finer. As in Web Control, a paused group can only be folded: Finish is disabled for it. "Finish all" is one command without a group, as Web Control sends it, and is disabled when every group is paused. It also sets `finish` on paused groups, but they stay paused (fah-tray shows them as paused) and the client clears the flag when they are folded. Dumping a unit is left to Web Control; fah-tray only shows the Dumping / Dumped status. The toolbar, the group buttons and the tray menu all send through the same code (`ClientView.CommandTargets`). Everything else via **Open Web Control** (http://127.0.0.1:7396).
- **Show what the client reports.** Wrong device names or GPU assignments are client bugs, not something the tray corrects.

## Client WebSocket protocol

- Endpoint: `ws://127.0.0.1:7396/api/websocket` (`Server.cpp`). No authentication for local connections.
- **The first message after connecting is the full state**, a JSON object with top keys `info`, `config`, `groups`, `units`. Every later message is an **update array** `[key1, key2, ..., lastKey, value]`, e.g. `["units", 1, "wu_progress", 0.098]`. Walk the path from the root, creating `{}` (or `[]` if the next key is an integer) where missing; then on the last container:
  - array and lastKey == -1 → push value
  - array and lastKey == -2 → append all items of value (a list)
  - array and value == null → remove index lastKey
  - value == null → delete key
  - otherwise set key = value

  (Web Control's `updatable.js`.) Implemented in `src/FahTray/Core/ClientState.cs`.
- The client sends the JSON string `"ping"` after 15 s of silence (`WebsocketRemote.cpp`). fah-tray ignores it, treats 30 s without any message as a dead connection, and reconnects 1 s after a close, as Web Control does.
- Commands (`Remote.cpp`):
  - `{"cmd":"state","state":"fold"|"pause"|"finish","time":"<ISO-8601 UTC now>"}` applies to all groups.
  - Add `"group":"<name>"` for one group (`Groups.cpp`). The default group's name is the empty string `""`.
  - Always send `time`. The client drops a state command whose time, in whole seconds, isn't later than the last one it accepted (`App::validateChange`), so several commands sent at once lose all but the first. fah-tray sends "all groups" as one command and keeps each command's time at least a second after the previous one (the client allows 65 minutes of skew).

### State fields used

- `info`: `mach_name`, `gpus` (map id like `gpu:101:00:00` → `{description, ...}`).
- `groups`: map name → group.
  - `config`: `paused`, `finish`, `cpus` (count), `gpus` (map id → `{enabled}`; every GPU is listed, check `enabled`). Group state: `paused` → Paused (even with `finish` set), else `finish` → Finishing, else Folding.
  - `failed` (non-empty when the client paused the group after too many lost units), `failed_wus`, `lost_wus` (`Group.cpp`).
- `units`: list of units.
  - `id` (stable key), `group`, `state` (ASSIGN / DOWNLOAD / CORE / RUN / FINISH / UPLOAD / CLEAN / DUMP), `result` once done (`credited`, `failed`, `expired`, `retries`, `rejected`, `missing`, `aborted`, `dumped`), `pause_reason`, `wait` (ISO time; waiting while now < wait), `delay`, `retries`. (`number` is only a counter and isn't shown.)
  - `assignment`: `project`, `gpus`, `cpus`, `time`, `deadline` and `timeout` (seconds after `time`).
  - `wu`: `run`, `clone`, `gen`. PRCG = `project (run, clone, gen)` identifies a work unit.
  - `cpus`, `gpus`: the devices the unit holds now. A unit past RUN holds none (`Group.cpp`), so for uploads fall back to `assignment.gpus` / `assignment.cpus`.
  - `wu_progress` (0–1 folding progress); `progress` is download/upload byte progress.
  - `ppd`, `eta` (seconds, or an interval string like `"6h 16m"`), `run_time` + `start_time` (TPF = run time / (wu_progress × 100)).
- Display state (as in Web Control's `unit.js`): `result` if set; else waiting → e.g. "Upload Wait"; else RUN in a finishing group → Finishing; else `pause_reason` → Paused; else `state`.

All derived values are computed in `src/FahTray/Core/ClientView.cs`.

## Status window

Opens above the tray on left-click, 540 px wide (scaled with DPI). It hides when it loses focus, on Esc and on its close button; clicking the tray icon toggles it.

1. **Title line:** `Client: <mach_name>`, a green **Online** chip (grey **Offline** when disconnected) and the state: "Running", "Paused", "Finishing", mixed ("Running · 2 folding, 2 paused"), or "Paused by client · too many failed units".
2. **Toolbar:** Fold all / Pause all / Finish all, icon above label. Pressed: Pause when all groups are paused, Finish when some finish and none fold (paused groups take no part in a Finish), Fold when all fold; none otherwise. Finish all is disabled when every group is paused. Beside it a "Points Per Day" box with the total.
3. **Folding Slots:** columns Project 52 px | Status 100 px | Description (rest, ellipsis) | Progress 104 px | ETA 62 px | PPD 74 px.
   - Rows are grouped under a heading per resource group, with the group's state chip and small Fold / Pause / Finish buttons. A group with no units shows an italic "No work unit".
   - **Only one group:** no heading. The toolbar buttons read Fold / Pause / Finish (no "all") and the box title carries the resources: "Folding Slots · 6 CPUs + 1 GPU".
   - **Heading text:** `<name> · <resources>`. The default group is "Default group", others "Group <name>". Resources from the group config: `8 CPUs`; one GPU alone by its short name (drop `NVIDIA`/`AMD`/`Intel`, then `GeForce`/`Radeon`/`Arc`: `GTX 1050 Ti`); `2 GPUs`; `6 CPUs + 1 GPU`; `no CPUs or GPUs`. Hovering shows the full GPU names.
   - **Status colours**, each with black text: Running `#2fe02f`; Finishing `#00cc99` (Web Control's finishing colour, also the group chip); Paused `#ffb347`; Uploading / Downloading `#8fd0ff`; waiting `#ffd36b` with a clock icon; failed results `#ff6b5b` with a ✕ icon. Icons make sure state isn't carried by colour alone.
   - **Progress bar:** fill `#46668a`, centred "88.10%". The text is white over the fill and dark over the empty track, so it stays readable wherever the edge falls.
   - **Uploads overlap folding.** A unit past RUN releases its devices, so the group fetches a new unit as soon as one starts uploading: a group can show a Running row plus upload rows (up to `GPUs + CPUs/64 + 3` units per group). Folding units sort first.

     | Case | Status | Progress bar | ETA | PPD |
     |---|---|---|---|---|
     | Uploading | Uploading | upload bytes (`progress`) | — | — |
     | Retry pending (`wait` in the future) | Upload Wait + clock | countdown `1 - (wait-now)/delay`, "retry in 3m 05s" | — | — |
     | Gave up / expired | Max Retries / Expired + ✕ | — | — | — |

     The client retries each collection server, then backs off `2^min(retries, 9)` s (max 512 s); after 50 retries the unit fails with `retries`. Past the deadline it expires.
   - **Total PPD** counts only running units in unpaused groups; other rows show "—".
   - A group the client auto-paused shows a red **Failed** chip and, under its heading, a pale red line with the `failed` text, "(5 failed in a row)" and an **Open Web Control** link. It stays until the client clears it on a credited unit, even if the group has been resumed.
4. **Selected Work Unit** (click a row to select it): PRCG, Resources, Status, ETA (red, "after the deadline", when the ETA is past the deadline), Estimated PPD, Estimated TPF, Timeout (red "(passed)" once past). A unit with retries gets a plain row "Retries: 8 · next in 3m 05s".
5. **Status bar:** total PPD on the left, **Open Web Control** on the right.

## Tray icon

A folding glyph plus a status badge; the highest matching state wins. Badges differ in **shape** as well as colour, so they read without colour vision.

| Priority | State | When | Badge |
|---|---|---|---|
| 1 | Failed | a group with non-empty `failed`, or `failed_wus > 1`, or a unit whose `result` is failed / expired / retries / rejected / missing / aborted | red `#ff6b5b` disc with white `!` |
| 2 | Offline | not connected | grey icon, hollow grey ring |
| 3 | Attention | a unit with 3 or more retries, or an ETA past the deadline | yellow `#ffd000` triangle with dark `!` |
| 4 | Paused | all groups paused | grey icon with a white "zzz", like the client's own `inactive.ico` |
| 5 | Finishing | some group finishing and none folding (groups pause themselves one by one as they finish) | teal `#00cc99` dot |
| 6 | Folding | otherwise | green `#4caf50` dot |

Tooltip: two short lines, "fah-tray · Folding" and "4,431,804 PPD · 3 of 4 folding" (units folding of units in folding slots; uploads don't count), plus "1 upload waiting" when an upload is retrying. Windows cuts tray tooltips at 127 characters, so it doesn't list units; the window does.

Right-click menu: Show status · Open Web Control · Fold · Pause · Finish and stop (all groups, same rules as the toolbar; the current state checked) · Start with Windows · Notify on errors · Notify when Finish completes · Quit tray app (folding keeps running).

## Notifications

There is deliberately no notification per finished work unit.

- **Notify on errors:** once when the tray turns red, naming the group or unit.
- **Notify when Finish completes:** after Finish on all groups, once every group has paused itself and no unit is folding (the client pauses a finishing group when its last unit is done, `Group.cpp`). Folding again, or pausing while units still fold, cancels it. It mentions results that are still uploading. Logic in `src/FahTray/Core/FinishWatcher.cs`.

## Settings

Stored per user in the registry:

- `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `FahTray`: Start with Windows (at login).
- `HKCU\Software\FahTray`, DWORDs `NotifyErrors` and `NotifyFinished`: on unless 0.

## Build notes

- `nuget.config` in the repo adds nuget.org, for machines whose NuGet config has no package sources.
- Single-file self-contained publish is about 50 MB (.NET 10). `IncludeNativeLibrariesForSelfExtract` (set in the csproj) packs the runtime's native DLLs into the exe. Trimming isn't supported for WinForms.
- Windows PowerShell 5.1's `ConvertFrom-Json` can't read the client state (the default group's key is `""`); use `System.Text.Json`.

## Not yet checked

- Displays above 100% scaling: drawing scales by `DeviceDpi / 96` but hasn't been tried.

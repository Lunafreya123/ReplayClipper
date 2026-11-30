# Development notes

How to run Replay Clipper in isolation for testing, which test hooks exist, and how the controller code is organised. For building, see [Building](../README.en.md#building) in the README; for the recorder protocol, see [`src/engine/PROTOCOL.md`](../src/engine/PROTOCOL.md); for the recorder and save-path test tools, see [`tools/engine-tools/`](../tools/engine-tools/README.md).

## Running an isolated test copy

A copy started from the folder of an installed or running Replay Clipper can disturb it: `ReplayClipper.exe --quit` closes every instance started from the same folder, whatever data folder it uses, and the installer reads the real `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\ReplayClipper` key. Test with a copy in a scratch folder instead:

1. After `build.cmd`, copy `ReplayClipper.exe`, `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`, `WebView2Loader.dll` and the folders `ui\`, `ffmpeg\` and (for real recording) `engine\` to a scratch folder.
2. Start the copy's `ReplayClipper.exe` with at least `REPLAYCLIP_DATA` set (see the table below). Only one instance runs per data folder.
3. Read `<data>\instance.txt`: line 1 is the HTTP port, line 2 the token for this run, line 3 the process id. The app listens on `127.0.0.1`, on the first free port from 47800 to 47819, and accepts only local requests that carry the token as the `X-Token` header or the `k` query parameter.
4. Stop the copy with its own `ReplayClipper.exe --quit` (same environment), or end it by process id. The app writes its log to `<data>\log.txt`.

`--background` starts the copy without a window and without loading the page (tray only); the HTTP API and the fake controller work. This is the quietest way to test anything that does not need the page.

### Environment variables

All variables are read at start. None of them is set by the installer or the app itself.

| Variable | Effect |
| --- | --- |
| `REPLAYCLIP_DATA` | Data folder (settings, log, `instance.txt`, WebView2 profile, default replay buffer) instead of `data\` next to the exe. With it set, the copy does not register under Installed apps unless `REPLAYCLIP_REG_KEY` is also set, does not write the autostart value unless `REPLAYCLIP_RUN_VALUE` is also set, and does not touch the OBS configuration of 1.x installs unless `REPLAYCLIP_OBS_CONFIG` is also set. |
| `REPLAYCLIP_FOLDER` | Save folder for clips. Overrides the folder in the settings, also after the settings are changed. |
| `REPLAYCLIP_RUN_VALUE` | Name of the value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` used for "start with Windows" (default `ReplayClipper`). |
| `REPLAYCLIP_REG_KEY` | Name of the key under `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall` (default `ReplayClipper`). Used by the app and the uninstaller; the installer ignores it. |
| `REPLAYCLIP_OBS_CONFIG` | Folder used in place of the OBS Studio configuration when cleaning up after a 1.x install (app and uninstaller). |
| `REPLAYCLIP_UNINSTALL_AUTO` | Any value: the uninstaller asks nothing and takes the default answer to every question (for automated uninstall tests). `profile`: also removes the dedicated OBS profile left by a 1.x install. |
| `REPLAYCLIP_DEBUG_PORT` | Enables the Chrome DevTools Protocol on this port for both WebView2 pages (main window and overlay), and DevTools in the overlay. When the app falls back to an Edge app window, the port is passed to Edge. |
| `REPLAYCLIP_HEADLESS` | `1`: no tray, hotkeys, controller input or own window; the page opens in headless Edge (`--headless=new`, 1500×940). Useful for page-only checks over CDP. |
| `REPLAYCLIP_NO_WEBVIEW` | `1`: skip the app's own WebView2 window and use the Edge app-window fallback. |
| `REPLAYCLIP_FAKE_ENGINE` | Do not start the recorder; a stand-in reports "recording" and creates test clips on save. Value: comma-separated options, or `1` for the defaults: `start=<ms>` start-up time (1200), `save=<ms>` extra time per save with progress (1500), `fail=<code>` start always fails with this error, `encoders=<vendor:codec+...>` reported encoders (default `nvidia:h264+amd:hevc+software:h264`), `empty` buffer starts empty. Saves are made with ffmpeg's `lavfi` and `libx264`, which the bundled minimal ffmpeg does not contain: put a full FFmpeg build on `PATH` and leave `ffmpeg\` out of the copy. |
| `REPLAYCLIP_TEST_ENCODERS` | Comma-separated encoder ids the real recorder tries instead of the computed list (ids that do not exist are allowed), to test encoder start failures. |
| `REPLAYCLIP_FAKE_MONITORS` | Simulated display layout: `x,y,width,height[,p];...` (`p` marks the primary display). |
| `REPLAYCLIP_FAKE_HOTKEYS` | `1`: hotkeys are not registered with Windows, so a copy does not take them from a running installation. Saves can still be triggered by posting `WM_HOTKEY` (0x0312) to the hidden window titled `ReplayClipper.Control`, with `wParam` = 1-based index of the length in the sorted list (only lengths with a hotkey). |
| `REPLAYCLIP_FAKE_PAD` | `1`: enables `GET`/`POST /api/fakepad` (below). |
| `REPLAYCLIP_PAD_GAME` | Process name (without `.exe`) that the save menu treats as "the game" to suspend, instead of the full-screen program on the recorded display. Set it to a name that does not exist to make sure a test never suspends a real program. |
| `REPLAYCLIP_MENU_DEBUG` | Save menu bar: `1` magenta, excluded from capture; `2` magenta and *not* excluded (control case: it must then appear in clips); `3` normal colours, not excluded (for screenshots). |
| `REPLAYCLIP_PAD_LAG` | Delay in ms between the trigger press and the moment the replay buffer is frozen for the save (default 800; see "Save menu"). |

Controllers connected to the PC also reach a test copy. Its save menu opens on the bound button like the installed app's, and choosing a light-bar colour in a copy writes to the real controller.

## Test-only HTTP endpoints

All requests need the token (see above). Bodies are JSON.

### `POST /api/fakepad` and `GET /api/fakepad`

Only with `REPLAYCLIP_FAKE_PAD=1`; otherwise 404. `POST {"script": "<steps>"}` queues steps separated by spaces. They run in order on the app's background thread and produce DualSense input reports that go through the same parser as a real controller (the call returns before they have run).

| Step | Effect |
| --- | --- |
| `down:<button>`, `up:<button>`, `tap:<button>` | Press, release, or press for 60 ms. Button names are `PadButton` names (case-insensitive): `Cross`, `Circle`, `Square`, `Triangle`, `L1`, `R1`, `L2`, `R2`, `L3`, `R3`, `Create`, `Options`, `PS`, `Touchpad`, `Mute`, `Up`, `Down`, `Left`, `Right`. |
| `wait:<ms>` | Pause. |
| `axis:<lx\|ly\|rx\|ry\|l2\|r2>=<value>` | Stick position −1…1 (right and down positive) or trigger 0…1. |
| `touch:<x>,<y>`, `touch:off` | One finger on the touch pad (0…1). |
| `pad:dualsense`, `pad:xbox` | Following reports come from a simulated controller of this type. `xbox` goes through the same path as a polled XInput controller; button names stay `PadButton` names (`Cross` = A). |
| `power:off`, `power:on` | Simulates the wireless receiver while the controller is off (reports with all-zero motion data). |
| `battery:<hex byte>` | DualSense status byte, e.g. `08` (level 8, on battery), `13` (level 3, charging), `2A` (full). |
| `xbattery:<0-4>` | Battery step of the simulated Xbox controller (0 = not reported). |
| `key:<Keys name>` | While the save menu is open, handled like a key press (`Left`, `Right`, `Enter`, `Escape`). |

The simulated controllers are subject to the one-controller-in-control rule (see below): when a real controller is connected, the simulated one takes over only with a real press after the current one has been idle for 5 s. Scripts therefore usually start with a throwaway press such as `pad:dualsense tap:cross`.

`GET /api/fakepad` returns the state of the save menu: `open`; the bar's screen rectangle `x`, `y`, `w`, `h` and `barW`, `barH`; `selected` item; `paused` (process id of the suspended game, 0 if none); `snapshot` and `buffered` seconds; animation statistics `frames`, `maxFrameMs`, `alpha`, `frameLog` (`[[time, pill x, draw ms], ...]`); `overlay` (a card or viewer session is active), `overlayVisible`, `overlayReady`; `padPages` (number of open Controller pages).

### `POST /api/fake`

Only with `REPLAYCLIP_FAKE_ENGINE`; otherwise 404. Fields: `crash` (ms the stand-in reports the recorder as gone, then recovers), `failNext` (error code for the next start), `saveMs` (extra time per save), `failSave` (error code; the next save fails at 60 %), `free` (pretend free bytes on the buffer drive; −1 = real value).

### Controller endpoints used by the page

Not test-only, but the usual way to check controller behaviour without a window:

- `GET /api/pad`: settings (`on`, `button`, `buttons`, `pause`, `light`, `quick`), `bindings` per controller type (`keys` as `PadButton` names in press order, display `name`), `family` last used, `quickSeconds`, `connected` names, `unsupported` vendor:product ids, `supported` models.
- `POST /api/pad`: change any of `on`, `pause`, `quick` (seconds; 0 = shortest length), `light` (`""` = never write, or `#RRGGBB`), `button` (one binding such as `"dualsense:L1+R1"`) or `buttons` (`{"dualsense": ..., "xbox": ...}`). Invalid bindings are ignored. Returns the same object as `GET`.
- `POST /api/pad/capture`: waits for the next button or combination pressed (up to 20 s) and returns `{button, buttonName, family, familyId}`, `{refused: true, buttonName, pressed}` for a button the menu needs, `{tooMany: true}` for more than three buttons, `{timeout: true}` or `{cancelled: true}`. It does not change the binding. `{"cancel": true}` ends a pending capture. Buttons pressed while a capture is pending do not open the menu.
- `GET /api/pad/live`: server-sent events with the state of the controller in control, at most every 16 ms while it changes: `c` connected, `f` name, `fid` type id, `b` `PadButton` bits, `lx ly rx ry` sticks, `l2 r2` triggers, `t` touch points, `bat` battery 1–100 (0 = unknown), `chg` 0/1/2 (battery, charging, full), `bst` Xbox battery step 1–4 (0 = none).

## Page hooks

Both pages are served by the app and can be driven over CDP on `REPLAYCLIP_DEBUG_PORT`. In the target list, the main page is the one on `127.0.0.1` whose URL does not contain `/overlay`.

- `ui/index.html` exposes `window.__app`: state `S` (`S.pad` holds the controller settings from `/api/state`), Controller page state `P` (`P.art` drawing, `P.live` last live event, `P.capturing`, `P.held`), `showPage('home' | 'pads')`, `refresh()`, `closeSetup()`, `EN`, and the clip, trim, slot and recording functions listed at the end of the file.
- `ui/overlay.html` exposes `window.__ov = { O, act, onShow, onSave, onHide, onPad, layout }`. `O.open`, `O.mode` (`panel` = card, `viewer`), `O.ctl` (viewer controls shown), `O.vfocus` (`play`, `fav`, `del`) and `O.held` describe the state; `act(name, repeat)` performs `up`, `down`, `left`, `right`, `ok`, `back`, `prev`, `next`; `onPad({b, lx, ly})` feeds controller state directly, bypassing the app. The overlay page is created at the first trigger press after start and kept.

The host and the overlay page talk through WebView2 web messages. Host to page: `{t: "show", from: "menu" | "quick", b, pad, save}`, `{t: "hide"}`, `{t: "save", save}`, `{t: "pad", b, lx, ly}` (at most every 8 ms). Page to host: `{a: "ready"}`, `{a: "back"}`, `{a: "gallery"}`, `{a: "hidden"}`.

Notes for page tests: hover styles are easiest to test with CDP `CSS.forcePseudoState` (moving the real cursor cancels emulated hover). The save menu is a layered window, not a page: capture it from the screen with `BitBlt` and `CAPTUREBLT`, with `REPLAYCLIP_MENU_DEBUG=3`.

## Controller code

| File | Contents |
| --- | --- |
| `src/Gamepad.cs` | `PadButton`, `PadState`, controller types (`PadFamilies`), DualSense report parsing (`DualSenseReport`) and light-bar output (`DualSenseOut`), XInput access (`XInput`), and `PadReader`, which tracks every device and decides which one is in control. Read-only except for the light bar. |
| `src/CaptureMenu.cs` | Settings (`pad` in `settings.json`), bindings and button capture, the Controller page's live stream, the save menu window (`CaptureMenuWindow`, `MenuBackdrop`), game suspension (`GamePause`), the trigger logic and the test hooks. |
| `src/Overlay.cs` | The "Recently Created" card and viewer window (`OverlayWindow`), the session that alternates between menu and card, saves started from the controller, favourites (`<data>\favorites.json`). |
| `src/Background.cs` | The hidden control window that receives `WM_INPUT` and `WM_INPUT_DEVICE_CHANGE`, on the same background thread as the tray, hotkeys and toast. |
| `ui/index.html` | Controller page (`#pads`, script section "手柄页"), and the home page hint for the double press. |
| `ui/overlay.html` | Card and viewer: layout, navigation, key repeat, stick scrubbing. |
| `ui/dualsense.svg`, `ui/xbox.svg` | Drawings from AL2009man's Gamepad Asset Pack (MIT, notice at the top of each file). Parts carry `data-b` (`PadButton` name), `data-part="color"` (the fill that lights up), `data-stick`, `data-lvl` (trigger level overlay); the DualSense light bar carries `data-led`. |
| `ui/pad-buttons.svg` | Button icons from Kenney Input Prompts (CC0) as symbols `pb-<PadButton>` (PlayStation) and `pbx-<PadButton>` (Xbox). |

### Input

- DualSense controllers are read through Raw Input (usage page 1, usages 4 and 5, `RIDEV_INPUTSINK | RIDEV_DEVNOTIFY`), so input arrives while a game is in front. No driver is installed.
- XInput controllers are polled from the same background thread through `xinput1_4.dll` (fallback `xinput9_1_0.dll`): connected slots on every tick, empty slots every 1.5 s. Ordinal 100 (`XInputGetStateEx`, undocumented, also used by Chromium and SDL) adds the guide button; ordinal 108 (`XInputGetCapabilitiesEx`) reports vendor and product ids. The Share button of Xbox Series controllers is not available through XInput. The Raw Input interface of an XInput controller (device path containing `IG_`) is ignored rather than reported as unsupported.
- A 15 ms timer drives `OnPadTick` (XInput polling, light-bar retries, menu timing, key repeat, closing). Each `WM_INPUT` also runs it when at least 8 ms have passed, because Windows may slow down timers while all windows are hidden.
- `PadButton` uses PlayStation names. Other controllers map by position and role (A = `Cross`, B = `Circle`, LB = `L1`, View = `Create`, Menu = `Options`, Xbox button = `PS`; LT/RT count as pressed above 30/255). The left stick doubles as a D-pad (`StickUp` etc.) beyond about 62 % of its travel. Menu, card and viewer logic is therefore the same for every controller type; display names come from `PadFamily.Names`.
- To add a controller type, add a `PadFamily` (id, display name, models, vendor/product match, parser to `PadState`, default binding, button names), a drawing with the same `data-*` attributes, its icons, and an entry in `PAD_ART` in `index.html`.

### One controller in control

Several controllers can be connected (including two of the same type); only one is in control (`PadReader.FeedState`). The first controller that sends data takes control. Another one takes over when the controller in control is unplugged or switched off, or when it has been idle for 5 s (`HandOverMs`) and the other one is really pressed or moved (`Active`: a button, a trigger above 5 %, a stick above 30 %, or a touch); that press counts. Only the controller in control produces button events and live-view updates; the others are only tracked, so a takeover does not see buttons that were already held.

XInput controllers that look emulated (vendor `28DE`, Steam; or `045E:028E`, the Xbox 360 id that DS4Windows-style tools use) are ignored while a DualSense is connected, because they usually mirror it. Some third-party dongles report themselves as a genuine `045E:028E`, so such a controller is also ignored while a DualSense is on.

### DualSense specifics

- Report layouts (`DualSenseReport.Layout`): `0x01` with at least 64 bytes (USB and the wireless adapter), `0x31` with at least 78 bytes (Bluetooth), and the short Bluetooth report `0x01` (no touch pad, battery or motion data). Field offsets are in `Parse`.
- Battery: the status byte (offset 53 over USB, 54 over Bluetooth) holds the level 0–10 in the low nibble and the state in the high nibble (0 battery, 1 charging, 2 full). The app shows `min(level × 10 + 5, 100)` %, and 100 % when full.
- Wireless adapter: it enumerates exactly like a wired DualSense (`054C:0CE6`) and keeps sending reports while the controller is off, with all-zero motion data and nothing pressed (measured: about 40 reports/s, against several hundred per second with the controller on). A device that has sent motion data before and then sends such a report is treated as switched off (buttons released, `DevicesChanged`, log line `gamepad off`); the next report with motion data brings it back. Devices that never send motion data are exempt.
- Light bar (`DualSenseOut`): written only when the user picked a colour (`pad.light`). As in Linux `hid-playstation`, a "fade out" light-bar setup report is sent first, then the colour (valid flag `0x04`). USB and the adapter use output report `0x02`; Bluetooth uses `0x31` with a sequence number and a CRC32 over `0xA2` plus the first 74 bytes. `WriteFile` must use the device's `OutputReportByteLength` from `HidP_GetCaps`. The colour is applied 300 ms and 1.5 s after a controller starts sending, because the adapter resets the bar to white when it connects. Switching back to the default sends white once and then stops writing; the firmware's reset flag (`0x08`) switches the bar off and is not used. Writes run on the thread pool. The Bluetooth path has not been tested on hardware.
- DualSense Edge (`054C:0DF2`) is read as a DualSense; its Fn buttons and back paddles are not parsed.

### Save menu

- Bindings are stored per controller type as `"<type>:<button>[+<button>...]"` with that type's button names, for example `"dualsense:Create"`, `"dualsense:L1+R1"`, `"xbox:LB+RB"`. Up to three buttons. A combination fires only when its buttons go down in the stored order (hold the first ones, then press the last). Buttons that operate the menu (D-pad, left stick, Cross, Circle) cannot be bound (`CanOpenMenu`).
- On the trigger press, the app schedules a snapshot of the replay buffer 800 ms later (`REPLAYCLIP_PAD_LAG`; measured, the screen reaches the buffer 0.5–0.7 s later) so that a clip ends at the press, and opens the menu 150 ms after the press with a 180 ms fade. A second press within 400 ms of the first is a double press: it saves the length set in `pad.quick` (the shortest when that length no longer exists) and shows the card instead of the menu.
- The menu appears on the recorded display. It and a nearly invisible backdrop over that display take the focus, so mouse and keyboard input do not reach the game. A game reads controllers directly, regardless of focus; to keep menu input away from it without third-party tools, the app suspends the full-screen program on the recorded display with `NtSuspendProcess` while the menu or card is open (`pad.pause`, on by default; Explorer, DWM and Steam's own UI are excluded). The picture stands still, and the game continues by the real time that has passed when it is resumed. A second copy of the exe (`--resume-guard <pid> <file>`, started before suspending; the file is `<data>\paused.pid`) resumes the game if the app exits unexpectedly.
- On closing, the menu goes blank at once; the game is resumed and the focus handed back only when all controller buttons, mouse buttons, Enter and Esc have been released for 80 ms (at most 1.5 s), so the game does not see a button that is still held.
- The menu bar, its backdrop, the overlay and the toast use `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` and do not appear in recordings.
- Drawing: the bar is a per-pixel-alpha layered window. Frames are paced by a thread that waits on `DwmFlush` (the first frame is posted at once, because `DwmFlush` blocks while nothing on screen changes); the pill moves on a critically damped spring and only the changed rectangle is redrawn.

### Card and viewer

The overlay is a top-most window over the recorded display whose background is a screenshot taken just before it appears (the game is suspended, so the picture matches), drawn with `BitBlt`; a transparent WebView2 page on top does all animation and video. Both WebView2 instances share the data folder, so they must be created with identical environment options (`CreateWebViewEnvironment` in `Host.cs`). While the card or viewer is shown, the controller state is forwarded to the page, which handles directions, key repeat and stick scrubbing itself; the app only handles the trigger, which ends the session. The game stays suspended until the whole session (menu and card) is closed.

### Controller page

While the page is visible it reads `/api/pad/live` and lights up the drawing (`data-b` parts, trigger level, stick caps, touch points). Settings apply immediately through `POST /api/pad`; rebinding uses `/api/pad/capture`, and during a capture the buttons pressed in that round stay lit. The periodic `/api/state` refresh re-renders the settings only when they have changed, so controls and the scroll position are not reset.

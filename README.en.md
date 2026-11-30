<div align="center">

<img src="docs/images/icon.png" width="88" alt="">

# Replay Clipper

Instant replay recorder for Windows games

[![Release](https://img.shields.io/github/v/release/Lunafreya123/ReplayClipper?color=4cc2ff)](https://github.com/Lunafreya123/ReplayClipper/releases/latest)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
[![License](https://img.shields.io/github/license/Lunafreya123/ReplayClipper)](LICENSE)

[Download](https://github.com/Lunafreya123/ReplayClipper/releases/latest) · [Issues](https://github.com/Lunafreya123/ReplayClipper/issues) · [简体中文](README.md)

</div>

Replay Clipper records the screen continuously in the background and saves the most recent footage as a video file when you ask for it, similar to the "save recent gameplay" feature of game consoles. Clips can be saved with global hotkeys or, in a game, from a save menu opened with the controller. Recording is built on the core libraries of OBS Studio, and clips are saved by joining the recorded footage without re-encoding.

<p align="center"><img src="docs/images/home-en.webp" alt="Replay Clipper main window: save lengths and clips grouped by date"></p>

## Features

- **Continuous background recording**: records the selected display and system audio, optionally the microphone. The replay length can be set from 15 minutes to 12 hours; older footage is discarded automatically. The buffer is kept on disk, and recording stops when less than 1 GB of free space remains.
- **Hotkey saving**: up to six save lengths (3, 5, 15 and 30 minutes by default), each with its own global hotkey that also works in games.
- **Controller saving**: press the Create button in a game and a save menu appears at the bottom of the screen, offering the full video or any save length; a double press saves right away. The button can be changed, and it can be a combination. DualSense and Xbox/XInput controllers are supported.
- **In-game playback**: after saving, a "Recently Created" card appears on the left of the screen, where the clip can be played, scrubbed, favorited or deleted on top of the game. Neither the menu nor the card is ever recorded.
- **Controller page**: shows buttons, sticks, triggers and the touch pad live. The menu button, the length saved by a double press, pausing the game and the DualSense light bar colour are all set on this page, which also shows the battery level.
- **Fast, lossless saving**: clips are joined from the segments in the disk buffer without re-encoding, so quality is unchanged. A 30-minute clip saves in about one second (see [Performance](#performance)).
- **Hardware encoding**: NVIDIA NVENC, AMD AMF and Intel Quick Sync, producing H.265 or H.264, with a software fallback when no hardware encoder is available. 1080p, 1440p or native resolution at 60 or 30 fps.
- **Clip library**: clips are grouped by date and can be favorited; the built-in player offers 0.5×–4× speed, and frame-accurate trims are exported without re-encoding.
- **Self-contained**: the recorder ships with the installer, so OBS does not need to be installed, and installation requires no administrator rights. Runs from the system tray, can start with Windows, and comes in English and Simplified Chinese.

## Preview

### Saving with a controller

<p align="center"><img src="docs/images/menu-en.webp" alt="Pressing Create in a game opens the save menu; Last 3 Minutes is saved and the card on the left shows the progress"></p>

Press Create and the game pauses while the save menu appears at the bottom of the screen. Pick a length and press `✕`: the card on the left shows the progress and then plays the new clip. `○` closes everything and the game continues.

### Watching in the game

<p align="center"><img src="docs/images/viewer-en.webp" alt="Opening the Recently Created card from the cover in the save menu, enlarging the clip, bringing up the progress bar and adding it to favorites"></p>

Select the cover on the left of the menu to open the "Recently Created" card, then press `✕` on the video to enlarge it. D-pad down brings up the progress bar, the left stick scrubs, and one more step down reaches Favorite and Delete.

### Controller page

<p align="center"><img src="docs/images/controller-en.webp" alt="Controller page: the drawing shows buttons, sticks, triggers and the touch pad live, and the light bar follows the colour strip"></p>

The drawing shows pressed buttons, trigger travel, stick positions and fingers on the touch pad as they happen. The label on the left sets up the save menu; the one on the right picks the light bar colour.

### Main window

<table>
<tr>
<td width="50%"><img src="docs/images/slots-en.webp" alt="Save lengths and hotkeys"><p align="center">Save lengths and hotkeys</p></td>
<td width="50%"><img src="docs/images/settings-en.webp" alt="Recording settings"><p align="center">Recording settings</p></td>
</tr>
</table>

<p align="center"><img src="docs/images/trim-en.webp" alt="Playback and trimming"><br>Playback and trimming</p>

## Installation

Download `ReplayClipper-Setup-x.y.z.exe` from the [Releases](https://github.com/Lunafreya123/ReplayClipper/releases/latest) page and run it. It installs to `%LOCALAPPDATA%\Programs\ReplayClipper` by default; another empty folder can be chosen during setup.

> [!NOTE]
> The installer is not code-signed. If Windows SmartScreen shows "Windows protected your PC", select "More info", then "Run anyway".

**Requirements**

- Windows 10 or Windows 11 (64-bit)
- WebView2 Runtime (included in Windows 11; on Windows 10 usually installed with Microsoft Edge)
- An NVIDIA, AMD or Intel GPU with hardware video encoding is recommended

## Usage

1. On first start, Recording settings opens. Select the display to record, review the settings and select "Start recording".
2. Replay Clipper now records in the background. To save a clip, press the matching hotkey, select a save length in the main window, or press Create on the controller in a game to open the save menu.
3. Saved clips appear in the main window, grouped by date, where they can be played, trimmed, favorited or shown in their folder.

### Hotkeys

| Action | Default hotkey |
| --- | --- |
| Save the last 3 minutes | `Alt` + `F7` |
| Save the last 5 minutes | `Alt` + `F8` |
| Save the last 15 minutes | `Alt` + `F9` |
| Save the last 30 minutes | `Alt` + `F10` |

Select "Edit lengths" in the main window to change lengths and hotkeys. Function keys can be used on their own; other keys must be combined with `Ctrl` or `Alt`.

### Controller

#### Save menu

With a controller connected, press Create (View on an Xbox controller) and the save menu appears at the bottom of the display being recorded, offering the full video or any save length. A clip ends at the moment the button was pressed, and the menu itself is never recorded.

| Button | Action |
| --- | --- |
| D-pad left / right, left stick | Move; hold to keep moving |
| `✕` | Save the selected length |
| `○` | Close the menu |
| Double press Create | Save at once, without the menu |

- The length saved by a double press is chosen under "Double press saves" on the Controller page; the shortest length by default. If the menu button is a combination, hold the first buttons and press the last one twice.
- The leftmost item of the menu is the cover of the newest clip. Select it and press `✕` to open the "Recently Created" card without saving anything.
- The menu also works with the mouse and the keyboard.
- Games keep reading the controller in the background and would react to the buttons pressed in the menu, so the game's process is paused while the menu is open and continues when it closes. Online games cannot really be paused: turn off "Pause the game while the menu is open" on the Controller page for them.

#### Recently Created card and viewer

When a save finishes, the "Recently Created" card appears on the left of the screen and plays the new clip without sound. Press `✕` on the video to enlarge it into the viewer, which plays with sound.

| Button | Card | Viewer |
| --- | --- | --- |
| `L1` / `R1` | Switch clips | Switch clips |
| D-pad | Move between the video, Favorite, Delete and "Open in Replay Clipper" | Up / down: bring up the progress bar; down from the bar reaches Favorite and Delete<br>Left / right: back / forward 5 seconds |
| Left stick | Same as the D-pad | Up / down as the D-pad; left and right scrub |
| `✕` | Enlarge the video, or run the selected action | Pause / resume, or run the selected action |
| `○` | Back to the save menu or the game | Hide the progress bar; once it is hidden, back to the card |

Up on the bar, Down on the bottom row or a few seconds without input put the progress bar away; it comes back on the item that was selected. Deleting a clip asks for confirmation first. The card and the viewer also work with the mouse and the keyboard and are never recorded either. Favorite clips carry a heart in the main window.

#### Controller page

The Controller page in the side bar shows the controller in use, doubles as a button and stick test, and holds every controller setting:

- **Save menu**: turn controller saving on or off; change the menu button (select "Change", then press the new button or combination on the controller, up to three buttons, or click a button in the drawing); choose the length saved by a double press; choose whether the game pauses while the menu is open.
- **Light bar** (DualSense): pick a preset colour or switch the light off, or drag along the colour strip for any other colour. The controller turns that colour every time it connects. By default the light bar is left alone.
- **Battery**: a DualSense reports its level in steps of 10%, with a lightning bolt in the battery icon while charging. An Xbox controller reports only four levels, and nothing is shown while it is wired or when it doesn't report one.

#### Supported controllers

| Controller | Notes |
| --- | --- |
| DualSense, DualSense Edge | USB or wireless. The Edge's Fn buttons and back paddles are not read |
| Xbox Series X\|S, Xbox One, Xbox 360 and other XInput controllers | Wired, Bluetooth or the wireless adapter. Buttons map by position: `A` confirms, `B` goes back, `LB` / `RB` switch clips, View opens the menu. The Share button of Series controllers can't be read; the Xbox button can be bound, but it opens the Xbox Game Bar by default, which then has to be turned off in Windows Settings |

When several controllers are connected (two DualSense controllers included), only one of them is in control: the one connected first. Once it is unplugged, switched off or left untouched for 5 seconds, pressing a button on another controller hands control to that one. Steam, DS4Windows and similar programs present a DualSense once more as an Xbox controller; so that one press doesn't count twice, such emulated controllers are not used while a DualSense is connected, which also leaves out some third-party controllers that use the Xbox 360 device ID.

### Playback and trimming shortcuts

| Key | Action |
| --- | --- |
| `Space` | Play / pause |
| `←` / `→` | Back / forward 5 seconds; 1 frame while trimming (1 second with `Shift`) |
| Hold `→` / hold `←` | Play at 4× / keep rewinding until released |
| `↑` / `↓` | Volume up / down 10% |
| `M` | Mute |
| Mouse wheel | While trimming, zoom the timeline around the pointer; over the volume button, change the volume |
| `Shift` + mouse wheel | Pan the timeline while trimming |
| `I` / `O` | Set start / end at the current position |

### File locations

| Content | Default location |
| --- | --- |
| Saved clips | `Videos\Replay Clipper`, configurable in Recording settings |
| Replay buffer | `data\buffer` in the program folder, configurable in Recording settings |
| Settings, favorites and logs | `data` in the program folder |

## Performance

To save a clip, Replay Clipper reads the MPEG-TS segments from the buffer and writes the MP4 file directly, so the time taken depends mainly on disk throughput. The table compares saving times with joining the same footage using ffmpeg:

| Clip length | Replay Clipper | ffmpeg join |
| --- | ---: | ---: |
| 5 minutes | ~0.2 s | ~1 s |
| 30 minutes | ~0.9 s | ~5 s |
| 60 minutes | ~2 s | ~10 s |

Test system: Windows 11, AMD GPU (AMF H.265), NVMe SSD, 1080p at 60 fps, about 16 Mbps. While recording, the recorder uses about 7% of one CPU core.

## Architecture

```mermaid
flowchart LR
    A["Display<br>system audio / mic"] --> B["Recorder<br>libobs + hardware encoder"]
    B --> C[("Ring buffer on disk<br>2-second MPEG-TS segments")]
    C --> D["MP4 writer<br>no re-encoding"]
    K["Hotkeys<br>controller save menu"] -- "save" --> D
    D --> E["Clip library<br>play / trim"]
```

| Component | Path | Description |
| --- | --- | --- |
| Application | `src/` | C# (.NET Framework 4.x). Window, global hotkeys, tray icon, local HTTP interface and MP4 writer |
| User interface | `ui/index.html` | Single-file web UI hosted in WebView2 |
| Controller input | `src/Gamepad.cs` | Reads DualSense controllers through Raw Input and Xbox and other controllers through XInput, with no driver to install; sets the DualSense light bar colour |
| In-game UI | `src/CaptureMenu.cs`, `src/Overlay.cs`, `ui/overlay.html` | The save menu (a layered window) and the Recently Created card and viewer (WebView2). These windows are excluded from screen capture; the game's process is suspended while the menu is open |
| Recorder | `src/engine/` | Headless helper process that uses libobs from OBS Studio 33.0.1 for capture and encoding and writes a ring buffer on disk. Talks to the application over a named pipe ([protocol](src/engine/PROTOCOL.md)) and is restarted automatically if it exits unexpectedly |
| ffmpeg | `ffmpeg/` | Minimal build of FFmpeg 9.0.2 for save verification, fallback joining, trimming, media information and thumbnails |
| Installer | `installer/` | Inno Setup 6 |

On every save, ffmpeg also converts the first segment of the clip as a reference. The application's output is used only if it matches that reference byte for byte; otherwise the whole clip is joined by ffmpeg instead.

## Known issues

- Fully tested only on Windows 11 with an AMD GPU. The NVIDIA and Intel encoder settings follow OBS's recommended values but have not been verified on real hardware.
- Exclusive-fullscreen games have not been tested.
- When the display is in HDR mode, the picture is recorded in SDR using Windows' "SDR content brightness" setting; HDR highlights above that level are clipped. Recording HDR video is not supported yet.
- AV1 encoding is not supported yet.
- Pausing the game while the save menu is open suspends the game's process: the picture stands still, and the game then continues by the time that has really passed, which is not the same as the game's own pause.
- A DualSense connected directly over Bluetooth has not been tested on real hardware yet (USB and a wireless receiver have).
- Xbox controller support has been tested only with a third-party XInput controller and simulated input, not yet with a genuine Microsoft controller; the Xbox battery display has been tested with simulated data only.

## Building

The project compiles with the C# compiler included in Windows (.NET Framework 4.x); Visual Studio is not required. Binary dependencies are not stored in the repository. Place them in the following folders first:

| Folder | Files | Source |
| --- | --- | --- |
| repository root | `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`, `WebView2Loader.dll` | NuGet package [Microsoft.Web.WebView2](https://www.nuget.org/packages/Microsoft.Web.WebView2) 1.0.2903.40 (folders `lib\` and `runtimes\win-x64\native\`) |
| `engine\bin\64bit\` | `obs.dll` and the other files listed under `bin/64bit/` in [`engine/licenses/FILES.sha256.txt`](engine/licenses/FILES.sha256.txt) | official Windows x64 build of [OBS Studio 33.0.1](https://github.com/obsproject/obs-studio/releases/tag/33.0.1), folder `bin\64bit` |
| `engine\core\<name>\` | `<name>.dll` for win-capture, win-wasapi, obs-ffmpeg, obs-x264, obs-nvenc and obs-qsv11 | same OBS build, folder `obs-plugins\64bit` |
| `engine\data\libobs\` | `*.effect` files | same OBS build, folder `data\libobs` |
| `ffmpeg\` | `ffmpeg.exe` (FFmpeg 9.0.2) | built with [`tools/ffmpeg/build-ffmpeg.sh`](tools/ffmpeg/build-ffmpeg.sh); see [`ffmpeg/README.txt`](ffmpeg/README.txt) |

Copy the OBS files unchanged and verify them against `FILES.sha256.txt`. Do not copy any plugin data folders; without them OBS makes no network requests.

```bat
build.cmd                       :: builds ReplayClipper.exe, Uninstall.exe and the recorder
installer\build-installer.cmd   :: builds dist\ReplayClipper-Setup-<version>.exe (requires Inno Setup 6)
```

Inno Setup is expected in `tools\innosetup`, or set `ISCC` to the path of `ISCC.exe`. Close any copy of the application running from the repository folder before building. The application can run directly from the repository folder and then stores its settings in `data\`. Test tools for the recorder and the save path are in [`tools/engine-tools/`](tools/engine-tools/README.md); running an isolated test copy, the test endpoints and the controller code are described in [docs/DEVELOPMENT.md](docs/DEVELOPMENT.md).

## Contributing

Bug reports and suggestions are welcome in [Issues](https://github.com/Lunafreya123/ReplayClipper/issues), and pull requests are welcome too. When reporting a recording problem, please include your Windows version and GPU model, and attach `data\engine\logs\engine.log`. For controller problems, please name the controller model and how it is connected, and attach `data\log.txt`.

## License

Replay Clipper is licensed under the [GPL-3.0](LICENSE). The recorder (`src/engine/`) is licensed under GPL-2.0-or-later.

Versions, licenses and source locations of third-party components are listed in [`engine/licenses/THIRD-PARTY-NOTICES.txt`](engine/licenses/THIRD-PARTY-NOTICES.txt) and [`ffmpeg/README.txt`](ffmpeg/README.txt).

## Acknowledgements

- [OBS Studio](https://obsproject.com/): libobs and the plugins used by the recorder
- [FFmpeg](https://ffmpeg.org/): save verification, trimming and thumbnails
- [Microsoft WebView2](https://developer.microsoft.com/microsoft-edge/webview2/): user interface
- [Inno Setup](https://jrsoftware.org/isinfo.php): installer
- [Gamepad Asset Pack](https://github.com/AL2009man/Gamepad-Asset-Pack) (AL2009man, MIT License): the DualSense and Xbox drawings on the Controller page (`ui/dualsense.svg`, `ui/xbox.svg`; the license text is at the top of each file)
- [Kenney Input Prompts](https://kenney.nl/assets/input-prompts) (Kenney, CC0): the button icons on the Controller page (`ui/pad-buttons.svg`)

"OBS" and "OBS Studio" are trademarks of their respective owners. This project is not affiliated with or endorsed by the OBS Project.

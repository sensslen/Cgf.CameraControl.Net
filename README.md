# <img src="packaging/icon/icon-128.png" alt="" width="48" align="center" /> Camera Control

> [!WARNING]
> **Beta software.** Configuration and user-facing behavior may change incompatibly between releases.

Drive Blackmagic ATEM switchers and PTZ cameras from a game controller.

![Main window with preview and program state](docs/images/window.png)

The screenshots use a passthrough mixer and simulated controllers and cameras.

This is a .NET port of [Cgf.CameraControl.Main](https://github.com/sensslen/Cgf.CameraControl.Main),
the headless TypeScript implementation.

## What it does

- Steers the preview camera and stops it when preview changes.
- Runs cut, auto, keyer toggles and macros, including conditional macro toggles.
- Stores camera framings as scenes and recalls them on every camera not on program.
- Combines camera tally from preview and program buses.
- Shows live controller bindings, connection lamps and a component-filtered log.
- Provides configurable keyboard and mouse controls.
- Rumbles on transitions, cameras going on air and lost connections.

## Install

| Platform | |
| --- | --- |
| Windows | `winget install Sensslen.CameraControl`, or the installer from [Releases](../../releases) |
| macOS | the `.dmg` from [Releases](../../releases), then drag to Applications |
| Linux | `flatpak install ./CameraControl-<version>-linux-x64.flatpak` |

Every binary is NativeAOT compiled, so there is no .NET runtime to install.

**Help → About** shows the installed version and links to [Releases](../../releases).
On macOS it is in the application menu.

| Windows | macOS |
| --- | --- |
| ![About window on Windows](docs/images/about-windows.png) | ![About window on macOS](docs/images/about-macos.png) |

![macOS application menu with About Camera Control](docs/images/about-macos-menu.png)

Release notes identify unsigned Windows or ad-hoc-signed, unnotarized macOS builds. Windows may
show SmartScreen. On macOS, use **System Settings → Privacy & Security → Open Anyway**, or
`xattr -dr com.apple.quarantine "/Applications/Camera Control.app"`.

## Configure

Open `config.json` with **File → Import**. The application reopens that file on startup.
See the [configuration reference](docs/Configuration/README.md) for fields and validation.

| Sample | Purpose |
| --- | --- |
| [offline.json](samples/offline.json) | check the interface with a passthrough mixer, without a switcher |
| [two-operators.json](samples/two-operators.json) | a gamepad and two keyboards sharing one mixer |

### Editing the configuration

Choose **Edit configuration**. Without a configuration, the app opens **Desk overview**.
Use **Import** there to open a JSON file before making changes.

![Desk overview with mixer inputs, cameras and scenes](docs/images/edit-mode.png)

1. Use **+** on a device tile to add a camera, mixer or interface. Choose its type and fill in
   the settings. The sidebar shows device addresses and validation errors.
2. Under **Signal routing**, choose **+ Input** on an interface and pick a camera. The editor
   assigns the first free input starting at 1. Select the interface to change the input or mixer.
3. Use **Controls** for [gamepad and keyboard bindings](docs/Configuration/Interfaces.md) and
   **Functions** for named actions. [Scenes](docs/Scenes.md) store camera positions in the same draft.
4. Select **Issues** to see what blocks saving. Select a message to edit the affected device.
   **Save** writes the file and starts the desk. **Done** offers to save or discard pending changes.

Mixers and controller bindings stop during editing. Framing a scene connects the draft cameras
and moves them live. Discarding changes reloads the file and leaves cameras where you moved them.

![Camera address, tally and linked pan and tilt speed controls](docs/images/camera-editor.png)

Deleting a camera removes its input mappings. Deleting a mixer leaves its interfaces needing a
replacement. The confirmation lists affected interfaces. Controller serial suggestions also accept
unlisted controllers. Saving omits unset options and removes JSON comments.

Duplicate instances, missing required fields and undefined camera, mixer or function references
block saving. Selecting a mixer input without a mapped camera is valid.
[Invalid entries](docs/Configuration/Root.md#when-an-entry-is-wrong) have no form.
The editor follows the selected language's reading direction.

### Cameras

Supports VISCA over UDP and websocket/SignalR LANC controllers.
See [camera configuration](docs/Configuration/Cameras.md) for connection fields, speed and tally.

See [camera compatibility](docs/CameraCompatibility.md) for tested cameras.

### Color correction

Supported VISCA cameras show a color-wheel button in the **Cameras** pane. Click it for one-push
white balance and manual red/blue gain corrections.

![VISCA color-correction popover with its pointer and camera button](docs/images/camera-color-popover.png)

See [color correction](docs/ColorCorrection.md) for controls, screenshots and troubleshooting,
and [camera compatibility](docs/CameraCompatibility.md) for hardware verification.

### Scenes

See [scenes](docs/Scenes.md) to capture VISCA presets and bind them to a controller.

### Controller bindings

![Gamepad controls and their configured bindings](docs/images/interface-gamepad.png)

See [gamepad bindings](docs/Configuration/Interfaces.md#gamepad) for controls and live indicators.
SDL uses one normalized layout.
See [choosing a gamepad backend](docs/Configuration/Interfaces.md#choosing-a-gamepad-backend).

### The keyboard panel

![A keyboard interface](docs/images/interface-keyboard.png)

See [keyboard controls](docs/Configuration/Interfaces.md#keyboard) for the panel, mouse behavior,
key names and focus requirements. Configure separate interfaces to share a mixer between operators.

### Languages

English plus ten more, picked from the operating system on first run and changeable under
**Language**. English is the source text; every translation is machine made and none has been
reviewed by a native speaker.

## Build

Requires the .NET 11 SDK.

```bash
dotnet build
dotnet format --verify-no-changes
```

The test projects are Microsoft.Testing.Platform executables, so run them directly rather than
through `dotnet test`:

```bash
for suite in tests/*/bin/Debug/net11.0/*.Tests; do "$suite"; done
```

### Application icons

SVG and raster artwork share one generator. Generation needs Pillow; verification uses only
Python's standard library:

```bash
python packaging/icon/generate.py
python packaging/icon/verify.py
python -m unittest discover -s packaging/icon -p "test_*.py"
```

Add `--windows-exe <path>` for each Windows executable or installer. Verification compares all
embedded sizes with the ICO, decodes PNG and classic ICNS RGB, and compares the caption glyph with
`packaging/icon/appicon-caption.png`. CI checks assets and assignments; Windows releases check
the NativeAOT binary and installer.

The title bar uses a high-DPI raster of the small glyph. Windows executables, shortcuts, uninstall
metadata and dialog windows use the ICO. macOS bundles use `AppIcon.icns`; the Linux window class
matches the desktop file and Flatpak icon identity.

### Layout

| Project | |
| --- | --- |
| `Cgf.CameraControl.Core` | the domain: factories, configuration, the mixer and camera contracts |
| `Cgf.CameraControl.Atem` | ATEM support over AtemSharp |
| `Cgf.CameraControl.Cameras.WebsocketPtzLanc` | the websocket PTZ LANC camera |
| `Cgf.CameraControl.Cameras.SignalrPtzLanc` | the SignalR PTZ LANC camera |
| `Cgf.CameraControl.Cameras.ViscaOverIp` | the VISCA over IP camera |
| `Cgf.CameraControl.Input.Sdl` | the controller logic and the SDL device layer |
| `Cgf.CameraControl.Licenses.Generator` | compiles the licence report into the app |
| `Cgf.CameraControl.App` | the Avalonia window and the composition root |

Only the app references Avalonia and only `Input.Sdl` references SDL, so everything else is testable
without a display or a controller.

### The `--aot-probe` switch

AtemSharp reflects over command types, and NativeAOT translations use embedded resources rather
than satellite assemblies. Trimming can break either without a build failure.
`CgfCameraControl --aot-probe` checks ATEM command decoding, SignalR state serialization through
the hub protocol, every language and the version. It exits non-zero on failure. Releases run it on every binary
before upload.

### Third-party licences

**Help → Third-party licences**, also a button in **Help → About**, lists shipped packages and artwork. Rows show full licence text,
using the package's published text or its declared SPDX licence. `Cgf.CameraControl.Licenses.Generator`
embeds texts and reports, with no runtime fetching. Artwork uses a separate hand-written report.
Missing text or a missing package report fails the build.

Texts are committed; each build generates its package report from restored versions.
After changing a package reference, refresh it with:

```bash
dotnet tool restore
python packaging/licenses/fetch-texts.py
```

| Option | Effect |
| --- | --- |
| `--report-only` | generate the report without changing committed texts; used by workflows |
| `--runtime win-x64` | include packages with assets for that runtime; each release supplies its identifier |

Other platforms' native packages resolve empty placeholders and are excluded. Each binary embeds
only texts named by its report.
CI checks the whole dependency graph with nuget-license's allowed-licence list.
Reports exclude Debug-only diagnostics and build tools, including the host-specific NativeAOT
compiler and trimmer, so build-machine packages do not enter shipped credits.

## Licence

MIT. See [LICENSE](LICENSE).

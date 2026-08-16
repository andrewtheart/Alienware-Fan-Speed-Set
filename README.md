# Alienware Fan Speed Set

[![Build and test](https://github.com/andrewtheart/Alienware-Fan-Speed-Set/actions/workflows/build.yml/badge.svg)](https://github.com/andrewtheart/Alienware-Fan-Speed-Set/actions/workflows/build.yml)

Alienware Fan Speed Set is a small, administrator-elevated WinUI 3 utility for monitoring and controlling the CPU- and GPU-associated chassis fan channels exposed by Alienware firmware.

The application is hardware-specific. It talks to Dell's `AWCCWmiMethodFunction` WMI provider and only displays fan channels that the firmware identifies as CPU or GPU cooling.

![Alienware Fan Speed Set showing four firmware fan channels](docs/images/alienware-fan-speed-set.png)

This is an independent community project. It is not affiliated with, endorsed by, or supported by Dell Technologies or Alienware. Alienware and related marks belong to their respective owners.

## Current status

- Forced dark-mode WinUI interface
- Four live fan channels detected on the development system
- Automatic boost application with no separate Apply button
- Independent periodic boost reapply for every fan
- Persisted boost, interval, and window-close preferences
- Notification-area icon with Show and Exit commands
- Shared fan plus alien-head icon in the app, executable, title bar, taskbar, and tray
- Self-contained x64 Release deployment
- `17` automated tests passing as of August 16, 2026

Clone the public source repository with:

```powershell
git clone https://github.com/andrewtheart/Alienware-Fan-Speed-Set.git
Set-Location .\Alienware-Fan-Speed-Set
```

Generated builds and publish folders are intentionally not tracked. Use the publish instructions below to create a self-contained executable folder.

## Supported hardware path

Development and live validation were performed on:

- Alienware motherboard `0D469V`
- Intel Core Ultra 9 275HX
- NVIDIA GeForce RTX 5090 Laptop GPU
- Alienware BIOS `2.5.0`

The laptop GPU reports direct NVIDIA fan control as unavailable. The physical fans are controlled by Alienware system firmware rather than NVAPI/NVML, so the application uses the installed Alienware WMI provider instead.

Observed firmware mappings on this system:

| App channel | Firmware fan ID | Firmware sensor type |
| --- | ---: | ---: |
| CPU fan 1 | `0x32` | `1` (CPU) |
| CPU fan 2 | `0x3B` | `1` (CPU) |
| GPU fan 1 | `0x33` | `6` (GPU) |
| GPU fan 2 | `0x3C` | `6` (GPU) |

Unknown or unsupported channel types are omitted instead of showing controls that cannot work.

## What boost means

Modern Alienware firmware exposes a **fan boost request**, not an absolute fixed-RPM target. A value from `0` to `100` requests additional cooling above the firmware-managed fan curve. Dell's thermal safeguards remain active.

Changing the slider or Percent field:

1. Updates the requested percentage immediately in the UI.
2. Waits for a 300 ms debounce so dragging does not flood the firmware.
3. Switches the thermal controller to manual boost mode if necessary.
4. Sends the requested boost to that fan channel.

There is intentionally no Apply button.

The firmware on the development system returns `-2` for fan speed percentage, so `speed --` is expected. RPM and temperature remain available, and the requested boost is displayed separately because the BIOS does not provide useful percentage feedback for every query.

## Live monitoring

The app refreshes fan telemetry every two seconds. Each card can display:

- Current RPM
- Associated CPU or GPU temperature
- Firmware speed percentage when supported
- Firmware boost response when supported
- Current requested boost
- Apply or periodic-reapply status

The refresh button requests an immediate telemetry update. A transient background read failure is ignored until a manual refresh can report it visibly.

## Periodic reapply

Firmware can gradually stop honoring a boost request. Every fan card therefore includes:

- **Reapply automatically** checkbox
- Whole-minute interval field
- Current schedule status
- Last successful reapply time

Behavior:

- Enabling periodic reapply sends the current requested boost immediately.
- The same boost is then sent again at the configured interval.
- Changing the boost restarts that channel's countdown after the new value is applied.
- Changing the interval restarts the countdown without sending an unnecessary immediate write.
- Every fan has an independent schedule.
- Schedules continue while the window is hidden in the notification area.
- The interval accepts any whole number of minutes greater than or equal to `1`; the app imposes no arbitrary product maximum.
- **Restore automatic** disables and persists all periodic schedules before restoring the original firmware profile.

## Restore behavior

The application records the active nonzero firmware thermal profile during startup when the provider reports it.

**Restore automatic**:

- Reapplies that original firmware profile.
- Leaves manual fan control mode.
- Disables all periodic reapply schedules.
- Persists the disabled schedule state.

**Restore firmware control when this app closes** is enabled by default. It applies only to a real application exit. Minimizing to the notification area does not trigger cleanup and does not stop monitoring or schedules.

Alienware Command Center or another OEM component can replace manual boost values when it changes thermal profiles. Periodic reapply is intended to recover from that behavior.

## Notification area and closing

Alienware Fan Speed Set creates a notification-area icon as soon as the main window is constructed.

Tray actions:

- Double-click the icon to show the window.
- Choose **Show Fan Speed Set** to show the window.
- Choose **Exit** to close the application completely.

The first use of the window close button asks whether to:

- **Minimize to tray**
- **Close app**
- **Cancel**

Selecting **Remember my choice (don't ask again)** persists the selected Minimize or Exit behavior. A tray Exit always performs a real exit and bypasses the close prompt.

To reset a remembered close choice, set `ClosePreference` to `0` in the settings file or delete the file. Deleting the file also resets saved fan boost and periodic-reapply settings.

## Persistent files

User state is stored under:

```text
%LOCALAPPDATA%\FanSpeedSet\
```

Files:

| File | Purpose |
| --- | --- |
| `settings.json` | Per-fan requested boost, periodic reapply state/interval, and remembered close behavior |
| `startup.log` | Startup boundaries, WMI discovery, firmware calls, telemetry, and error details |

Settings are keyed by firmware fan ID, so they remain associated with the physical channel rather than its visual order.

`startup.log` is replaced on every launch. It can contain frequent telemetry records while the app is running.

## Icon assets

The shared icon combines a fan with an offset alien-head badge. It is generated as:

- `Assets\FanSpeedSet.png` for the in-app header
- `Assets\FanSpeedSet.ico` with 16, 20, 24, 32, 40, 48, 64, 128, and 256 pixel frames for the executable, title bar, taskbar, and tray

Regenerate both assets with:

```powershell
.\scripts\generate-icon.ps1
```

## Requirements

Runtime requirements:

- x64 Windows
- Tested on Windows 11
- Alienware firmware exposing `root\WMI:AWCCWmiMethodFunction`
- Alienware Command Center firmware/WMI provider installed
- Administrator approval at launch

The project targets `net10.0-windows10.0.26100.0` with a minimum platform version of Windows 10 build `19041`, but the current hardware path has only been validated on the Windows 11 development system above.

Development requirements:

- .NET SDK `10.0.303` or compatible patch selected by `global.json`
- Windows x64 build environment
- PowerShell plus `System.Drawing` when regenerating icon assets

Key dependencies:

- Microsoft Windows App SDK `2.4.0`
- `System.Management` `10.0.11`
- .NET 10 Windows Forms runtime for the notification-area integration

## Build and test

From the repository root:

```powershell
dotnet build .\FanSpeedSet.slnx -c Release
dotnet test .\tests\FanSpeedSet.Tests\FanSpeedSet.Tests.csproj -c Release
```

The solution contains:

| Project | Purpose |
| --- | --- |
| `src\FanSpeedSet` | WinUI application, hardware controller, settings, diagnostics, and main lifecycle |
| `src\FanSpeedSet.Tray` | Small Windows Forms class library hosting `NotifyIcon` and its context menu |
| `tests\FanSpeedSet.Tests` | AWCC protocol, view-model, persistence, and close-preference tests |

The tray implementation is isolated in a separate class library because enabling Windows Forms directly in the WinUI executable causes the desktop SDK to process WinUI XAML as WPF.

## Publish and run

Create a self-contained Release deployment:

```powershell
dotnet publish .\src\FanSpeedSet\FanSpeedSet.csproj `
	-c Release `
	-o .\artifacts\publish\win-x64

.\artifacts\publish\win-x64\FanSpeedSet.exe
```

The executable requests administrator elevation through `app.manifest`, so Windows displays a UAC prompt.

Important deployment notes:

- Keep the entire publish directory together. Do not copy only `FanSpeedSet.exe`.
- The self-contained output includes .NET, Windows App SDK, and Windows Forms runtime files and is approximately 266 MB in the current build.
- `FanSpeedSet.pri` must remain next to the executable. It contains compiled WinUI resources.
- `Assets\FanSpeedSet.ico`, `Assets\FanSpeedSet.png`, and `FanSpeedSet.Tray.dll` are required at runtime.
- The project uses `<EnableMsixTooling>true</EnableMsixTooling>` even though it is unpackaged; without it, the application PRI is not generated and `MainWindow.InitializeComponent()` fails at startup.

## Troubleshooting

### The app reports no supported fan controls

1. Confirm the UAC prompt was approved.
2. Confirm Alienware Command Center and its WMI provider are installed.
3. Check `%LOCALAPPDATA%\FanSpeedSet\startup.log` for the failing method and HRESULT.
4. Confirm `AWCCWmiMethodFunction` exists in `root\WMI`.

The firmware on the validated system returns WMI error `0x80041001` after inventory index 12 as its end-of-list marker. The controller treats that response as normal after previously discovered entries.

### Speed shows `--`

This is expected when the firmware returns `-2` for speed percentage. Use RPM and temperature as the live measurements; the requested boost remains visible on the card.

### The window disappears but the process remains

The remembered close behavior is Minimize to tray. Restore it from the notification-area icon or reset `ClosePreference` in `settings.json`.

### The app exits but boost remains active

Confirm **Restore firmware control when this app closes** was checked. If firmware restoration itself fails, details are written to `startup.log`; Alienware Command Center or another OEM profile change can also restore firmware control.

### The app crashes during XAML startup

Confirm the complete publish folder is present and includes `FanSpeedSet.pri`. A build that omits application PRI resources fails while loading `MainWindow.xaml`.

## Safety and limitations

- Fan writes are serialized through a single hardware-operation gate.
- Slider changes are debounced to avoid flooding firmware.
- Only firmware-enumerated CPU/GPU fan channels are exposed.
- Automatic boost is a firmware request, not a guaranteed fixed RPM.
- Firmware and OEM software remain able to override the request.
- Closing to the tray keeps fan control and timers active by design.
- A real exit can restore the original profile when restore-on-exit is enabled.
- No live hardware writes are performed by the automated test suite; tests use a fake AWCC transport.

## License

The source code is available under the [MIT License](LICENSE).
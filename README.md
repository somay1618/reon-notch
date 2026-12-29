# Reon Notch — Classic + Advanced Tools

A Windows Dynamic Island-style control center built around the original, lightweight [PixelPerch](https://github.com/Rover1218/PixelPerch) v1.4.2 renderer, with optional Reon Advanced Tools. The main notch keeps PixelPerch's friendly, compact interface and its original animation engine. Extras open in a separate window only when selected.

## Download and run

1. Download the Windows x64 portable ZIP from [Releases](https://github.com/somay1618/reon-notch/releases).
2. Extract the entire archive into a normal folder.
3. Double-click **Start-Reon-Notch.cmd**. Hover over the floating notch.
4. Click the AI/robot tab to find **Advanced Tools**, **AI Agent HUD**, and **Edit Reminders**.
5. Use the tray menu to quit; auto-start and taskbar replacement are off by default.

The original PixelPerch binary runs directly on supported Windows 11 PCs. Advanced Tools requires the [.NET Desktop Runtime 8 x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Windows 10 support for the companion is best-effort. No Rust compiler, server, sign-in, administrator access, or AI API key is required.

If automatic registration cannot modify an existing customized AI list, use PixelPerch's native AI Settings to add the shortcuts in AdvancedTools/Launchers, or double-click Open-Advanced-Tools.cmd. The setup preserves existing customization and never deletes notes or reminders.

## What's included

- Original PixelPerch music, playback, calendar, reminders, notes, to-do, shelf, quick controls, widgets and task manager.
- System monitor: actual CPU, RAM, GPU where available, temperature, battery, network and Bluetooth.
- Developer HUD: opt-in local process presence and user-authored build/deploy status. Not official ChatGPT, Codex or Claude quota telemetry.
- Advanced media controls, album artwork, track progress, master and per-app audio mixer.
- Pomodoro, stopwatch, calendar, reminders, editable notes/tasks with undo, file path shelf, optional clipboard history and Windows screenshot/OCR launcher.
- Windows settings and brightness when supported by the device.
- Advanced Tools supports English and Bahasa Indonesia. Original PixelPerch v1.4.2 does not include an Indonesian translation.
- Optional original Reon native notch mode (run AdvancedTools/ReonNotch.exe without arguments); not the default.

### Correct an original calendar reminder

Open **Edit Reminders**, exit PixelPerch from its tray menu, and click Load. Select a reminder, edit its date/time/text or Revoke it; Undo restores your latest removal. Save changes, then reopen PixelPerch. The editor checks for conflicts and keeps a timestamped backup. It refuses to read/write reminders while the original application runs.

## Privacy and compatibility

No automatic clipboard capture, cloud login, or account/credential scraping. The companion data is stored locally under %LOCALAPPDATA%/ReonNotch. The original notch keeps its own data next to its executable. Game FPS and official AI quotas are shown as unavailable unless a real supported data source is provided; display refresh rate is not game FPS. Hardware and media functionality depends on Windows APIs and active applications.

## Build from source

Requires Windows, .NET 8 SDK, and PowerShell. The script downloads the unmodified, MIT-licensed PixelPerch v1.4.2 official ZIP and checks both the ZIP and executable SHA-256 hashes.

    .\Build-Portable.ps1

Or use a previously downloaded verified upstream archive:

    .\Build-Portable.ps1 -PixelPerchArchive "C:\path\PixelPerch-portable-x64.zip"

The build creates a fresh dist folder and ZIP; it never overwrites an existing output. Advanced Tools' source is in src/. The release uses a generically configured PixelPerch binary, not a forked/modified renderer.

## Credits

Reon extensions and packaging: [somay1618](https://github.com/somay1618) / [@id_reon16](https://github.com/somay1618).

Core original notch: PixelPerch by Rover1218, MIT license. Upstream binary and licensing are preserved; this is an unofficial companion integration, not an official PixelPerch distribution or affiliation. See licenses/PixelPerch-MIT.txt and [upstream source](https://github.com/Rover1218/PixelPerch).

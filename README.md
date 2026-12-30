# Reon Notch — Classic + Advanced Tools

A Windows Dynamic Island-style control center built around the original, lightweight [PixelPerch](https://github.com/Rover1218/PixelPerch) v1.4.2 renderer, with optional Reon Advanced Tools. The main notch keeps PixelPerch's friendly, compact interface and its original animation engine. Extras open in a separate window only when selected.

## Download and run

1. Download the Windows x64 portable ZIP from [Releases](https://github.com/somay1618/reon-notch/releases).
2. Extract the entire archive into a normal folder.
3. Double-click **Start-Reon-Notch.cmd**. Hover over the floating notch.
4. Click the rightmost **folder icon** to directly open **Reon Files**. For other utilities, use Open-Advanced-Tools.cmd and Edit-Reminders.cmd.
5. Use the tray menu to quit; auto-start and taskbar replacement are off by default.

The Reon-customized PixelPerch renderer runs directly on supported Windows 11 PCs. Advanced Tools requires the [.NET Desktop Runtime 8 x64](https://dotnet.microsoft.com/en-us/download/dotnet/8.0). Windows 10 support for the companion is best-effort. No Rust compiler, server, sign-in, administrator access, or AI API key is required.

The folder icon replaces the former AI slot while preserving existing panel ordering. The setup preserves existing customization and never deletes notes or reminders.

## Reon Files (v0.4.0)

- Double-click **Start-Reon-Workspace.cmd** to start the original notch and Reon Files together.
- **Start-Reon-Notch.cmd** starts only the lightweight notch. Open Reon Files directly through the rightmost folder icon, the Advanced Tools header, or **Open-Reon-Files.cmd**.
- Tabs, file browsing, address/history/navigation, folder search, sort by name/date/size, previews for images and text; copy/cut/paste, rename, new folder and Windows Recycle Bin.
- Storage: drive usage from Windows, known-folder breakdown (Desktop, Downloads, Documents, Pictures, Videos, Music), selected drive/folder analysis and largest files.
- Folder listing and scan are asynchronous; results use a virtualized list, scans can be cancelled. Scan is read-only, skips junctions/symlinks and protected paths, and reports logical file sizes (not exact disk allocation).
- No default Explorer/shell, startup, registry, cloud account, or settings changes; no automatic scanning or deletion. No Rust compiler required.
- Initial release: direct media/PDF previews, archive editing, dual panes, network transfer and Explorer shell replacement are not implemented. File preview opens images/text only; double-click other formats to open their default app.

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

Requires Windows, .NET 8 SDK, PowerShell, and a Rust toolchain for the custom renderer build only. Build the customized MIT-licensed renderer first with Build-Renderer.ps1 against the pinned upstream v1.4.2 checkout. Build-Portable.ps1 verifies the original archive and replaces its renderer with the compiled custom executable.

    .\Build-Portable.ps1 -CustomRendererExe "C:\path\pixelperch\target\release\pixelperch.exe"

Or use a previously downloaded verified upstream archive:

    .\Build-Portable.ps1 -PixelPerchArchive "C:\path\PixelPerch-portable-x64.zip" -CustomRendererExe "C:\path\pixelperch\target\release\pixelperch.exe"

The build creates a fresh dist folder and ZIP; it never overwrites an existing output. Advanced Tools' source is in src/. The release uses a customized renderer with a folder launcher; upstream source and patch are identified in patches/.

## Credits

Reon extensions and packaging: [somay1618](https://github.com/somay1618) / [@id_reon16](https://github.com/somay1618).

Core original notch: PixelPerch by Rover1218, MIT license. Upstream source attribution and licensing are preserved; this is an unofficial companion integration, not an official PixelPerch distribution or affiliation. See licenses/PixelPerch-MIT.txt and [upstream source](https://github.com/Rover1218/PixelPerch).

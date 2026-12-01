# Birdcage for Windows — Walkthrough

Birdcage has been ported from macOS Swift/AppKit/SwiftUI to a native Windows 11 application built with **C# / .NET 10 WPF + Win32 P/Invoke** at the repository root (`D:\Projects\birdcage_win32`).

## What Was Built

### 1. Core Library (`src/Birdcage.Core`)
- [URLMatcher.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/URLMatcher.cs): Matches `x.com`, `twitter.com`, and all subdomains for both strict `http`/`https` URLs (`IsBlockedUrl`) and scheme-less Chromium/Firefox omnibox strings (`IsBlockedOmniboxText`), rejecting search queries and lookalike domains.
- [HostsFileEditor.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/HostsFileEditor.cs): Idempotently inserts and removes `# >>> BIRDCAGE-START >>>` / `# <<< BIRDCAGE-END <<<` blocks covering all 14 X/Twitter domains over IPv4 (`127.0.0.1`) and IPv6 (`::1`), emitting **one domain per line** to stay compliant with the Windows DNS Client's 9-hostname-per-line limit and preserving CRLF line endings.
- [HostsBlocker.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/HostsBlocker.cs) & [PipeProtocol.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/PipeProtocol.cs): Reads `C:\Windows\System32\drivers\etc\hosts` directly, communicates over `\\.\pipe\BirdcageHostsHelper` when the 1-click Windows Service is installed, falls back to elevated UAC (`Birdcage.Helper.exe --action block|unblock`), preserves NTFS ACLs via in-place write with Defender retry backoff, and flushes DNS (`DnsFlushResolverCache` + `ipconfig /flushdns`).
- [BrowserWatchdog.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/BrowserWatchdog.cs): Combines Win32 `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND` + `EVENT_OBJECT_NAMECHANGE`) on a dedicated STA message-pump thread with a 900ms fallback sweep and Windows UI Automation (`TreeWalker` skipping `ControlType.Document` for speed and safety) to immediately redirect active X/Twitter tabs across Chrome, Edge, Brave, Arc, Vivaldi, Opera, Firefox, Zen, Floorp, and Waterfox — plus minimizes chromeless X PWA windows and opens the focus page.
- [BlockedPageServer.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/BlockedPageServer.cs): Lightweight `TcpListener` HTTP server on `127.0.0.1:48912` serving the dark-mode Focus Page (`GET /blocked`) with HTML escaping and interactive goal checkboxes (`POST /toggle-goal?id=<guid>`).
- [StateStore.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/StateStore.cs), [DurationFormatter.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/DurationFormatter.cs), [MathChallenge.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/MathChallenge.cs), and [Roasts.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Core/Roasts.cs): Atomic JSON state persistence (`%LOCALAPPDATA%\Birdcage\state.json`), 3 mental math generators, and all roasts localized for Windows (`Alt-Tab`, `Ctrl+V`, `Ctrl+W`, `system tray`).

### 2. Privileged Helper & Windows Service (`src/Birdcage.Helper`)
- [Program.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Helper/Program.cs), [HostsService.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Helper/HostsService.cs), and [ServiceInstaller.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.Helper/ServiceInstaller.cs): Supports direct UAC fallback (`--action`), installing/uninstalling the `BirdcageHosts` Windows Service into `%ProgramFiles%\Birdcage\Helper\` (including `runtimes\win` assemblies), and serving the strict user-SID-restricted Named Pipe accepting only `block`, `unblock`, and `status`.

### 3. WPF System Tray App (`src/Birdcage.App`)
- [App.xaml.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/App.xaml.cs), [AppController.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/AppController.cs), [TrayIconRenderer.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/TrayIconRenderer.cs), and [NativeMethods.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/NativeMethods.cs): Single-instance mutex + wake-up signal, programmatic bird / caged-bird / active-pass tray icons, Launch-at-Startup registry toggle, Windows 11 dark DWM chrome, and locked Quit while caged.
- [TrayPopoverWindow.xaml](file:///D:/Projects/birdcage_win32/src/Birdcage.App/Views/TrayPopoverWindow.xaml) & [TrayPopoverWindow.xaml.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/Views/TrayPopoverWindow.xaml.cs): Dark rounded flyout anchored above the system tray with status pill, primary lock/unblock CTA, 1-click helper install banner, daily goals checklist, stats tiles, and locked quit footer.
- [NoPasteTextBox.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/Controls/NoPasteTextBox.cs) & [UnblockGauntletWindow.xaml](file:///D:/Projects/birdcage_win32/src/Birdcage.App/Views/UnblockGauntletWindow.xaml) / [UnblockGauntletWindow.xaml.cs](file:///D:/Projects/birdcage_win32/src/Birdcage.App/Views/UnblockGauntletWindow.xaml.cs): All 5 stages of the Walk of Shame (10s focus-tracked goals confrontation, no-paste live-highlighted confession, cursor-dodging button arena, 3-in-a-row mental math, and 15-second hold-of-shame unlocking a 15-minute auto-relock pass or full unblock) with an always-available green bailout footer.

### 4. Tests, Scripts & Docs
- `tests/Birdcage.Tests/`: 6 xUnit test suites (`URLMatcherTests`, `HostsFileEditorTests`, `MathChallengeTests`, `StateStoreTests`, `BlockedPageServerTests`, `PipeProtocolTests`).
- [scripts/install.ps1](file:///D:/Projects/birdcage_win32/scripts/install.ps1), [scripts/uninstall.ps1](file:///D:/Projects/birdcage_win32/scripts/uninstall.ps1), and [README.md](file:///D:/Projects/birdcage_win32/README.md).

---

## Verification Results

| Check | Command / Action | Result |
| --- | --- | --- |
| Release Build | `dotnet build Birdcage.sln -c Release` | **Passed** — 0 warnings, 0 errors across all 4 projects |
| Automated Tests | `dotnet test Birdcage.sln -c Release --no-build` | **Passed** — 39/39 tests passed in `0.58s` |
| Helper CLI Smoke Test | `Birdcage.Helper.exe --action status` | **Passed** — printed `unblocked`, exit code `0` |
| Live App Launch & Focus Server | Launched `Birdcage.exe` and queried `http://127.0.0.1:48912/blocked` | **Passed** — stayed running cleanly, returned `HTTP 200` with `Birdcage Active` & `Ctrl+W` |

## Try It Out

```powershell
# Run straight from source
dotnet run --project src/Birdcage.App

# Or install Release build + Start Menu shortcut and launch
.\scripts\install.ps1
```

# Birdcage for Windows

A native Windows 11 system tray app that cages Twitter / `x.com` with one click and forces you through an unskippable, humiliating 5-stage Walk of Shame to unblock it.

Ported to Windows (C# / .NET 10 WPF + Win32) from Thorsten Ball's original macOS [Birdcage](https://github.com/mrnugget/birdcage).

## What it does

- **1-click blocking from the system tray:** Blocks `x.com`, `twitter.com`, and their subdomains (`www`, `mobile`, `api`, `pro`, `tweetdeck`, `syndication`, `abs.twimg.com`, `pbs.twimg.com`) in `C:\Windows\System32\drivers\etc\hosts` (IPv4 + IPv6, one domain per line for Windows DNS compatibility) and flushes the Windows DNS cache (`DnsFlushResolverCache` + `ipconfig /flushdns`).
- **Active Windows browser watchdog:** Hooks `SetWinEventHook` (`EVENT_SYSTEM_FOREGROUND` + `EVENT_OBJECT_NAMECHANGE`) and Windows UI Automation across Chrome, Edge, Brave, Arc, Vivaldi, Opera, Firefox, Zen, Floorp, and Waterfox. The moment you `Alt+Tab` to an X/Twitter tab, it redirects that tab to a local focus page (`http://127.0.0.1:48912/blocked`) displaying your goals for the day (with live checkboxes) and a roast.
- **No sneaky exit:** While caged, `Quit` and `Alt+F4` are locked and roast you if you try. Even if force-killed via Task Manager, the Windows `hosts` file stays blocked and Birdcage resumes directly in caged mode on relaunch.
- **Optional 1-click Windows Service helper:** Works out of the box via UAC prompts, or click **Install 1-Click Helper** once to install a locked-down `BirdcageHosts` Windows Service (`%ProgramFiles%\Birdcage\Helper\Birdcage.Helper.exe`) exposing a user-SID-restricted Named Pipe (`\\.\pipe\BirdcageHostsHelper`) that accepts only `block`, `unblock`, and `status`. Locking, unlocking, and 15-minute auto-relock become instant with zero UAC prompts.
- **Daily goals & scoreboard:** Track today's goals right in the tray popover (persisted in `%LOCALAPPDATA%\Birdcage\state.json`). They stare back at you on the blocked browser page and inside the unblock gauntlet.

## The 5-Stage Walk of Shame

Every step has a big, inviting green **Never Mind — Back To Work** escape hatch. To actually unblock X, you have to survive all five stages:

1. **Confront Your Goals:** Shows how long you lasted, peeks caught today, unfinished goals, a roast, 4 pathetic excuses, and a 10-second mandatory timer that pauses whenever you switch away from the window.
2. **Type Your Confession:** Character-for-character humiliating confession with live green/red highlighting. `Ctrl+V`, `Shift+Insert`, right-click Paste, and drag-and-drop are all blocked and roast you if you try.
3. **Chase Your Dignity:** Catch a tiny red target button 5 times inside a box while it smoothly dodges your cursor.
4. **Wake Up Your Prefrontal Cortex:** Solve 3 two-step mental arithmetic problems in a row. Wrong answers roast you and replace the problem with a fresh one.
5. **The 15-Second Hold of Shame:** Press and hold for 15 unbroken seconds while staring at your unfinished goals and live roasts. Letting go or switching windows resets the bar to `0.0s`. Surviving unlocks either a **15-Minute Pass (auto-relocks)** or a **Full Unblock**.

## Build, Test & Install

Requires **Windows 10/11** and the **.NET 10 SDK**.

```powershell
# Run unit & integration tests
dotnet test Birdcage.sln

# Run directly from source
dotnet run --project src/Birdcage.App

# Build Release, install to %LOCALAPPDATA%\Birdcage\app, create Start Menu shortcut, and launch
.\scripts\install.ps1
```

To uninstall Birdcage (including removing the `BirdcageHosts` Windows Service and unblocking `hosts` if installed):

```powershell
.\scripts\uninstall.ps1
```

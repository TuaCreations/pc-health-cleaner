# PC Health Cleaner

A free, open Windows app that keeps a PC tidy and fast, without a yearly subscription.

## Ground rules

- **Nothing is removed without your review.** Every cleaner scans first and shows each file, its size and why it was picked. You untick anything you want to keep.
- **Recycle Bin by default.** Removed files go to the Recycle Bin, so mistakes can be undone.
- **Everything is logged.** Each scan and clean is written to `%LOCALAPPDATA%\PcHealthCleaner\logs`.
- **No registry "cleaning".** It doesn't measurably speed Windows up and can break programs, so this app doesn't do it.

## What it cleans today

| Cleaner | What it removes | Kept back |
|---|---|---|
| Temporary files | Your temp folder and the Windows temp folder | Files changed in the last 2 days |
| Browser caches | Cache folders for Chrome, Edge, Brave and Firefox. Never history, passwords, cookies or bookmarks | Files changed in the last hour |
| Windows Update leftovers | Already-used update downloads and Delivery Optimization cache | Files from the last 10 days |
| Crash dumps and error reports | `.dmp` files, `MEMORY.DMP`, Windows Error Reporting archives | Reports from the last day |
| Thumbnail cache | Explorer `thumbcache_*.db` and `iconcache_*.db` | Files Explorer has open |

The Recycle Bin card shows its size and can empty it (with a confirmation, since that one is permanent).
Some Windows folders need administrator rights. The app says when that's the case and offers **Restart as admin**.

## Other tabs

- **Startup**: every program that starts when you sign in, with an on/off switch. It uses the same switch as Task Manager's Startup tab, so nothing is uninstalled or deleted and every change can be undone (there or here).
- **Health**: free space and drive health, memory use, power plan, how long since Windows last updated, time since the last restart, and how many startup programs are on. Each item says what to do and can open the right Windows setting. Also shows the top 10 apps using memory and CPU right now.
- **Duplicates**: finds files with exactly the same contents (size, then a fingerprint of the first 64 KB, then the whole file), whatever their names. The oldest copy of each set is marked Keep, you can't remove every copy, and removed copies go to the Recycle Bin. Hidden folders like AppData are skipped.
- **Large files**: the 100 biggest files in a folder you pick. Read-only: **Show** opens the file's folder so you decide what to do with it.

## Roadmap

1. Foundation and safety: scan, review, clean flow, Recycle Bin, logging, first cleaner (temp files)
2. Junk cleanup: browser caches, Windows Update leftovers, crash dumps, thumbnail cache, Recycle Bin
3. Performance checks: startup programs, resource use, drive health, large files, power plan, Windows Update status
4. Ready to share: health summary, installer, testing on a clean PC

## Installing

Download **PcHealthCleaner-Setup-x.y.z.exe** from the [Releases page](https://github.com/TuaCreations/pc-health-cleaner/releases) and run it. Everything is bundled, so there's nothing else to install. It installs for the current user without an admin prompt (choose "all users" in the installer if you prefer).

Windows SmartScreen may say it "protected your PC" because the installer isn't code-signed. Click **More info**, then **Run anyway**.

To publish a new version: bump `<Version>` in `src/PcHealth.App/PcHealth.App.csproj` and merge. Then on GitHub go to **Releases → Draft a new release**, create a tag like `v1.0.1` on `main`, and press **Publish release**. GitHub Actions builds the installer and attaches it to that release within a few minutes. (Pushing a `v*` tag from the command line works too.)

## Building

Requires the .NET 8 SDK on Windows (Visual Studio 2022 17.8 or later works).

Open `PcHealthCleaner.sln` in Visual Studio, set **PcHealth.App** as the startup project, and press F5.

From a terminal:

```
dotnet build
dotnet test
dotnet run --project src/PcHealth.App
```

## Project layout

- `src/PcHealth.Core`: cleaners, safety rules, the clean engine and the action log. No UI, fully tested.
- `src/PcHealth.App`: the WPF desktop app.
- `tests/PcHealth.Core.Tests`: unit tests for the safety rules and cleaners.

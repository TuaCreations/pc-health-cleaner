# PC Health Cleaner

A free, open Windows app that keeps a PC tidy and fast, without a yearly subscription.

## Ground rules

- **Nothing is removed without your review.** Every cleaner scans first and shows each file, its size and why it was picked. You untick anything you want to keep.
- **Recycle Bin by default.** Removed files go to the Recycle Bin, so mistakes can be undone.
- **Everything is logged.** Each scan and clean is written to `%LOCALAPPDATA%\PcHealthCleaner\logs`.
- **No registry "cleaning".** It doesn't measurably speed Windows up and can break programs, so this app doesn't do it.

## Roadmap

1. Foundation and safety: scan, review, clean flow, Recycle Bin, logging, first cleaner (temp files)
2. Junk cleanup: browser caches, Windows Update leftovers, crash dumps, thumbnail cache, Recycle Bin
3. Performance checks: startup programs, resource use, drive health, large files, power plan, Windows Update status
4. Ready to share: health summary, installer, testing on a clean PC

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

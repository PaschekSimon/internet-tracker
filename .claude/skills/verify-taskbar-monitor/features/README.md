# RouterTaskbarMonitor verification map

This directory is the maintained source for verifying what a user sees from the tray app. Read the index, then use the matching feature file as the recipe.

## Baseline preconditions

- No other `RouterTaskbarMonitor` is running (the user's copy shares the config file).
- `verify launch` printed `READY router=fake` and `verify doctor` prints `OK`.
- Baseline state: fake router mode `ok`, bar visible at (100,100), Line 1 = combined speed, Line 2 = combined signal, 1 s refresh.
- Fake router values: rx 1,000,000 B/s, tx 100,000 B/s, RSRP -95, RSRQ -11, RSSI -67, band `B3`, CA active, 3 Wi-Fi + 1 LAN clients, uptime 3725 s, WAN `10.20.30.40`.

## Driving conventions

- `verify <cmd>` means `powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/verify-taskbar-monitor/scripts/verify.ps1 <cmd>` from the repo root.
- Router-side actions go through `verify control`; tray actions go through computer-use on the tray icon and its menu.
- Wait at least 2 refresh intervals (2 s) after an action before capturing.
- Decimal separators follow the Windows locale (`8,00` on a German system, `8.00` on English). Accept either.
- Return the fake router to `ok` after each recipe.

## Proof and skip reporting

- Each step: a `verify capture -Name <feature>-<step>` PNG plus the `verify log` counts at that moment.
- Menu choices also need the stored result: `Get-Content $env:APPDATA\RouterTaskbarMonitor\config.json` (test config only; it holds `test-password`, never the real one).
- Report a recipe you could not drive with the attempted command and the unmet precondition. Never report a skipped entry point as verified through another one.

## Feature entry contract

Each feature file has an H1, one paragraph, and the H2s `Sub-features`, `How to get to it (user POV)`, `Driving it with verify.ps1`, `Gotchas`, in that order.

## Features

- [Live metrics bar](./live-metrics.md) covers login, polling, and the two painted lines. **Proven end to end on 2026-12-05.**
- [Session recovery](./session-recovery.md) covers router-side logout, rejected login, and recovery without restart.
- [Display line selection](./display-lines.md) covers choosing the metric for Line 1 and Line 2 from the tray menu.
- [Pause and resume](./pause-resume.md) covers toggling the bar from the tray icon and the menu, and that polling stops while paused.

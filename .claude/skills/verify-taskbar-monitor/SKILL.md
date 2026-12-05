---
name: verify-taskbar-monitor
description: Drive the RouterTaskbarMonitor Windows tray app (taskbar-monitor/Program.cs) the way a user sees it, against a fake ZTE router or the real one, and capture proof (bar screenshots + router request log). Use after any change to taskbar-monitor, or to prove login, polling, metric display or session recovery works.
---

# Verify RouterTaskbarMonitor

The app is a WinForms tray app: a tray icon (left-click toggles, right-click menu) and a small always-on-top "bar" window that paints two metric lines. It logs in to a ZTE router (`/goform/goform_set_cmd_process`) and polls two `goform_get_cmd_process` requests every `RefreshIntervalSeconds`.

Everything runs through one driver. Run from the repo root:

```
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/verify-taskbar-monitor/scripts/verify.ps1 <command>
```

Below, `verify <command>` means that line.

## Isolation: read before launching

- The app has **one config file**, `%APPDATA%\RouterTaskbarMonitor\config.json`, holding the user's real router password. `launch` copies it to `config.json.verify-backup` and writes a test config; `cleanup` moves it back. Never edit or delete the backup by hand. If a run dies, `cleanup` still restores it.
- Only one instance can be driven. `launch` refuses if any `RouterTaskbarMonitor` is running (the user's own copy shares the config). Ask the user to exit theirs from its tray menu; never kill it.
- Never read or print the backup or real config: it contains the password.
- Default is `-Router fake`. Use `-Router real` only when the user asks for a live-router check; it hits `192.168.0.1` with the saved password, and values are live, so assert format, not numbers.

## Launch

`verify launch` (or `verify launch -Router real`):

1. builds `taskbar-monitor/Program.cs` with the .NET Framework `csc.exe` into a new run dir `.verify-runs/<yyyyMMdd-HHmmss>/` (the repo's own `build.bat` exe is untouched; `build.log` lands there),
2. backs up the real config and writes the test config: router `http://127.0.0.1:18080`, password `test-password`, 1 s refresh, Line 1 = combined speed, Line 2 = combined signal, bar shown at (100,100) logical px,
3. starts `scripts/fake_router.py` (Python stdlib) and the app.

Ready means usable: it prints `READY router=... appPid=... runDir=...` only after the bar window is visible and the fake router has seen an accepted login plus a speed poll. Exit code 1 with `FAIL:` otherwise; then run `doctor` and `cleanup`.

## Doctor

`verify doctor` is read-only. It checks the app PID is ours and runs this run's exe, no other instance is running, the config backup exists, the fake router answers and the config points at it, and polling is live (last request < 5 s ago while the bar is shown). Prints `OK` or `PROBLEM:` lines and exits 1. Run it first whenever anything looks off.

## Drive

- **Fake router state:** `verify control -Mode ok|reject_login|logout_once`.
  - `logout_once`: the next signal poll answers `{"loginfo":"logout"}`; the app must re-login on its own.
  - `reject_login`: all sessions expire and login answers `{"result":"3"}`, like after a password change.
  - `ok`: back to normal; the app must recover without a restart.
- **Router traffic:** `verify log` groups `requests.jsonl` by `kind, answer, accepted, hash_ok`. `hash_ok=True` proves the app sent `SHA256(base64(password))` in uppercase hex, as the real router expects.
- **Bar contents:** `verify capture -Name <step>` writes `<run-dir>/<step>.png` and `<step>.json` (physical window rect). The text is painted, not in the accessibility tree, so the PNG is the evidence; open it with Read and compare against the expected strings in the feature file.
- **Tray icon and menus:** use computer-use (`mcp__computer-use__*`, load via ToolSearch, `request_access` for the taskbar/Explorer). The icon may sit in the overflow (`^`) area; its tooltip starts with `Router`. Right-click menu items: `Show Bar`, `Line 1 Display`, `Line 2 Display`, `Reset Position to Taskbar`, `Settings`, `Exit`. Do not use `Exit` to stop a run; use `cleanup`. Do not press `Save` in Settings with "Start automatically with Windows" checked: it writes the user's registry Run key.

## Evidence

Everything lands in the run dir and survives cleanup: `build.log`, `requests.jsonl`, `<step>.png` / `<step>.json`. Proof standards:

- Capture before and after each action (e.g. `01-live-metrics`, `02-login-rejected`, `03-recovered`), not just the end state.
- Pair every screenshot with the `verify log` counts showing the router traffic that produced it (side effect, not just pixels).
- Only drive through the user path: tray menu, tray click, router responses. Don't edit the config mid-run to fake a menu choice; a menu choice must show up as a changed `config.json` *and* a changed bar.
- The fake router is a mock at the HTTP boundary, the same boundary the real router sits behind. Anything about real firmware quirks still needs `-Router real`.

## Cleanup

`verify cleanup` stops only the app and fake-router PIDs it recorded (checked by name), restores the real config (or removes the test config if none existed), deletes `.verify-runs/current.json`, and prints where the evidence is. Safe to run repeatedly; run it after every failed attempt too. `.verify-runs/` is git-ignored; delete old run dirs only when the user asks.

## Feature map

`features/README.md` indexes the user-facing features and how to prove each. A proof that drives one entry point is incomplete when the map lists others.

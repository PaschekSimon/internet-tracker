# Session recovery

The router drops sessions (timeout, someone logging in from the web UI, password change). The app must re-login on its own, show `Router offline` / `Login failed` while the router refuses it, and recover without a restart once login works again.

## Sub-features

- `recover-logout` re-logs in after a `loginfo: logout` answer and keeps showing metrics.
- `recover-rejected` shows `Router offline` over `Login failed` (red dot; tray icon bars dimmed with a red dot) while login is refused.
- `recover-restore` returns to live metrics after login is accepted again.

## How to get to it (user POV)

- Router session expires while the bar is showing.
- Router password changes (login refused) and later the router accepts it again.

## Driving it with verify.ps1

Preconditions:

- Baseline state, `verify log` shows one accepted login.

- **Forced logout.** Run `verify control -Mode logout_once`, wait 3 s, `verify log`. One `signal, logout` row and a second `login, True, True`; `signal, data` keeps rising. `verify capture -Name recover-01-logout` shows live metrics (no error text).
- **Login refused.** Run `verify control -Mode reject_login`, wait 4 s, `verify log`. `login, False, True` rows grow by about one per second (hash correct, router refuses). `verify capture -Name recover-02-rejected` shows `Router offline` over `Login failed` (red dot; tray icon bars dimmed with a red dot).
- **Recovery.** Run `verify control -Mode ok`, wait 3 s. `verify log` gains a `login, True, True` row; `verify capture -Name recover-03-ok` shows live metrics again.

## Gotchas

- `reject_login` only bites once the session is gone; the fake router expires sessions in that mode for this reason.
- Likely behavior (read from `FetchMetrics`, not yet caught on screen): on the poll where the session drops and the re-login fails, the app still treats the logout answer as data and can paint zeros (`↓ 0 B/s   ↑ 0 B/s`, `RSRP 0 · RSRQ 0.0`) for one interval before `Router offline`. Don't mistake a capture of that frame for a pass or for a flake.

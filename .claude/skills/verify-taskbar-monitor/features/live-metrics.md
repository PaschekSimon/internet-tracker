# Live metrics bar

When the app starts with the bar enabled, it logs in to the router and the bar shows current speed and signal, refreshed every interval.

## Sub-features

- `metrics-login` logs in with the hashed password and keeps the session cookie.
- `metrics-poll` polls signal and speed once per refresh interval.
- `metrics-render` paints Line 1 and Line 2 from the latest poll.

## How to get to it (user POV)

- Start `RouterTaskbarMonitor.exe` with "Show Bar" enabled in the config.
- Save the Settings dialog (triggers an immediate poll).

## Driving it with verify.ps1

Preconditions:

- Baseline state from the README.

- **Start.** Run `verify launch`. Prints `READY router=fake ...`.
- **Login.** Run `verify log`. Exactly one `login, True, True` row (accepted, hash correct).
- **Polling.** Run `verify log` again 3 s later. `signal, data` and `speed, data` counts rose by about 3 each and stay equal.
- **Render.** Run `verify capture -Name live-01`. The PNG reads `↓ 8.00 Mb/s  ↑ 98 KB/s` on line 1 and `RSRP: -95 | RSRQ: -11.0` on line 2 (locale decimal separator).
- **Real router (opt-in).** `verify cleanup`, then `verify launch -Router real`, `verify capture -Name live-real`. Line 1 has the `↓ … ↑ …` shape and line 2 `RSRP: <negative int> | RSRQ: <number>`; neither line reads `Login Failed`, `Connecting...` or `Error:`.

## Gotchas

- Line 1 mixes units on purpose of the formatter: ≥1 Mbit/s is shown in bits (`Mb/s`), below that in bytes (`KB/s`, `B/s`). `98 KB/s` for 100,000 B/s is expected.
- The first paint can say `Connecting...`; `launch` waits 1.5 s after the first poll, but capture again if you see it.
- On a scaled display the window rect in `<step>.json` is in physical pixels, so (100,100) logical becomes e.g. (130,130) at 130 %.

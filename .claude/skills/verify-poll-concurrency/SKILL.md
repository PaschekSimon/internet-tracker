---
name: verify-poll-concurrency
description: TLA+ model check of RouterTaskbarMonitor's polling concurrency (taskbar-monitor/Program.cs, TrayApplicationContext DoPoll / PollTimer_Tick / ToggleBar). Use when a change touches how polls are queued, how results reach the bar or tray tooltip, or how pause/resume works, and to check a fix for the two known races.
---

# Verify poll concurrency (TLA+)

## What is checked

The WinForms timer queues `DoPoll` on the thread pool every refresh interval (1-4 s), while one `FetchMetrics` can take up to ~10 s (4 s login + 3 s + 3 s timeouts). Polls therefore overlap, and they write the bar and tray tooltip from pool threads, while `ToggleBar` changes `ShowTaskbarBar` on the UI thread. There are no locks.

Two properties, both checked over every interleaving of up to 3 polls with any number of pause/resume clicks:

- **PausedTooltip.** Once the user has paused and nothing is still running, the tray tooltip says Paused. *Harm:* the tooltip says "Router: Connected …" while polling has stopped, until the user shows the bar again.
- **BarNeverRegresses.** The bar never goes back to an older poll's result after showing a newer one. *Harm:* a slow poll paints `Login Failed` / `Error: …` over fresh metrics after the router has recovered (until the next poll).

## Current status: both pass

`QueuePoll` gives every poll a `pollId`. After `FetchMetrics`, `DoPoll` hands the result to the UI thread (`_infoForm.BeginInvoke`). There, `ShowPollResult` drops it if the bar is paused or if `pollId <= _lastShownPoll`. Because pausing (`ToggleBar`) also runs on the UI thread, the two can no longer interleave.

The model keeps three variants that must fail, so a pass means something:

- **`old`:** the code before the fix, which wrote from the pool thread. Both races show up:
  1. A poll passes its last `ShowTaskbarBar` check. The user pauses, and the tooltip turns Paused. The poll then writes "Connected" over it.
  2. Poll 1 and poll 2 run at the same time. Poll 2 paints first, then poll 1 paints its older result over it.
- **`nocheck`:** the current code without the paused re-check in `ShowPollResult`. PausedTooltip fails.
- **`noseq`:** the current code without the `pollId` check. BarNeverRegresses fails.

## Run it

```
powershell -NoProfile -ExecutionPolicy Bypass -File .claude/skills/verify-poll-concurrency/run.ps1
```

This needs Java 11 or newer (JDK 21 is on this machine) and `tools/tla2tools.jar` (TLA+ tools v1.7.4, sha256 `936a262061c914694dfd669a543be24573c45d5aa0ff20a8b96b23d01e050e88`, git-ignored). If the jar is missing, ask the user before downloading it from https://github.com/tlaplus/tlaplus/releases/tag/v1.7.4. A run takes about 10 s.

The script runs six TLC checks and compares each result to the expectation table in `run.ps1`. `OK` on every line and exit code 0 mean nothing changed. Each TLC log, including the counterexample trace, is written to `.verify-runs/formal/<variant>-<property>.out`. Use `-MaxPolls 4` for a deeper check, which takes longer.

## Reading results

- Read every violation trace with the pstack `/statechart` skill (`/pstack:statechart`). It turns the shortest failing path into plain steps. When everything passes, it can draw the state chart.
- The action names in a trace map to code: `Tick` = `PollTimer_Tick` → `QueuePoll`, `HideStart`/`HideTooltip` = the hide branch of `ToggleBar`, `ShowBar` = its show branch, `Check1` = the first `ShowTaskbarBar` check in `DoPoll`, `Fetch` = `FetchMetrics`, `Post` = `ShowPollResult` on the UI thread. `Check2`/`Update`/`Check3`/`Write` exist only in the `old` variant (the pre-fix pool-thread writes).
- **Real bug or model error?** Replay the trace against `Program.cs`. If every step matches a line the code can really reach in that order, the bug is real. Report it in the code's words and do not change the model to hide it. If a step has no matching code, or the model joins two code steps into one (or splits one), the model is wrong. Fix the model and say so.
- `DIFF` on a `current` row (now `fail`) after you changed the model to match a code change means that change brought a race back. Report the trace in the code's words; don't relax the expectation.

## Coverage record

| Covered code (taskbar-monitor/Program.cs) | Model part |
| --- | --- |
| `TrayApplicationContext` constructor: initial `ShowTaskbarBar`, tooltip, first `QueuePoll()` | `Init`, `Tick` |
| `PollTimer_Tick`, `QueuePoll` (`_lastQueuedPoll`) | `Tick`, `Queue` |
| `ToggleBar` (both branches, incl. `ResetSession` and the Paused tooltip) | `HideStart`, `HideTooltip`, `ShowBar` |
| `DoPoll` (first `ShowTaskbarBar` check, `FetchMetrics`, `BeginInvoke`) | `Check1`, `Fetch` |
| `ShowPollResult` (paused check, `_lastShownPoll`, `UpdateMetrics`, tooltip write) | `Post` |
| Settings dialog OK → `QueuePoll()` | not modelled; behaves like `Tick` |

**Sync commit: `f27c80f` plus the uncommitted poll fix (`QueuePoll` / `ShowPollResult`).** This is the last code state at which someone confirmed the model describes the covered code. Once the fix is committed, replace this with that commit. If `git diff <sync> -- taskbar-monitor/Program.cs` touches any function above, re-read it against `PollRace.tla` before you trust a pass. Update the model and the comments that name lines, rerun, and only then move the sync commit forward.

## Scope and assumptions

- The model covers up to `MaxPolls` = 3 polls per run. Pause and resume clicks are unbounded.
- `FetchMetrics` is modeled as one step. Its results, and the login and session state inside `RouterApiClient` (`_isLoggedIn`, `_cookieHeader`), are **not** modeled. That leaves two races unchecked: concurrent `Login()` calls, and `ResetSession` running while a fetch is in progress.
- Reads of `ShowTaskbarBar` are assumed to see the latest write. This assumption is optimistic, because the field is not `volatile`. Real hardware can only add more failing orders.
- The Settings dialog, which changes the timer interval and queues a poll, is not modeled. It behaves like an extra `Tick`.
- The model does not cover the router, painting, or the web-dashboard and backend.

To check the app end to end in the real UI, use the `verify-taskbar-monitor` skill.

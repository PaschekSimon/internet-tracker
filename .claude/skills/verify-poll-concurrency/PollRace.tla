---------------------------- MODULE PollRace ----------------------------
(***************************************************************************)
(* Model of RouterTaskbarMonitor's polling (taskbar-monitor/Program.cs,    *)
(* class TrayApplicationContext). One UI thread runs the WinForms timer    *)
(* and the tray toggle; every timer tick queues DoPoll on the thread pool, *)
(* so polls overlap whenever a fetch outlasts the refresh interval         *)
(* (FetchMetrics has 4 s + 3 s + 3 s timeouts, the interval is 1-4 s).     *)
(*                                                                         *)
(* Each poll gets a sequence number when it is queued; higher = newer.     *)
(* What FetchMetrics returns does not matter to these properties, so the   *)
(* whole fetch is one step; its duration is covered by interleaving.       *)
(*                                                                         *)
(* Variant:                                                                *)
(*   "current"  the code as it is: after the fetch, DoPoll hands the       *)
(*              result to the UI thread (BeginInvoke -> ShowPollResult),   *)
(*              which re-checks ShowTaskbarBar and drops results older     *)
(*              than the one shown (pollId <= _lastShownPoll)              *)
(*   "old"      the code before that fix (wrote from the pool thread)      *)
(*   "noseq", "nocheck"  current with one half removed (must fail)         *)
(***************************************************************************)
EXTENDS Naturals

CONSTANTS MaxPolls, Variant

VARIABLES
    show,       \* _config.ShowTaskbarBar
    tooltip,    \* _trayIcon.Text: "Startup" | "Paused" | "Live"
    barSeq,     \* seq of the poll whose metrics _infoForm paints (0 = none)
    stale,      \* TRUE once an older poll overwrote a newer one on the bar
    nextSeq,    \* next poll sequence number
    pc,         \* pool thread program counter per poll
    seq,        \* sequence number per poll
    ui          \* UI thread mid-ToggleBar: "none" | "hiding"

vars == <<show, tooltip, barSeq, stale, nextSeq, pc, seq, ui>>
Polls == 1..MaxPolls
Fixed == Variant \in {"current", "noseq", "nocheck"}

Init ==
    /\ show = TRUE              \* config ShowTaskbarBar = true at start
    /\ tooltip = "Startup"      \* "Router Taskbar Monitor (Left-click to toggle)"
    /\ barSeq = 0
    /\ stale = FALSE
    /\ nextSeq = 1
    /\ pc = [p \in Polls |-> "unborn"]
    /\ seq = [p \in Polls |-> 0]
    /\ ui = "none"

\* QueuePoll() (pollId = ++_lastQueuedPoll) from the constructor,
\* PollTimer_Tick, or ToggleBar's show branch. Polls beyond MaxPolls are not modelled.
Queue(p) ==
    /\ pc' = [pc EXCEPT ![p] = "check1"]
    /\ seq' = [seq EXCEPT ![p] = nextSeq]
    /\ nextSeq' = nextSeq + 1

\* ---- UI thread -----------------------------------------------------------

\* PollTimer_Tick: if (_config.ShowTaskbarBar) QueuePoll().
Tick ==
    /\ ui = "none" /\ show /\ nextSeq <= MaxPolls
    /\ Queue(nextSeq)
    /\ UNCHANGED <<show, tooltip, barSeq, stale, ui>>

\* ToggleBar, hide branch, part 1: flip + Save, _infoForm.Hide, ResetSession.
HideStart ==
    /\ ui = "none" /\ show
    /\ show' = FALSE /\ ui' = "hiding"
    /\ UNCHANGED <<tooltip, barSeq, stale, nextSeq, pc, seq>>

\* ToggleBar, hide branch, part 2: _trayIcon.Text = "Router Monitor (Paused ...)".
HideTooltip ==
    /\ ui = "hiding"
    /\ tooltip' = "Paused" /\ ui' = "none"
    /\ UNCHANGED <<show, barSeq, stale, nextSeq, pc, seq>>

\* ToggleBar, show branch: flip + Save, _infoForm.Show, QueuePoll().
ShowBar ==
    /\ ui = "none" /\ ~show
    /\ show' = TRUE
    /\ IF nextSeq <= MaxPolls THEN Queue(nextSeq) ELSE UNCHANGED <<pc, seq, nextSeq>>
    /\ UNCHANGED <<tooltip, barSeq, stale, ui>>

\* ---- Pool thread: DoPoll --------------------------------------------------

Goto(p, l) == pc' = [pc EXCEPT ![p] = l]

\* if (!_config.ShowTaskbarBar) return;   (first line of DoPoll)
Check1(p) ==
    /\ pc[p] = "check1"
    /\ Goto(p, IF show THEN "fetch" ELSE "done")
    /\ UNCHANGED <<show, tooltip, barSeq, stale, nextSeq, seq, ui>>

\* RouterMetrics metrics = _apiClient.FetchMetrics();
Fetch(p) ==
    /\ pc[p] = "fetch"
    /\ Goto(p, IF Fixed THEN "post" ELSE "check2")
    /\ UNCHANGED <<show, tooltip, barSeq, stale, nextSeq, seq, ui>>

\* old: if (!_config.ShowTaskbarBar) return;   (after FetchMetrics)
Check2(p) ==
    /\ pc[p] = "check2"
    /\ Goto(p, IF show THEN "update" ELSE "done")
    /\ UNCHANGED <<show, tooltip, barSeq, stale, nextSeq, seq, ui>>

\* old: _infoForm.UpdateMetrics(metrics);   (from the pool thread)
Update(p) ==
    /\ pc[p] = "update"
    /\ barSeq' = seq[p]
    /\ stale' = (stale \/ seq[p] < barSeq)
    /\ Goto(p, "check3")
    /\ UNCHANGED <<show, tooltip, nextSeq, seq, ui>>

\* old: if (_trayIcon != null && _config.ShowTaskbarBar)
Check3(p) ==
    /\ pc[p] = "check3"
    /\ Goto(p, IF show THEN "write" ELSE "done")
    /\ UNCHANGED <<show, tooltip, barSeq, stale, nextSeq, seq, ui>>

\* old: _trayIcon.Text = trayText;   ("Router: Connected ..." or "Router: <error>")
Write(p) ==
    /\ pc[p] = "write"
    /\ tooltip' = "Live"
    /\ Goto(p, "done")
    /\ UNCHANGED <<show, barSeq, stale, nextSeq, seq, ui>>

\* current: _infoForm.BeginInvoke(() => ShowPollResult(pollId, metrics)); the UI thread
\* runs ShowPollResult as one message-loop callback, so it cannot interleave with ToggleBar.
Post(p) ==
    /\ pc[p] = "post" /\ ui = "none"
    /\ LET checkShow == Variant # "nocheck"
           checkSeq  == Variant # "noseq"
           apply     == (~checkShow \/ show) /\ (~checkSeq \/ seq[p] > barSeq)
       IN  IF apply
           THEN /\ barSeq' = seq[p]
                /\ stale' = (stale \/ seq[p] < barSeq)
                /\ tooltip' = "Live"
           ELSE UNCHANGED <<barSeq, stale, tooltip>>
    /\ Goto(p, "done")
    /\ UNCHANGED <<show, nextSeq, seq, ui>>

Poll(p) == Check1(p) \/ Fetch(p) \/ Check2(p) \/ Update(p) \/ Check3(p) \/ Write(p) \/ Post(p)

Next == Tick \/ HideStart \/ HideTooltip \/ ShowBar \/ \E p \in Polls : Poll(p)

Spec == Init /\ [][Next]_vars

\* ---- Properties ----------------------------------------------------------

Quiet == \A p \in Polls : pc[p] \in {"unborn", "done"}

\* Once the user has paused and nothing is still running, the tray tooltip says Paused.
\* Harm if broken: the tooltip claims "Router: Connected" while the app is paused and
\* polling has stopped, and it stays that way until the user shows the bar again.
PausedTooltip == (~show /\ ui = "none" /\ Quiet) => tooltip = "Paused"

\* The bar never goes back to the result of an older poll after showing a newer one.
\* Harm if broken: a slow poll (e.g. a 4 s login timeout) paints "Login Failed" or
\* "Error: ..." over fresh metrics after the router has already recovered.
BarNeverRegresses == ~stale
=============================================================================

# Diagnostics

After export, **Open diagnostics folder** opens the report directory and
**Copy report path** puts the newest ZIP's full path on the clipboard.
Host recovery shows elapsed time for observed loading, world copies, item receipts,
battle entry and rest waits. Those timers measure how long the host has observed the
wait, including time before the panel was opened.

Hosts and guests can use **Pause → Co-op → Help & Recovery → Export diagnostics**.
Each local report is an atomically written ZIP in `BepInEx/GK2Coop-Diagnostics`, containing
`session.txt`, `BepInEx-recent.log` and `Unity-recent.log`. Each log tail is limited to
256 KiB; a missing or locked log is described inside the report. The session snapshot
includes game/mod/protocol versions, connection state and the existing detailed
diagnostic state. Reports can contain player names, addresses and technical log paths.
No save files, settings, screenshots or automatic uploads are included. The resulting
path or export failure is shown in game. The export is only performed on request.

Hosts also have **Host recovery** in the same menu. It shows known scene controllers,
world-copy sending progress, a live connected-player roster, pending item receipts,
battle readiness and sleep/energy waits. Before fresh presence arrives a connection
is labelled joining/loading. A client disconnects while importing/loading its world;
that disconnected interval cannot be measured from the host and may use a new client
ID when it reconnects. The panel reports observed connections, not a remote loading
percentage. World-copy percentages are acknowledged chunks only.

## Host F9: collect a session report

Starting in 0.66.15, **F9 on the host** writes the host snapshot to the log
and requests a fresh snapshot from each connected guest who has completed the
mod handshake. The game shows the ZIP path when collection finishes. The ZIP
has the host's diagnostic files at the top and a `guests/guest-<client ID>/`
folder for every guest who replied. Each guest folder has a timestamped local
snapshot and up to 32 KiB each of recent BepInEx and Unity logs. Snapshots list
the exact input-control flags blocking that player, along with scene, dialogue,
work and connection state. The animation cleanup count records discarded entries
whose animations had already been removed. A guest with a lingering UI lock can
reconnect while the host stays in the session.

Start with `timeline.txt`: it merges the preceding 60 seconds of control locks
and releases, dialogue and scene transitions, and connection events, including
events received while guests reply. Guest event times are aligned to the host's
clock using their age at send time; network latency can affect ordering between
PCs. Guest **F9** writes the local snapshot and marks that moment in the host's
timeline, including the guest's current control locks.

The host report lists who replied, was still joining, opted out, disconnected
during collection, or timed out (after about eight seconds). Guests send a small
state summary about every five seconds and when they send events. If a guest
doesn't provide a fresh snapshot, `guests/guest-<client ID>/last-known.txt`
contains the last state and recent events the host received, with timestamps.
The host retains summaries for up to 16 recent departures in the session.
Guests can opt out of sharing logs, timelines, and state with
`[Session] RelayLogToHost = false` before launching. Reports are shared only
with the session host, with no automatic upload or inclusion of save files.

**Release my scene view** uses the existing local viewing-stop request and is shown
only to a viewing host. It does not abort the source player's script or complete its
quest. Return home retains the normal travel checks. Diagnostics are observational;
they never refund a transfer, award an item or force battle/progression completion.

Logs for bug reports, an opt-in profiler, a read-only developer window, and test tools for test
copies.

## Logs

Everything goes to `BepInEx\LogOutput.log` (the game replaces it at start).

- **Always:** session events, every sync's warnings, the game's own errors and networking
  messages (`[Diagnostics] UnityLogBridge`).
- **`[Diagnostics] DetailedLogs = true`** (on by default in 0.66.15) adds:
  player census (`PlayerCensus`), command counts (`CommandTelemetry`), network volume every 30 s
  ([CoopNetStats.cs](../src/GK2Coop/CoopNetStats.cs), `MeasureNetworkVolume`), the drop trace
  ([CoopDropTrace.cs](../src/GK2Coop/CoopDropTrace.cs), `TraceDrops`), and filtered Unity
  informational messages. Detailed logging costs some frame time. Existing configs
  keep their saved value.
- **`[Session] RelayLogToHost = true`** streams guest co-op log lines to the host,
  marked `[guest N]` with the guest's UTC time. The relay is bounded; F9 uses the guest's
  own recent log files, so it can include lines the relay shortened or missed.
- [CoopDiagnostics.cs](../src/GK2Coop/CoopDiagnostics.cs) holds the read-only observation and the
  cached reflection helpers `GetMember` / `GetStatic` that the whole mod uses.

## Profiler

[CoopProfiler.cs](../src/GK2Coop/CoopProfiler.cs), `[Diagnostics] Profiler = true`. Times the mod's
per-frame entry points (by method name, `EntryNames`), every Harmony patch the mod owns and
every named-message handler, plus frame times, garbage collections and traffic per message and
peer. Writes a report every 10 s. "mod ms/frame" counts only the outermost mod sections. A new
per-frame entry point needs its name in `EntryNames` to be timed.

## The F8 window

`[UI] OverlayKey` (F8) shows a read-only report of the game's network objects; F9 writes the local
report to the log and collects guest diagnostics when hosting. "Initialize native network" starts the game's network layer by hand (it
normally starts by itself, `[Network] AutoInitialize`). It has no host or connect buttons: an
older "Host new test world" button replaced the loaded world with a blank one, which the next
save wrote into the player's slot.

## Test tools

[CoopTestTools.cs](../src/GK2Coop/CoopTestTools.cs), only with `[Testing] TestTools = true` (test
copies, never players): Pause > Co-op > Help & Recovery > Test tools builds a test yard (chest, stations, autopsy
table, graves with bodies, a garden bed, a working zombie), hands out a kit, starts scenes and
sermons, teleports, sets the weather. English only. `[Testing] ContinueSlot` makes Continue open
a given slot (the playground).

## Tests

Regression run `testtools`; `-PerfMinutes` runs of the harness read the profiler.

# Joining: the world copy

A joiner plays in a copy of the host's world. While still on the main menu, the joiner
downloads the host's world, stores it as a separate save slot, and opens it with the game's own
Continue. The joiner's own saves are never changed.

If several guests join together, the host serves one world copy at a time in arrival
order. Waiting guests see their position. A world copy with no acknowledged chunks
for 25 seconds expires so the next player can proceed. Players who leave are removed
from the queue. The queue covers the copy itself; guests load the received world locally.

## How it works

### Host setup

On the main menu, the host selects **Steam** or **LAN**, then chooses **Host New Game**,
**Continue Hosted Game**, or **Host Saved Game**. The saved-game picker shows existing
saves by day and date. Continue Hosted Game opens the last successfully hosted save.
`CoopMenu` validates the LAN port before launching. The startup driver attaches hosting
when the world is ready. It announces successful startup or shows a persistent error
in `CoopStatus` and the HUD if the native host call fails.
Direct IP uses at least 4,096 UDP packet slots on both sides so the transport
can handle bursts of updates during joins and shared rest.
Before opening the listener, `CoopSaveBootstrap.EnsureHostSave` checks that the
loaded slot has both its `.dat` and `.info` files. If either is absent, it calls
the game's synchronous `SaveSystem.Save` and verifies its success callback and
both output files. A failure prevents hosting and is displayed as an error.
This first save does not advance the day; existing saved worlds are not rewritten
by this check. Shared sleep still saves as normal. The host can also use
**Pause → Co-op → World → Save world** to write the current slot during normal play,
including the tutorial, without sleeping or advancing the day. Wait for an
active cutscene or scene transition to finish before saving. Next time, choose
**Continue Hosted Game** or pick a particular slot with **Host Saved Game**.
Guests rejoin that world the usual way.

The co-op menu shows the elapsed time since the host's last world save. It
updates after normal sleep and manual saves. **Save and quit** uses the same
save checks, then returns the host to the main menu and disconnects guests.
The session stays open if the save fails.

Continuing a manual save keeps pending sleep objectives at the saved step.
A guest who copies a live world gets the host's current sleep and quest
progress. The next shared rest advances the same objective on both copies.

`ContinueSceneTranspiler` replaces the one entry-scene getter call in native
Continue with `SavedEntryScene(gameSave)`, which honors the recorded
`currentGameSceneId` only if it matches an installed game scene config. The
prison opening keeps RuinedTemple as its base world and
`LoadOpeningScenesPrefix` enables the native additional opening-scene load.
The prison script creates its workable coffin in RuinedTemple's data; loading
only Prison left that replacement without a view. This loading flag does not
restart quests or change a continued world into a new game. Other unknown scenes
use the native default. Vanilla Continue always
chooses RuinedTemple, which is unsuitable for a prison-start save or a copied
world whose host is indoors. The native loader and player initialization still
load the selected scene and position.

Copied worlds in North Ruined Temple load RuinedTemple's base terrain before the
northern scene. Movement and the world handshake wait for a grounded landing;
an invalid position is reported as a join failure instead of spawning a falling
player.

Direct hosting listens on all IPv4 adapters by default. If a VPN advertises the
same subnet as the host's home network, close the host game and set
`ListenAddress` under `[Network]` in `BepInEx/config/com.fabio.gk2coop.cfg` to
the host's Ethernet or Wi-Fi IPv4 address. Restart the game, choose direct
hosting, and give guests that address. Clear the setting to listen on all IPv4
adapters again. A displayed address still needs a reachable network path and
firewall access. `tests/Verify-HostFeedback.ps1` checks actual menu clicks,
invalid ports, successful startup and an occupied-port failure in a test copy.
The two-PC LAN test reproduced a menu copy timeout when the host's route to
the guest used Tailscale. Binding the game to Ethernet restored the world copy
and the subsequent gameplay connection. Later tests repeated the copy after
loading the same campaign. [Verification summary](verification/README.md).

### Join flow

Choose **Cancel** while connecting or copying the world to return to the join
form. The address and port stay filled in. The mod closes the pending
connection and discards the copy if the game has yet to start loading it.

1. **Menu-stage connection.** "Join" in the Co-op menu (or a Steam invite) calls
   `CoopMenu.CopyAndJoin`: it sets `StartupMode = Connect` and starts
   `CoopSaveBootstrap.Begin`, which connects while the joiner is still on the main menu. The
   normal handshake is held back (`CoopSession.SuppressHello`) for this connection.
2. **Request.** The joiner sends `BootstrapRequest` with its protocol number. The host queues
   a request when a world copy is in progress. An incompatible protocol or missing
   save slot returns `BootstrapError` in the joiner's language.
3. **The live world, not the last save.** The host serializes its loaded world in memory with
   the game's own save serializer (gardens grown and repairs made since the last save come
   along). The session's player records are taken out for that one call. If that fails, it
   sends the saved file instead.
4. **Transfer.** Deflate-compressed, in 1 KB chunks, 16 in flight, each confirmed by the joiner
   (`BootstrapChunk` / `BootstrapAck`), resent from the first unconfirmed chunk after 1.5 s
   without progress. Limits: 32 MB compressed, 128 MB unpacked. The joiner checks a SHA-256 of
   the result.
5. **An isolated slot.** The joiner writes the world as `GK2Coop_<16 hex>.dat/.info` (through
   `.part` files), dated 1 January 2000 so it is never the newest save.
6. **Open it.** The joiner disconnects, waits until Netcode has shut down, then presses the
   game's Continue for the player. `ActiveSlotPostfix` points Continue at the copy only during
   that press. Windows opened over the main menu meanwhile are closed.
7. **Connect in the world.** `StartupMode = Connect` connects again, `AttachClientToExistingWorld`
   makes the joiner's and the host's player records, and the [handshake](session.md) runs.
   The mod discards native movement arriving before the host record is attached.
8. **Join snapshot.** [CoopJoinSnapshot.cs](../src/GK2Coop/CoopJoinSnapshot.cs): the host replays
   what changed since its session started (deaths, chest contents, drops, quest transitions)
   with the same messages it uses live. The joiner first removes the drops of its copy
   (`CoopDropSync.ClearForJoinSnapshot`), so the host's drops are the whole truth.

## Saves

- **A joiner never saves while joined** (`JoinerSavePrefix`), and never into a world copy
  afterwards. The host keeps the world, [player profiles](player-profiles.md) keep the joiner's
  inventory.
- **The host's saves stay single-player saves.** [CoopSaveHygiene.cs](../src/GK2Coop/CoopSaveHygiene.cs)
  takes the session's player records out of `GameSave` for each `SaveSystem.Save` call and puts
  them back afterwards.
- **Old copies.** At game start, `TidyWorldCopies` moves world copies older than 5 minutes to
  `<save folder>\GK2Coop\world-copies` and keeps only the newest 20 files there. Test slots go
  to `GK2Coop\test-slots`.

## Files

[CoopSaveBootstrap.cs](../src/GK2Coop/CoopSaveBootstrap.cs), [CoopJoinSnapshot.cs](../src/GK2Coop/CoopJoinSnapshot.cs),
[CoopSaveHygiene.cs](../src/GK2Coop/CoopSaveHygiene.cs), [CoopMenu.cs](../src/GK2Coop/CoopMenu.cs) (`CopyAndJoin`),
[CoopProgressWindow.cs](../src/GK2Coop/CoopProgressWindow.cs) (the join window).

## Messages

| Name | Direction | Content |
| --- | --- | --- |
| `GK2Coop.BootstrapRequest.v1` | joiner → host | protocol |
| `GK2Coop.BootstrapQueued.v1` | host → joiner | position in the copy queue |
| `GK2Coop.BootstrapMeta.v1` | host → joiner | transfer id, sizes, SHA-256, slot `.info` |
| `GK2Coop.BootstrapChunk.v1` | host → joiner | transfer id, index, bytes |
| `GK2Coop.BootstrapAck.v1` | joiner → host | transfer id, index |
| `GK2Coop.BootstrapError.v1` | host → joiner | reason (English) |
| `GK2Coop.LastSave.v1` | host → guest | age of the last world save |

## Settings

`[Coop] SendJoinSnapshot` (true).

## Limits

- Friends can join once the host's world finishes loading and its first save exists.
- The host sends one copy at a time. Other guests see their queue position.
- The menu-stage connection waits 20 seconds and retries once. The host advances
  the queue after a copy goes 25 seconds without acknowledgement. The guest copy
  waits up to 60 seconds without activity before it reports a failure.

## Tests

Regression runs `menu`, `worldcopy`, `lobby`, `nav`, `rehost`.
The [0.66.64 rendered delay test](testing.md#everyday-animation-and-appearance)
copies the world again while another guest carries a log. The returning player
sees the same carrier, that player's latest appearance, and the original log
when it is put down.

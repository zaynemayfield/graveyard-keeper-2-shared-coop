# Player bodies

Other players' characters stand and move in your world. The game's own multiplayer code was
unfinished; these parts make its remote bodies behave.

## How it works

- **Movement** travels as a pose containing position, facing, animation and logical scene.
  [CoopSceneSync.cs](../src/GK2Coop/CoopSceneSync.cs) keeps the latest pose until the remote body
  can use it. The host sends the party's current poses to a joining player and relays new poses.
  Moving players send updates up to 12.5 times per second. Stationary players refresh once per
  second. Viewers blend nearby updates and place the body immediately after a teleport, room
  change or body rebuild. The game's movement commands are a fallback if pose updates stop.
- **Work animations** use the active local tool animation when a player chops, mines,
  digs, gathers or crafts. The host relays the appearance of the action to the other
  players in the same area. Starting, changing or ending work uses reliable delivery.
  The viewer's animation callback is suppressed on remote bodies so the swing cannot
  apply another hit, change progress, or consume the viewer's energy.
- **Other actions** use the same pose stream. Nearby players see fishing poses and the rod line
  and bobber, planting and fertilizer feedback, ladder phase, faster footsteps during Shift-to-run,
  resting, sermon results, and visible combat layers. One-shot cues expire and a rebuilt or
  returning body receives the player's current action. A remote bow or sword only animates the
  character, with damage and stamina still decided by the acting player's existing combat path.
- **Carrying** sends the ordered overhead load. Observers see the body or each stacked log, and
  pickup and put-down use reliable delivery. Ground drop identity and ownership still use the
  shared drop system.
- **Armor** follows each keeper's active native armor view, including its helmet, palette and
  visible weapon stance. When that view closes, the other clients restore that keeper's own look.
- **Combat swings** keep playing between pose updates. Each swing sound is keyed to the acting
  player's cue so a delayed pose or a rebuilt view does not replay it. The host shares confirmed
  hit reactions and combat health separately from the swing.
- **Repairs to the game's remote-player setup.** [CoopPatches.cs](../src/GK2Coop/CoopPatches.cs):
  remote bodies stay kinematic so replicated moves are accepted (`[Fixes] RemoteBodyKinematic`),
  a new remote body is put into the local player's scene (`MatchRemoteBodyScene`), and it spawns
  at the local player's position instead of the origin until its first move arrives
  (`SeedRemoteSpawnPosition`, in `Plugin.SeedRemoteSpawnPosition`). With `DetailedLogs`, it also
  counts the game's commands.
- **Finding bodies cheaply.** [CoopBodies.cs](../src/GK2Coop/CoopBodies.cs) keeps the list of bodies
  as the game prepares them. A search through every object in memory cost 8 to 11 ms; per-frame
  and per-second code must use `CoopBodies.All()` instead.
- **Another player's death** plays only its animation on your screen; it no longer opens "you're
  dead" or freezes your controls ([CoopRemoteBodyGuard.cs](../src/GK2Coop/CoopRemoteBodyGuard.cs)).
- **A departed player's body** no longer breaks the players who stay: its leftover event
  handlers unsubscribe themselves ([CoopStaleBodyFix.cs](../src/GK2Coop/CoopStaleBodyFix.cs)).
  Before, the host could no longer sleep after a joiner had come and gone.
- **The wisp** (the story's companion) belongs to the local player only; other players' bodies
  get theirs switched off ([CoopWispFollow.cs](../src/GK2Coop/CoopWispFollow.cs)).
- **Acting as another player.** [CoopPlayerContext.cs](../src/GK2Coop/CoopPlayerContext.cs) points
  `MainGame.PlayerData` and `MainGame.PlayerController` (their backing fields) at a given player
  for one synchronous call, so the game's own code credits a remote player's action to them. A
  reference captured inside the scope and used later escapes it; `VerifyNotLeaked` runs every
  frame and logs a leaked scope.
- **Records and doubles.** Each player is a record (`GameSave.hostPlayer` / `clientPlayers`) plus a
  body. [CoopWatchdog.cs](../src/GK2Coop/CoopWatchdog.cs) removes ghost records and second bodies;
  [CoopLifecycle.cs](../src/GK2Coop/CoopLifecycle.cs) removes them at session end.
- **Other scenes** hide a player: see [story scenes](scenes.md#players-in-other-scenes).

Players can walk through each other's solid colliders during co-op, including when
leaving a blueprint or work spot. `CoopBodies.RefreshCollisions` applies this only to
pairs of player colliders; world geometry, interaction triggers and enemies keep their
native rules. It covers new bodies and re-enabled colliders, and restores the previous
collision rules when the session ends.

## Settings

`[Fixes] RemoteBodyKinematic` (true), `SeedRemoteSpawnPosition` (true), `MatchRemoteBodyScene`
(true), `RemoteBodyAppearance` (false).

## Tests

Regression runs `rehost`, `tagtrace`, and every run that moves players.
The rendered `Verify-Reliability.ps1 -PlayerCount 2 -WorkAnimationsOnly` run
checks chopping, mining, gathering and crafting in both directions. The everyday tests also
capture both screens and compare what they draw with the underlying player and world state.
The [0.66.64 coverage](testing.md#everyday-animation-and-appearance) includes
walking, sprint pace, climbing phase, work after a tool change, carrying and
dropping, planting and the fishing line across a room transition. The delayed
three-player run verified guest-to-guest motion, hair changes and work handoff.

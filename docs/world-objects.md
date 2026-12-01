# World objects

A tree one player fells, a rock one player mines, a bush one player harvests is gone for
everyone. An object that turns into another (a crop into a ready crop, a tree into a stump, a
broken thing into a repaired one) has the same id on every machine, so later syncs still find it.

## How it works

- **Deaths.** [CoopWorldSync.cs](../src/GK2Coop/CoopWorldSync.cs): when a world object dies on one
  machine, that machine sends its id (`WgoDeath`); the host passes it on. The receiver kills its
  copy through the game's own HP path, so the death animation, sound and cleanup run. Scene
  objects carry the same unique id on every machine, so the id names the object. If an
  unloaded animation leaves a dead object waiting on the original callback, the
  machine with the pending callback finishes it after the animation window.
  The host issues the original yield and guests follow the same completion.
  A replacement
  of a different type keeps its current state. When a guest works in an area the host has
  not loaded, the host still applies damage and issues the yield. An unloaded
  copy can finish the object cleanup without the hit or destruction animation.
  Temporary objects, battle enemies and arena casualties of returning
  squad members stay out of this journal. Those casualties use
  [combat sync](fights.md).
- **Renewable deposits.** The host shares each refill and subsequent work
  in order. Guests see the refreshed progress bar when a deposit such as
  clay keeps its ID through several harvests.
- **Drops of a mirrored death.** With [drop sharing](drops.md) on (default), only the machine that
  caused the death makes the drops. `[Coop] RemoteDeathDrops` (off) instead lets every machine
  make its own drops; it is ignored while `ShareDrops` is on.
- **Death logic on joiners.** [CoopDeathLogicFix.cs](../src/GK2Coop/CoopDeathLogicFix.cs): the game
  skips every after-death effect on a co-op client (drops, quest triggers, inventory spill). The
  mod lets the joiner run it as in single player, by clearing `IsCoopGame` for that one call.
- **Stable replacement ids.** [CoopStableIds.cs](../src/GK2Coop/CoopStableIds.cs):
  `WorldData.ReplaceWgoData` gives a replacement a random id. While a session runs, the mod
  derives it from the replaced object's id and the new object type instead, so every machine
  gets the same id. The constructor receives it before registering navigation. The same rule
  covers an authored `replace` event that spawns a tagged successor in the original prop's
  place, such as opening the Astrologer's portal.
- **Tool use (experiment, off).** [CoopToolSync.cs](../src/GK2Coop/CoopToolSync.cs) replays each
  tool tick on the other machine inside [CoopPlayerContext](player-bodies.md). Off by default:
  with deaths replicated it is not needed.

## Files

[CoopWorldSync.cs](../src/GK2Coop/CoopWorldSync.cs), [CoopDeathLogicFix.cs](../src/GK2Coop/CoopDeathLogicFix.cs),
[CoopStableIds.cs](../src/GK2Coop/CoopStableIds.cs), [CoopToolSync.cs](../src/GK2Coop/CoopToolSync.cs).

## Messages

`GK2Coop.WgoDeath.v1` (any → host → others), `GK2Coop.ToolUse.v1` (experiment).

## Settings

`[Coop] ReplicateWorldDeaths` (true), `RemoteDeathDrops` (false), `StableReplacementIds` (true),
`ReplicateToolUse` (false); `[Fixes] ClientRunsDeathLogic` (true).

## Tests

Regression runs `surveys`, `rejoin`, and the `mix` / `chaos` runs, which count every berry.

A private legacy tree fixture reached zero health on the host while the guest
still saw it standing. The host's native callback waited until the view was
destroyed. On 0.66.116 the delayed harvest finished during the test and both
players saw the same yielded stacks. The legacy replacement prefab is absent
from this game installation, so appearance of its replacement has no result.
An ordinary fir also passed the isolated delayed-view test.
[Verification summary](verification/README.md)
and [Verification summary](verification/README.md).

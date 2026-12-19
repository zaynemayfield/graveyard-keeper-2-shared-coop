# Zombies

Zombies are the host's: one set of workers, run in one place. Joiners see the host's zombies
move and work.

## How it works

- Zombie work moves things (porters carry items between chests, gardeners tend beds, crafters
  run stations), so two copies of one zombie working would do everything twice.
- **Placing and picking up are shared.** A placement
  (`ZombieSystemData.PutZombieFromStoreToGameScene`) sends the zombie whole (game serializer,
  `Zombie.Presence`); the others place it through the same game call. A pickup takes it off
  everyone's scene. A zombie dropped on a road can be picked up even when it has
  no construction zone to refresh.
- **Choir workers.** The host matches the worker's item identity on the organ or
  choir stand before accepting a transfer. The worker moves once and every copy
  receives the resulting station stock.
- A power source publishes its completed dock assignment. Receivers reserve that dock and update the factory's power total. Removing the worker frees the dock and recalculates power for everyone. This uses the same placement message as the barracks.
- **Only the host runs them.** `ZombieSystem` and `ZombiePorterSystem` update only on the host.
  Guests use the workstation's current recipe for its mastery indicator while zombie assignments sync.
- **Motion.** The host sends changes to each zombie's position, facing, and visible pose. While
  a zombie follows a path, guests play the walk animation at the host's pace. When it stops,
  they show its idle or work pose. New guests also receive the current poses in their join snapshot.
- **Sand and clay.** Either player can assign or remove a shovel-equipped zombie at the Riverside
  digger stands. Both players see the worker and job, and the output goes into shared storage.
  If an older save already cleared both Old Mine passages, hosting restores any missing unlock
  credit for Zombie Digging. The host can then buy the research under Metallurgy.
- The host keeps a journal of the session's zombie changes, cleared when its session ends.
- **Progression.** A normal host can open **Pause → Co-op → World → Grant zombie points**.
  Dedicated-server operators with `GrantZombiePoints` use **Server administration**. Search for a
  zombie and enter up to 9,999 points of each color. The form previews the balance before you
  confirm. Guests can buy talents in the native zombie window. The host validates the costs,
  prerequisites, available red skull slots, and proximity, then shares the balances and talents.
  The zombie keeps the result when carried and when the world is saved.
- Conveyors work the same way: see [crafting](crafting.md#conveyors).

## Files

[CoopZombieSync.cs](../src/GK2Coop/CoopZombieSync.cs) (`Tick` runs every frame from `Plugin.Update`).

## Messages

`GK2Coop.Zombie.Presence.v1`, `GK2Coop.Zombie.Motion.v2`.
Progression uses `GK2Coop.ZombieTalentBuy.v1` and `GK2Coop.ZombieProgress.v1`.

## Settings

`[Coop] ShareZombies` (true).

## Tests

Regression runs `zombies`, `zombie-work`, `zombie-out`, `zombie-grab` (Full; one zombie
experiment per run), `testtools`.

`tests/Verify-ZombieProgress.ps1` uses a private copy of a progressed save. Use `-Dedicated`
for the headless server and two guests. The check grants all three colors through the menu,
attempts the same native purchase twice, picks up and places the worker, then saves and rejoins.

Both physical PCs installed and removed workers at the original repaired power sources. Each saw the same power change when the other player took over. The two installed workers provided 24 power on both copies. [Verification summary](verification/README.md).

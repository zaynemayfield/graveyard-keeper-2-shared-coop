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
- **Motion.** A few times a second the host sends each zombie's position, facing and animation
  (`Zombie.Motion`); joiners apply them to their copies.
- The host keeps a journal of the session's zombie changes, cleared when its session ends.
- Conveyors work the same way: see [crafting](crafting.md#conveyors).

## Files

[CoopZombieSync.cs](../src/GK2Coop/CoopZombieSync.cs) (`Tick` runs every frame from `Plugin.Update`).

## Messages

`GK2Coop.Zombie.Presence.v1`, `GK2Coop.Zombie.Motion.v1`.

## Settings

`[Coop] ShareZombies` (true).

## Tests

Regression runs `zombies`, `zombie-work`, `zombie-out`, `zombie-grab` (Full; one zombie
experiment per run), `testtools`.

Both physical PCs installed and removed workers at the original repaired power sources. Each saw the same power change when the other player took over. The two installed workers provided 24 power on both copies. [Verification summary](verification/README.md).

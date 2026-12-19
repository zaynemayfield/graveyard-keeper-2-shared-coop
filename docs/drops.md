# Drops

Items on the ground exist once in the shared world. Each is made on one machine and shown on
all; the host decides who picks it up, so an item is never credited twice and never lost.

## How it works

- **Spawn.** The machine whose action made a drop sends
  `DropSpawn`: the drop's id, item id, count, scene, position, and the world object it came
  from. The host passes it on. Receivers make the same drop under the same ID, including
  drops queued in an unloaded area.
- **Two players finish the same object** at almost the same moment: the host keeps the first
  harvest's drop and takes the second back from everyone (`SecondHarvest`).
- **Pickup is a request.** `PlayerData.CollectDrop` and `CollectResDrop` on a joiner become a
  `DropPickupRequest`. The guest sends one request per drop while waiting for the result
  and can retry if the reply times out. The host checks the drop,
  uses the room reported by the player's bag, credits at most the remaining count, and sends
  `DropPickupResult` to everyone in order with spawns and merges. Any overflow goes back on the ground.
  The player who receives ordinary items sees the game's pickup notice with the actual quantity
  added to their bag.
- **Merges.** The host reports the new counts when drops touch or when placement adds to a nearby
  stack. Guest placement preserves each new drop's ID. Queued drops keep their IDs until the
  area loads and the host can merge visible stacks.
- **Automatic cleanup.** The host runs the game's corpse expiration and crow collection.
  Guests apply the resulting removal or remaining stack size by ID. Any grave marker the
  expiry creates is shared with its original ID, and the crow nest uses the shared container
  update to show what was collected.
- **Join.** The host's [join snapshot](joining.md) includes drops on the ground and queued drops
  in unloaded areas. The guest clears the world copy's old drops before receiving the snapshot.
- **Tech points.** Red, green and blue ground rewards use the same shared drop IDs.
  Rewards from mirrored harvests and craft completions are skipped. When a guest
  earns a drop, the guest waits for the host to publish it before it can be collected.
  Previously saved colored orbs are converted to shared drops when the host loads
  the world. The game's resource cap applies to each color. The whole orb disappears
  on pickup and the balance gains only the points that fit. Keepers can attract
  orbs at the cap, and the orbs cannot physically push keepers.
- **Quest rewards.** The machine advancing the quest creates its shared ground
  rewards. Other players receive the drops and apply the quest update without
  issuing a second set. The starter gear system still grants each eligible player
  their own equipment.
- **Harvesting, crafting and fishing.** A harvest, catch, or collected craft is
  reserved for the player who finished or collected it. The harvest keeps that
  player through the delay before the native drops spawn. A guest's bag claims
  what fits. Excess items stay on the ground and become shared after 15 seconds.

## Files

[CoopDropSync.cs](../src/GK2Coop/CoopDropSync.cs); [CoopDropTrace.cs](../src/GK2Coop/CoopDropTrace.cs)
logs where a harvested item went (diagnostics only, with `DetailedLogs`).

## Messages

| Name | Direction |
| --- | --- |
| `GK2Coop.DropSpawn.v3` | any → host → others |
| `GK2Coop.DropPickupRequest.v2` | joiner → host |
| `GK2Coop.DropPickupResult.v2` | host → all |
| `GK2Coop.DropMerge.v1` | host → joiners |
| `GK2Coop.DropCleanup.v1` | host → joiners |

## Settings

`[Coop] ShareDrops` (true; forces `RemoteDeathDrops` off); `[Diagnostics] TraceDrops` (with
`DetailedLogs`).

## Tests

Regression runs `surveys`, `zombie-out`, `zombie-grab`, `mix`, `chaos`. Run
`tests/Verify-Reliability.ps1 -PlayerCount 2 -TechDropsOnly` for colored ground drops,
contested pickups, a mirrored mushroom harvest, and pickups at the shared point
cap. Set `GK2COOP_TEST_PERSONAL_TECH=1` for the separate test with personal balances.

The audit reproduced three stack count mismatches using sticks, stone, and marble.
On 0.66.114, both copies agreed after full absorption, partial absorption, and guest
placement. Two host placements and one guest placement in an unloaded area also
kept their original IDs and counts through a fresh world copy.
[Verification summary](verification/README.md),
[Verification summary](verification/README.md), and
[Verification summary](verification/README.md).

Version 0.66.115 also runs an item's native pickup expressions on the player who
received it. The expression gets the quantity that actually fit. The shared
inspiration system then sends that progress to the rest of the party. Two-copy
tests picked up looter keys and each of the three story tiers, then retried the
same pickup and checked the inspiration value on both copies.
[Verification summary](verification/README.md) and
[Verification summary](verification/README.md).


## Carried items

The native large-drop interaction for logs, corpses, and other carryable items
asks the host to grant the pickup. The result removes the ground copy and
preserves the item data for its new carrier. Player-state updates show the ordered
load on remote characters, including multiple logs. Pickups and put-downs use
reliable pose updates. Putting an item down restores the original drop ID at its
new location.

A zombie drop carries its native zombie record, including the item and its
equipment. Peers register it under the same ID as the body before adding the
drop. A player can pick up and place a zombie delivered by someone else.

Run `tests/Verify-Reliability.ps1 -PlayerCount 2 -GatherAndCraftOnly` to verify
contested pickups, log handoffs, and shared manual work in two game copies.
The `-HarvestOwnershipOnly` check runs with the host next to the guest while the
guest harvests berries and a ripe wheat plot. Each check compares the actual backpack counts.
The [rendered everyday checks](testing.md#everyday-animation-and-appearance)
verify bodies and stacked logs, and check that a reconnecting observer sees
only the original carrier.

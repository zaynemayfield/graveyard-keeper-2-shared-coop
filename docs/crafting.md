# Crafting

In co-op, opening a workshop or starting work away from a garden bed clears
the selected seed or fertilizer icon. After the host deducts the supplies for
a garden edit, the held icon shows the remaining amount and clears at zero.

Conveyor repairs that use the game's `SpawnConveyorWgoOnThis` expression share one host-run job. The party sees the recipe and work progress as soon as the job starts. The host deducts the ingredients from the player who started it. On completion, each guest applies the native machine replacement and connection setup. The new machine has the same derived GUID on every copy. Both authored carousels passed on separate PCs, with the players swapping who started and finished. [Verification summary](verification/README.md).

World-changing repair completions now keep the object's GUID when the native operation
replaces its definition. Otherwise every peer generated a different identity for the same
repaired object. The host journals repair completions for late joins and replays them through
the normal completion handler; an already changed object is not completed twice. This
operates on saved world data even when the host's character is in a different area.

Workbenches, anvils, ovens and kilns are shared stations run by the host. Crafts that change a
world object (repairs, cleared blockages, opened doors, grown crops) finish for everyone.
Conveyors run on the host.

The host runs native tree and bush growth and shares the exact replacement
variant and its next queued growth stage, including with guests in other areas.

## Zombie gardeners

The host runs planting jobs for zombie gardeners in the garden and vineyard. They
use their own seed cargo, and both players see the crops they plant. When the
host loads an existing save, empty beds with crop tablets recover any missing
planting orders. Each bed keeps its existing crop tablet and fertilizer.

## Shared work in progress

Manual grave jobs and ordinary manual world recipes use the existing host-run
craft queue. The host sends the current recipe and work ticks through the native
craft state. Each computer draws the game's own recipe icon and progress bars.
Nearby players with the required tool and mastery can put their work into the
same job, including after the player who started it walks away.

For shared jobs outside a crafting zone, the host checks and uses the acting
guest's bag alongside the job's own storage. The game normally gets the bag
from the worker attached to the job. The host can process a guest's action
without reserving that work spot.

A guest's start or queue request checks the station again so recently learned
recipes take effect on the host. On 0.66.114 the jeweler refused eight guest
starts on unzoned fixtures. On 0.66.115 all eight guest starts and four host
starts showed a shared job and cleared on both copies after the other player
worked it. [Verification summary](verification/README.md)
and [Verification summary](verification/README.md).

An ordinary production menu can also contain a one-time recipe with no item
output. On 0.66.116 learning the fairy recipe leaves the kitchen table's
shared queue active. A guest started the fairy recipe and the host finished
it. Both kitchen tiers also showed and cleared normal cooking jobs.
[Verification summary](verification/README.md)
and [Verification summary](verification/README.md).

A guest's ingredient selections travel with the craft request. The host checks
each selection against the corresponding recipe group, keeps the native quantity,
and recalculates the craft parameters with the guest's chosen ingredients. The
guest's burger with a gold onion now starts and charges that onion, one minced
meat and two bread. [Verification summary](verification/README.md)
and [Verification summary](verification/README.md).

Outputless manual repair jobs that open a path through native events use one
host-run job. The host pays and finishes it. Guests replay the opening events once
from the finished job. The basement mine, resurrection and storage door jobs were
started by the guest and finished by the host in the two-player fixtures.
[Verification summary](verification/README.md).

The host also applies player tool hits on harvestable world objects. A partially
worked object sends its remaining work to guests, who use the same segmented
bar. The existing world-death and drop sync distribute the result once.

Player-specific minigames and autopsy operations use their existing interactions.

## Production milestones

The host credits completed work to the party's shared totals. Sand and clay
count from their deposits or dedicated zombie stations. The boards track
counts wooden planks produced at a woodworking bench or circular saw.
Logging, mining, foraging, crop growth, and other eligible workshop output
have separate tracks. A ripe crop bed counts as one completed growing job.
Chest transfers, pickups, and copied multiplayer updates add no credit.

The bonus applies to native work ticks or elapsed production time and takes
effect as soon as the crew reaches the milestone. Fractional manual ticks
carry across hits and jobs during the session. Whole bonus ticks stop at the
end of the current job, even when the bonus is set to +500%. With zombie participation
enabled, their manual and timed production use the rate for the same track,
including dedicated diggers, miners and sawmill workers. Porter travel,
conveyor movement, combat, fishing, respawns, and item quantities use their
existing rules. [Production milestone settings](world-settings.md#production-milestones)

## Crafting stations

[CoopCraftSync.cs](../src/GK2Coop/CoopCraftSync.cs) covers the stations that open the game's craft
window (`WGODef.InteractionType.Craft`). A craft takes ingredients from the station, the chests
in the zone and the player, so two machines running one craft would each consume. Therefore:

- **Only the host runs these stations.** A joiner's add, remove and cancel become requests to
  the host (`CraftRequest`), sent after a fresh upload of the joiner's inventory
  (`CraftInventory`).
- The host queues the craft and remembers who ordered it. When it starts, the ingredients are
  taken as that player, and the joiner is told exactly what to remove (`CraftConsume`).
- Taking a finished product out of a station is a request too (`CraftInventoryTake` /
  `CraftInventoryTakeResult`).
- When a guest presses F to collect a completed timed recipe, the host
  checks the guest's range and the station's ready state. The host runs the
  native completion, publishes one batch of output and clears the job for
  the party. The guest can collect while the host is elsewhere.
- When **F Work** starts an existing timed batch, a guest's press asks the host to
  start the same queue entry. The ingredients still come from the person who queued
  the recipe and the station's shared supplies while the orderer is connected. If
  they disconnect before the batch starts, the player who starts it can use their
  own supplies and the station's shared supplies.
- Timed recipes that put fuel or flasks directly into the station's shared
  stock use the same queue and collection rules.
- Once a second the host sends every station whose state changed (`CraftState`, the game's
  `LazySerializer`), and joiners load it into their copy. A joiner does not advance these
  stations itself. On joining, the host sends all of them.
- Production station queues cover the standard craft window. Instant crafts
  (`skipQueue`) and specialized garden and autopsy operations have separate handling.
- A guest's explicit native `TryStartCraft` forwards a separate Start request. The host
  retains native force-start intent instead of merely queueing the recipe and losing
  its subsequent `TryContinueFromQueue(true)`. Ordinary Add remains a queue action.
  Continuing a queue passes its native optional Boolean argument explicitly.
- The guest's tool and mastery checks apply to both Start and Add to Queue.
  The host checks guest orders with the orderer's player data; requests rejected
  for worker qualifications never become orders run with the host's tools.
- Remote player worker assignments made during an action are cleared when that
  action returns. Starting a hosted world also clears stale player assignments
  from saved crafting stations, garden beds and study tables; zombies stay assigned.
- Installed only when `[Coop] ShareCrafting` is on at start.

## Alchemy workbench

The native Mix window submits the selected recipe and batch size to the host.
The host checks the bench, the mix and any attached boost, spends the starting
player's ingredients and the bench's flask stock, and publishes the native
craft state. Players near the bench can see the mix and finish the same job.
The player who finishes uses the usual craft output and discovery effects.

## Study table

The studying player's game runs the native study and displays its result. A
completed one-time study is sent through knowledge sync so it counts for the
party. Closing the study window releases its temporary worker assignment.

## Crafts that change the world

[CoopCraftEndSync.cs](../src/GK2Coop/CoopCraftEndSync.cs): a craft whose recipe replaces or
removes its object (`CraftDef.replaceWgoId`) ends in `WgoData.OnCraftEnd`. The machine where it
ends sends the object, what it was, and the recipe (`CraftEnd`); the host passes it on. A
receiver ends the same recipe on its copy (same replacement, same end scripts), unless its copy
has already changed. [Stable ids](world-objects.md) make the replacement the same object
everywhere. Host-run stations are left to `CoopCraftSync`.

## Conveyors

[CoopConveyorSync.cs](../src/GK2Coop/CoopConveyorSync.cs): `ConveyorSystem.CustomUpdate` runs only
on the host. Joiners skip their own conveyor ticks and see the results through the station and
chest syncs.

When a guest starts the tutorial armor recipe, the host sets up the game's
workshop worker and starts the conveyor. The host also resumes pending armor
jobs saved before the worker was set up.

After the basement factory is cleared and has enough power for its belts, the
host releases the conveyor pause left by the opening workshop.

## Messages

`GK2Coop.CraftRequest.v1`, `CraftState.v2`, `CraftInventory.v1`, `CraftInventoryTake.v1`,
`CraftInventoryTakeResult.v1`, `CraftConsume.v1`, `CraftEnd.v1`, and `HarvestWork.v1`.

## Settings

`[Coop] ShareCrafting` (true), `ShareFinishedWorldCrafts` (true).

## Tests

Regression runs `world` (crafting), `craftend`, `conveyor`.
Use `Verify-Reliability.ps1 -PlayerCount 2 -WorkProgressOnly` for work takeover.
Use `Verify-Reliability.ps1 -PlayerCount 2 -OvenAndFishingSleepOnly` to check starting
and collecting baked fish as a guest, including batches queued by the host, and
continuing a fishing cast during a host bed request.
The [0.66.64 work checks](testing.md#everyday-animation-and-appearance) also
verify the visible recipe, partial progress, the other player's takeover, and
the final yield in the two-player sawhorse test. The delayed three-player test
hands the same job from one guest to another.

On two physical PCs, the timed collection checks covered a brick kiln, a
bronze furnace, and a distillation station. the guest collected the kiln and
furnace output while the host was elsewhere. The host collected a
distillation batch started by the guest. Both players saw each finished job
clear. A second collection left the output totals unchanged.
[Verification summary](verification/README.md),
[Verification summary](verification/README.md),
and [Verification summary](verification/README.md).

The charged alchemy workbench uses the native Mix window and its own shared
completion path. The reverse handoff check saw the recipe clear on both PCs,
with the three produced powder split between the two inventories.
[Verification summary](verification/README.md).

The kitchen table repair exercised the shared work and replacement path
on two physical PCs. the guest saw the progress from the host’s first swing
and finished the repair. Both copies kept the original object ID and
offered the same Fairy recipe on the repaired table.
[Verification summary](verification/README.md).

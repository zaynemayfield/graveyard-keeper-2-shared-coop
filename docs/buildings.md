# Buildings

What one player builds or removes in build mode appears or disappears for everyone.

## How it works

- Placing a building (`WgoBuildPointer.TryDoBuildAction`) creates a world object on the
  builder's machine only. The builder sends the new object whole (`Build`, the game's save
  serializer), after the building's own after-build expressions ran, including any workbench
  it extends.
- The receiver adds it through `WorldData.AddWgoData`, which spawns its view when the scene is
  loaded. The object keeps its id everywhere, so later crafts, repairs and deaths on it line up.
- Removing a building immediately (`RemovePointer.ConfirmSelection` → `Wgo.DoBuildRemove`)
  sends the removed object's id. Deconstruction jobs use the usual craft completion path.
- Buildings with authored scoring areas, including graveyard modules, share the
  same area when placed. Removal clears the matching area. The native module
  counter changes once with the area, keeping the build allowance and rating in sync.
- Barracks fortifications use the native military base builder. Sharing the
  building also updates the barracks rating and the roster used to bring
  those defenses into a fight. Removing the building clears it from that roster.
- Conveyor placement shares every piece the builder creates, including
  attached belt cells. The receiver restores the native connector directions
  and slots before registering the pieces with its conveyor system.
- Materials are taken from the builder's own inventory; dropped contents are
  [shared drops](drops.md). The host passes every change on and keeps a journal of the session's
  changes, cleared when its session ends.
- Stationary upgrades that replace one object or spawn one at a fixed world point
  are purchased on the host through the inventory receipt path. This covers the
  kitchen table and oven, millstone, sawmill, conveyor storage and other builder
  entries that follow the same pattern. The host verifies the cost and publishes
  the changed object or the new placement.
- The morgue crematorium uses the same purchase path. The first tier appears
  at its built-in location for the whole party. Upgrading it keeps the station's
  ID, so both copies use the same station and its current craft state.
- In the 0.66.161 morgue check, all 13 regular placements appeared on both
  game copies. All 10 construction frames also became the same finished
  station on both copies, including the autopsy, embalming, and resurrection
  tables, the corpse pallets, and the chests.
- The church exterior and garden storage tiers run their native world upgrade
  after the host verifies and charges the purchase. The host journals the
  finished upgrade. Guests apply the matching replacement and its associated
  build points or conveyor links while keeping control of their characters.
- Graveyard fence and road upgrades also run through the shared purchase path.
  Both copies switch the same old and new world points and add the zone rating
  bonus once.
- Barracks, graveyard, garden, and vineyard expansions use the same host purchase
  path. The host shares the enabled and disabled build points, the purchase lock,
  and any matching building replacement or blueprint from the expansion. The
  graveyard inspiration advances once through the shared talent system.
- Town building signs use the same purchase and receipt path. The host runs
  the native construction once and shares the objects it adds or removes. The
  same transaction shares repaired houses, removed rubble and new scenery, with
  the same object IDs on all copies. Buildings and merchants retain their links
  when a guest rejoins.
- Quest-driven town repairs derive replacement scenery IDs from the
  original repair sign. The replacements use the sign's world scene, so hosts
  and guests apply the same repair when the quest advances across the party.
- Building desks without registered offers follow the game's empty-offer path
  in co-op. Interacting with one leaves player controls available.
- When hosting starts, a locked scripted upgrade with a still-valid original
  object or spawn point and no completed result becomes purchasable again.
- For host burials, the mod publishes the grave after digging, inserting a corpse,
  covering it, or installing decorations. The guest replaces the matching grave
  and the game recalculates its rating from the synchronized corpse and parts.
- Tagged objects placed by a shared scene use this path too. A replay reuses an
  object with the same definition, tag, and spawn location.
- [Test tools](diagnostics.md) place their test yard through this path.

## Files

[CoopBuildSync.cs](../src/GK2Coop/CoopBuildSync.cs),
[CoopStableIds.cs](../src/GK2Coop/CoopStableIds.cs),
[CoopConveyorPlacement.cs](../src/GK2Coop/CoopConveyorPlacement.cs) and
[CoopGraveSync.cs](../src/GK2Coop/CoopGraveSync.cs).

## Messages

`GK2Coop.Build.v8` relays builds, story object placements, part states and story
interaction markers from their owner through the host. The host also publishes
upgrades, graves and town scenery changes.
Purchases and cost receipts use `GK2Coop.Transfer.v2`.

## Settings

`[Coop] ShareBuilding` (true).

## Tests

Regression runs `build` (Full), `fightbuild`, `testtools`.
The `Verify-Reliability.ps1 -PlayerCount 2 -GraveOnly` check covers the blueprint,
dug, open, covered, and decorated grave and its native quality.

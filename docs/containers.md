# Chests

A chest, barrel or any other world container has one content for everyone.

## How it works

- **Joiners send what changed, not what is there.** A prefix on `Inventory.AddItemToInventory`,
  `AddItemsToInventory`, `RemoveItemById` and `Clear` records the contents; the postfix sends
  the difference (`ContainerDelta`, `itemId:+n;itemId:-m`). Whole contents were
  last-writer-wins and lost one of two edits made at once.
- **The host's contents are the truth.** The host applies a delta on top of its current
  contents and sends the result to everyone (`ContainerState`, `itemId x count` per stack, with
  a revision number per container). Joiners ignore an older revision. A delta the host cannot
  apply (items no longer there) is answered with the host's contents.
- **Rich containers** hold items with their own state: a body with organs, a worn tool, nested
  items. "id x count" cannot carry those, so the whole contents travel in the game's own
  serialized form (`ContainerRich`, at most 512 KB), and the last change wins. Containers with
  more than 40 stacks or a list longer than 480 characters are also sent whole.
  The host sends the current body in each [grave or autopsy table](work-lock.md)
  after it processes a corpse move or autopsy job.
- **Naming a container.** By the unique id of the world object that owns it, the same on every
  machine. The mod indexes inventories when the world's objects change and updates nested items
  when their container changes. Temporary crafting inventories can be checked without scanning
  the world. A change to the joiner's own backpack goes to [player profiles](player-profiles.md).
- **Linked access points.** Upper and lower conveyor access points can expose the same stock.
  The original container retains the stock ID. The host accepts a transfer when the guest is
  close to the original container or to a native access point for the same inventory in their scene.
- **Join.** The host's [join snapshot](joining.md) sends every container changed this session.
  Guests apply the complete set of host stacks together, even if their copy still has older
  size or stack settings. Local restrictions still apply to ordinary deposits and withdrawals.

## Files

[CoopContainerSync.cs](../src/GK2Coop/CoopContainerSync.cs).

## Messages

| Name | Direction |
| --- | --- |
| `GK2Coop.ContainerDelta.v3` | joiner → host |
| `GK2Coop.ContainerState.v3` | host → all |
| `GK2Coop.ContainerRich.v1` | any → host → others |

## Settings

`[Coop] ShareContainers` (true).

## Morgue capacity

On a hosted save with regular corpse deliveries unlocked, Shared Co-op checks the morgue count
once while the host has control and is the only connected player. It checks bodies on pallets,
tables, in open graves, on the ground, and in the host's and saved guests' carried items. Finished
graves, cremators already processing a body, and bodies discarded in the river have already freed
their slots. The recount corrects an inflated count and leaves the bodies in place. Guests receive
the host's count when they join and the next world save keeps the correction.

## Limits

- Native inventory-window moves use `CoopTransfers`: the host approves withdrawals before
  an item reaches the guest's bag. Deposits reserve offered items and refund anything the
  destination cannot accept. Concurrent clicks on the final item grant it only once.
  Receipts are idempotent; committed bags are stored in profiles before acknowledgement.
  Older profile uploads cannot undo a committed transfer.
- Mods that mutate inventories directly can bypass the native move handler. The inherited
  delta/rich-snapshot paths still handle those changes; they are not a transactional API.
- Nested organ inventories retain the native handler. Players can have the same
  autopsy table or grave open. The host validates each move against the current
  body and destination, and windows refresh when the host accepts the change.
  Other rich containers still use the latest snapshot.

Direct item giving is in the native inventory context menu. Select a nearby player and a
quantity. The host checks the eight-unit distance, current scene, quantity and destination
capacity. Quest/protected items cannot be given. Each bag keeps a transfer revision across
reconnects. Acknowledgements carry the actual resulting bag. If capacity changed during
delivery, only the host creates the overflow drop, after committing that bag. Incoming gifts
also preserve any separately reserved outgoing items. Native item actions briefly wait while
a transfer is pending. After twelve seconds the guest asks for the outcome. The host
replays a receipt when it has one, or records a cancellation before letting the guest
restore its reserved items. If the host has started an operation, it must settle the
recorded result before the inventory can unlock. F9 includes pending transfers and receipts.

## Tests

Regression runs `surveys`, `mix`, `chaos`; `tests/vm/Verify-VmCoop.ps1` (chest edits both ways
across a real network).

For the morgue, load private copies of affected saves with an empty and a near-full morgue. Check
the corrected count on both peers and after saving and rejoining. Use `morgue-delivery|run` on
the isolated host to exercise the native delivery, then compare the count and pallet body IDs
on both peers with `morgue-delivery|status`.

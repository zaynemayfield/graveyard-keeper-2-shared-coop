# Vendors

Each vendor's stock, cash and weekly budget follow its trades. The party's
money follows the host's [shared resource pool setting](knowledge.md#action-gems).

## How it works

- Opening a shop requests a reservation from the host. A guest receives the latest stock and
  cash before the native trade window opens. The same shop serves one player at a time.
  Players can trade at different shops simultaneously.
- A successful native deal sends the committed shop state to the host, which keeps the
  warehouse orders and sends the resulting state to the party.
- Existing saves restore the game's ability to expand a vendor's stock when it buys a new
  item. The vendor still needs enough cash and a valid deal.
- Closing the window cancels any unpaid basket before releasing the reservation. A disconnect
  also releases the reservation. The host applies any deferred daily restocks on release.
- **Shop stock and cash per guest** raises eligible stock targets and pays extra income
  after restocking. At 100%, each guest adds one normal day's income. Players can spend
  that purse through normal trades until the next daily restock.
- Either player can select an order on the warehouse board. The host checks the order and
  slot, and runs the game's normal order fulfillment when an order is selected or a guest
  stocks a pallet. Everyone sees the same slot and remaining items.
- Claiming a finished order clears the slot and credits the town once. Rejoining restores
  the host's open orders, delivered counts, and reward state.

## Files

[CoopVendorSync.cs](../src/GK2Coop/CoopVendorSync.cs) and
[CoopVendorOrders.cs](../src/GK2Coop/CoopVendorOrders.cs).

## Messages

`GK2Coop.Vendor.v2` carries shop reservations, deal commits, and stock updates.
`GK2Coop.VendorOrders.v1` carries order selection and reward requests and the host's board state.

## Settings

`[Coop] ShareVendors` (true).

## Tests

The `vendor` regression tests the last item with either player buying. It also covers
different shops staying available and canceled baskets returning their stock.
[Verification summary](verification/README.md).

`tests/Verify-Reliability.ps1 -PlayerCount 2 -ShopIncomeOnly` checks Herm's daily
income with scaling off and on, a restock deferred until the shop closes, and a
guest sale using the replenished cash.

The vendor capacity regression uses a disposable copy of the affected save. The host
sells a burial certificate to Januarius and the guest sells 50 wheat to Herm. Both copies
check the stock, payment, and cash after the sale.

In the physical two-PC campaign, the host crafted the iron crate and the guest carried it to the
warehouse pallet. the guest then picked the iron order on the original board, and both PCs saw the
same order finish and the pallet empty. the guest claimed the reward, both PCs gained 20 happiness,
and the host could no longer claim that order.
[Verification summary](verification/README.md),
[Verification summary](verification/README.md),
and [Verification summary](verification/README.md).

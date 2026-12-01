# Host world settings

Open **Co-op → Host a game → World settings** for defaults. In a hosted game,
open **Pause → Co-op → World → World settings** to edit that world's values. Guests can
read them under **World rules**. The middle value button resets that setting to
**Default**. Use **Back** beside the tabs to leave World Settings. Time entries use the in-game clock.

- **Resources.** Fish capacity is per species per fishing spot. The refill amount
  limits how much is added each time, up to capacity. The default refill amount
  fills to capacity when a custom timer or capacity is in use. The host settles
  competing catches and creates the winning pickup. Ordinary outdoor mushrooms,
  berries, forage flowers, trees, stone, and clay can have their own regrowth
  delays. Trees and stone inside building zones stay clear. Four existing starter
  iron sites can return after both native mining stages are exhausted. Each setting has a single
  row for the name, minus, value and plus. Returning to the starting value restores **Default**.
  When fish stock or refill timing varies, the first step uses the most common native game value.
  The starter iron count starts from the game's base drop, while **Default** also applies the mining perk.
  When there is no single native regrowth timer, **+** sets a one-day override and **-** returns it
  to **Default**. Gathering yield starts at 100% and increases in 25-point steps.
- **Pacing.** The default is 100% for all four settings. Crop growth, timed crafting,
  and work energy change in 25-point steps. Manual crafting changes in 100-point
  steps because the game counts whole work ticks. These recipe controls apply to
  ordinary item recipes. The work energy setting applies to harvesting and crafting.
- **Party.** Guest teleport controls the manual **Go to** action in **Pause → Co-op**.
  Both players must be free of cutscenes, combat, and sleep. The economy row shows
  the current sharing mode. Separate balances are coming soon. Sleep, story advancement,
  and tutorial skip are on **Host a game**. Existing saves keep any per-world rest
  or story override set in an earlier version.
- **Player.** Set the base backpack size from 1 to 80 slots. The base game starts
  with 20 and its own inventory bonuses still apply. When changing to a smaller
  bag, players keep the slots they already occupy until those slots empty.
  **Item stack limits** has a searchable, scrollable catalog with 20 items per
  page. Use **<** and **>** to change pages. Select a stackable item to open its
  editor underneath, then select it again to collapse it. **Apply** saves a limit
  from 1 to 9,999 and **Default** restores the native limit. Equipment,
  bags, quest items, and carry items keep their native limits. A stack already
  above a new limit keeps its items and stops accepting more.
  **Shift-to-run speed** is off by default. Enable it and choose a speed up
  to 300%, then hold either Shift key while moving.

World settings and pending regrowth are saved alongside the host's co-op profile
data under `GK2Coop/world-rules`. The base game's **Save world** action still
saves the world itself. A resource already scheduled to return can finish its
timer after the host switches that resource category back to **Default**.

Two-process regression:
`tests/Verify-Reliability.ps1 -PlayerCount 2 -WorldSettingsOnly`.
Backpack, stack limits, and sprint regression:
`tests/Verify-Reliability.ps1 -PlayerCount 2 -InventoryRulesOnly`.

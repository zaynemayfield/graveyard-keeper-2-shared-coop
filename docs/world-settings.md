# Host world settings

Open **Co-op → Host a game → World settings** for defaults. In a hosted game,
open **Pause → Co-op → World → World settings** to edit that world's values. Guests can
read them under **World rules**. Select the displayed value to open the editor.
Type a whole number and choose **Apply**, or choose **Default** in the editor to
restore the game's setting. The **−** and **+** buttons still adjust by preset
steps. Numeric defaults show the value in parentheses, such as
**Default (100%)** for pacing and **Default (20)** for backpack slots. Resource
counts and intervals with a starting value show the number used by the editor.
Regrowth with no fixed timer shows **Default (varies)**. Use **Back** beside the
tabs to leave World Settings. Resource settings in hours and days use the in-game clock.

On a headless server, an operator with the WorldSettings permission can change live rules in the same menu.
The owner can pin individual options and item stack limits in the `[World]` entries of `GK2Server.cfg`.
[Headless server settings](headless-server.md#world-settings)

- **Resources.** Fish capacity is per species per fishing spot. The refill amount
  limits how much is added each time, up to capacity. The default refill amount
  fills to capacity when a custom timer or capacity is in use. The host settles
  competing catches and creates the winning pickup. Ordinary outdoor mushrooms,
  berries, forage flowers, trees, stone, and clay can have their own regrowth
  delays. Trees and stone inside building zones stay clear. Four existing starter
  iron sites can return after both native mining stages are exhausted. Each setting has a single
  row for the name, minus, value and plus. Stepping back to the starting value restores **Default**.
  When fish stock or refill timing varies, the first step uses the most common native game value.
  The starter iron count starts from the game's base drop, while **Default** also applies the mining perk.
  When there is no single native regrowth timer, **+** sets a one-day override and **-** returns it
  to **Default**. Gathering yield starts at 100% and increases in 25-point steps.
  **Beehive refill interval (minutes)** controls built Vineyard hives. The default
  is eight minutes at normal game speed. Choose 1–60 minutes. The new rate applies
  to refills already in progress and keeps the progress they have made.
- **Pacing.** The default is 100% for all four settings. Crop growth, timed crafting,
  and work energy change in 25-point steps. Manual crafting changes in 100-point
  steps because the game counts whole work ticks. These recipe controls apply to
  ordinary item recipes. The work energy setting applies to harvesting and crafting.
- **Party.** Guest teleport controls the manual **Go to** action in **Pause → Co-op**.
  Both players must be free of cutscenes, combat, and sleep. The economy row shows
  the current sharing mode. Set **Who can advance the story?** to **Leader Only**
  or **Anyone**. New installations default to **Leader Only**. Existing saves keep
  their saved story rule and can change it here. Sleep and tutorial skip are on
  **Host a game**.
  **Quest turn-in increase per extra player** is **Off** by default. Choose
  **25%**, **50%**, **75%**, or **100%** to raise the item cost of 30 audited
  hand-ins. One player pays from their own bag and everyone gets quest progress.
  If the player count or setting changes while a price is open, reopen the
  dialogue to see the new amount. [Quest hand-ins](quests.md#world-setting)
- **Player.** Set the base backpack size from 1 to 80 slots. The base game starts
  with 20 and its own inventory bonuses still apply. When changing to a smaller
  bag, players keep the slots they already occupy until those slots empty.
  **Item stack limits** has a searchable, scrollable catalog with 20 items per
  page. Choose a **Stack multiplier** from **2×** through **10×**, then choose
  **Apply to all**. This replaces editable limits with a multiple of each item's
  game default. To give every editable item the same limit, enter a **Fixed stack
  limit** from 1 to 9,999 and choose **Apply amount to all**. Both actions include
  items outside the current search. Overrides cap at 9,999. Items pinned in the
  server config keep their configured limits.
  Use **<** and **>** to change pages. Select a stackable item to open its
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

### Crew options

Open **Pause → Co-op → World → World settings → Party** to find the crew
options. Each starts Off and can be set independently. Guests can check their
current values in **World rules**. Dedicated server owners can set or pin
these values in the `[World]` section.

| Rule | Effect when enabled |
| --- | --- |
| **Help with active work** | Each keeper working an ordinary manual craft adds their own tool ticks and spends their own energy. Two keepers with equal tools and mastery can put about twice as much work into the same batch per work cycle. |
| **Town orders for the crew** | Open **Pause → Co-op → Crew** to start a repeatable town order. The required quantities use the party size at acceptance. Each keeper can deliver some goods from their bag. A completed order grants town happiness once and the next opens on a new day. |
| **Shop stock and cash per guest** | Choose 25%, 50%, 75%, or 100%. Enter 0 or choose **Default (Off)** to turn scaling off. Eligible seeds, bait, and staples have a higher stock target. Each vendor receives the same percentage of extra daily income per guest after the bank restocks the shop. |
| **Battle difficulty by participants** | Guests can join or stay behind for later Sewer Arena rounds. Every keeper after the first adds 25% enemy health. The count is fixed when the waves start. |
| **Extra morgue deliveries** | A normal Donkey visit after the opening quest can bring one more body per extra player, up to the room's available capacity. |
| **Meals for the crew** | At the keeper's home or a battle camp, open **Crew** to serve bread from your bag. Each keeper can take one serving per day at that site for 25% of their maximum energy. |
| **Crew achievements** | The **Crew** menu shows progress and personal credit for shared workshop batches, crew orders, and crew meals. |
| **Achievement gameplay rewards** | The first crew unlock of each achievement awards one point of town happiness when this setting and achievement tracking are enabled. |

### Production milestones

Under **World settings → Pacing → Production milestones**, enable **Track
production milestones** to show the crew's progress. **Production speed
bonuses** applies the earned rates. **Include zombie workers** lets zombie
production count and use the same earned rates. All three switches start off.

Set any of the rates from 0% to +500%. Select a percentage to enter an exact
value or restore its default. Each track uses the percentage for its highest
reached milestone.

| Units | Default bonus |
| --- | --- |
| 25 | +5% |
| 100 | +10% |
| 250 | +15% |
| 500 | +20% |
| 1,000 | +25% |

At +500%, work advances six times as fast at default pacing. The bonus
multiplies the existing crafting or crop pacing setting where applicable.
A multiplayer world saves its totals and settings separately from other
worlds. Guests can view their world's active rates in the Crew menu.

### Crew achievements

- **Many Hands** goes to the keepers who put work ticks into the same ordinary
  manual production batch before it finishes. **Help with active work** lets
  them contribute at the same time. They can also take turns on the same batch.
- **Everybody Pitched In** goes to the contributors when a crew order is
  filled by at least two keepers. Enable **Town orders for the crew** to make
  those orders available.
- **The Crew’s Table** goes to keepers who take a serving at a shared meal.
  Two keepers qualify at a table set for two. A larger table needs at least
  three. Enable **Meals for the crew** to serve a meal.

The world save records personal credits and the crew's first unlocks.
Progress on an unfinished workshop batch is tracked for the current session.
Track achievements with rewards off for recognition alone. Turning rewards
on applies to future crew unlocks. A keeper who joins later can earn personal
credit by contributing to another qualifying batch, order, or meal.

Two-process regression:
`tests/Verify-Reliability.ps1 -PlayerCount 2 -WorldSettingsOnly`.
Backpack, stack limits, and sprint regression:
`tests/Verify-Reliability.ps1 -PlayerCount 2 -InventoryRulesOnly`.

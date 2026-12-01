# Host world settings

Open **Co-op → Host a game → World settings** for defaults. In a hosted game,
open **Pause → Co-op → World settings** to edit that world's values. Guests can
read them under **World rules**. The middle value button resets that setting to
**Default**. Time entries use the in-game clock.

- **Resources.** Fish capacity is per species per fishing spot. The refill amount
  limits how much is added each time, up to capacity. The default refill amount
  fills to capacity when a custom timer or capacity is in use. The host settles
  competing catches and creates the winning pickup. Ordinary outdoor mushrooms,
  berries, forage flowers, trees, stone, and clay can have their own regrowth
  delays. Trees and stone inside building zones stay clear. Four existing starter
  iron sites can return after both native mining stages are exhausted.
- **Pacing.** Crop growth affects the growing stage after planting. Timed and
  manual production controls apply to ordinary item recipes. The work energy
  setting applies to player harvesting and crafting.
- **Party.** Choose who starts shared rest, who advances the story, whether guests
  can teleport to teammates, and whether to share money and tech points. Economy
  changes apply the next time the world is hosted. Tutorial skip applies when
  creating a world.
- **Player.** Set the base backpack size from 1 to 80 slots. The base game starts
  with 20 and its own inventory bonuses still apply. When changing to a smaller
  bag, players keep the slots they already occupy until those slots empty.
  **Item stack limits** has a searchable, scrollable catalog with 20 items per
  page. Select a stackable item to give it a limit from 1 to 9,999. Equipment,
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

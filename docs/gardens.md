# Gardens

Garden beds and vineyard plots share the host's crop, fertilizer slots, planting work,
growth, and harvest. Players can fertilize a plot, plant it, and take turns doing its
planting work.

- The host accepts seed and fertilizer edits against the current bed. If two players
  choose different seeds for the same bed, the first successful edit spends supplies.
  A fertilizer replacement applies only if the selected slot still matches the one
  the player selected.
- The host runs the game's crop growth and uses the native yield. Guests see the
  same crop and harvest through the shared drop system.
- Native fertilizer effects and slot assignments stay with the bed after harvesting.
- A guest joining through the co-op menu receives the current farm in the host's
  world copy.

`[Coop] SharePlanting` defaults to true.

`GK2Coop.GardenPlant.v3` carries plot edit requests to the host and authoritative
plot changes back to the guests. Planting progress uses the shared crafting messages.

Run `tests/Verify-Reliability.ps1 -PlayerCount 2 -FarmingOnly` for two-process
fertilizer, planting, growth, harvesting, and reconnect checks.

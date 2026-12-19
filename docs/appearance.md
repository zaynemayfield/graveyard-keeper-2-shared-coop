# Appearance

The player's armor view follows the same keeper across the host and guests. The remote
model uses its own armor palette, preserves the player's face in the no-helmet version,
and restores their usual palette when armor view ends. Drawing this model leaves the
viewer’s own appearance and equipment alone.

Each player is drawn with their own look on everyone's screen. F11 opens the game's character
customization during a session; the others see the new look.

## How it works

- The game draws a player from `PlayerData.customization` through helpers that know only the
  local player, so every remote player looked like whoever was watching.
- Confirming customization publishes the player's complete look immediately using the game's
  `LazySerializer`. The host passes joiners' looks on and sends the current looks to each newcomer.
  Closing a preview clears its callback, so it cannot carry over to the next edit.
- Every machine draws each remote body with that player's preset and colour palette. A new body,
  room change or replacement of its skin preset triggers a redraw. An unavailable renderer
  retries with increasing delays up to eight seconds between attempts.
- A redraw uses the atlas name for a keeper sprite that has already been replaced by a
  runtime copy. This keeps arms and the rest of the outfit visible on subsequent redraws.
- A returning joiner's look is part of their [profile](player-profiles.md).

## Files

[CoopAppearanceSync.cs](../src/GK2Coop/CoopAppearanceSync.cs).

## Messages

`GK2Coop.Appearance.v1`.

## Settings

`[Coop] ShareAppearance` (true), `[UI] ChangeLookKey` (F11). `[Fixes] RemoteBodyAppearance`
(false) is an older fix that re-applies the standard look to remote bodies.

## Tests

Regression run `rejoin` (Full). The rendered everyday action checks compare the hair style and
rendered palette, capture the acting keeper and the observer, and check both roles and guest to guest.
The delayed three-player test verifies that a returning guest draws the other
guest's latest hairstyle and color after copying the world again.
The two-player arms check redraws both keepers with and without armor and verifies that
the observers still see the correct arm sprites.
[0.66.64 evidence](testing.md#everyday-animation-and-appearance).

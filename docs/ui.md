# Menus, HUD, controller and translations

Version 0.66.8 adds Export diagnostics to Pause > Co-op for every player and a
host-only Host recovery page. The page lists observed connections, the scene
controller, world-copy transfer progress and pending item, battle and rest waits.
It uses the existing viewing-release and return-home actions. See
[diagnostics](diagnostics.md) for report contents and the limits of loading status.

Version 0.66.7 adds party icons and names to the native world map. Their coordinates use
the game's projection outdoors and its world-zone anchors indoors. Departed/stale players
are hidden. Pause > Co-op has Go to, host-only Bring here and Unstuck: return home.
The host's `AllowPlayerTeleport` setting controls guest travel. Travel is unavailable while
either participant is in a scene, a fight or sleep. Denied requests show an in-game reason.
Right-click inventory items to give a chosen quantity to a nearby player; quest/protected
items stay with their owner. Transfer notices and these controls follow the game language.

The Co-op menu on the main menu, the status panel and name tags in the game, a Co-op entry in
the pause menu, full controller support, and every text in the game's eleven languages.

## Co-op menu

[CoopMenu.cs](../src/GK2Coop/CoopMenu.cs). The main menu's **Co-op** button opens a centered window
that spans 75% of the view. **Host a game** and **Join a game** stay visible side by side at the top
and highlight the selected tab. The Host tab offers a shared-rest rule, the opening tutorial
toggle, the story advancement rule and a 2–8 player limit. Choose **Steam** or **LAN**, then
select **Host New Game** to start a new world, **Continue Hosted Game** to resume the last
world this installation hosted, or **Host Saved Game** to pick an existing save. Hosting opens
when the world is ready.
For LAN, the menu displays the local IP addresses and port guests can use. The session listens
on all IPv4 adapters. The connection preferences are written to the settings
(`[Network] Address`, `Port`, `Transport`, `MaxPlayers`, `NightPasses`), which the
plugin acts on (see [architecture](README.md#architecture)). Guests can select a Steam friend or
open **Join by LAN** to enter the host's IP address and port or fill them from a recent address.
Both paths copy and load the host's world. [CoopProgressWindow.cs](../src/GK2Coop/CoopProgressWindow.cs)
shows the progress.

## In the game

- **Status panel and name tags.** [CoopHud.cs](../src/GK2Coop/CoopHud.cs): F6 status, F7 name tags.
  Name tags sit over the drawn head and are left out for players in another scene.
- **Notices.** [CoopStatus.cs](../src/GK2Coop/CoopStatus.cs): `Announce` shows a short notice;
  `Set` sets the session status shown in the panel and the join window.
- **Pause > Co-op.** [CoopPauseEntry.cs](../src/GK2Coop/CoopPauseEntry.cs) includes Messages,
  invitations, appearance, status and name tags, and test tools on test copies. The footer shows
  the last world save time and the mod version. A controller can reach the F-key actions here.
- **Host controls.** This menu shows the last world save to everyone. The host can
  use **Save world**, **Save and quit**, **Host recovery**, and **World settings**.
  Guests can read the active settings under **World rules**.
- **Sleep status.** The HUD and bed panel report how many players are asleep, who
  is still awake and whose energy is still filling during rest.

## The game's look

[GameUi.cs](../src/GK2Coop/GameUi.cs) copies the game's own window frame, buttons, fonts and input
field from the live game (as the game's Workshop window does), so the mod's screens look and
react like the game's. When the parts cannot be found (a game update renamed them),
`GameUi.Ready` stays false and every screen draws its plain IMGUI fallback.
`[UI] GameStyle = false` forces the plain look.

## Controller

[CoopInput.cs](../src/GK2Coop/CoopInput.cs) reads the game's own input (`LazyInput` over Rewired):
whether a controller is in use, a button read through every game key bound to it, hiding buttons
from the game while a mod screen uses them, and the game's button icons.
[CoopKeyboard.cs](../src/GK2Coop/CoopKeyboard.cs) is an on-screen keyboard where Steam offers none.

## Translations

[CoopText.cs](../src/GK2Coop/CoopText.cs) (class `L`). Every player-facing sentence is English in the
code and is the key: `L.T("text")`, `L.F("text {0}", value)`, or `L.Key("text")` to mark a key
looked up later. A missing translation shows English. The language follows the game's own
setting. Tables: `CoopText.<lang>.cs`, generated from [tests/translations.py](../tests/translations.py)
by `python tests/Generate-Translations.py`, except German, kept by hand in `CoopText.de.cs`.
`python tests/Check-Translations.py` checks every text has every language with the same
placeholders. Developer-only screens (F8, test tools) stay English.

## Keys and settings

`[UI] ShowCoopMenu` (true), `GameStyle` (true), `ShowSessionStatus` (true), `SessionStatusKey`
(F6), `ShowNameTags` (true), `NameTagKey` (F7), `InviteKey` (F10), `ChangeLookKey` (F11),
`ChatKey` (T), `OverlayKey` (F8, [diagnostics](diagnostics.md)); `[Coop] RecentAddresses`.

**Control help** (F5 or Pause → Co-op) reports the current input lock. It also shows a brief hint for recognized movement, interaction, and work refusals. Press F5 again or click the action to release an active sleep, work, or scene lock when a recovery is available. F9 includes the last detected reason.

## Tests

Regression runs `menu`, `plain`, `nav`, `pause`, `prompt`, `tabs`, `tagtrace`, `world` (HUD
look); `surveys` (every language, resolutions).

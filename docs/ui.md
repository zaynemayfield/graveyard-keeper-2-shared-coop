# Menus, HUD, controller and translations

**Help & Recovery** includes Export diagnostics for every player and a host-only
Host recovery page. The page lists observed connections, the scene
controller, world-copy transfer progress and pending item, battle and rest waits.
It uses the existing viewing-release and return-home actions. See
[diagnostics](diagnostics.md) for report contents and the limits of loading status.

Version 0.66.7 adds party icons and names to the native world map. Their coordinates use
the game's projection outdoors and its world-zone anchors indoors. Departed/stale players
are hidden. **Pause → Co-op → Party** has Go to and host-only Bring here.
**Help & Recovery** has Unstuck: return home.
The host's `AllowPlayerTeleport` setting controls guest travel. Travel is unavailable while
either participant is in a scene, a fight or sleep. Denied requests show an in-game reason.
Right-click inventory items to give a chosen quantity to a nearby player; quest/protected
items stay with their owner. Transfer notices and these controls follow the game language.

To clear out spare rusty equipment, right-click it in your backpack and choose **Destroy**.
The action is available when your backpack or tool belt holds another piece of the same kind.

The Co-op menu on the main menu, the status panel and name tags in the game, a Co-op entry in
the pause menu, full controller support, and every text in the game's eleven languages.

## Co-op menu

Click the **X** in the top-right corner of a co-op window to close it from any page.
Use **Back** to move up one level in a submenu. The connection window's **X** cancels
the join while **Cancel** is available.

[CoopMenu.cs](../src/GK2Coop/CoopMenu.cs). The main menu's **Co-op** button opens a centered window
that spans 75% of the view. **Host a game** and **Join a game** stay visible side by side at the top
and highlight the selected tab. The Host tab offers a shared-rest rule, the opening tutorial
toggle, the story advancement rule and a 2–8 player limit. Choose **Steam** or **LAN**, then
select **Host New Game** to start a new world, **Continue Hosted Game** to resume the last
world this installation hosted, or **Host Saved Game** to pick an existing save. Hosting opens
when the world is ready. Existing saves keep their saved rest and story overrides.
For LAN, the menu shows the IP addresses and port guests can use. If `[Network] ListenAddress`
is set to a specific interface, the menu shows that address. The connection preferences are
written to the settings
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
- **Pause → Co-op.** [CoopPauseEntry.cs](../src/GK2Coop/CoopPauseEntry.cs) puts the option to watch a player’s scene
  first when a scene is available. The regular order is **Messages**, **Party**, **World**
  for hosts or **World rules** for guests, **Appearance & HUD**, **Help & Recovery**, then **Close**.
  Each submenu has **Back**, and the footer shows the last save time and mod version.
- **Host controls.** This menu shows the last world save to everyone. The host can
  use **Save world**, **Save and quit**, and **World settings** under **World**, and **Host recovery**
  under **Help & Recovery**.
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

**F2** holds the work input for the job you're facing. Face a station with a manual recipe
queued, or an eligible harvest target, then tap **F2**. Tap it again to release, or move
away. Repeatable deposits such as sand and clay keep working through each refill.
The hold releases when a job runs out of work, a menu or scene takes control, or the game
loses focus. To change the shortcut, set `[UI] WorkHoldKey` in the mod config to an unused
key. Set it to `None` to disable it.

**Control Help** defaults to off (`[UI] ControlHelp`). Turn it on in **Pause → Co-op → Help & Recovery**
to see brief hints for blocked movement, interaction, and work. Choose **Open Control Help** or press
**F5** during play to inspect the current input lock. Use the displayed recovery action or press
F5 again when recovery is available. F9 includes the last detected reason.

## Tests

Regression runs `menu`, `plain`, `nav`, `pause`, `prompt`, `tabs`, `tagtrace`, `world` (HUD
look); `surveys` (every language, resolutions).

`tests/Verify-Reliability.ps1 -PlayerCount 2 -WorkHoldOnly` checks repeated crafting as host
and guest, repeatable sand and clay work, shared progress, item delivery, and cancellation by toggling off or moving.

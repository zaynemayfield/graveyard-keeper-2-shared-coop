# How the co-op mod works

These pages explain each feature of the mod: what it does, which files hold it, which network
messages it sends, which settings change it, what it cannot do yet, and which test run checks it.
Read [architecture](#architecture) first.

## Current coverage and open issues

**Experimental build 0.66.189 · protocol 116 · game 1.012.7**

[Installation](install.md) · [Windows headless server setup](headless-server.md) · [Public verification results](verification/README.md)

| Area | Shipped fixes and verification |
| --- | --- |
| Opening, joining and recovery | Hosting creates the first save, normal and skipped starts share starter gear, and group rest restores full energy and releases controls. During a join, the game discards movement packets received before the host record is ready. See [Joining](joining.md), [Sleep](time-and-weather.md), [Control help](ui.md#keys-and-settings), and [opening playthroughs](quest-checklist.md#two-player-opening-playthroughs). |
| Story, rewards and world state | Shared progress, prompts and NPC changes reach players who decline a replay. Scene viewers wait for arrival, follow the owner's choices and regroup, with recovery for orphaned controls. Guest-led burial, town access, the boat, Doctor, forest mine, factory and Resurrection passed in private two-player playthroughs. See [Scenes](scenes.md), [Quests](quests.md), and the [quest checklist](quest-checklist.md). |
| Shared work and host controls | Players see native progress bars and hand off eligible work, including repairs and autopsy. Town purchases share repaired houses and replacement scenery. The host resolves chest transfers and ground pickups. World settings control resource and fishing stock, pacing, inventory and sprint. See [Crafting](crafting.md), [Buildings](buildings.md), [Bodies and autopsy](work-lock.md), [Chests](containers.md), and [World settings](world-settings.md). |
| Combat, movement and appearance | The host owns fight results and damage. Two rendered copies verified attacks and hit reactions, everyday poses, carried bodies and stacked logs, and live hair changes. Three rendered copies verified guest-to-guest crafting and appearance, and a rejoin during a carry with 110 ms of extra delay each way. See [Fights](fights.md), [Player bodies](player-bodies.md), and [Testing](testing.md#everyday-animation-and-appearance). |

All 562 objectives have two-player completion evidence across fresh starts and prepared
saves. The last 24 follow existing game milestones. The last-item trade passed with
either player buying. After reproducing the first-sleep outhouse stall from a fresh
start, the patched retest from that saved world confirmed that the host could finish
the work alone and the returning guest received the completed objective.
[Quest checklist](quest-checklist.md) and [0.66.65 test evidence](testing.md#06665-quest-trading-and-first-wake-up-checks).

A guest can copy and rejoin over Ethernet using the host's Ethernet IPv4 as
the listen address. The campaign on separate PCs went from the original prison
start through the factory, final Sewer Arena, Palace and credits. It kept the
ending through Save and Quit, Continue, and a fresh Ethernet world copy. The run
used scripted controls, calendar advances, and supplied resources for some
prerequisites. The rendered delay tests used private copies on one PC.
[Two-PC join evidence](testing.md#06666-direct-join-on-separate-pcs) and
[campaign ending and rejoin](testing.md#ending-of-the-continuous-two-pc-campaign).

## Features

| Page | What players see |
| --- | --- |
| [Session and handshake](session.md) | Joining, leaving, version check, names, the shared clock |
| [Party rules and test history](party-coop.md) | Shared resources, party settings, and archived verification |
| [Joining: the world copy](joining.md) | A joiner plays in a copy of the host's world |
| [Steam](steam.md) | Hosting and joining over Steam, invites, the lobby |
| [Headless server preview](headless-server.md) | Windows setup, operator permissions, in-game controls, and backups |
| [Player profiles](player-profiles.md) | A joiner keeps their own inventory between sessions |
| [World objects](world-objects.md) | Cut trees, mined rocks and replaced objects are the same for everyone |
| [Drops](drops.md) | Items on the ground exist once; only one player picks each up |
| [Chests](containers.md) | One content per chest for everyone |
| [Crafting](crafting.md) | Shared work, F2, guest oven starts, handoffs, repairs and conveyors |
| [World settings](world-settings.md) | Resources, pacing, party rules, backpack size and bulk stack limits |
| [Gardens](gardens.md) | A planted seed grows for everyone |
| [Quests](quests.md) | Quest progress is shared |
| [Quest checklist](quest-checklist.md) | Two-player completion evidence and playthrough notes for 562 objectives |
| [Tech tree, recipes and gems](knowledge.md) | One tech tree; one pool of action gems |
| [World values](world-values.md) | Town rating, reputation, congregation, sermon readiness |
| [Vendors](vendors.md) | Shared trades, restocking and optional extra income per guest |
| [Buildings](buildings.md) | Build mode changes reach everyone |
| [Zombies](zombies.md) | Worker assignments, movement, point grants and shared talent purchases |
| [Sleep, time, pause and weather](time-and-weather.md) | Shared rest until full energy; one sky |
| [Story scenes and conversations](scenes.md) | Watch another player's scene; see their conversation |
| [Fights](fights.md) | The whole party can fight in the same arena |
| [Bodies and autopsy](work-lock.md) | Shared corpse moves, autopsy work and burial |
| [Chat](chat.md) | Text chat |
| [Appearance](appearance.md) | Each player is drawn with their own look |
| [Player bodies](player-bodies.md) | Other players' characters in your world |
| [Menus and HUD](ui.md) | The Co-op menu, status, name tags, controller support, translations |
| [Workshop updates](workshop-updates.md) | The mod updates itself from the Steam Workshop |
| [Diagnostics](diagnostics.md) | Logs, the profiler, the F8 window, test tools |
| [Testing](testing.md) | Offline checks and the live regression |
| [Build and release](build-and-release.md) | Build, version numbers, zip, Workshop folder |

## Architecture

**A BepInEx plugin inside the game.** [Plugin.cs](../src/GK2Coop/Plugin.cs) is the entry point.
`Awake` binds every setting, calls `Init(Logger)` on each `Coop*` class, sets its `Enabled` from
the settings and installs its Harmony patches. `Update` drives the per-frame parts;
`RunSecondTicks` runs the once-a-second `Tick` of each part, each at its own moment in the
second so they do not add up to one long frame.

**The game's own network code, finished by the mod.** Graveyard Keeper 2 ships an unfinished
co-op layer (`LazyNetwork`, Unity Netcode for GameObjects). The mod starts it, repairs it
([CoopPatches.cs](../src/GK2Coop/CoopPatches.cs), [CoopHostRelay.cs](../src/GK2Coop/CoopHostRelay.cs))
and moves player movement through it. Everything else the mod shares travels as Netcode
*named messages* called `GK2Coop.<Name>.v<N>`.

**A star around the host.** Joiners send only to the host. The host applies a joiner's message
and passes it on to the other joiners. A message handler therefore starts by checking its role
(`IsHost`) and, on a joiner, that the sender is the host (`NetworkManager.ServerClientId`).

**Who decides what:**

| State | Decided by |
| --- | --- |
| Clock, weather, the shared night | Host |
| Picking up and merging drops | Host |
| Chest contents | Host (joiners send what changed) |
| Crafting stations, zombies, conveyors | Host runs them |
| Corpse moves, fight control | Host |
| Action gem pool | Host (adds up everyone's changes) |
| Deaths, quests, tech tree, buildings, planting, finished crafts, vendors, looks, fight level stage | The player who acted; the host passes it on |
| World values | The host validates guest changes against the previous value and confirms the result |

**Reading and changing the game.** Most game access is by reflection: `Plugin.FindGameType`
finds a game type once, `CoopDiagnostics.GetMember` / `GetStatic` read a member (cached per
type). Harmony prefixes and postfixes hook the game's own methods. When a remote player's
action must run through the game's code, [CoopPlayerContext.cs](../src/GK2Coop/CoopPlayerContext.cs)
points the game's "the player" statics at that player for one synchronous call.

**One session start and end.** Hosting starts from the Co-op menu: it sets
`[Network] StartupMode = Host`; once the world is loaded and the player has control,
`Plugin.HostExistingWorld` starts the game's host. Joining copies the host's world first
([joining](joining.md)), opens it with the game's Continue, then connects
(`StartupMode = Connect`). [CoopLifecycle.cs](../src/GK2Coop/CoopLifecycle.cs) notices when a
session ends and runs every reset in one place.

**Settings.** Every setting with its description and default is in
[package/com.fabio.gk2coop.cfg](../package/com.fabio.gk2coop.cfg). In a game it lives in
`BepInEx\config\com.fabio.gk2coop.cfg`. Each feature page lists its own.

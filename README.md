# GK2 Shared Co-op

An open-source Windows mod for playing **Graveyard Keeper 2** with friends. One host runs the world, and up to seven friends can join. This community project builds on Fabio Unterholzer's original MIT-licensed co-op mod and Frederic Stadler's continuation. [Credits](CREDITS.md)

**Experimental release 0.66.165 · Game 1.012.7 · Protocol 108**

[Download 0.66.165](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/releases/tag/v0.66.165) · [Install and join](docs/install.md) · [Changelog](CHANGELOG.md) · [Report a bug](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/issues/new/choose)

## What you can do together

- Share story progress, watch another player's scenes, or decline a teleport and keep playing.
- Set personal cutscene preferences in **Co-op → Cutscenes**. Stay where you are or watch your own replay at your own pace.
- Start work at a station and let another player finish it. Share chests, ground drops, crops, fishing stock, vendors, zombies, and conveyors.
- Zombie gardeners plant crops for the whole party. Hosting an existing save restores missing planting jobs for empty beds with crop tablets.
- Fight the same battles. See other players' attacks, equipment, carried items, and appearance.
- Set party sleep rules, resource respawns, fishing stock, beehive refills, backpack size, item stack limits, and sprint speed from the host's world settings. Adjust stacks individually or apply a 2×–10× multiplier to editable items.

The host keeps the world save. Each player keeps their inventory, equipment, and appearance. Guests join by copying the host's world. Everyone uses the same game and mod versions.

## Install

1. Open the game's folder in Steam using **Manage → Browse local files**. Close the game before changing files.
2. Install **BepInEx 5 for Windows x64** if it is missing. Launch the game once and close it to initialize the loader. [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)
3. Extract the mod ZIP into the game folder. The DLL should be at `BepInEx/plugins/GK2SharedCoop/GK2Coop.dll`. Keep one co-op mod installed per game copy.
4. Launch the game and open **Co-op**. The host chooses **Host a game**, selects **Steam** or **LAN**, then starts a new world, continues the last hosted world, or chooses a save. Friends can join once the world is ready.

[Detailed setup, updates, uninstall, and troubleshooting](docs/install.md)

This release offers five optional production milestones with
configurable speed bonuses up to +500% for keepers and zombie workers. The
Windows Co-op main menu can configure, start, and manage a dedicated server.
During connection or world copy, **Cancel** returns to the join form with your
address and port still filled in. Dedicated server operators with **Give items**
can send items directly to a connected player's backpack. The **Story recovery**
permission allows operators to advance server dialogue, retry eligible active
quest steps, and regroup at a completed scene. Dedicated servers can designate
one guest to lead the story from **Server administration → Manage players**.
World Settings shows the value that a default restores, such as **Default (20)**
for the backpack. Story recovery can also check and hide stale quest
magnifying glasses for the party. In-game hosts can open **Co-op → World → Check quest markers**.
Teleporting or joining a shared scene ends an active fishing cast. Open
**Co-op → Crew → Contributions** for per-player work, assists, zombie production,
and session or all-time crew totals.
[Production milestone settings](docs/world-settings.md#production-milestones)
[Headless server setup and world settings](docs/headless-server.md)

## Verification and contributing

Two private PCs played through the campaign and rejoined after the credits. The gameplay catalog records **2,665 passes** and **53 references**, and the quest checklist has **562 objectives with two-player completion evidence**. The latest barricade fix used two rendered copies on one PC. Longer sessions on several physical PCs and Steam relay between separate accounts remain verification gaps. [Verification results](docs/verification/README.md)

[Contributing](CONTRIBUTING.md) · [Build from source](docs/build-and-release.md) · [Project documentation](docs/README.md) · [MIT license](LICENSE)

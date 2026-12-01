# GK2 Shared Co-op

An open-source Windows mod for playing **Graveyard Keeper 2** with friends. One host runs the world, and up to seven friends can join. This community project builds on Fabio Unterholzer's original MIT-licensed co-op mod and Frederic Stadler's continuation. [Credits](CREDITS.md)

**Current build 0.66.127 · Game 1.012.7 · Protocol 91**

[Download 0.66.127](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/releases/tag/v0.66.127) · [Install and join](docs/install.md) · [Changelog](CHANGELOG.md) · [Report a bug](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/issues/new/choose)

## What you can do together

- Share story progress, watch another player's scenes, or decline a teleport and keep playing.
- Start work at a station and let another player finish it. Share chests, ground drops, crops, fishing stock, vendors, zombies, and conveyors.
- Fight the same battles. See other players' attacks, equipment, carried items, and appearance.
- Set party sleep rules, resource respawns, fishing stock, backpack size, item stack limits, and sprint speed from the host's world settings.

The host keeps the world save. Each player keeps their inventory, equipment, and appearance. Guests join by copying the host's world. Everyone uses the same game and mod versions.

## Install

1. Open the game's folder in Steam using **Manage → Browse local files**. Close the game before changing files.
2. Install **BepInEx 5 for Windows x64** if it is missing. Launch the game once and close it to initialize the loader. [BepInEx 5.4.23.5](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)
3. Extract the mod ZIP into the game folder. The DLL should be at `BepInEx/plugins/GK2SharedCoop/GK2Coop.dll`. Keep one co-op mod installed per game copy.
4. Launch the game and open **Co-op**. The host chooses **Host a game**, selects **Steam** or **LAN**, then starts a new world, continues the last hosted world, or chooses a save. Friends can join once the world is ready.

[Detailed setup, updates, uninstall, and troubleshooting](docs/install.md)

## Verification and contributing

Two private PCs played through the campaign and rejoined after the credits. The gameplay catalog records **2,665 passes** and **53 references**, and the quest checklist has **562 objectives with two-player completion evidence**. The latest barricade fix used two rendered copies on one PC. Longer sessions on several physical PCs and Steam relay between separate accounts remain verification gaps. [Verification results](docs/verification/README.md)

[Contributing](CONTRIBUTING.md) · [Build from source](docs/build-and-release.md) · [Project documentation](docs/README.md) · [MIT license](LICENSE)

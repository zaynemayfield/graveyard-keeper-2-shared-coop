# GK2 Shared Co-op

Play **Graveyard Keeper 2** with up to seven friends on Windows. Host a new or existing world over Steam or LAN, or run a dedicated Windows server. The host keeps the world save. Guests play in separate copies and keep their own inventory, equipment and appearance between sessions.

**[Download 0.66.189 for Windows x64](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/releases/download/v0.66.189/GK2SharedCoop-0.66.189-experimental.zip)** · Experimental · Game 1.012.7 · BepInEx 5 · Protocol 116

[Install and join](docs/install.md) · [Changelog](CHANGELOG.md) · [Nexus Mods](https://www.nexusmods.com/graveyardkeeper2/mods/456) · [Report an issue](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/issues/new/choose)

## What's new since 0.66.165

- **Grant zombie points.** Open **Pause → Co-op → World → Grant zombie points** as host, or **Server administration** as an authorized operator. Find a worker, enter red, green and blue amounts, check the preview and confirm. The whole group sees the worker's balance and purchased talents. [Zombie progression](docs/zombies.md)
- **Tap F2 to keep working.** Face a queued manual job or harvest target. Work continues through sand and clay refills and uses the usual tools and energy. Tap F2 again or move to stop. Guests can start queued oven batches with F and take over unstarted orders after the owner leaves. [Controls](docs/ui.md#keys-and-settings)
- **Adjust the economy.** Apply a fixed stack size or a 2×–10× multiplier across editable items. Set extra shop stock and daily income per guest. The extra coins arrive after restocking. [World settings](docs/world-settings.md)
- **Keep the party moving.** Waystones take only the traveler. Anglers can finish their cast when the host requests sleep. Jeffry's pottery trade awards a basic fishing rod to each eligible keeper, including late joiners.
- **Recover existing worlds.** Hosting can free stale morgue slots and restore access to Zombie Digging research once both Old Mine passages are clear. Guests receive the host's tree and bush growth stages. [All changes](CHANGELOG.md)

## Install and play

1. Close the game. In Steam, use **Manage → Browse local files** to find the folder containing `GraveyardKeeper2.exe`.
2. If needed, extract `BepInEx_win_x64_5.4.23.5.zip` there. Run the game once and close it. [BepInEx 5 download](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)
3. Extract the **GK2SharedCoop** release ZIP into the same folder. Check for `BepInEx/plugins/GK2SharedCoop/GK2Coop.dll` and disable any other co-op plugin.
4. Open **Co-op → Host a game**, choose **Steam** or **LAN**, and select a world. Once it loads, use **F10** for Steam invitations. On LAN, guests open **Join a game → Join by LAN** and enter the host's address and port (default **8889**).

**Updating a group?** Back up the host world and profiles, save and stop any dedicated server, then update every computer to the same build. Keep your customized `GK2Server.cfg`. [Upgrade instructions](docs/install.md#update-an-existing-world)

## Play together

| Goal | Where to start |
| --- | --- |
| Run a world while the owner is away | **Co-op → Dedicated server** prepares a separate server copy of an existing save. Configure backups, permissions and startup in the Windows menu. [Server guide](docs/headless-server.md) |
| Follow one story at different speeds | Set **Leader Only** or **Anyone** under **World settings → Party**. Each player can choose whether to travel, watch independently or regroup under **Co-op → Cutscenes**. [Story scenes](docs/scenes.md) |
| Work on the same project | Share chests, crops, fishing stock, conveyors and zombies. Hand off jobs or enable **Help with active work**. The player who finishes a harvest gets first claim on what fits in their bag. [Crafting](docs/crafting.md) |
| Track contributions | Open **Co-op → Crew → Contributions** for session and all-time totals, assists and zombie work. Optional crew orders, meals, achievements and production bonuses give the party shared goals. [Crew options](docs/world-settings.md#crew-options) |
| Tune a world | Choose resource and beehive refill times, fishing stock, backpack size, sprint speed and quest costs. Five production milestones can give keepers and zombies up to +500% speed. [Production settings](docs/world-settings.md#production-milestones) |
| Fight together | Join battles with shared damage and results. See each keeper's equipment, appearance, attacks and carried items. [Combat](docs/fights.md) |
| Help a stuck player | Hosts and authorized operators can open story recovery with **F4**, check quest markers and regroup after eligible scenes. **Give items** can deliver equipment or place large supplies beside a player. [Help and recovery](docs/diagnostics.md) |

## Testing and support

Version 0.66.189 has been tested with a normal host and guest and with two guests on a Windows dedicated server. Earlier campaign tests on separate PCs reached the credits and verified a rejoin. The cumulative catalog covers **562 quest objectives** and **2,665 gameplay checks**, with 53 additional reference entries. Longer sessions across three or more physical PCs and Steam relay across separate accounts still need verification. [Test scope and results](docs/verification/README.md)

Press **F9** to export diagnostics. Review logs for names, addresses and local paths before sharing excerpts in an issue. Include the game and mod versions, hosting mode and steps to reproduce.

## Credits and source

This open-source continuation builds on Fabio Unterholzer's original MIT-licensed co-op mod and Frederic Stadler's work. Zayne Mayfield maintains GK2 Shared Co-op. [Credits](CREDITS.md) · [MIT license](LICENSE) · [Build from source](docs/build-and-release.md) · [Contributing](CONTRIBUTING.md) · [Project documentation](docs/README.md)

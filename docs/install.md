# Install, host, and join

## Requirements

- Windows x64 and a local copy of Graveyard Keeper 2. This build was verified with game **1.012.7**.
- Shared Co-op **0.66.189** uses protocol **116**. Update the host, any dedicated server, and all guests to the same game and mod versions.
- BepInEx **5** for Windows x64. If your game already loads BepInEx 5, continue with the mod installation.

## Install the loader and mod

1. Close the game. In Steam, choose **Library → Graveyard Keeper 2 → Manage → Browse local files**. Use the folder that contains `GraveyardKeeper2.exe`.
2. If BepInEx 5 is missing, download `BepInEx_win_x64_5.4.23.5.zip` and extract it into that folder. The loader's `winhttp.dll` belongs beside the game executable. Start the game once, then close it. [Official BepInEx download](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.5)
3. Download `GK2SharedCoop-0.66.189-experimental.zip` from the release assets. Extract it into the same folder so `BepInEx/plugins/GK2SharedCoop/GK2Coop.dll` exists. Disable any other Graveyard Keeper 2 co-op plugin before launching. [Download 0.66.189](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/releases/tag/v0.66.189)
4. Launch the game. On the main menu, open **Co-op** and check the displayed mod version.

## Play over Steam

- The host opens **Co-op → Host a game**, selects **Steam**, and chooses **Host New Game**, **Continue Hosted Game**, or **Host Saved Game**. Friends can join after the world has loaded.
- The host presses **F10** to invite Steam friends. Guests can accept the invite or look for the host under **Co-op → Join a game**. Keep Steam running on each computer.

## Play on a home network

- The host selects **LAN** in **Host a game**, shares the displayed IP address and port, and chooses a world to host.
- Guests choose **Join a game → Join by LAN**, enter the host computer's LAN IPv4 address, and use port **8889** unless the host changed it. Use **Join** to copy the world.
- If a VPN and the home network use the same subnet, the host can set `[Network] ListenAddress` to the active Ethernet or Wi-Fi IPv4 address in `BepInEx/config/com.fabio.gk2coop.cfg`, then restart the game. [Connection details](joining.md)

## Update an existing world

1. Save and quit. Stop any dedicated server with **Save and stop server**. Close the game on each PC.
2. Back up the host's `%USERPROFILE%\AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2` folder and `BepInEx/config/GK2Coop` in the game folder. Dedicated hosts should also back up their server world and settings. [Server guide](headless-server.md)
3. Extract the new ZIP over your existing installation. Replace the old mod DLL and keep your customized `GK2Server.cfg` if you use one.
4. Check that each Co-op menu shows **0.66.189**. Reopen the hosted world or start the dedicated server, then have guests rejoin.

## Settings and saves

The first time you host an existing world after updating, pick it with **Host Saved Game**.
**Continue Hosted Game** becomes available after the mod records a successful host startup.

Use **Pause → Co-op → World → World settings** on the host to adjust the current world’s resource and player rules. **World** also has **Save world** and **Save and quit**. The host's save holds shared world progress. Joining copies that world into a separate guest slot.

To uninstall, close the game and remove the `BepInEx/plugins/GK2SharedCoop` folder. Other plugins can continue using BepInEx.

## If something goes wrong

| Symptom | Check |
| --- | --- |
| The Co-op button is missing | Confirm the DLL path and that BepInEx starts. Check `BepInEx/LogOutput.log` for the Shared Co-op plugin line. |
| The guest cannot reach the host | Confirm the host is inside a world, everyone is on the same versions, and the address and port match the host. |
| The screen stays dark or input is stuck | Press **F9** or use **Pause → Co-op → Help & Recovery → Export diagnostics** if the menu is available. Include the scene or interaction name when reporting it. |

Review diagnostic excerpts before posting them. Remove player names, addresses, save paths, and other identifying information. [Issue tracker](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/issues/new/choose)

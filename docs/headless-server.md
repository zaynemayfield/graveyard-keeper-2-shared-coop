# Windows headless server preview

Use Windows x64, a local installation of Graveyard Keeper 2 1.012.7, BepInEx 5, and Shared Co-op 0.66.189 (protocol 116). Install the same game and mod version on the server and every guest. The server runs the retail game with Unity's null graphics device and keeps the native world simulation, save system, and co-op transport.

To update, use **Save and stop server** and wait for shutdown. Back up the server world, guest profiles, world rules and operator registry. Extract the release into the game folder and keep your customized `GK2Server.cfg`. Restart the server before guests reconnect. To let an existing operator grant points, enable **Grant zombie points** in that operator's permissions.

## Start from the main menu

1. On the server PC, open **Co-op → Dedicated server → Server settings**.
   Select **Choose saved game** and pick an existing save. The mod makes an
   independent server copy. Selecting that slot again resumes its server copy.
2. Set the port, listen address, pause-when-empty rule, and save and backup
   intervals. The default listen address `0.0.0.0` accepts connections on
   the PC's local network adapters. **World settings** opens the usual
   resource, pacing, party, and player controls for this server copy.
3. Choose **Start server**. Wait for **Server ready**. **Join server** connects
   the game on the server PC. Other players go to **Co-op → Join a game →
   Join by LAN** and enter the address and port shown on the server screen.
4. Return to **Co-op → Dedicated server** to save, make a backup, manage
   operators, or choose **Save and stop server**. After a stop, **Start server**
   reopens the copy with the saved startup settings. The background server
   can keep running while the regular game is closed.

For a new world, finish the opening prison dialogue in the regular game, wait
until you can move, and save before choosing that slot. The server reports an
error if the player position in the save is still at the opening placeholder.

Use **Server operators → Add operator** to set permissions and generate a
pairing code. The menu copies the code to your clipboard. The player pastes it
into **Pause → Co-op → Server administration** after joining. Select their
name in **Server operators** to update or revoke their access.

The menu keeps server data under `GK2Coop/dedicated` in the regular game's
save data folder. The first launch prepares a separate local game runtime in
the BepInEx cache. It uses the installed game files and its own boot settings
so the regular game and server can run together.

## Set up a world with the PowerShell launcher

1. Install BepInEx and extract the mod ZIP into the game folder.
2. Create and save a world in the regular game or choose an existing world. Close the game.
3. Create a folder such as `world` next to `GK2Server.cfg`. Copy the world's matching `.dat` and `.info` files into it. These usually live in `AppData\LocalLow\Lazy Bear Games\Graveyard Keeper 2` under your Windows user profile.
4. To move existing Shared Co-op progress, copy the world's `GK2Coop/players/<slot>` directory from `BepInEx/config` and the `GK2Coop/world-rules/<slot>.*` files from the regular save folder. Put both under `world`, keeping the same relative paths and slot name.
5. Edit `GK2Server.cfg`. Set `SaveSlot` to the filename without its extension, for example `Steam_1`, and set `DataDirectory = world`.
6. Open PowerShell in the game folder, start the server, and check that its state is `ready`.

   ```powershell
   .\GK2Server.ps1 -Action Start
   .\GK2Server.ps1 -Action Status
   ```

7. On each playing PC, use **Co-op → Join a game → Join by LAN**, enter the server PC's LAN or VPN IP and the configured UDP port, and select **Join** to copy the world.

To upgrade an existing server, stop it and replace the mod DLL and launcher. Keep your existing `GK2Server.cfg` and world directory. The launcher uses the backup defaults if your config predates those options.

The default port is UDP 8889. Allow inbound traffic on the configured port from the players' network. If the server PC has more than one network interface, you can set `ListenAddress` to the IPv4 address you want to use. Guests connect to that address. With `0.0.0.0`, guests use a reachable address of the server PC.

The retail game's headless host remains the authority for world changes. Operator commands use the existing Unity Netcode for GameObjects connection (`CoopSession.EnsureHandlers`) and apply through the same setters and save queue as local host commands. Server administration does not require a separate listener or service.

## World settings

Stop the server before editing its config. Uncomment the settings you want to pin in the `[World]` section and start the server again. Operators can edit unpinned settings in game. The server saves and shares changes with both current players and players who join later. For a production milestone percentage, `0` pins a zero bonus. Remove a config line to make the setting editable again.

| Settings | Examples |
| --- | --- |
| Fishing stock and restock | `FishStock`, `FishHours`, `FishRefill` |
| Built Vineyard beehive refill | `BeehiveMinutes` (1–60 minutes at normal game speed, 0 uses the native 8 minutes) |
| Resource regrowth and yield | `BerryDays`, `MushroomDays`, `IronDays`, `IronYield`, `TreeDays`, `Yield` |
| Farming and work | `CropSpeed`, `CraftSpeed`, `ManualSpeed`, `WorkEnergy` |
| Player and party rules | `InventorySlots`, `StackLimits`, `SprintSpeed`, `Teleport`, `SharedEconomy`, `QuestTurnInIncrease` |
| Crew rules | `HelpWithWork`, `CrewOrders`, `ShopStockIncrease`, `PartyBattleDifficulty`, `CrewMorgue`, `CrewMeals`, `CrewAchievements`, `CrewAchievementRewards` |

For example, `InventorySlots = 24` expands each player's backpack. Set individual stack limits by item ID, such as `StackLimits = stick=120`. Follow the config template for multiple items.

Connected players count toward shared rest. The world resumes when the first guest joins. Any guest can advance shared story progress. This preview supports direct IP and up to seven guests. Shared economy is set at startup. Use the server config to change the address, port, autosave, backup policy, or shared economy, then restart the server.

## In-game operators

1. On the server PC while the server is running, issue a code with one or more
   permissions. The owner can give several people the same permissions.

   ```powershell
   .\GK2Server.ps1 -Action GrantOperator -Operator "Garage" -Permissions Save,WorldSettings
   .\GK2Server.ps1 -Action GrantOperator -Operator "Co-host" -Permissions All
   ```

2. Send the code privately to the intended player. It is valid for 10 minutes and works once. Issuing a new code cancels the previous unused code.
3. The player joins the world, opens **Pause → Co-op → Server administration**, pastes the code, and selects **Pair as operator**. Access follows their Windows user and game installation when they rejoin this server.

Once paired, open **Pause → Co-op → Server administration** to see who is
online, when the world last saved, and which actions are available.

| Permission | Action in the game |
| --- | --- |
| `Save` | **Save world** queues a save and updates the last-save indicator on completion. |
| `WorldSettings` | **World settings** changes live, unpinned rules for everyone. |
| `ManagePlayers` | **Manage players** disconnects a selected guest after confirmation. That player can rejoin. |
| `StopServer` | **Save and stop server** confirms shutdown, waits for a successful save, and disconnects everyone. The final save is part of shutdown. |
| `GiveItems` | **Give items** delivers backpack items or places large items beside a connected player. |
| `GrantZombiePoints` | **Grant zombie points** grants red, green, and blue points to a selected zombie. |
| `StoryRecovery` | **Story recovery** continues server dialogue, retries active quest steps, and regroups the party at a completed scene. |

`All` grants all seven permissions. Grants without `-Permissions` receive
`Save,WorldSettings,ManagePlayers`. Existing operators keep their saved
permissions. To enable item grants for an existing operator, edit their
permissions under **Co-op → Dedicated server → Server operators** and turn on
**Give items**.
Operators without `WorldSettings` can still view **World rules**. The server
owner retains control of pairing, revocation, startup, and backups.

In **Pause → Co-op → Server administration → Give items**, select a connected
player, find an item by name, and enter the quantity. Choose **Give items** for
backpack items or **Place nearby** for large items such as supply crates and logs.
Nearby delivery uses shared drops and can place up to 16 items per request.
The picker shows each variant's quality and accepts searches such as `skull silver`.
**Back** returns to the previous step. Reopening the picker keeps the search.
The recipient gets a notification for a backpack delivery. The menu includes
ordinary backpack items, equipment, Dynamite, and the Inquisitor’s Medallion for
story recovery. The operator can give one medallion to a player who does not
already carry one.

Turn on **Grant zombie points** in the operator's permissions to give access to that page under
**Pause → Co-op → Server administration**. Choose a zombie and enter up to 9,999 points per
color per grant. The native zombie window shows the updated balance. Perk costs, prerequisites,
and red skull slots apply when players buy talents.

### Story leader

Under **World settings → Party**, select **Leader Only** to give one player
control of the shared story. The first connected guest leads by default. The
**Party** menu shows their name. Operators with **Manage players** can designate
another connected player from **Server administration → Manage players** between
scenes or battles. If the leader disconnects, the longest-connected player
takes over.

### Story recovery

Grant **Story recovery** in the owner's **Server operators** menu. On a joined
operator's PC, press **F4** during a scene or open **Co-op → Server
administration → Story recovery** from the pause menu.

- **Continue server dialogue** moves through a skippable line or an available
  single answer with no cost. Branch choices and item turn-ins require normal
  player interaction.
- **Advance quest step** lists the current objectives. Stand near the relevant
  action and select the step to retry it. The server can retry a native trigger
  it observed for that step during this session, or a quest step that waits for
  a window to close. It checks the game's prerequisites again. Branch choices
  and paid turn-ins use the normal game interaction.
- At the morgue, place the corpse on the tutorial autopsy table and have a
  player stand beside it. Select **Search Pockets** for the follow-up scene or
  **Autopsy Tutorial** if that step is still open. Take the burial certificate
  and carry the body into the graveyard to continue with burial.
- **Recover town gate** uses the game's retreat completion trigger after the
  first battle. Confirm the action to advance the open gate quest and start
  the normal crossroads scene.
- **Regroup at scene end** sends connected players to the last completed
  shared scene's recorded position. Players in a scene, fight or rest have
  up to a minute to regain control and travel. The destination is available
  for the current server session.
- **Quest markers → Check quest markers** reviews the magnifying-glass prompts
  using shared quest progress. It hides prompts linked to a confirmed completion
  and keeps active or unrecognized prompts. The page reports how many markers
  were hidden or kept in the operator's world copy. Quest states and interactions
  are preserved. Guests who rejoin during the same server session get the check
  automatically. Run it again after a server restart.

```powershell
.\GK2Server.ps1 -Action Operators
.\GK2Server.ps1 -Action SetOperatorPermissions -OperatorId '00000000000000000000000000000000' -Permissions Save
.\GK2Server.ps1 -Action RevokeOperator -OperatorId '00000000000000000000000000000000'
```

Replace the example ID with the ID shown by `Operators`. Permission changes
replace the previous set and take effect while the server is running. The
player keeps the same pairing. The server logs permission changes and actions.
To authorize another game installation or recover access after losing its
local credential, issue a fresh code and revoke the old entry. Keep the
server config folder and its `.operators` file private. Run the preview on a
trusted LAN or private VPN.

## Save, stop, and back up

```powershell
.\GK2Server.ps1 -Action Status
.\GK2Server.ps1 -Action Save
.\GK2Server.ps1 -Action Stop
.\GK2Server.ps1 -Action Backup
.\GK2Server.ps1 -Action Backups
```

`Save` queues a world save. `Stop` and **Save and stop server** queue a save and exit after it succeeds. When shared rest or a story scene is active, queued commands wait for a suitable point. Check for the `saved` or `stopped` status before proceeding. To play again, start the server on its PC and rejoin from the Co-op menu. `AutosaveSeconds` defaults to 300. Set it to `0` to turn off timed saves. Shared rest still saves the world. `PauseWhenEmpty` defaults to `true`.

After a successful save, the server can create a ZIP beside `GK2Server.cfg` in the `.backups` folder. It includes the native save pair, world rules, and the latest guest profiles received by the server. By default it takes a backup at the first eligible save and about every 30 minutes thereafter, retaining the latest 12. `BackupSeconds = 0` turns off automatic backups. `Backup` schedules a save and takes an extra backup. Use `Backups` to confirm the archive appeared. Keep copies of the config and operator registry separately if you want to keep the same startup settings and access after moving the server.

To restore, stop the server and any regular game using that world directory, then choose a filename from `Backups`.

```powershell
.\GK2Server.ps1 -Action Restore -BackupName 'Steam_1-20261202-073000000-1234abcd.zip'
.\GK2Server.ps1 -Action Start
```

Restore requires a configured `DataDirectory`. It validates the archive before changing the selected slot, keeps the displaced files under the reported `PreviousFiles` path, and respects the server and slot locks. If the restore is interrupted, run it again before starting. On restart, pinned settings from the current config apply again.

The launcher writes the Unity log and the command and status files beside your server config. Check `GK2Server.cfg.unity.log` and `BepInEx/LogOutput.log` if the server fails to start. Use `-ConfigPath` for a config elsewhere and `-GamePath` if you moved the launcher outside the game folder.

If PowerShell blocks scripts on a clean machine, run the launcher in its own process with `powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\GK2Server.ps1`. Add `-Action Status` to the same command when checking a startup failure. The `Detail` field gives the reason.

## Start after a Windows reboot

Create a Task Scheduler task that runs as the Windows account owning the game
and server data. Choose **Run whether user is logged on or not**, trigger it
**At startup**, and add a short delay so the network interface can come up.
Run the launcher with the full paths to the script, game folder, and server
config. The task and its account need access to those local paths. After a
restart, check the status and join from another PC to verify the listener.

This preview targets Windows. Wine or Proton on Linux needs separate verification.

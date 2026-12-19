# Changelog

**[Download 0.66.189](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/releases/tag/v0.66.189)** · Windows x64 · Graveyard Keeper 2 1.012.7 · BepInEx 5 · Protocol 116

This experimental release includes builds **0.66.166 through 0.66.189**. Update the host or dedicated server and all guests together. Back up your world and keep your customized `GK2Server.cfg` when extracting the ZIP.

### Since the previous public release, 0.66.165

- **Zombie workers** gain a points menu, synchronized talent purchases, and more accurate walking, working and carrying animations. Hosting also restores missing Zombie Digging research access after both Old Mine passages are clear.
- **Shared work** gets an F2 toggle, guest oven starts, takeover of unstarted orders after a disconnect, and first claim on a harvest for the player who finishes it.
- **World settings** can set one stack limit across eligible items and scale vendor income alongside stock. The item picker distinguishes quality levels and can place large supplies beside a player.
- **Party play** gets individual waystone travel, a fishing rod for each eligible player, and uninterrupted fishing during a sleep request.
- **Existing worlds** benefit from morgue slot recovery, improved shop capacity, synchronized tree and bush regrowth, and fewer inventory scans during work.

[Compare the releases](https://github.com/zaynemayfield/graveyard-keeper-2-shared-coop/compare/v0.66.165...v0.66.189)

## 0.66.189

- **Grant zombie points** lets the co-op host or an authorized dedicated-server operator choose a zombie and grant red, green, and blue points in one action.
- Zombie point balances and talent purchases synchronize through the host, even when two players buy the same talent together.
- Protocol 116 requires hosts, servers, and guests to use the same version.

## 0.66.188

- Hosted saves automatically reclaim stale morgue slots. The count preserves bodies on pallets, tables, the ground and in players' carried items. Guests receive the corrected count.

## 0.66.187

- Reduces stutter during crafting and zombie work by indexing container inventories and updating the index when containers or nested items change.

## 0.66.186

- Restores the Zombie Digging and other zombie-gathering research unlocks when both Old Mine passages are already cleared in a hosted save.

## 0.66.185

- The inventory's **Destroy** action works on spare rusty axes, pickaxes, hammers, shovels, swords, and armor when you own another piece of the same kind.

## 0.66.184

- **Give items** delivers the requested number of armor pieces, weapons, and other non-stackable items when the selected backpack has room.
- The **X** in the top-right corner closes the co-op menu from any page. It also cancels a connection while cancellation is available.

## 0.66.183

- Deploys the paid mercenary squad when a battle with a defence requirement reaches the arena with an empty roster.

## 0.66.182

- **Give items** lets hosts and server operators give Dynamite to the selected player.

## 0.66.181

- F2 keeps digging through the refill between yields at repeatable deposits such as sand and clay.

## 0.66.180

- **Give items** can place large items such as Supply: Fabric on the ground beside the selected player.

## 0.66.179

- World Settings can apply one fixed stack limit to every editable item at once.

## 0.66.178

- Tutorial recovery waits for the host world and player to finish loading.
- The host shares the exact tree and bush growth stage and its next growth job.
- Conversation replays restore the starting NPC position when the viewer still has the actor in another area.

## 0.66.177

- Waystones move the player who uses them without sending cutscene invites to the party.
- Another player can take over a queued craft if the original orderer disconnects before it starts.
- Guest zombie work indicators use the recipe shown at the station, including while the assignment is catching up.
- Guests apply complete host container inventories even when their local stack rules differ.
- The direct IP transport allows larger bursts of world updates during joins and shared sleep.

## 0.66.176

- Reserves harvest drops for the player whose final hit produced them, including when the drop spawns after a delayed harvest animation.

## 0.66.175

- Restores stock expansion in existing shops so players can sell goods such as burial certificates and wheat when the vendor has the money.
- Keeps keeper sprites visible when their outfits are redrawn, including the arms when switching between armor and regular clothes.

## 0.66.174

- Guests see zombies play their walk animation at the host's pace and facing. When a zombie stops or starts working, guests see the pose change.

## 0.66.173

- Other players see the carried zombie's head and colors when someone picks it up.

## 0.66.172

- The shop stock setting also scales daily vendor income per guest. Vendors receive the extra coins after buying stock, giving them cash to buy from players.

## 0.66.171

- Guests can use **F Work** to start a queued batch at an oven or another eligible timed station. Starting a batch keeps its original ingredient payer.
- Host-requested sleep leaves active fishing alone. The party waits at normal speed until the angler goes to bed.

## 0.66.170

- Completing Jeffry's pottery trade gives a basic fishing rod to every player who needs one. Players can claim it once per world, including after joining a world that already completed the quest.

## 0.66.169

- **F2** toggles holding the work input at your current job. It uses the game's normal tools and energy and switches off when you move, finish the job, or lose control.

## 0.66.168

- Red, green, and blue tech orbs are picked up in full even at the game's point cap. The balance gains only what fits and the excess is discarded.

## 0.66.167

- Give Items shows star quality in the picker and quantity screen. Skull variants also show their red and white counts. Search for an item and quality together, such as `skull silver`.
- Back moves one step at a time through Give Items. The search stays in place when you go back or reopen the menu.

## 0.66.166

- Red, green, and blue tech-point drops cannot push keepers. At the game's point cap, the drop waits on the ground. A pickup adds the amount that fits and leaves the rest available to collect after spending points.

## 0.66.165

- Added **Co-op → Cutscenes** on the main and pause menus. Each player can stay in place, watch at their own pace, choose whether to see the travel prompt, stay when it expires, and turn off regrouping at the end.
- Independent replays let the viewer advance dialogue after the story leader has skipped ahead. The leader's choices and quest progress remain shared.

## 0.66.164

- End an active fishing cast when a player teleports or joins a shared cutscene. The old fishing pose, window, and control lock clear so the player can move and fish again.

## 0.66.163

- Clear the faith icon when a shared sermon finishes or a viewer stops watching.
- Clear selected seed and fertilizer icons when a player switches to workshop activity. Refresh the held icon after the host deducts gardening supplies.

## 0.66.162

- Added **Co-op → Crew → Contributions** with per-player stats, one row for zombies, and a crew total. The player who finishes shared work earns the output credit. Each helper earns one assist when the work finishes. Switch between the current hosting session and all-time counts saved with the world.

## 0.66.161

- Share the morgue crematorium when it is built or upgraded, so guests can see the station and use it as soon as the purchase completes.

## 0.66.160

- Send each catch and craft pickup to the player who caught the fish, finished the manual work, or collected a timed craft. Excess items stay on the ground when the player's backpack is full.

## 0.66.159

- Let the first guard battle's ending continue and return control if an escort guard is missing at the Barracks.

## 0.66.158

- Set how often built Beehives refill under **World Settings → Resources**. The default is eight minutes at normal game speed, and the setting applies to existing hives.

## 0.66.157

- Route Herbert's alternate walks to his Barracks entrance so he reaches his indoor post.
- Move Herbert inside when hosting a save where he is already stuck at the doorway during **Swords and Bell**.

## 0.66.156

- Let zombie gardeners plant their assigned crops using seeds from their own cargo.
- Restore missing planting orders for empty garden and vineyard beds with crop tablets when the host loads an existing world.

## 0.66.155

- Put the Inquisitor’s Medallion in each player’s backpack when starting with the tutorial skipped.
- Let hosts and authorized server operators restore one medallion through **Give items** for a player who is missing it.

## 0.66.154

- Apply a 2×–10× multiplier to the default stack limit of every editable item at once. The bulk edit caps overrides at 9,999 and skips items pinned in the server config.
- Send large stack-limit updates in batches so guests receive the complete catalog change.
- Include all current operator permissions when the headless server script receives `-Permissions All`.

## 0.66.153

- Select a numeric World Settings value to type it directly. The editor keeps the existing limits and shows the default, and **−** and **+** still adjust by preset steps.

## 0.66.152

- In-game hosts can give an item and quantity directly to a selected player's backpack from **Co-op → World → Give items**.
- **F4** opens Story recovery for in-game hosts. Hosts can retry an eligible quest step and regroup the party at the recorded scene ending.

## 0.66.151

- In-game hosts can check quest markers under **Co-op → World**. The check hides completed magnifying glasses on the host and guests and keeps current markers visible.

## 0.66.150

- Give harvestable debris spawned by story scenes a shared identity. Guests can clear the Abandoned House piles and see each other's work progress on a headless server.
- Keep completed leader scenes in the duplicate check so a delayed headless quest event cannot offer the same scene again.
- Suppress blank coin notifications when the shared tech-point balance is synchronized.

## 0.66.149

- Restored native pickup notices with the item name, icon and quantity for the
  host or guest who collected the items.
- Guests can break town barrels and clear other harvestable objects across the
  boundary between the two connected outdoor map layers. Both screens show the
  same work progress. Tool belt changes are sent promptly so the server checks
  work against the equipped tools.

## 0.66.148

- Added **Quest markers** in dedicated server Story recovery. Operators can
  hide stale magnifying glasses across the party and see a count on their
  screen. Active and unrecognized prompts stay visible.

## 0.66.147

- Completed prison inspection prompts no longer appear at the outdoor door.

## 0.66.146

- World Settings shows the default number on numeric values and reset buttons,
  including backpack slots, item stack limits, pacing, and production bonuses.

## 0.66.145

- Single-leader groups follow the playable leader at the end of a scene. Scenes
  run by the headless server offer an optional view while players stay where
  they are by default.
- A scene offered by the playable leader takes precedence over the same native
  scene on the headless server. Shared quest updates continue.
- The leader can use the prison key even when another player picks it up.
  Shared note objectives keep the note window with the playing keeper.
- The headless retreat uses the game's gate dialogue after the party earns the
  royal signet.
- Headless servers dismiss local tutorial and character windows so they cannot
  stall shared work. The morgue tutorial also recognizes a corpse placed by a
  guest while the server has a local UI lock.

## 0.66.144

- **Leader Only** lets one player start story scenes and make dialogue choices for the
  party. The regular host leads. A dedicated server starts with its first guest,
  and operators with **Manage players** can pass the role between scenes.
- Nearby followers watch the same scene in place. Distant followers can watch
  immediately, meet the leader once the scene finishes, or decline travel. Shared
  progress reaches the party in all three cases.

## 0.66.143

- **F4 → Advance quest step** lets dedicated-server operators find a current
  objective and retry a missed game trigger. The server rechecks the objective
  and applies the game's own quest effects to the shared world.
- Morgue recovery checks the tutorial body and table. It can advance **Search
  Pockets** and the **Autopsy Tutorial**. The party can regroup at the actual
  end of a recovered scene.

## 0.66.142

- Dedicated server owners can grant a **Story recovery** permission. Press **F4**
  during a scene or open Story recovery from **Co-op → Server administration**.
- Operators can continue server-owned dialogue and recover the town-gate quest
  after the first battle through the game's own crossroads sequence.
- **Regroup at scene end** brings the party to the recorded ending position.
  Players in a scene, fight or rest travel after they regain control.

## 0.66.141

- Dedicated server operators with **Give items** can select a connected player,
  search for an item, and send a quantity directly to that player's backpack.
- The server confirms delivery, reports insufficient backpack space, and saves
  items delivered through the operator menu with the recipient's profile.

## 0.66.140

- Cancel a pending connection or world copy and return to the join form with
  the address and port still filled in.
- A Windows dedicated server checks whether the save reached the first playable
  prison spawn before opening its listener. A save taken too early now reports
  how to prepare a playable world.

## 0.66.139

- Production now has milestones at 500 and 1,000 units, with default speed
  bonuses of +20% and +25%. Each of the five rates can be set from 0% to +500%.
- Boosted manual work is capped at the progress remaining on its current job.
- Harvesting bonuses now apply when the native tool hit advances a resource node.

## 0.66.138

- The Crew menu shows production milestones for sand, clay, boards, logging,
  mining, foraging, crops, and workshop output.
- Hosts can enable milestone tracking, speed bonuses, and zombie participation
  independently. Each of the three milestones has an editable percentage.

## 0.66.137

- The Crew menu tracks **Many Hands**, **Everybody Pitched In**, and
  **The Crew’s Table**, with personal credit for participating keepers.
- Hosts can enable crew achievements and gameplay rewards independently.
  An enabled reward grants one point of town happiness on the crew's first
  unlock of an achievement.

## 0.66.136

- The Windows Co-op main menu can copy a save, set world rules, and launch a
  graphics-free dedicated server. The regular game can join it from the same menu.
- The owner can save, back up, grant and change operator permissions, and
  save and stop the server from the dedicated server menu.

## 0.66.135

- Dedicated server owners can grant saving, world settings, player management,
  and shutdown independently. Live permission changes keep the same pairing.
- Operators with shutdown access can confirm **Save and stop server** from
  the Co-op menu. The server exits after saving successfully.
- Existing operator records keep their original access. Protocol 96 requires
  updating the host and guests together.

## 0.66.134

- Moved the six crew options to the top of the Party tab and aligned the
  On and Off choices. Guests see the current value for each rule.
- Shop stock and quest pricing controls show when they reach a limit.
  Select the displayed percentage to turn scaling off.

## 0.66.133

- Added six opt-in Party world settings for simultaneous manual work, shared
  town orders, common shop stock, arena difficulty, extra morgue deliveries,
  and crew meals. Each starts Off.
- The Crew menu shows shared contributions and servings. A keeper can join
  selected arena battles or stay where they are.

## 0.66.132

- Hosts can increase 30 quest hand-in prices by 25%, 50%, 75%, or 100% per
  extra player from **World settings → Party**. The new setting defaults to Off.
- The host authorizes one payment for those quests. When two players try to
  hand in the same quest, one pays and quest progress goes to the whole party.

## 0.66.131

- Server administration puts saving, world settings, and player management
  in one menu. Pairing and save requests show their status in place.
- Back returns from the operator's world settings to server administration.
  Removing a player shows who will be disconnected and offers Cancel.

## 0.66.130

- The Windows headless server supports in-game operators. The owner grants access
  with a one-time code and can revoke it while the server is running.
- Operators can inspect the last save, queue a save, change live world settings,
  and disconnect a player. Settings pinned in the server config stay read-only.
- The server rotates backups of the world, saved rules, and guest profiles.
  The Windows launcher can take an extra backup and restore a selected archive.
  [Server guide](docs/headless-server.md)

## 0.66.129

- The headless server recognizes guest-owned story scenes when it processes
  shared quests, so mirroring a quest cannot replay that guest's scene as host.
- The headless server completes the native battle result. Guests can read their
  result windows, and the server's hidden character stays out of loot pickups.
- Invalid server settings and startup failures show a reason in the launcher.
  The launcher detects an already-running server using the same config and
  checks that BepInEx and the co-op mod are installed.

## 0.66.128

- The Windows headless server preview loads an existing world and listens for
  direct-IP guests. The graphics-free host stays out of sleep votes and sharing
  of scenes, and guests can advance shared story progress.
- The server can pause an empty world, autosave, and save before stopping. World
  settings can be changed before launch in `GK2Server.cfg`.
  [Server guide](docs/headless-server.md)

## 0.66.127

- The centered Co-op menu can start a new hosted world, resume the last hosted world,
  or open a selected save. LAN displays the address and port to share with guests.
- The pause menu groups messages, party tools, world settings, appearance, and recovery.
  Messages puts preset phrases and typed chat in one place. Control Help can be enabled
  under **Help & Recovery**.
- World Settings shows resource defaults and lets hosts edit item stack limits in place.
  Existing worlds retain their saved rest and story rules.

## 0.66.126

- Guests see the same remaining health as the host when the opening battle's
  barricades take damage. The host processes health-based story triggers.

## 0.66.125

- Either player can place or retrieve the same squad banner on a barricade.
  If the barricade is destroyed, both games show its temporary flag stand.
- Players can pick up loose zombies outside construction zones. The host
  settles choir worker handoffs so both screens see the same occupied slot.
- A sermon stand with missing church data keeps players in control.

## 0.66.124

- Equipping gear in co-op moves duplicate belt entries from older saves into
  the backpack when there is room. The equip action keeps the incoming item in
  the backpack if the belt cannot accept it.

## 0.66.123

- Building desks with no registered offers now keep players in control when used in co-op.

## 0.66.122

- Scripted town repairs give replacement scenery the same ID for all players, including the Workshop Foreman's lot.

## 0.66.121

- Either player can dispose of a corpse at either river site. The host
  records the disposal once and both players see the same floating body and
  morgue count.
- Rejoining after a battle preserves the defenses returned to barracks stock.
  The join snapshot skips old placement messages for buildings the host has
  already removed or replaced.

## 0.66.120

- One-time pickups settle on the host. Either player can take the stock and
  both copies clear the pickup prompt.
- Guest conveyor jobs use the same native recipe type as host jobs. Shared
  repair replays no longer credit the same inspiration reward twice.
- A guest who starts the same story event as the host keeps their controls
  when their duplicate scene is cancelled. Global replays use the source
  scene’s duration to give the viewer time to finish.

## 0.66.119

- Guests can withdraw from linked conveyor storage at either floor. The host
  checks distance to a valid access point and publishes one shared inventory.
- Drop diagnostics keep the total pickup-attempt count and limit detailed lines
  when a full bag retries collection every frame.
- The expanded audit tracks exact recipe inputs and outputs, organ payouts,
  storage access, and timed fishing refills. [Audit plan and evidence](docs/remaining-multiplayer-audit.md)

## 0.66.118

- Either player can load a crematorium. Both players see the burn progress and
  either player can collect its result once the burn finishes.
- The Vineyard bridge uses one shared repair. Either player can contribute
  work, and both copies show the repaired bridge when it finishes.
- Resurrection tables share the prepared body and keep the same zombie ID
  across players. A guest can supply the collar and resurrection liquid.
- Garden well refills and draws use shared stock, so either player can take the
  water as it becomes available.
- When a guest assigns a zombie to clay, sand, mine, or sawmill work, the host
  starts the native job and both copies share the resulting storage contents.
- All computers need **0.66.118**, protocol **88**.

## 0.66.117

- Guest crafting uses the selected ingredient variant and quality. The host
  checks the selection against the native recipe and charges the recipe's amount.
- Scripted door jobs share work progress. The host finishes the job and each
  guest applies the opening events.
- Embalming shares the body and treatment between players. The station charges
  one reagent when the job starts. Autopsy insertions and replacements also
  charge the ingredient when the station accepts the job.
- All computers need **0.66.117**, protocol **87**.

## 0.66.116

- If a tree reaches zero health and its animation never finishes the harvest, the host completes the original callback and shares the result.
- Production stations keep their shared queue when a one-time quest recipe produces an event without an item. This includes preparing the fairy recipe at a kitchen table.

## 0.66.115

- Looter keys and stories advance the game's normal inspirations when either player collects them. Shared inspiration progress counts each pickup once.
- Shared craft stations outside a workshop zone check the guest's bag when they start a recipe. A newly learned recipe can be submitted as soon as the host has learned it.

## 0.66.114

- Drops created in an unloaded area keep their IDs and counts on both computers. A fresh world copy includes those queued drops.
- The host publishes the new quantity when placing an item adds to a nearby stack. Guest-created items keep their own IDs until the host merges them.

## 0.66.112

- The host tells guests when a battle unit dies or leaves the arena. Guests clear it promptly, and an older movement update cannot bring it back.

## 0.66.111

- Town rating changes now go through the host. Recruiting through Linda, building and other native town effects update the rating that both players see and that the game's quests and shops read. Each recruitment keeps its cost on the buyer.

## 0.66.110

- Town repairs and shop purchases share the repaired structures and replacement scenery with the rest of the party. The host runs the original purchase once and keeps the same scenery in the replay for players joining later.

## 0.66.109

- New games that skip the tutorial apply the original opening interaction locks. Later quest rubble, doors, and the royal mailbox become usable through their normal quests.

## 0.66.108

- Shared tool work respects the game's interaction lock on story rubble and other harvestable objects. Players can work the object once the game unlocks it.

## 0.66.107

- Mounting or removing a zombie worker at a conveyor power source now shares the occupied dock and updates factory power on each computer.

## 0.66.106

- Scripted conveyor repairs now share the native recipe icon and work bars, so one player can start the repair and another can finish it. The repaired machine keeps a common identity across the party.

## 0.66.105

- A camp dialogue that ends during arena travel can no longer send players
  back after they reach the battlefield. Starting any shared battle clears
  older teleport offers and keeps the battle arrival.
- Battle cleanup continues if a banner view has already disappeared, so
  retreating or winning still clears arena defenses and restores controls.

## 0.66.104

- Graveyard, garden, and vineyard expansions share the build areas and other
  world changes from the purchase. The host awards the graveyard inspiration
  once for the party.

## 0.66.103

- The host processes upgrades that open a new build area, such as expanding
  the barracks. Both players see the same build area and follow-up blueprint,
  and the purchase charges the builder once.

## 0.66.102

- Closing a dialogue through a follow-up scene clears its co-op input lock
  tracking when the game returns control. This restores saving and clears
  the old dialogue from scene diagnostics after transitions like the election
  tavern exit.

## 0.66.101

- The host shares automatic ground cleanup. Every player sees an expired corpse
  disappear and receives its grave marker when the game creates one. Items carried
  away by the crow clear from the ground and appear in the shared nest once.

## 0.66.100

- When a scene can start either from a conversation or by entering an area,
  completing the main objective also closes its equivalent hidden interaction
  quest. The host also closes stale entries when loading an affected save.

## 0.66.99

- The host runs scheduled morgue deliveries once for the party. This covers
  both the regular Donkey route and the Nun's replacement deliveries during
  the strike. Guests receive the shared corpse and quest updates.

## 0.66.98

- Shared scenes remove redundant portal loops from scripted NPC routes when
  the route returns to the same waypoint. The NPC reaches the original
  destination and the scene resumes through the game's arrival callback.
- The masked Mayor scene went from nearly four minutes to under two minutes
  on two physical PCs. Both players saw the dialogue through to the end and
  regained control.

## 0.66.97

- The host checks which value a guest saw before submitting a shared quest
  flag or world counter change. A delayed change leaves the newer value in
  place, and the host confirms the result to every player.

## 0.66.96

- The host finishes watching a camp conversation before joining an arena
  opened by a guest. Starting waves preserves the host's position inside the
  arena after the initial arrival.

## 0.66.95

- A squad banner returns to a stand when its carrier is knocked out. The
  surviving player can take the banner and lead the squad.

## 0.66.94

- The party can enter an arena while a player finishes watching the camp dialogue.
  The game waits for the viewer to reach the arena before starting the fight.
- Ending a shared replay preserves a native transition already in progress.

## 0.66.93

- The quartermaster opens squad slots for everyone. One shield pays for
  each slot, even when two players choose the same offer.
- Both players see the zombie fighters assigned to each squad and the gear
  they bring to the planner. Picking one up clears its slot for everyone.
- A queued scene waits for the keeper's own scene to finish before it can
  take over the screen. This prevents two players who start conversations
  together from waiting indefinitely on one another's replay.
- All computers need **0.66.93**, protocol **81**.

## 0.66.92

- When a guest is carrying a squad banner, the mod releases its local copy
  before the game ends or cancels the battle. Both PCs complete cleanup and
  return their defenses to barracks stock.
- All computers need **0.66.92**, protocol **80**.

## 0.66.91

- Returning mercenaries and temporary copies of deployed zombie fighters use
  combat sync for casualties. The original squad members stay in the shared
  world when the game's battle cleanup brings them back.
- Fortifications returned to barracks stock receive the same ID on each
  computer. Either player can use or remove the returned building.
- All computers need **0.66.91**, protocol **80**.

## 0.66.90

- Battle enemies use combat sync for their full lifetime. Their deaths no
  longer add entries to the shared world-object journal.
- The game opens the same victory or defeat window for guests. The host
  confirms the result and advances the party.
- All computers need **0.66.90**, protocol **80**.

## 0.66.87

- Either player can select a warehouse order, deliver to a warehouse pallet,
  and claim a finished order. The host commits each change once and updates
  the board, pallet inventory and town reward for everyone.
- All computers need **0.66.87**, protocol **79**.

## Versions 0.66.88 and 0.66.89

- A guest who copies a running world starts at the host's current rest-related
  quest step. A host who uses **Save and quit** while awake keeps any pending
  sleep objective until the party actually rests.
- All computers need **0.66.89**, protocol **79**.

## 0.66.86

- A guest waits for the host's answer after requesting a ground pickup. This
  prevents repeated contact from sending several requests for the same quest
  reward, harvest drop, or crafting output.
- Pickup results arrive in order with ground spawns and merges so every player
  sees the same remaining stack.

## 0.66.85

- Both players can take, carry, and place the same squad banner. Everyone
  sees the carrier, and the host moves the squad with the banner.
- When a guest leaves while carrying a banner, the host returns the flag to
  an available stand.
- All computers need **0.66.85**, protocol **78**.

## 0.66.84

- Capture points share the host's owner, capture progress, and availability.
  Guests see when the next point opens and when enemies are taking a point back.
- All computers need **0.66.84**, protocol **77**.

## 0.66.83

- Starting the battle closes any open build preview and releases its input
  lock for everyone. One player can start while another is placing a defense.
- All computers need **0.66.83**, protocol **76**.

## 0.66.82

- Opening the battle planner lets either player prepare defenses. The waves
  begin after Start, and both players can see the selected squad during preparation.
- Battle health and hit effects use the shared fortifications already placed
  in the world, so guests see one copy of each defense.
- All computers need **0.66.82**, protocol **76**.

## 0.66.81

- The host uses the squad selection from the player's battle plan when a
  guest starts a fight. The party sees the same squad selection and allies.
- All computers need **0.66.81**, protocol **75**.

## 0.66.80

- The host runs the battle waves and scripted enemy spawners. Guests see the
  host's enemies and timeline without starting an extra wave on their PC.
- All computers need **0.66.80**, protocol **74**.

## 0.66.79

- Native conveyor placement shares the new pieces, attached belt cells and
  connector links. The host can register a guest's belt while working in
  another area.
- All computers need **0.66.79**, protocol **74**.

## 0.66.78

- Barracks fortifications use shared placement and removal. Both players see
  the same structures, barracks rating, and roster of defenses.
- All computers need **0.66.78**, protocol **73**.

## 0.66.77

- Graveyard modules share their scoring areas. The rating and module limits
  update when either player builds or removes a module. The same code handles
  other authored buildings that add a scoring area.
- Graveyard fence and road upgrades use the host's purchase processing and
  apply the new world points and rating to the party.
- All computers need **0.66.77**, protocol **73**.

## 0.66.76

- Alchemy mixes now use shared work progress. Either player can start or finish
  a mix, and the host charges the starting player and shared flask stock once.
- All computers need **0.66.76**, protocol **72**.

## 0.66.75

- Timed recipes that fill shared flask or fuel storage use the shared crafting
  queue. Everyone sees when a batch is ready, and a guest can collect it while
  the host is elsewhere.
- All computers need **0.66.75**, protocol **71**.

## 0.66.74

- When a player finishes a conversation and the next scene starts with a
  different NPC, viewers can move on to the new scene without waiting for
  the old replay to time out.
- All computers need **0.66.74**, protocol **71**.

## 0.66.73

- The party shares church exterior and garden storage tier upgrades. The host
  charges the materials once and shares the replacement and its world effects
  without interrupting the other players.
- All computers need **0.66.73**, protocol **71**.

## 0.66.72

- Guests collect completed timed recipes through the host. The recipe clears
  for the party and yields one batch, even when the host works elsewhere.
- All computers need **0.66.72**, protocol **70**.

## 0.66.71

- Renewable deposits such as clay keep the same work progress across repeated
  harvests. A refill arrives before the next work update on a guest's game.
- All computers need **0.66.71**, protocol **69**.

## 0.66.70

- Guests can harvest when the host is elsewhere. The game applies damage
  and produces the normal yield when that object has no loaded mesh on
  the host.
- All computers need **0.66.70**, protocol **69**.

## 0.66.69

- If the game leaves a felled tree's cleanup waiting on an unloaded animation,
  the receiving player's game finishes it without issuing another harvest.
- Includes the direct LAN and cutscene fixes. All computers need **0.66.69**,
  protocol **69**.

## 0.66.68

- When a guest yields a duplicate scene to the host, an active teleport keeps
  its fade and can finish releasing the player's controls.
- Includes the direct LAN and workshop handoff fixes. All computers need
  **0.66.68**, protocol **69**.

## 0.66.67

- When the host's conveyor finishes the tutorial armor, the party can leave the
  Foreman's waiting dialogue and continue. A player can decline the follow-up
  teleport and still regain control.
- Includes the direct LAN listen-address setting from 0.66.66. All computers
  need **0.66.67**, protocol **69**.

## 0.66.66

- Direct hosts can bind to their Ethernet or Wi-Fi IPv4 address to keep sessions
  on that adapter when a VPN advertises an overlapping subnet.
- All computers need **0.66.66**, protocol **69**.

## 0.66.65

- The 24 remaining quest objectives now follow existing game milestones. The checklist
  records two-player evidence for all 562 objectives across fresh starts and prepared saves.
- The host reserves each shop for one trader. Closing an unpaid basket returns its stock,
  and players can still trade at separate shops at the same time.
- Work reachability uses the acting player's collider, so a departing player cannot block
  the remaining players' work. The first scout wake restores movement when the scene
  has returned control and left the keeper's body frozen in the yard.
- All computers need **0.66.65**, protocol **69**.

## 0.66.64

- Hair style, color and other appearance changes publish as soon as you confirm them in the F11 customization window. Canceling a preview keeps your previous look.
- Other players see the full overhead load when you carry multiple logs. Picking up or dropping an item updates the visible load for the party.
- Joining players ignore early movement packets until the game has attached the relevant player records.
- All computers require **0.66.64**, protocol **68**.

## 0.66.63

- Remote combat animations keep playing between position updates. Each sword, spear or bow cue plays once for each viewer.
- Both players see hit feedback for confirmed strikes and see matching combat health. The host checks each target separately when a guest swings through more than one enemy.
- All computers require **0.66.63**, protocol **67**.

## 0.66.62

- Guests can purchase newly unlocked station upgrades and porter stations immediately. The host receives the blueprint unlock before it checks the purchase.
- Powered basement factory conveyors resume after the factory cleanup, including in saves that still carry the workshop's conveyor pause.
- Active story replays let their NPCs finish scripted movement and give guests time to hear the last lines before regrouping.
- All computers require **0.66.62**, protocol **66**.

## 0.66.61

- The host starts the tutorial armor conveyor when a guest queues the job and resumes a pending armor job left by an earlier session.
- Covering a grave keeps the same body and covered grave on every screen, including when the guest completes the work.
- All computers require **0.66.61**, protocol **66**.

## 0.66.60

- The final Sewer Arena victory completes the quest for the party. Hosting a save with the final victory already recorded also completes its stuck journal entry.
- All computers require **0.66.60**, protocol **66**.

## 0.66.59

- Open dialogue choices update when the player gains or spends an item they require.
- Tagged actors spawned by quest effects share a world ID. A player who leaves a stuck NPC scene can reopen that actor's dialogue.
- Scenes that open with a screen fade offer guests the choice to watch or stay before the teleport.
- Shared battles keep the host's first accepted result and clear guest combat state when the battle ends.
- Tutorial skip preserves the Fairy movement target used by later scenes and restores it when an earlier skipped save is loaded.
- All computers require **0.66.59**, protocol **66**.

## 0.66.58

- Shared battles report their start and outcome once. Guest copies of battle targets are cleared before the game's battle cleanup.
- All computers require **0.66.58**, protocol **66**.

## 0.66.57

- Retired conversation choices stop accepting payment or giving rewards even if a player already had the menu open.
- Replaced world objects that register navigation during construction, including the Astrologer's portal, now use the same identity on the host and guests.
- All computers require **0.66.57**, protocol **66**.

## 0.66.56

- A quest update still reaches the party if the local game changes the journal and a later quest callback throws.
- A finished scene that restored the speaker’s controls clears inherited cinematic bars, so viewers can return to play.
- All computers require **0.66.56**, protocol **66**.

## 0.66.55

- Story changes to battle camps, including revealing the sewer arena entrance, now reach guests who stay away from the scene.
- All computers require **0.66.55**, protocol **66**.

## 0.66.54

- The watching panel closes when the speaker and viewer finish an NPC conversation and the viewer has control again.
- All computers require **0.66.54**, protocol **66**.

## 0.66.53

- Mercenary hiring and available contract upgrades now sync to the whole party, including players who decline the hiring conversation. The contract also clears for everyone when the battle spends it.
- All computers require **0.66.53**, protocol **66**.

## 0.66.52

- Viewers follow both actors in the mayor’s first tavern conversation, including the masked dialogue and the final trade choice. The player leading the scene opens the shop, and viewers regain control when the scene ends.
- All computers require **0.66.52**, protocol **65**.

## 0.66.51

- The host shares named NPCs spawned by story setup before a cutscene begins. Guests reuse the shared actors if their own setup runs too.
- All computers require **0.66.51**, protocol **65**.

## 0.66.50

- Shared replays start after the viewer has reached the scene. A failed arrival drops the replay, and stopping during travel lets the game finish any teleport already underway.
- When a finished story script leaves its input lock behind, the mod restores the scene leader’s controls and releases viewers.
- Guests can break the tutorial coffin with the pickaxe even though the game stores it in a different scene layer.
- All computers require **0.66.50**, protocol **65**.

## 0.66.49

- Town construction purchases run on the host. Everyone sees the old sign come down and receives the same building and linked merchant. The player who buys the building pays for it once.
- The party map waits until a guest’s character loads before exchanging locations.
- All computers require **0.66.49**, protocol **65**.

## 0.66.48

- A quest cutscene that takes over from an open dialogue gets its own scene offer. When a guest inserts the fifth portal fragment, the host can watch the follow-up as it starts.
- Giving the Old God his eye updates the character for the whole party, including players who skip the dialogue. Completed quests also repair this state when a co-op save loads.
- All computers require **0.66.48**, protocol **65**.

## 0.66.47

- Using a one-time story prompt clears it on the other copies, even when the game spawned the same actor with different IDs. This also works for players who decline the scene.
- When a dialogue or scripted walk throws an error during a shared scene, the mod releases the affected player. The scene leader returns to safe ground and the party keeps the progress it already earned.
- All computers require **0.66.47**, protocol **65**.

## 0.66.46

- Story actors removed by the host disappear for everyone, including players who skip the scene. An active viewer can finish the actor's dialogue before the removal applies.
- Only the player who opens the resurrection chest gets its note window. The chest objective still advances for the party.
- Guests see the Donkey arrive and can use his quest prompt. Using a shared NPC prompt removes that prompt for the other players.
- All computers require **0.66.46**, protocol **65**.

## 0.66.45

- Story scenes triggered by the same zone entry play in order. Other players follow the scene offers instead of independently starting the next scene from a mirrored quest update.
- The Donkey's departure updates on the host when the host watches a guest lead the scene.
- If a replay fails to start, its cleanup restores controls and clears the scene's screen effects.
- All computers require **0.66.45**, protocol **64**.

## 0.66.44

- Shared dialogues apply the speaker's completed choices when the game checks several answers together. Viewers can reach the native ending of conversations such as the Nun's Donkey complaint.
- Guests can use their own supplies to start shared repairs outside crafting zones, including the Nun's well. Finishing the repair advances both players' journals.
- All computers require **0.66.44**, protocol **64**.

## 0.66.43

- Quest updates follow the game's actual state changes, including delayed objectives.
- Applying a completed quest leaves follow-ups that have already started in their current state.
- Shared quest rewards drop once when one player completes an objective. The party still receives personal starter gear for each player.
- A viewer whose replay hits a dialogue error returns to normal play.
- All computers require **0.66.43**, protocol **64**.

## 0.66.42

- Players who watch Larry's conversation also see the bandit cutscene that follows it.
- The forest explosives quest awards one dynamite to the party. Clearing the quarry opens its entrance for everyone, including players elsewhere in the world.
- All computers require **0.66.42**, protocol **64**.

## 0.66.41

- The mayor's forest-pass follow-up plays for everyone in the shared scene. Viewers follow the speaker's answer and can open the Royal Mailbox afterward.
- The mailbox certificate, forest pass, and royal pardon each drop once for the party when their quest issues them.
- All computers require **0.66.41**, protocol **64**.

## 0.66.40

- Story characters still sync when their scene starts during save loading, before the host opens the session.
- Only the player leading a scene activates its story zones. Remote avatars and spectators arriving or regrouping during a replay no longer start a second guard scene at the forest gate.
- All computers require **0.66.40**, protocol **63**.

## 0.66.39

- Guests receive story characters and objects that appear while their copy of the world is loading. This fixes the missing nun and her conversation prompt when the foreman's letter scene plays during a join.
- All computers require **0.66.39**, protocol **63**.

## 0.66.38

- Watching the Doctor's cure conversation now continues into the tavern scene. The viewer stays with the same scene and sees Linda's part of the conversation.
- All computers require **0.66.38**, protocol **63**.

## 0.66.37

- Completing a marked quest conversation clears its prompt for everyone. This prevents Albert and Linda's completed notebook conversations from starting again on another player's screen.
- Hosting or joining also clears those stale prompts from older co-op saves when the quest is already complete.
- All computers require **0.66.37**, protocol **63**.

## 0.66.36

- Shared replays reuse the same uniquely tagged NPC after it moves, preventing a second Doctor from appearing during the basement encounter.
- A guest's own cutscene can move story NPCs without the host's cached position pulling them back. When the host finishes watching, the host shares the updated positions.
- All computers require **0.66.36**, protocol **63**.

## 0.66.35

- Shared scenes replay repeated dialogue choices in order. A fast player can answer several Astrologer questions while the other player catches up.
- When a cutscene leads into an NPC conversation, viewers follow the scene owner's conversation. This prevents a leftover dialogue panel from blocking the next NPC.
- Shared zombie drops include the native zombie record so another player can carry, place, and use the same zombie.
- Story work markers sync even when a player declines the cutscene, including the port repair sign after Linda's conversation.
- All computers require **0.66.35**, protocol **63**.

## 0.66.34

- Accepting a shared scene while in bed keeps your sleep vote and waits for sleep to finish or for you to get up. This prevents a queued scene from interrupting the party's rest and blocking story events that start on waking.
- Story scenes share changes to existing world objects. The port bridge finishes for everyone, including players who decline the replay.
- All computers require **0.66.34**, protocol **62**.

## 0.66.33

- Skipping the tutorial places the two village watchmen at their posts. Loading an older skipped world also moves watchmen left at the retreat positions.
- Shared conversations find the corresponding NPC when the game created a different object ID on each computer.
- Tagged objects created by shared scenes reach all players, including the unfinished boat. The game reuses an object already placed by the scene at the same spot.
- The host shares the final position of story NPCs whose scripted route ends after the scene.
- All computers require **0.66.33**, protocol **61**.

## 0.66.32

- Press **F5** or open **Pause → Co-op → Control help** to see what is holding movement or interaction. Available recovery actions include waking up, releasing a shared scene view, and releasing stuck work controls. F9 includes the last detected reason.
- When the host and a guest both start the same scripted story event, the guest joins the host's scene. The shared story stays under one scene owner.
- All computers require **0.66.32**, protocol **60**.

## 0.66.31

- Nearby players see each other's fishing poses and line, planting and fertilizer
  feedback, ladder climbing, sprint cadence, resting, sermon results, and visible
  combat animation. Scripted NPC cues also reach nearby guests outside scene playback.
- The tutorial armor view now shows on the wearer on each screen and restores that
  player's usual appearance when the armor view ends.
- Ending a replay dismisses the modal windows it opened and releases their movement lock.
- Co-op can return a falling player to their last grounded spot. F5 can leave an
  active shared scene that has locked movement.
- A corpse put in a dug grave by a guest advances the grave on the host. Older host
  saves with a corpse inside a grave still marked empty are repaired when hosted.
- Corpse drops keep their original contents. Autopsy results update the body on
  every screen, and extracted items go into the worker’s bag when there is room.
- A player can start autopsy work and another player can finish it. Viewing a
  table or grave does not reserve it.
- All computers require **0.66.31**, protocol **60**.

## 0.66.30

- Hosts and guests see each other chop, mine, gather, and craft. The work animation
  ends on the other screen when the player stops.
- All computers require **0.66.30**, protocol **59**.

## 0.66.29

- The **Player** tab in **World settings** adds a backpack size of 1–80 base
  slots, with 20 as the default. Smaller sizes retain occupied slots until
  they empty.
- **Item stack limits** lists the item catalog with search. The host can set
  individual limits of 1–9,999 for stackable materials. Existing stacks
  above a new limit are kept in place.
- **Shift-to-run speed** sets an optional sprint up to 300% of normal movement.
- All computers require **0.66.29**, protocol **58**.

## 0.66.28

- The co-op HUD and Wake up panel show how many players are asleep and who is
  still awake. During shared rest they show whose energy is still filling.
- **Pause → Co-op** shows how long ago the host's world was saved. The host can
  choose **Save and quit** to save and return to the main menu after confirming.
  A failed save leaves the session running.
- All computers require **0.66.28**, protocol **57**.

## 0.66.27

- **Pause → Co-op → World settings** lets the host set fishing stock and refill,
  resource regrowth, renewable starter iron, gathering yield, work pacing, and
  party rules. Guests can see the current world rules.
- Fishing spots have shared stock. The host settles two catches competing for the
  last fish.
- All computers require **0.66.27**, protocol **56**.

## 0.66.26

- The host settles competing seed and fertilizer edits. Supplies are spent once
  for an accepted seed or fertilizer slot change.
- Players share planting progress. The host grows the crop and sends the same
  harvest yield to everyone.
- All computers require **0.66.26**, protocol **55**.

## 0.66.25

- The host settles simultaneous pickups of logs and other large items.
  Other players see what the carrier is holding and can pick up the same item
  when it is set down.
- All computers require **0.66.25**, protocol **54**.

## 0.66.24

- Guests see the native recipe icon and bars for shared manual grave and repair
  jobs. Anyone with the required tool and mastery can help finish the same job.
- Ordinary harvesting shares one remaining-work bar so another player can pick
  up where the first player stopped.
- The host sends story NPC positions and visibility when native scenes move
  them. Late viewers and players who decline keep the same NPC locations.
- NPC dialogue offers use the event that actually takes player control,
  including named progression conversations.

All computers require **0.66.24**, protocol **53**.

## 0.66.23

- Host burial changes sync the grave, its corpse, and its decorations. Guests use
  those same objects to calculate graveyard quality.
- A five-second teleport prompt gives each player a choice for each shared scene.
  `[Coop] AskBeforeSceneTeleport = false` restores immediate automatic joining.
- The guards' bonfire script can no longer replace a real scene offer during
  the tavern conversation.
- Reusing a dialogue bubble preserves the next line's completion callback.

All computers require **0.66.23**, protocol **51**.

## 0.66.22

- Guests follow the host donkey's departure after a delivery.
- Corpse pickup is decided by the host. Both players see who is carrying the corpse,
  and setting it down updates its ground location under the same item identity.

All computers require **0.66.22**, protocol **50**.

## 0.66.21

The co-op UI keeps updating when the game's animation manager receives a cleanup
entry for an animation it already removed. This addresses the animation error that
left a guest unable to open the inventory or pause menu.

All computers require **0.66.21**, protocol **49**.

## 0.66.20

The tutorial axe stump's speech bubble clears on guest screens after the shared axe
quest completes. The prison magnifying glasses continue to follow the host.

All computers require **0.66.20**, protocol **49**.

## 0.66.19

Guests see the host's current inspection prompts at the prison gate, desk and secret wall.
When the host uses the gate or desk, its magnifying glass clears on guest screens as well.
Returning guests get the current prompts when they reconnect.

All computers require **0.66.19**, protocol **48**.

## 0.66.18

- Guests receive a player's position, facing, animation and room as soon as they join.
  A periodic update keeps stationary players visible when their bodies finish loading.
- Nearby movement is smoothed and teleports go straight to the destination. Players in
  other rooms stay hidden until they return.
- Each player's own appearance is restored after a view rebuild. The mod retries a
  redraw if the renderer is still loading.

All computers require **0.66.18**, protocol **47**.

## 0.66.17

- A guest who misses a completed host cutscene gathers at its final location once
  their controls are free. Each scene instance has its own identifier, including
  consecutive events in the same script.
- Simultaneous joiners wait in order while the host copies the world. The join screen
  shows queue position. A copy with no acknowledged progress for 25 seconds expires.
- When a transfer stalls, the guest checks its outcome with the host. The host resends
  a completed receipt or confirms that an uncommitted request can be cancelled. The
  guest restores the reserved items only after a confirmed cancellation.
- Players can open the same autopsy table or grave. The host applies each body
  move once and shares the result with everyone.
  Each new holder starts with the host's current contents.
- Host recovery shows elapsed waits. Players can open the diagnostics folder or copy
  their report path after export.

All computers require **0.66.17**, protocol **46**.

## 0.66.16

- When the host finishes a shared cutscene, guests stop replaying it, clear
  its fades and input lock, and gather at the host's final location. They won't start a queued
  replay of a host scene that's already over.
- **Pause → Co-op → Save world** writes the host's current slot without sleeping
  or advancing the day. Save between cutscenes during the tutorial, then host
  again and choose **Continue** (or **Load** to select the slot).

All computers require **0.66.16**. Protocol remains **45**.

## 0.66.15

- Detailed logging defaults to on. Guest co-op logs stream to the host with
  the guest's client ID and UTC time.
- Host **F9** gathers each responding guest's local state and recent BepInEx
  and Unity logs into one ZIP. Snapshots list which control flags are blocking
  the local player's input.
- The ZIP merges the preceding minute of control, dialogue, scene, and connection
  events. Guest F9 adds an incident marker. Guests who disconnect leave a
  timestamped last-known report when the host has received their state.

All computers need the refreshed **0.66.15** build (protocol **45**). It cannot
connect to the earlier 0.66.15 package (protocol 44).

## 0.66.14

- The road-to-the-bridge trigger waits for the preceding scout dialogue. If
  the bridge helper already ran and ended with movement locked, co-op restores
  control and ends the shared view without changing quest progress.
- Rejoining a host in North Ruined Temple loads the base terrain first and
  checks the landing before enabling movement.

All computers require **0.66.14**. Protocol remains **43**.

## 0.66.13

- New tutorial-skip worlds no longer show interaction prompts for the skipped
  prison, scout, or workshop tasks. Old tutorial-skip saves clear those prompts
  when loaded, without moving the player or changing quest progress.
- The option is now called **Skip opening tutorial for new games**. It starts
  at the crossroads with starter gear; the home, church, and graveyard
  introductions still play.

All computers require **0.66.13**. Protocol remains **43**.

## 0.66.12

- The host applies supported stationary upgrades purchased by guests, including
  the kitchen oven and table, millstone, sawmill and conveyor storage. Materials
  are charged once. A locked scripted purchase with a missing result can be
  offered again when the host opens the world.
- One-time studies count for the party; the result window stays with the player
  who studied. Stale player worker assignments are cleared when hosting starts.
- Shared production stations respect the guest's tool and mastery checks for
  both Start and queueing. Recipes awaiting ingredients can still be queued.

All computers require **0.66.12**, protocol **43**.

## 0.66.11

- **Only the leader can advance the story** also stops guests from starting
  an independent cutscene or story conversation on their own screen. Guests
  still watch scenes started by the leader.

All computers require **0.66.11**. Protocol remains **42**.

## 0.66.10

- Red, green and blue tech-point drops are shared loot. A mirrored harvest or craft
  no longer generates a private set on each machine. Any player can collect the
  shared drop, and it disappears for the whole party after the host accepts one pickup.
- When tech points are pooled, the host adds the points directly to the shared
  balance. If pooling is off, only the player who collects the drop gets the points.

All computers require **0.66.10**. Protocol remains **42**.

## 0.66.9

- Fixes an ambiguous reflection lookup in replayed scene flow nodes, observed in
  the donkey/autopsy tutorial. Hidden generic `value` properties resolve to the
  most-derived declaration instead of throwing out of the dialogue continuation.
- Co-op speech-bubble completion callbacks run once. Replacing a bubble while its
  previous callback starts another line for that same speaker no longer invokes
  the old callback recursively. `[Coop] GuardDialogueCallbacks` defaults to true.
- Includes `Disable-GK2EpicOverlay.ps1` for the separate native Epic overlay crash
  recorded on the host. With the game closed, run it from the extracted game root
  using PowerShell. It backs up and changes only this game's EOS configuration.
  Restore its `.before-coop-overlay-*.bak` file to undo it. This disables the Epic
  overlay UI; the global Epic installation and other games are unchanged.

The script uses the EOS plugin's documented `DisableOverlay` platform flag:
[EOS Unity plugin FAQ](https://github.com/EOS-Contrib/eos_plugin_for_unity/blob/stable/com.playeveryware.eos/Documentation~/frequently_asked_questions.md).
The recorded fault was `EOSOVH-Win64-Shipping.dll`, access violation `0xc0000005`;
that native crash report does not establish the cause of every guest's exit.
All computers require **0.66.9**, protocol **42**. Personal saves are retained.

## 0.66.8

- **Pause → Co-op → Export diagnostics** saves a local ZIP under
  `BepInEx/GK2Coop-Diagnostics`. It contains a current session snapshot and recent
  BepInEx/Unity log tails. It does not include saves or upload anything.
- Hosts have **Pause → Co-op → Host recovery** with scene controller names,
  current connection/loading status, world-copy sending progress and players still
  needed for item receipts, battle entry or sleep/energy.
- A host watching a scene can release their own view through the normal stop path.
  Return-home unstuck retains its existing scene/combat/sleep checks. Neither action
  completes another player's scene or advances a quest.

All computers require **0.66.8**. Protocol remains **42**.

## 0.66.7

- Native chest withdrawals and deposits are approved by the host, with duplicate-request
  protection and inventory receipts retained across reconnects. Nested organ inventories
  retain native handling and rich synchronization.
- Give ordinary items to nearby players through the inventory context menu. The host
  handles capacity changes and creates any overflow drop after recording the receipt.
- The world map shows named party markers. Pause → Co-op offers **Go to**, host-only
  **Bring here**, and **Unstuck: return home**. Hosts can disable player-to-player travel
  with `[Coop] AllowPlayerTeleport = false`. Travel waits during sleep, scenes and combat.
- The watching panel names the scene controller. Missing owner heartbeats release a
  stalled viewer without marking an unfinished quest complete.
- Completed remote repairs retain their object identity and reach late joiners.
- Shared combat sends the final battle stage and victory landing to all participants.
- A guest's native Start craft action now starts the host's recipe, including automatic
  recipes that normally wait for an operator. Queueing alone retains its native meaning.

All players require **0.66.7, protocol 42**. The eight-process encounter test used
headless private copies; rendered UI checks used up to three copies. Full campaign,
long-session stability and performance on eight separate computers remain unverified.

## 0.66.6

- Optional **Skip tutorial for new games** starts at the crossroads after giving the
  medallion at the gate, with an equipped axe, pickaxe, sword and armour. Continue and
  existing worlds retain their progression and location. Hammer and shovel are earned later.
- Tutorial hammer and shovel are shared as personal gear, alongside the original starter
  equipment and medallion. Late joiners receive gear the party has already earned.
- An already placed corpse can satisfy the active tutorial autopsy placement step.
  Watching the donkey scene does not fire another body delivery on each guest PC.
- Guests can claim inspirations and purchase shared perks with leader-only story mode on.
  Claims use the guest's faith; the host checks the shared level and rejects stale claims.
- Players pass through one another to avoid blocking blueprint exits.
- Sleep ends at full energy, clears tiredness, and lets each player wake early.

All players require **0.66.6, protocol 39** for this release.

## 0.66.5

- Shares key tutorial rewards once per player, including the medallion. Cutscene recovery clears camera fades and returns control.

## 0.66.4

- Clears the scripted sleep fade and restores controls on wake-up. Shared scenes regroup players and F9 captures the active locks.

## 0.66.3

- Loads the prison's dependent scenes so both players can use the coffin. Shared replays follow the triggering player's dialogue.

## Upstream releases

Fabio Unterholzer started the MIT-licensed mod. The upstream history includes 0.65.4 through 0.65.6 and Frederic Stadler's compatibility and documentation work. See [Credits](CREDITS.md).

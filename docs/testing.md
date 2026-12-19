# Testing

## Without the game

```powershell
python tests/Check-Messages.py
python tests/Check-Translations.py
```

These checks run on GitHub. The live tests require a local game installation
and use copies with separate save directories. [Public results](verification/README.md)

## Live regression

On Windows, use PowerShell 7 and a .NET SDK. Configure the game path for the build.
[Build guide](build-and-release.md)

Create two disposable game copies with the game's normal files and BepInEx 5.
Use the test scripts to copy your own installation into the ignored `testbed`
directory.

```powershell
.\scripts\Setup-LocalCoopClient.ps1 -ClientPath testbed\GK2Coop-FullHost
.\scripts\Setup-LocalCoopClient.ps1 -ClientPath testbed\GK2Coop-FullClient
.\tests\Verify-FreshHostJoin.ps1
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -GatherAndCraftOnly
```

The progressed-save harness uses a private copy of a suitable save under
`artifacts/save-backups/test-world/` named `Steam_1.dat` and `Steam_1.info`.
Choose a checkpoint with the stations and quests required by the test. The
release test runner writes its summaries under `testbed/GK2Coop-Artifacts/`.

```powershell
.\tests\Run-Regression.ps1 -Only worldcopy,menu
.\tests\Run-Regression.ps1 -Profile Full
```

The harness checks personal save hashes when it removes the test processes.

### Zombie points and talents

Use a private progressed save pair in the test environment and supply its path without the `.dat` or `.info` extension. The test adds a worker to a disposable copy. Build the mod and gameplay probe in Release mode first. The dedicated run also needs a third private copy at `testbed/GK2Coop-Third`.

```powershell
.\tests\Verify-ZombieProgress.ps1 -Fixture path\to\checkpoint
.\tests\Verify-ZombieProgress.ps1 -Fixture path\to\checkpoint -Dedicated
```

The test checks grant permissions, the points preview, open talent windows, duplicate purchase requests, pickup and placement, and persistence after restarting the host and rejoining. [Results](verification/README.md)

### Native regrowth and the Nun's church walk

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -RegrowthAndNunOnly -PostBoatFixture path\to\before-sermon-checkpoint
```

Use a checkpoint with the church quality objective in progress. The two private
copies check startup, two successive native growth stages for trees and bushes,
and the Nun's church conversation with the viewer joining from Prison. The
scenario checks the NPC's final position, shared quest state, and input release.

### Waystones and session recovery

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 5 -Headless -SessionRepairOnly
```

The scenario uses the native waystone map on the host and a guest, checks a shared
chest with different local limits, and calls the zombie status widget while its
assignment is missing. It also checks timed craft takeover after a disconnect
and a full-party rejoin and rest on the direct IP transport.

### Quest turn-in prices

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -QuestTurnInsOnly -AnimationDelayMs 175 -PostBoatFixture path\to\early-checkpoint
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -QuestTurnInNpcOnly -PostBoatFixture path\to\church-checkpoint
```

The first run compares native prices on both rendered copies for all five
rates. It checks all 30 eligible and 39 unchanged hand-ins. It stages
inventory and quest state for the pottery, writing supplies, and captain's
beer buttons, then exercises the game's native debit and quest completion
handlers. Both players try to pay with enough stock. The writing test also
checks insufficient stock and a guest authorization while the host presses
before replication arrives. The beer test checks that changing the rate
rejects an old quote and that reopening updates the price.

The second run uses a save with the Nun present and the writing hand-in still
available. It exercises the host's Party menu and the native conversation
while the host watches. [Quest hand-in rules](quests.md#world-setting)

### Crew world options

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -CrewOptionsOnly -PostBoatFixture path\to\progressed-checkpoint
```

Use a private checkpoint after the opening home conversation. The run
checks host-only settings and defaults, a native seed restock, competing
contributions to a town order, and two keepers eating once each. It stages
the accepted Donkey schedule and calls the native delivery quantity with
normal and spare capacity. It also runs native work ticks using each
keeper's tool and energy on one production job, and enters a later Sewer
Arena round with a guest who declines and again with a guest who joins.
[Crew settings](world-settings.md#crew-options)

### Windows headless server

Use three disposable copies at `testbed/GK2Coop-Peer6`,
`testbed/GK2Coop-Peer7`, and `testbed/GK2Coop-Peer8`. Build the mod and
GameplayProbe in Release. Supply a checkpoint with the Fairy swamp map
objective still available, with both save files named `Steam_1`.

```powershell
.\tests\Verify-DedicatedServer.ps1 -Checkpoint path\to\checkpoint
```

The test runs the package launcher against the copied save, uses normal
world-copy joins from two rendered clients, and verifies the null graphics
device, save lock, empty-world clock, world settings, and automatic saving on
shared rest. It completes a native quest objective from a prepared checkpoint
and checks the quest, each guest inventory, and world settings after restart.
The milestone passed against game 1.012.7 in three processes on one Windows PC.
[Server setup](headless-server.md)

Run the startup checks against any valid `Steam_1.dat` and `Steam_1.info` pair.
They exercise invalid settings, missing save files, a busy UDP port, and the
config and save-slot locks. A failed start must explain what happened and
leave the fixture files intact.

```powershell
.\tests\Verify-DedicatedServerStartup.ps1 -Checkpoint path\to\checkpoint
```

The Windows LAN run used two physical PCs. The server shared a PC with one
rendered guest. The other guest joined over Ethernet. Both guest profiles,
shared quest progress, and settings survived a restart, a forced stop after
an autosave, and a backup restore. On 0.66.129, a guest accepted a cutscene
from another area while the server deferred a save. Both guests regained
control, and the queued save completed. A guest started each Palace battle
round. Defeat and victory completed on all copies, and a guest received the
item reward once. Windows Task Scheduler loaded a copied save after reboot
and the other PC joined before anyone had to sign in to the server PC.

The operator checks use two rendered guests. They exercise one-time
pairing, rejection of ordinary guest changes, live setting broadcasts,
config-pinned rules, an operator save, reconnect authentication, removal of
another guest, and revocation. The full run also rotates backups, refuses a
restore while the world is open, and restores quest progress, settings, and
both inventories. Use `-OperatorUiOnly` on `Verify-DedicatedServer.ps1` for
the UI check. It captures pairing, server administration, regular and narrow
settings layouts, removal confirmation, and queued and completed saves. It
also checks the settings Back button, controller B, and removal cancellation.
The Party tab check changes a live crew rule and verifies that a server-pinned
rule displays its value with the server configuration note.
The permissions check pairs a save-only operator, updates access live, and
pairs a second operator with the same full access. It also checks a shutdown-only
operator, cancellation, a deferred save before exit, and reconnect with the
updated permissions. The full server run also loads an older operator registry.

### Party settings

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -CrewSettingsUiOnly -PostBoatFixture path\to\progressed-checkpoint
```

The two rendered copies click the host's five toggles in both directions,
step shop stock from Off to 100%, and reset it by selecting the percentage.
The guest's read-only values update live. The test reopens the stored world
rules and captures the normal and narrow layouts.

### Main-menu dedicated server

```powershell
.\tests\Verify-DedicatedMenu.ps1 -Checkpoint path\to\progressed-checkpoint
```

The test clicks the Windows game's **Dedicated server** menu, imports a
private save, edits the port and a world rule, and launches the separate
graphics-free runtime. A guest joins and pairs with a code issued in the menu.
The test changes the guest's permissions, requests a backup, cancels a stop,
then confirms shutdown. It restarts the server and joins with the local game's
**Join server** button. It checks the original save and boot file hashes.

### Everyday animation and appearance

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -WorkAnimationsOnly
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -EverydayViewsOnly
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -EverydayViewsOnly -AnimationDelayMs 110
.\tests\Verify-Reliability.ps1 -PlayerCount 3 -EverydayViewsOnly -AnimationDelayMs 110
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -ZombieCarryOnly -AnimationDelayMs 110
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -ZombieMotionOnly -AnimationDelayMs 110
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -RemoteArmsOnly
```

The rendered tests compare both game views, then check native animation state,
held item IDs, and shared work. The two-player case interrupts a fishing cast by
changing rooms, checks that the window and controls clear on the actor and the
pose clears on both copies, then starts another cast. The three-player case checks
guest-to-guest crafting and appearance and a rejoin during a carry. The zombie
case compares the rendered mesh and palette when each player picks up the same
worker, then checks that placement clears the carry pose on both screens.
The zombie motion case starts a native path and checks that both copies play the
walk clip at the same pace and facing, then switch from walking to idle and working.
The guest rejoins while the worker is still working and sees the current pose.

### Personal cutscene preferences

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -CutscenePreferencesOnly -PostBoatFixture path\to\first-sermon-checkpoint
```

The private checkpoint has the first sermon objective and its earned prayer.
The two-player run opens the settings before and after connecting, checks local
persistence, tests nearby and distant invitations and regrouping, and advances
the guest's live sermon replay after the host has already finished it.

### Gameplay catalog audit

`tests/Verify-Reliability.ps1 -PlayerCount 2 -GameplayAuditOnly -Hold`
exports each copy's catalog to an evidence directory. Use the focused
`tests/Check-Audit*.ps1` scripts with that directory. A prepared fixture
checks the listed definition and behavior on both copies. The public catalog
preserves per-entry notes and marks inactive entries as references.
[Gameplay and reference data](verification/README.md)

### 0.66.65 quest, trading, and first wake-up checks

The first-sleep stall was reproduced from a fresh start and fixed. In the
retest the host finished the outhouse after the guest disconnected. The
returning guest received the completed objective. Both directions of the
last-item trade and canceled baskets also passed.

### 0.66.66 direct join on separate PCs

Two PCs joined over Ethernet. Binding the host to its Ethernet IPv4 address
worked around an overlapping VPN route. [Direct join setup](install.md#play-on-a-home-network)

### Two B3 encounters and the refugee follow-up

The two-PC campaign finished the original B3 encounters and their follow-up,
and the party kept the result after a fresh world copy.

### Ending of the continuous two-PC campaign

The campaign reached the Palace and credits. Both journals kept the ending
after Save and Quit, Continue, and a fresh Ethernet copy. The players regained
control at the same location.

### 0.66.126 opening barricade health

The private host applied native damage to the three original opening
barricades. On 0.66.125 the host showed 20 HP and the guest showed 30.
On 0.66.126 both showed 20 HP, including after a fresh copy. Both copies
removed the originals at zero health, and the middle barricade left one
matching visible replacement. [Reference review](verification/reference-review.tsv)

### 0.66.137 Crew achievements

The LAN run used a Windows host and a headless Windows guest on a separate PC.
Both Crew menus showed Many Hands at 1/2 after the host's first work cycle.
The guest finished the same native batch and both keepers earned credit after
it produced output. The order and meal awarded personal credit to both
participants and added one happiness each. Many Hands was earned with rewards
off. Enabling rewards did not pay it retroactively. Repeat serving requests
and toggling tracking off and back on preserved the earned state. After the
host saved and the guest left and copied the world again, both players kept
all three unlocks and the same happiness total.

To run the focused regression on two private copies, use
`tests/Verify-Reliability.ps1 -PlayerCount 2 -CrewAchievementsOnly -PostBoatFixture <fixture-folder>`.

### 0.66.138 Production milestones

The LAN test used private copies on two Windows PCs. The guest dug four
sand and both totals advanced from 24 to 28. Adding sand to the guest's
inventory left the total alone. The two copies showed the same Crew progress
and the same host-set rates. At +20%, five manual ticks advanced six ticks.
The +50% and +100% tiers replaced the lower bonus. A bread batch and a growing
beet crop advanced twice as far with +100%. The ripe crop added one shared
farming credit and a completed woodworking batch added one board. A zombie
at the same test sawhorse worked at normal speed with its switch off and
twice as fast with it enabled. The dedicated zombie sand station added its
output to the same sand total as player digs. The host edited a percentage
in Pacing and the guest saw the new read-only value. The guest copied the
world again and kept the shared totals and customized rates.

Run `tests/Verify-Reliability.ps1 -PlayerCount 2 -ProductionMilestonesOnly -PostBoatFixture <fixture-folder>`
for the focused regression.

### 0.66.139 Production bonus limits

On two Windows PCs over LAN, the host set +500% in Pacing. The guest saw the
same value, and +501% was rejected. The active rate changed at exactly 500
and 1,000 units on both copies. With the corrected harvest hook, one boosted
guest hit produced four sand once. Manual and timed work moved six times as
fast at default pacing. The maximum combined pacing and milestone bonus
finished a single sawhorse batch, credited four flitches, and ripened one
beet bed. The zombie switch applied the same ceiling to a sawhorse zombie.

Run `tests/Verify-Reliability.ps1 -PlayerCount 2 -ProductionLimitsOnly -PostBoatFixture <fixture-folder>`
to repeat the maximum-rate checks.

### 0.66.140 Dedicated spawn and join cancellation

`tests/Verify-JoinCancel.ps1 -PreSpawnSave <pre-spawn-folder> -PrisonSave <playable-prison-folder>`
uses two private game copies and loopback networking. Give it one native
`Steam_1.dat/.info` pair captured before the opening prison teleport and a
second pair saved after the opening dialogue. The test checks that startup
refuses the first save without editing it, that Cancel returns from an
unanswered port and a paused world transfer without leaving a copy, and that
the same guest can retry and regain control in the prison.

### 0.66.141 Dedicated server item grants

Run `tests/Verify-DedicatedServer.ps1 -ItemGrantsOnly -Checkpoint <fixture-folder>`.
The headless server and two rendered guests verify the item grant permission,
recipient selection and item search, delivery to one backpack, rejection for
insufficient space, and the exact item count after a server restart and rejoin.

### 0.66.142 Dedicated server story recovery

Run `tests/Verify-DedicatedServer.ps1 -StoryRecoveryOnly -Checkpoint <fixture-folder>`
with a private copy of a save after the barricade battle while the town gate
quest is still in progress. The test uses a headless server and two rendered
guests over loopback. It checks the server-side permission, recovery through
the native gate trigger, dialogue continuation, and matching quest journals.
It also checks the actual crossroads landing, a regroup deferred by a busy
guest, rejection of a repeated recovery, and the completed quest after restart.

### 0.66.143 Active quest recovery

Run `tests/Verify-DedicatedServer.ps1 -QuestRecoveryOnly -Checkpoint <fixture-folder>`
with a private save where **Search Pockets** is in progress and the tutorial
corpse and certificate are still on the autopsy table. The test uses a headless
server and two rendered guests. It checks permission enforcement, the morgue
prerequisites, the game's follow-up scene, and regroup at its recorded end.
It also tests a different quest step with and without a recorded native event.

### 0.66.144 Single story leader

Run `tests/Verify-Reliability.ps1 -PlayerCount 2 -LeaderOnly` to verify that
the regular host advances the story, the nearby guest watches the autopsy
scene, and the guest can still use shared storage and rest. The test also
switches back to **Anyone** and confirms the guest can start a scene.

Run `tests/Verify-DedicatedServer.ps1 -StoryLeaderOnly -Checkpoint <fixture-folder>`
with a private early-morgue save. Two rendered guests verify one shared quest
journal, one replay of the native autopsy scene, and one arrival at the ending
for a distant guest. They also verify the option to stay, operator permissions,
and automatic reassignment after the story leader disconnects.

### 0.66.148 Quest marker check

Run `tests/Verify-DedicatedServer.ps1 -StoryMarkersOnly -Checkpoint <fixture-folder>`
with a private prison-start save. The headless server and two rendered guests
check permission enforcement, removal of a completed magnifier from the HUD,
and preservation of active and unrecognized markers. The test also checks
that underlying interaction events and quest states survive the check and
that returning guests reapply it.

### 0.66.152 In-game host tools

Run `tests/Investigate-Prison.ps1 -HostTools -Fixture <fixture-folder>` with a
private save pair named `Steam_3.dat` and `Steam_3.info`. Use the morgue checkpoint
with Search Pockets active and the body and certificate on the tutorial autopsy
table. The test checks who can use each tool, exact item delivery, full-backpack
feedback, the F4 handler, recovery prerequisites, shared quest advancement, and
the scene ending used for regrouping.

### 0.66.151 In-game host

Run `tests/Investigate-Prison.ps1 -ListenHost -Fixture <fixture-folder>` with a
private prison checkpoint named `Steam_3.dat` and `Steam_3.info`. The test opens
the host's **Co-op → World → Check quest markers** page, verifies that both copies
hide a completed marker and keep a current one, and checks the return to the World
menu. It also exercises the Scout wake-up, guest-to-host harvesting handoff,
and colored pickups with a player hosting from the game.

### 0.66.150 Scout house and pickup notices

Run `tests/Verify-DedicatedServer.ps1 -ScoutHouseOnly -Checkpoint <fixture-folder>`
with a disposable day-one tutorial save. The story leader runs the native Scout
sleep scene while the second guest is in the house. The test checks that both
guests regain control and that a delayed offer from the server does not replay the
scene. It then checks that both guests see the same pile and progress bar and that
the second guest can finish clearing it.

Set `GK2COOP_TEST_TRACE_HUD=1` when running `tests/Verify-Reliability.ps1 -PlayerCount 2 -TechDropsOnly`
to check the pickup HUD. Red, green, and blue points should update the shared
balance. Actual item pickups and coin changes should display their amounts, and a
zero-coin update should produce no notice.

### 0.66.149 Pickup notices and town harvest

Run `tests/Verify-Reliability.ps1 -PlayerCount 2 -GatherAndCraftOnly` to
verify that both host and guest can collect ordinary drops. The collector sees
the native item name, icon and count on their screen.

Run `tests/Verify-DedicatedServer.ps1 -TownHarvestOnly -Checkpoint <fixture-folder>`
with a private copy of the world with the barrel intact near the scout bridge.
Two guests check progress on the barrel whose work dock is across the outdoor
scene boundary, then finish clearing it with normal F input.

### Fresh headless tutorial and first burial

The 0.66.144 run used Game 1.012.7, a private day-one save taken after the
opening prison dialogue, a null-renderer dedicated server, and two rendered
guests over Windows loopback. It used native interactions from the first
chain through the pickaxe, starter gear, first sleep, and marked grave. Both
guests received one set of starter gear. All three copies agreed on the
first donkey delivery, the original corpse through autopsy and burial, the
grave marker and rating, and the completed burial tutorial. Both players
regained control.

The original run needed a leader transfer to the key holder, a retry after
a backward scout teleport, the existing gate recovery after the battle, and
release of the dedicated keeper's UI lock at the morgue and grave. The
corrected build was retested from the fresh prison save through the initial
scout arrival. The second guest collected the original prison key, the same
leader continued, only the leader saw the note, and each initial scout scene
played at most once for each guest. Focused tests used a prepared post-battle
save for the two native gate choices and an occupied autopsy table for the
placement objective with the server's UI locked. The gate fixture verified
both choices, with the complete retreat sequence still requiring a fresh run.
The final 0.66.145 package also confirmed both guests retained control in
the morgue. The same native tutorial window closed and ran its callback on
the headless server, while it stayed open for the guest who opened it.
On loading an already occupied table, the headless server waited for the
first playable guest before firing the placement trigger. The autopsy scene
then completed on the server without operator input. Both guests closed their
own tutorial pages and regained control with zero scene replays. The server
saved and shut down cleanly.

## Contribution board regression

Build the mod and `tests/GameplayProbe/GameplayProbe.csproj` in Release mode first.
`tests/Verify-Contributions.ps1 -Fixture <checkpoint-path-without-extension>`
runs against a copy of a progressed world with the home fishing spot unlocked.
It uses two private game installs and checks both directions of a crafting
handoff, timed pickup, individual catches, zombie production, tree work, and
farming. It opens the board on both peers and restarts from the private host
save to compare the session and all-time counters.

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

### Everyday animation and appearance

```powershell
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -WorkAnimationsOnly
.\tests\Verify-Reliability.ps1 -PlayerCount 2 -EverydayViewsOnly
.\tests\Verify-Reliability.ps1 -PlayerCount 3 -EverydayViewsOnly -AnimationDelayMs 110
```

The rendered tests compare both game views, then check native animation state,
held item IDs, and shared work. The three-player case adds delay and checks
guest-to-guest crafting and appearance and a rejoin during a carry.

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

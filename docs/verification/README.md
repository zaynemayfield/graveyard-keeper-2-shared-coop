# Multiplayer verification

## 0.66.189 release checks

The zombie progression tests used private game copies on one Windows PC. The regular session had a host and a guest. The dedicated session had a headless host and two guests.

| Check | Result |
| --- | --- |
| Grant points through the menu | The open zombie window and all peers showed 500 red, 600 green and 700 blue points. |
| Request the same talent twice | The worker gained one talent and paid its cost once. |
| Pick up and place the worker, save, restart and rejoin | The balance and talent stayed with that zombie on each copy. |
| Check access | Ordinary guests could not grant points. The server rejected a save-only operator's request and accepted it with the grant permission enabled. |

[Run the progression checks](../testing.md#zombie-points-and-talents)

## Gameplay catalog through 0.66.126

The catalog audit covers game 1.012.7. The checked entries combine native actions in private game copies, prepared fixtures, and checkpoints. The public files record the results and their scope. Raw logs and saves stay with the test environment.

| Gameplay area | Passed | Reference |
| --- | ---: | ---: |
| Equipment | 59 | 0 |
| Fishing | 28 | 5 |
| Garden items | 27 | 0 |
| Harvest objects | 350 | 2 |
| Item pickups | 822 | 0 |
| Recipes | 1,090 | 23 |
| Stations and interactions | 289 | 23 |
| **Total** | **2,665** | **53** |

[Per-entry gameplay results](gameplay-checklist.tsv) · [Final review of 56 references](reference-review.tsv)

## Quest coverage

The [quest checklist](../quest-checklist.md) records two-player completion evidence for all 562 catalogued objectives. It includes visible and hidden objectives. One campaign on separate PCs went from prison to the credits and verified the ending after a save and Ethernet rejoin. Some checks used scripted controls, calendar advances, or supplied prerequisites.

## Final reference review

Three originally placed barricades moved from reference to pass. A host and guest saw the same remaining health, the guest retained the damage after copying the world again, and both games agreed on removal or replacement. The other 53 entries lack a playable placement or setup, or represent display or lookup data.

## Remaining release verification

- Repeat the packaged 0.66.189 tests across separate physical PCs.
- Measure longer play and reconnects with three or more physical PCs. Earlier eight-player checks used headless processes and rendered tests used up to three local copies.
- Check Steam invitations and a world copy across separate accounts over the internet. The documented automated Steam case used one account.

[Run the tests](../testing.md)

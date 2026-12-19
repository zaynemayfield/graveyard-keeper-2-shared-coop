# Quests

This fork adds the host-owned LeaderOnlyProgression setting; see [shared party co-op](party-coop.md).


Quest progress is shared: one player doing the work advances the story for everyone.

## How it works

- The mod sends a quest update after the game changes its state. A delayed action sends its
  update when the native timer fires.
- A committed quest update still reaches the party if a later game callback throws. The
  original error remains visible in the game, and the receiving copy applies its native effects.
- Receivers use the game's own `QuestSystemData` methods. They skip duplicate updates,
  unknown IDs, and updates to finished or canceled quests. The host forwards a guest update
  after applying the change.
- Tagged actors spawned by native quest effects use the same world ID on both peers. Reapplying
  the same effect reuses the actor while it still exists.
- The final Sewer Arena quest completes on the host's native victory. A hosted save with the
  recorded victory stage also resolves the active entry left behind by an earlier build.
- The host also reconciles 24 objectives that shipped with absent or disabled completion
  triggers. Their entries follow existing milestones such as native battle results, warehouse
  orders, and installed factory equipment. For the two resurrection objectives, each
  graveyard rating threshold issues its authored shared reward once.
- Completing an interaction quest clears its used prompt by object definition or story tag.
  A prompt still used by another active quest stays available.
- When a completed objective removes an alternate interaction cue, the host also closes the
  hidden interaction quest if its sole effect completes that same objective. The shared
  journal therefore agrees whether a player uses the cue or reaches the area trigger.
  This also repairs a previously saved journal with the unused entry still active.
- Returning the Old God's eye also updates his persistent appearance for players who skip
  the conversation and for co-op saves that already recorded the hand-in.
- Jeffry's pottery trade unlocks a personal basic fishing rod for each player. Players who
  already have a rod keep it. A full backpack delays delivery until there is room, and players
  who join a world with the quest already completed can receive their reward too.
- The [join snapshot](joining.md) replays the transitions made since the host's session began.
- Story scenes that a transition starts play only for the player who caused them; the others
  are asked whether to watch ([story scenes](scenes.md)).

## Files

[CoopQuestSync.cs](../src/GK2Coop/CoopQuestSync.cs) and [CoopLegacyQuests.cs](../src/GK2Coop/CoopLegacyQuests.cs).

## Messages

`GK2Coop.Quest.v2` carries quest updates. Compatibility completions originate on the host.

## Settings

`[Coop] ShareQuestProgress` (true).

## Tests

The [co-op quest checklist](quest-checklist.md) lists the quests in the installed game
and records which objectives have passed two-player playthrough checks.
The [completion notes](quest-checklist.md#compatibility-objectives-in-10127) document
the replacement milestones and two-player retests for game version 1.012.7.

Regression runs `knowledge`, `mix`.

`tests/Verify-Reliability.ps1 -PlayerCount 2 -FishingRodOnly` checks the pottery hand-in,
personal rod delivery, a full backpack, and returning and new guest profiles.

## Quest turn-in scaling audit

Game 1.012.7 loaded **562 quest definitions** and **272 addressable visual scripts**
in the private audit. There are **78 consumed item prices on 69 objectives** in the
native quest dialogue data. All 69 have a matching native answer with no graph
override of that price. The [quest-by-quest audit](verification/quest-turn-in-audit.tsv)
records each objective's finish trigger, item prices, other dialogue requirements,
linked graphs, and evaluation.

| Dialogue item prices | Objectives | Treatment |
| --- | ---: | --- |
| Ordinary goods | 30 | Eligible for the optional party-size increase. |
| Supply or inventory needs a closer check | 7 | Check early candle and bell availability, paint and factory-production unlocks, and the bag space needed for extra equipment. |
| Story items or progression resources | 32 | Use the authored amounts for keys, documents, portal fragments, faith, and other special costs. The Sluice issues exactly three potatoes for Linda's hand-in. |

The other **493 objectives** have no consumed item price in the quest dialogue
table. Four have explicit custom answer data linked to their quest phrase or finish
trigger. Mercenary upgrade payments are an example. Crafting, building,
warehouse orders, showing an item, and bringing a corpse belong to separate game
systems. Those paths require their own review if their costs are ever scaled.

Eligible hand-ins include the village wheat and pottery,
the blacksmith's boat planks, the Nun's paper and ink, Foreman steel and
repair kits, Pardon ink, and the fisherman's fillets.

### World setting

Open **World settings → Party → Quest turn-in increase per extra player**.
Choose **Off**, **25%**, **50%**, **75%**, or **100%**. The default is **Off**
for new worlds and saves without a stored value. The amount for each eligible
line is the base amount times `1 + increase × (players − 1)`, rounded up.
The player count includes the connected keepers admitted to the world and
excludes the headless server's internal player record.

| Nun's writing supplies | Paper | Ink |
| --- | ---: | ---: |
| One player or Off | 5 | 2 |
| Two players at +25% | 7 | 3 |
| Two players at +50% | 8 | 3 |
| Three players at +50% | 10 | 4 |
| Four players at +100% | 20 | 8 |

The dialogue uses one quote for the displayed quantity, availability, and
deduction. If a settings or roster change makes that quote stale, reopen
the dialogue before paying. Players can pool supplies by trading them to
the player making the hand-in.

The host authorizes one player to pay against an active quest, even with
scaling Off. The game's normal answer handles the inventory debit and quest
effects. When two players submit the same quest, the other player keeps their
stock and receives the same shared quest progress. This applies to the 30
eligible native prices when shared quest progress is enabled.

### Reproduce the audit

Build the mod and GameplayProbe in Release. Run against a private checkpoint
with `Steam_1.dat` and `Steam_1.info`.

```powershell
.\tests\Export-QuestCosts.ps1 -Checkpoint path\to\checkpoint
python tests/Build-QuestCostAudit.py path/to/audit/world docs/verification/quest-turn-in-audit.tsv
```

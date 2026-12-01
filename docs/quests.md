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

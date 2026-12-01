# Tech tree, recipes and action gems

This fork also shares money, talents and inspirations; see [shared party co-op](party-coop.md).


One tech tree and one recipe book for everyone. Action gems (red, green and blue tech points)
are one pool by default.

## Knowledge

[CoopKnowledgeSync.cs](../src/GK2Coop/CoopKnowledgeSync.cs). Learned techs, recipes, buildings,
alchemy formulas, dialogue phrases, organs, unlocked character-window and tech-tree tabs, and
known map zones live in `GameSave.knowledgeSystem`, which is world state.

- Every couple of seconds each machine compares the lists with what it last saw and sends only
  what is new (`Knowledge`); the host applies a joiner's news and passes it on.
- Knowledge only grows: what one player learns, everyone knows.
- A learned tech is applied with the game's own `TechDef.Unlock(free: true)`, so its recipes,
  buildings and perks follow without charging the receiver.
- A joiner receives the host's whole knowledge on joining.
- A guest's station purchase sends the unlocked blueprint to the host on the
  same ordered delivery channel as the purchase. This makes the unlock available
  when the host checks the first purchase.

## Action gems

[CoopSharedGems.cs](../src/GK2Coop/CoopSharedGems.cs). The host's `[Coop] ShareActionGems` decides.

- Joiners send what changed since they last looked (+3 red, -10 blue), never a total, so two
  players earning at the same moment both count.
- The host adds each change to its own values (the pool) and sends the totals to everyone
  (`Gems`). A joiner's unsent gains go out before the host's totals are written.
- In shared drop mode, the host credits each red, green or blue ground pickup to
  the pool directly and sends the new total. The collector does not report that
  pickup again as a local gain. See [Drops](drops.md).
- With sharing off, each player keeps their own gems, and [player profiles](player-profiles.md)
  store them per player.

## Messages

`GK2Coop.Knowledge.v1` (any → host → others), `GK2Coop.Gems.v1` (both).

## Settings

`[Coop] ShareKnowledge` (true), `ShareActionGems` (true).

## Tests

Regression runs `knowledge`, `tabs`, `world` (gems).

## Inspirations and perks

`CoopSharedTalents` uses `SharedTalents.v2` (protocol 39). Guests can press Get and
purchase shared perks even when story progression is restricted to the leader.
The host validates the completed inspiration and expected level. Faith is charged
on the requesting guest; a stale request refunds that reservation. A successful
claim updates the shared experience bar and points. Applying the snapshot runs
native talent preparation to reconcile linked perks and refreshes an open page.

The integration checks cover free Get, guest-paid Get with an empty host wallet,
duplicate/stale claims and refunds, the third player's state, and actual perk ownership.

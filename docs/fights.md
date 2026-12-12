# Fights

The whole party can fight in the same arena. Any eligible player can start a
battle, and the host runs its enemies and accepts the shared result.

## How it works

- **Entry and retry.** The host sends the arena and waits for the connected
  participants to reach its entrance and finish the native teleport. A host or
  guest who is finishing a replay completes that transition before entering
  the arena. A new arena preparation supersedes earlier teleport offers and
  their end locations. Once the host has arrived, starting waves preserves their position
  inside the arena. A new attempt has its own generation so earlier
  damage and results cannot carry into the retry. When a guest starts the
  fight, the host verifies their squad selection against the native planner
  and uses those squads for the party. The squad appears for everyone during
  preparation. Starting waves is a separate action in the arena builder.
  The start closes any open building preview and releases its input lock.
  Placed fortifications use one shared world object each, and the combat
  stream applies health and hit effects to that object. Surviving
  fortifications receive a common ID when they return to barracks stock.
- **Opening barricades.** The host shares remaining health on the original
  world barricades and runs the native health-based story triggers. Guests see
  the same bar, and a fresh world copy keeps the damage. [Retest](testing.md#066126-opening-barricade-health).
- **Squad banners.** The host and guests can move a squad banner between
  stands and barricades. The host runs squad orders and shares the banner's
  destination and carrier. When a barricade is destroyed, the host shares the
  temporary stand created by the game. The first successful pickup clears it
  for everyone. The carrier uses
  the game's own banner attachment and collision behavior. A knockout or a
  guest departure returns the banner to an available stand. The mod releases a
  guest's replicated banner before the game clears the arena, so cleanup can return the
  fortifications even if that player is still carrying the banner. Cleanup skips
  the enable toggle for any banner view that the game has already destroyed.
- **Barracks slots.** The quartermaster commits the upgrade against the
  exact slot offered. A competing purchase of the same slot leaves the
  second shield with its keeper. The host shares the registered slot and
  its flag independently of the conversation.
- **Fighter assignments.** The zombie placement stream sends the finished
  fighter, including the squad assignment and equipment. The host settles
  competing placements in the same dock. Picking up a fighter releases
  its dock on every copy.
- **Attacks and injuries.** Guests draw copies of the host's enemies. The host
  handles a guest attack against the corresponding enemy, then shares the
  resulting health and hit reaction. A swing can hit several valid targets once
  each. Viewers see each keeper's facing, weapon and armor. Swing cues and
  confirmed hit reactions use separate messages or state, so replaying the pose
  does not apply a second hit.
- **Waves.** Only the host advances the native wave coroutine and runs
  scripted spawners. Guests receive the same battle timeline and enemy units
  from the host. Each capture point shares its owner, progress, and availability.
  Capture actions and their quest effects run on the host. Enemies that the
  game registers for the battle alone stay in the combat stream when they die.
  The same rule covers returning mercenaries and deployed zombie fighter
  copies so a casualty in the arena leaves the original squad record intact.
- **Knockout, defeat and retreat.** Knocked-out players wait while others keep
  fighting. If the whole party is knocked out, the host opens the defeat flow.
  Guests see the game's result window as soon as it opens on the host.
  The host advances the result and controls the party's exit, including the
  final stage and the victory return point. Guest target copies are cleared
  before cleanup.
- **Optional arena scaling.** With **Battle difficulty by participants** on,
  selected later Sewer Arena rounds let guests choose **Join battle** or
  **Stay here** in the Co-op menu. The host locks the list of arrived fighters
  when the waves start. Each fighter after the first adds 25% to enemy health.
  A keeper who stays behind can continue outside the arena.
- **Battle unit removal.** The host reliably sends the identities of the combat
  units it removes. A guest ignores older movement updates for those units.
  This covers enemy waves and allied fighters. Permanent defenses follow the
  shared building state.
- **Rewards and follow-up.** The final Sewer Arena victory completes the shared
  quest. Loading a hosted save that already recorded the victory also closes
  the old stuck entry. The Palace victory leads into the Keeper and tower scenes.

## Files and messages

- [CoopPartyCombat.cs](../src/GK2Coop/CoopPartyCombat.cs) runs party combat and [squad banners](../src/GK2Coop/CoopBattleRallies.cs) through `GK2Coop.PartyCombat.v10`.
- [CoopFightSync.cs](../src/GK2Coop/CoopFightSync.cs) sends arena stage changes through `GK2Coop.FightLevel.v1`.
- [CoopFightWatch.cs](../src/GK2Coop/CoopFightWatch.cs) publishes host battle notices through `GK2Coop.FightWatch.v1`.
- [CoopMercenarySync.cs](../src/GK2Coop/CoopMercenarySync.cs) shares contracts and barracks slots through `GK2Coop.Mercenary.v2`. [CoopZombieSync.cs](../src/GK2Coop/CoopZombieSync.cs) shares the deployed roster's original fighters.
- [CoopArenaRescue.cs](../src/GK2Coop/CoopArenaRescue.cs) returns a stranded player from an arena to its return point.
- [CoopPlayerActions.cs](../src/GK2Coop/CoopPlayerActions.cs) draws remote swings through the [player pose stream](player-bodies.md).

## Tests

Private two-player tests covered the final Sewer Arena waves and payout,
Palace entry, retreat, one- and two-player knockouts, retry, victory, and the
ending through credits, save and rejoin. Three hidden Palace markers have
disabled start conditions in the installed game. The actual battles completed
and both players regained control. See [late battles and ending](quest-checklist.md#late-battles-and-ending).

The rendered 0.66.63 combat checks compared both screens for host-only,
guest-only, and simultaneous sword swings. They also checked a guest swing
through two targets, incoming hits to both keepers, and a return to movement.
[Verification summary](verification/README.md).

The continuous Ethernet run played both original B3 encounters and the B5
encounter through full waves. The host started B3 and the guest started B5.
Both PCs saw the same B5 victory and four captured sectors, then regained
control together after the victory scene. [B3 chain evidence](testing.md#two-b3-encounters-and-the-refugee-follow-up) and [Verification summary](verification/README.md).

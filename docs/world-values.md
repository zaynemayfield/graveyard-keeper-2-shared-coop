# World values

Reputation, town rating, the congregation, happiness, sermon readiness, body counts and farming
modifiers are the same for everyone.

## How it works

- The game keeps these in the player's resource store (`GameRes`), next to the player's own
  money and energy. They changed only on the machine where something happened (a sermon, a
  reward).
- A guest sends each change with the value it observed before making it. The host accepts
  it if that value still matches. A late change based on an earlier value leaves the host's
  newer value in place. The host reports the result to the whole party, including the sender.
- Several keys in one update settle independently. The host's initial snapshot and later
  changes use the same ordered delivery.
- The town rating comes from the game's saved town system. The host adds each recruit or other
  town rating change once and sends the total. The game updates its own shop order slots and
  quest requirements from that total. Each paid recruit uses the buyer's own scrolls.
- Players keep their own values (`CoopPlayerProfiles.PersonalResources`, stamina). The game
  computes other zone ratings from the shared buildings. [CoopSharedGems](knowledge.md) pools
  the action gems by adding changes.
- A joiner receives all world values on joining.
- Each sermon stand uses its own church and congregation zones. If either
  zone is missing, a shared readiness update leaves that stand inactive.

## Files

[CoopWorldResSync.cs](../src/GK2Coop/CoopWorldResSync.cs).

## Messages

`GK2Coop.WorldRes.v3` (guest → host → all guests) carries the key, prior value, and new value.

## Settings

`[Coop] ShareWorldValues` (true).

## Tests

Regression run `worldres` (Full profile).

After the second district victory, its native cleanup reset the host's counter
to zero while an earlier guest update still carried one. The two PCs settled
on different values. The 0.66.97 two-PC retest repeated those values and kept
the reset on both. An update based on the confirmed value succeeded. A guest
reputation change made during a host update to a different key also succeeded.
[Verification summary](verification/README.md)
and [Verification summary](verification/README.md).

On 0.66.110, a ten-person recruitment from Linda increased the guest's rating from 20 to 30
and left the host at 20. On 0.66.111, the guest bought ten and the host bought five through
the original answers. Both saw 30 after the first purchase and 35 after the second. Each
player paid only their own scroll cost. The guest rejoined with the same rating and repaired
scenery. Paying further original recruitments reached 100 and unlocked Linda's dialogue for
both journals. [Verification summary](verification/README.md), [Verification summary](verification/README.md), [Verification summary](verification/README.md) and [Verification summary](verification/README.md).

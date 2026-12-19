# Story scenes and conversations

## Personal cutscene settings

Open **Co-op → Cutscenes** from the main menu or the pause menu. The settings
are saved on each player's PC and work across worlds.

| Setting | Default | When on |
| --- | --- | --- |
| **Never teleport for cutscenes** | Off | Stay in place, skip distant offers, and watch nearby scenes where you are. If a nearby replay itself needs to teleport, it ends locally. |
| **Watch at my own pace** | Off | Control your replay with the game's normal dialogue advance input. The leader can skip ahead or finish while you continue reading. Story decisions and quest progress still come from the leader. |
| **Ask before cutscene travel** | On | Get a five-second prompt before joining a scene that would move you. |
| **Stay if the timer runs out** | Off | Let the prompt expire to keep playing where you are. This also applies to your independent replay offers. |
| **Regroup after cutscenes** | On | Follow to the leader's final location when the replay and the leader's scene are complete. With **Leader Only**, this also enables following the leader's ending when you leave an ordinary prompt unanswered. |

Choosing **Never teleport** takes priority over the prompt and regrouping.
Nearby scripted walks and camera moves still play. Battle invitations use their
own travel controls. You can stop any replay with the X in the viewing panel,
N on the keyboard, or holding B on a controller.

Waystones move only the player who uses them. The rest of the party keeps playing
without a cutscene invitation.

When a conversation replay finds its NPC in another area, it starts that actor
from the position shared by the player who started the conversation.

## Default behavior

With **Leader Only**, nearby players watch the leader's scene in place. Players
farther away can use **Teleport** (Y) to watch immediately or **Do not teleport**
(N) to stay. After five seconds, they follow once the leader reaches the
ending. Consecutive scenes can hand off to each other before the party travels.
Quest progress still reaches players who stay behind.
If the headless server runs a scene, players can choose to join it. The timer
expires with the players still in place, since the server's keeper can be
somewhere else in the world.

With **Anyone**, the offer shows **Teleport** (Y) and **Do not teleport** (N) for five seconds
when a shared scene is offered. The corresponding controller buttons are Y and B.
Waiting five seconds joins automatically. If the source finished in that time,
joining takes the viewer to the final location. Declining keeps the player at
their current location while shared progression continues. A player can disable
the prompt locally with `[Coop] AskBeforeSceneTeleport = false`.

A native `Guards_Bonfire` event still runs for world scenery, with scene
publication reserved for the actual story script.

Since 0.66.159, the first guard battle's ending can finish when either escort
guard is missing. The scene continues through its remaining dialogue and returns
control to the player.

Version 0.66.24 tracks named NPCs when a host story graph moves, teleports,
hides, or shows them, and when an NPC speaks in a shared scene. Guests receive
their position, direction, and visibility even if they decline the scene or
join it late. The host's movement resolves the actor's final location
independently of the playback length. The native replay still runs its dialogue
and camera.

Since 0.66.62, the viewer's replay lets an NPC's local path finish before applying
the latest host pose. This lets the original movement callback run and gives the
viewer time to hear queued dialogue before regrouping. Both players reached the
last line of the forest mine scene and regained control after this fix.
[Verification summary](verification/README.md).

Version 0.66.98 trims a redundant portal loop when scripted NPC navigation
returns to the same waypoint in the same scene. The game still walks the
rest of the route and runs the original arrival callback. The check applies
to the speaker and viewers. It requires a repeated waypoint and a local
transition between those visits, with a separate guard for routes that
change scenes or whose length the story uses. In the masked Mayor scene the
two-PC replay cut the original wait by about two minutes and both players
regained control.
[Verification summary](verification/README.md),
[Verification summary](verification/README.md),
and [Verification summary](verification/README.md).

Version 0.66.51 also shares named NPCs spawned by a host story event that
prepares actors without taking control. A guest running the same setup reuses
the shared actor. The defence rehearsal checks the guard identities before
viewing the scene and after the guest runs the same setup.

Story actor updates also include whether the actor can be interacted with. The
Donkey's scheduled deliveries share his arrival even outside a cutscene. In
0.66.99 the host owns both recurring morgue deliveries, the Donkey route and
the Nun's replacement during the strike. Guests advance the native delivery
timers and receive the host's resulting corpse and quest changes. Other native
schedules keep their own rules. Using a custom NPC interaction consumes the
matching prompt for everyone. If the host removes a temporary actor, guests
apply the removal when their current replay ends. The resurrection chest's note
opens for the player who uses the chest.

Herbert's alternate approaches to the Barracks use his native indoor arrival.
When an existing world is hosted during **Swords and Bell**, Herbert moves to
his indoor post if he is still waiting at the doorway. Guests see him at the
same post. The party's story setting determines who can start his dialogue.

The dispatcher checks which NPC graph actually takes the player's controls
before offering an attached scripted conversation. It can share custom
progression events such as Herm's introduction.

Version 0.66.102 clears local dialogue ownership when the game returns its
flow input lock. This includes a follow-up scene that returns a lock first
taken by an NPC dialogue. The host save guard continues to check active
scenes, cinematic bars, loading, and sleep before writing the world.

Version 0.66.54 closes the watching panel once the speaker's conversation has
ended and the viewer's replay has returned control. Queued answers and active
continuations can finish before the viewer leaves.

Version 0.66.55 also shares battle camp visibility and interaction state when a
story flow changes them. Guests away from the camp receive the change even if
the setup runs without a cutscene.

Version 0.66.105 associates a scene offer with the current battle preparation.
After a new preparation starts, older offers expire and replay cleanup keeps
the native arena destination. This handles a short camp conversation that
ends before its five-second teleport offer expires.

Version 0.66.57 checks the current dialogue blacklist before the game handles a
choice's payment or reward. If shared progress retires a choice while another
player still has its menu open, that button stops accepting input. Viewers can
still replay the speaker's confirmed choice.

Version 0.66.17 gives every offer an instance number. Answers, heartbeats and endings
identify that instance, so two events in one script can queue independently. A guest
using immediate automatic joining who misses a completed host scene keeps the newest final landing and gathers there
once their controls are free. A newer host scene can supersede a deferred landing.
After a guest's gameplay handshake, the host sends active offers and previous choices
to that guest. Viewers wait for their inventory profile to settle before joining a replay.

Version 0.66.14 defers the scout's road-to-the-bridge helper while the previous
dialogue is active. The native helper would otherwise take control and end
immediately. If a direct call bypasses the wait, the scene driver releases the
finished helper's lock after confirming there is no active scout dialogue.

With `LeaderOnlyProgression` on, guests cannot open their own story conversations
or start independent cinematic and dialogue steps. The leader's replay is allowed.
Ordinary scripted utilities, such as beds and teleporters, keep their normal handling.

Version 0.66.9 resolves hidden generic port properties without ambiguous reflection.
The native `ValueInput<string>.value` and its base `ValueInput.value` both appear by
name; `GetProperty(name)` threw inside the replay body-delivery filter. The cached
diagnostics accessor now resolves the nearest declared non-indexed property when
that lookup is ambiguous.

`CoopDialogueGuard` wraps native speech-bubble completion callbacks once per phrase
in a co-op session. Native bubble reuse calls the previous completion before
replacing it; if it starts another line for the same speaker, the previous callback
can re-enter itself or the outer call can overwrite the next line. The guard runs
reuse callbacks after the new line is installed and marks each completion before
invoking it. Speech advances through the game's original callbacks, and single-player
callbacks retain native handling. F9/export snapshots include the wrapped and
suppressed callback counts.

Version 0.66.7 adds an owner heartbeat every three seconds. Viewers can release a replay
when its owner has stopped the scene or has not responded for twenty seconds, even if the
connection still exists. This clears presentation/control locks; it never fabricates quest
completion. Only the actual triggering player supplies choices and the final gathering spot.
Enabling leader-only mode during a guest's existing scene still lets that scene send its
answers and completion. A new guest-owned scene remains restricted by the host rule.

When native dialogue throws during a replay, the viewer automatically leaves that replay
and regains control through the normal stop-watching path. The owner keeps control of
the quest and can use F5 if the owner's own scene gets stuck.

The game can check several dialogue choices together before continuing a scene.
During a replay those checks use the temporary answer state, just like single
choice checks. The viewer can play the ending once the speaker has covered every
required answer.

Sharing covers NPC-attached conversations and queues overlapping scenes. See
[shared party co-op](party-coop.md).

Current scene messages use `GK2Coop.SceneShare.v7`. The offer carries
the source's scene, position and lighting preset; every viewer gathers there.
NPC offers also carry the actor's definition and story tag so viewers can match
an independently spawned copy when its object ID differs.
The end message carries the source's final scene, position and lighting preset.
Viewers finish at that final spot. A viewer whose replay finishes early waits
for the source's end message. An active global replay has up to 15 seconds to
finish its dialogue after the host ends the scene. Players who accept a host
scene after it ended go to the host's final spot.
If a guest is still loading into the scene, the mod waits for that arrival
before gathering at the host's final position. Guest-owned scenes retain their
grace period. Sleep fades are cleared when viewing ends. Modal windows opened during
the replay close as part of the same cleanup, including tutorial windows opened while waking up.
The watching panel's X and stop key are consumed by the scene driver; cleanup
releases stale story fades and their interception lock. If the game is already
teleporting the player, the native transition keeps its fade and destination.
An absent prop removal is idempotent during a co-op session. Native NPC dialogue
that is holding control can hand off to the next shared global story scene.

When one zone entry or exit starts two story scenes, the second waits until the
first releases control. Mirrored quest events wait for the source's shared scene
offer while a scene is active, including a brief grace period for the next offer
after the first scene ends. Unmatched events still run locally. Forwarded speech
bubbles stay suppressed during arrival and replay.

A shared sermon clears its faith icon when the replay ends or the viewer stops watching.
A replay that fails during startup uses the same cleanup as Stop Watching. The
cleanup terminates any partial graph and clears its UI, fade, and camera state.

The viewer starts a replay after the native teleport returns control and the
player reaches the scene. If the destination is unavailable, the game rejects
the teleport, or arrival takes more than 15 seconds, the mod drops that replay
request. Stopping while still travelling also drops the request and lets any
native teleport finish. Late viewing uses the same readiness checks.

If the graph that took the scene leader’s flow lock has been destroyed and no
other graph has taken that lock, the mod releases it from safe ground and ends
the offer. This applies to global scenes and NPC dialogue. An active script,
native teleport, party sleep, or combat can retain control while it runs.
When an NPC conversation hands off to a global scene, the finished graph can
return control while leaving the earlier cinematic bars visible. The shared
scene clears those bars and releases the viewers once the last controlling
graph has ended and the native controls are available.


Players nearby see the lines of another player's conversation. Players in another game scene
(prison, sewers) are hidden.

## Watching a scene together

The triggering player's game runs the original scene. [CoopSceneShare.cs](../src/GK2Coop/CoopSceneShare.cs)
offers other players a replay.

- When one starts there (a script event fires, then the cinematic bars appear or the player's
  control is taken), the others are asked (`SceneShare`).
- A story event that opens with a screen fade offers the same choice before its first teleport.
- Whoever accepts is taken to the triggering player, and the same scene plays on their machine:
  camera, dialogue, animations, and the story NPCs it moves or spawns. Every step the mod
  already syncs from the triggering player (quests, rewards, world values, weather, time,
  buildings, fights, zombies, further scripts) is skipped, so nothing happens twice.
- Afterwards the viewer gathers at the scene leader's final location. A player can stop watching.
- If a shared dialogue or scripted walk throws, recovery runs after the native callback unwinds. A viewer leaves the replay. A scene leader on safe ground ends the failed scene, restores controls, and publishes the final position to the party.
- Leaving an interrupted NPC dialogue resets its registered script so that the player can talk to the same NPC again.
- A follow-up cutscene can inherit the dialogue's movement lock. When its own cinematic starts, the source ends the dialogue offer and sends a new offer for the cutscene. A viewer already watching that dialogue can move on to the next scene promptly.
- The same handoff applies when that player ends an NPC dialogue and immediately
  starts a dialogue with a different actor. The viewer can leave the ended
  replay as soon as the new offer arrives.
- **The question.** [CoopScenePrompt.cs](../src/GK2Coop/CoopScenePrompt.cs): a game-style
  notification with the other player's head and a five-second countdown. Hold B
  to stop watching on a controller.

## Conversations

An open choice updates when its item, resource, day, or order requirement changes. The mod checks eligibility again when the player selects it.

[CoopSpeechShare.cs](../src/GK2Coop/CoopSpeechShare.cs). Every dialogue line (`Bubble.Talk`) also
goes to the others (`Speech`). A player in the same area, within a few steps, sees an NPC's line
above that NPC and the talking player's line above that player. The text travels as the game's
translation key, so everyone reads it in their own language. Only what is shown is shared.

## Players in other scenes

[CoopSceneSync.cs](../src/GK2Coop/CoopSceneSync.cs). All game scenes use the same coordinates, so a
player in the prison was drawn standing in the open world. Each player tells the others which
scene they are in along with their pose. A body in another scene has its renderers and name tag
hidden. Its state continues updating so the body appears at the new position when both players
are in the same scene.

## Tutorial interaction prompts

The prison gate, desk and secret wall use one-time magnifying-glass prompts. The host
shares which prompts are active as they change and when a guest joins. Applying the
host's state updates the guest's interaction markers without firing the object's scripts.
After the prison escape is complete, the HUD hides old gate, desk, and wall
inspection cues that would otherwise point back to the outdoor door.
The axe stump cue clears when the host's tutorial axe quest completes, including when
the pickup object has already been removed from the host's world.

One-time story cues also clear when a quest spawns the same NPC under different IDs on different copies. The receiving game uses the scene offer to find the unique actor with the matching definition, script, scene, and story tag where available. The host verifies the guest's cue against that guest's active scene offer before forwarding it.

## Donkey departure

The host's donkey sends its native departure and hide events to guests. The
delivery uses the normal shared ground drop, and a guest's dialogue replay skips
the delivery and departure actions.

## Research

If the host and a guest independently start the same global script and event, the guest ends the duplicate local scene and can join the host's scene. This leaves each distinct conversation available to its player. Once Control Help is enabled in **Pause → Co-op → Help & Recovery**, F5 offers to release your shared scene view while the owner continues.

A player in bed can accept an offered scene. The mod remembers that choice and waits for the player to finish or leave party sleep before entering the scene or moving them to its end position.

Shared replays retain the owner's answers in order, including several answers
to the same set of dialogue options. During viewing, a completed quest only
closes its dialogue option in the replay once that replay reaches the relevant
answer or script step.

When a cutscene opens an NPC's regular dialogue, the owner offers that
conversation separately. The replay skips opening its own local interaction
window, so the viewer can leave the scene and talk to another NPC normally.
The mayor's forest-pass follow-up stays in the original shared scene on both
PCs, including the second choice and the following lines.
The initial tavern introduction also stays in one shared scene across the
masked actor and the return to Januarius. Viewers follow the final trade choice
and finish the replay without opening a second shop.

Work and dialogue markers set by a story scene sync to the affected world object.
A player who skips the scene still receives markers such as the port repair sign.
When a story spawns a character or object during a join, the host sends its current state
after the guest finishes loading the world copy.
Each copy's local player activates story zones. Remote bodies leave the local entry
and exit state alone, and replays use the scene owner's quest triggers during
the viewing and regroup teleports.

[CoopCutsceneTrace.cs](../src/GK2Coop/CoopCutsceneTrace.cs) only logs what starts each scripted
scene and whether a mirrored quest transition was running at the time.

## Messages

`GK2Coop.SceneShare.v7`, `GK2Coop.Speech.v1`, `GK2Coop.PlayerState.v8`, `GK2Coop.TutorialHints.v1`.

## Settings

`[Coop] OfferScenes` (true), `WatchSceneKey` (Y), `SkipSceneKey` (N), `ShowOthersConversations`
(true); `[UI] HidePlayersInOtherScenes` (true).

## Limits

Replay viewers follow the scene owner's story decisions. Nearby players outside
the replay can still see spoken lines. Independent playback holds skippable
dialogue for the viewer and lets authored animations play locally.

## Tests

Regression runs `share`, `answer`, `skip`, `by-joiner`, `decline`, `stop`, `prompt`, `late`,
`late-ans`, `sermon`, `speech`, `scene` (Full).

The [quest checklist](quest-checklist.md) records the native story paths exercised
through the ending. The [scene arrival regression](testing.md#live-regression)
exercises a failed arrival and an abandoned input lock. The
[everyday view tests](testing.md#everyday-animation-and-appearance) verify that
an interrupted fishing cast clears on both copies when the actor changes rooms.
The acting player gets movement back and can cast again after returning. Joining a
shared replay also ends the player's fishing activity, including a replay nearby.

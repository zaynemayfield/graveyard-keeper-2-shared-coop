using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using GK2.FlowCanvasNodes;
using HarmonyLib;
using Pathfinding;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Mirror actors moved by native story graphs, independently of optional viewing.</summary>
    internal static class CoopStoryNpcSync
    {
        internal const string Message = "GK2Coop.StoryNpc.v3";
        private const int MaxActors = 128;
        private const string Herbert = "npc_head_of_the_guards";
        private const string EnterBarracks = "tp_to_barracks";
        private static ManualLogSource log;
        private static MethodInfo getTarget;
        private static bool installed;
        private static float nextSample;
        private static readonly Dictionary<string, Actor> actors = new Dictionary<string, Actor>();
        private static readonly HashSet<WgoData> replayActors = new HashSet<WgoData>();
        private static readonly Dictionary<MovementComponent, uint> storyPaths = new Dictionary<MovementComponent, uint>();
        private static AccessTools.FieldRef<MovementComponent, uint> pathRequestId;
        private static AccessTools.FieldRef<MovementComponent, MovementType> pathMovementType;

        private sealed class Actor
        {
            internal string Id, Definition, Tag;
            internal WgoData Data;
            internal Pose State;
            internal float Until, NextSend;
            internal uint LastCue;
            internal bool PendingReplay;
        }

        private sealed class Pose
        {
            internal string Scene;
            internal Vector3 Position;
            internal Vector2 Direction;
            internal bool Hidden, Moving, Interactable;
            internal uint Cue;
            internal int Animation;
            internal string Trigger;

            internal bool Matches(Pose prior) => prior != null && Scene == prior.Scene && Hidden == prior.Hidden &&
                Moving == prior.Moving && Interactable == prior.Interactable && Direction == prior.Direction &&
                (Position - prior.Position).sqrMagnitude < 0.0025f;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                getTarget = AccessTools.Method(typeof(GKCustomFlowNodeWithWgoData), "GetWgoData");
                var hook = new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(BeforeActorChange));
                harmony.Patch(AccessTools.Method(typeof(Flow_GoTo), "GoTo"),
                    prefix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(BeforeStoryPath)),
                    postfix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(AfterStoryPath)));
                harmony.Patch(AccessTools.Method(typeof(Flow_StopGoTo), "Stop"), prefix: hook);
                harmony.Patch(AccessTools.Method(typeof(Flow_SetWGOPosition), "Teleport"), prefix: hook);
                harmony.Patch(AccessTools.Method(typeof(Flow_SetWgoHiddenState), "SetHiddenState"), prefix: hook);
                harmony.Patch(AccessTools.Method(typeof(Flow_SetWgoInteractableState), "SetInteractableState"), prefix: hook);
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.OnPathComplete)),
                    postfix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(AfterScriptedPath)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.FireEvent)),
                    prefix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(RedirectBarracksArrival)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.SetStateToAnimator)),
                    postfix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(AfterActorAnimation)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.SetTriggerToAnimator)),
                    postfix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(AfterActorTrigger)));
                installed = true;
                InstallStoryPathCleanup(harmony);
            }
            catch (Exception ex) { log.LogWarning("Story NPC sync unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool HostOwnsState => installed && NetworkManager.Singleton?.IsHost == true && !CoopSceneShare.Replaying;

        private static bool LocalStoryActive => CoopSceneShare.StoryOwnsScreen &&
            MainGame.PlayerController?.IsControlEnabledByType(TakenControlType.ByFlow) == false;

        private static bool IsNpc(string id) => id != null && id.StartsWith("npc_", StringComparison.Ordinal);

        private static bool IsStoryObject(string id) => IsNpc(id) ||
            id?.StartsWith("battle_camp_", StringComparison.Ordinal) == true;

        private static void InstallStoryPathCleanup(Harmony harmony)
        {
            try
            {
                pathRequestId = AccessTools.FieldRefAccess<MovementComponent, uint>("pathRequestId");
                pathMovementType = AccessTools.FieldRefAccess<MovementComponent, MovementType>("movementType");
                harmony.Patch(AccessTools.Method(typeof(MovementComponent), "OnGDPathCalculated"),
                    prefix: new HarmonyMethod(typeof(CoopStoryNpcSync), nameof(RemoveStoryPathLoop)));
            }
            catch (Exception ex)
            {
                pathRequestId = null;
                log.LogWarning("Story NPC path cleanup unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void BeforeStoryPath(Flow_GoTo __instance, out (MovementComponent Path, uint Request) __state)
        {
            __state = default;
            BeforeActorChange(__instance);
            if (pathRequestId == null || NetworkManager.Singleton?.IsListening != true ||
                !LocalStoryActive || __instance.movePlayer || __instance.returnPathLength) return;
            try
            {
                var npc = getTarget.Invoke(__instance, null) as WgoData;
                if (IsNpc(npc?.id) && npc.MovementComponent is MovementComponent path)
                    __state = (path, pathRequestId(path));
            }
            catch (Exception ex) { log.LogWarning("Story NPC path target: " + Plugin.Unwrap(ex).Message); }
        }

        private static void AfterStoryPath((MovementComponent Path, uint Request) __state)
        {
            if (__state.Path == null) return;
            uint request = pathRequestId(__state.Path);
            if (request == __state.Request) return;
            if (pathMovementType(__state.Path) == MovementType.GDGraph) storyPaths[__state.Path] = request;
            else storyPaths.Remove(__state.Path);
        }

        private static void RemoveStoryPathLoop(MovementComponent __instance, Path p,
            uint ___pathRequestId, string ___startWorldId, string ___endWorldId)
        {
            if (!storyPaths.TryGetValue(__instance, out uint request)) return;
            storyPaths.Remove(__instance);
            if (request != ___pathRequestId || ___startWorldId != ___endWorldId || p.path == null || p.vectorPath == null ||
                (p.CompleteState != PathCompleteState.Complete && p.CompleteState != PathCompleteState.Partial)) return;

            // Local entrances can share coordinates across differently directed graph nodes.
            // A trip through a portal that rejoins the same position can be removed before
            // native movement builds its route. Arrival still runs the original callback.
            int transits = 0;
            var positions = new Dictionary<(string Scene, Int3 Position), (int Index, int Transits)>();
            for (int i = 0; i < p.path.Count; i++)
            {
                if (!(p.path[i] is GDPointNode node) || node.GdPointData == null ||
                    !string.IsNullOrEmpty(node.GdPointData.GameSceneDataIdToTransit))
                {
                    positions.Clear();
                    continue;
                }
                var point = node.GdPointData;
                var position = (point.GameSceneDataId, node.position);
                if (positions.TryGetValue(position, out var visited) && transits > visited.Transits)
                {
                    int removed = i - visited.Index;
                    p.path.RemoveRange(visited.Index, removed);
                    p.vectorPath.Clear();
                    foreach (GraphNode keep in p.path) p.vectorPath.Add((Vector3)keep.position);
                    log.LogInfo($"Story NPC path: removed a redundant portal loop at {point.Position:F2} ({removed} waypoints).");
                    return;
                }
                positions[position] = (i, transits);
                if (point.IsTransitPoint && !string.IsNullOrEmpty(point.TransitToGdPointId)) transits++;
            }
        }

        private static void BeforeActorChange(GKCustomFlowNodeWithWgoData __instance)
        {
            // A host replaying a guest's scene also changes the saved world. Track those
            // actors now so the host can publish their updated pose when the replay ends.
            var netcode = NetworkManager.Singleton;
            if (!installed || netcode?.IsListening != true || (__instance is Flow_GoTo go && go.movePlayer) ||
                (__instance is Flow_StopGoTo stop && stop.stopPlayer)) return;
            bool guestReplay = !netcode.IsHost && CoopSceneShare.InReplay(__instance);
            if (!netcode.IsHost && !guestReplay) return;
            var agent = __instance.graph?.agent;
            var script = agent?.GetComponent<GlobalFlowScript>();
            bool delivery = agent?.GetComponent<WgoDataScript>()?.wgoData?.id == "npc_donkey";
            if (!guestReplay && !delivery && !LocalStoryActive && script?.ScriptName?.StartsWith("Event_", StringComparison.Ordinal) != true) return;
            try
            {
                var npc = getTarget.Invoke(__instance, null) as WgoData;
                if (guestReplay)
                {
                    if (IsNpc(npc?.id)) replayActors.Add(npc);
                }
                else Track(npc);
            }
            catch (Exception ex) { log.LogWarning("Story NPC target: " + Plugin.Unwrap(ex).Message); }
        }

        private static void AfterScriptedPath(WgoData __instance, MovementComponent component)
        {
            // A route can fire its final teleport or hide event after the cutscene ends.
            // Renew only actors already tracked by a story and only on scripted arrivals.
            if (HostOwnsState && !string.IsNullOrEmpty(component.OnPathCompleteEvent) &&
                actors.ContainsKey(__instance.UniqueId.Id)) Track(__instance);
        }

        private static void RedirectBarracksArrival(WgoData __instance, ref string eventName)
        {
            // Herbert's alternate paths fire events that have no receiver in his graph.
            if (__instance.id != Herbert || (eventName != "tp_to_barracks_left" && eventName != "tp_to_barracks_right")) return;
            eventName = EnterBarracks;
            if (installed && NetworkManager.Singleton?.IsHost == true) Track(__instance);
        }

        internal static void RecoverBarracksArrival()
        {
            var game = MainGame.Instance;
            if (!HostOwnsState || game?.gameState != MainGame.GameState.InGame || MainGame.IsGamePaused ||
                CoopSceneShare.StoryOwnsScreen || GameUi.InCinematic || UIMultiAnswer.IsShowing) return;
            var save = game.GameSave;
            var quests = save?.questSystemData;
            if (quests == null || !quests.IsQuestInStatus("14_guard_faith_battle_prep_tutorial", QuestStatus.Completed) ||
                (!quests.IsQuestInStatus("14_guard_faith_bell", QuestStatus.InProgress) &&
                 !quests.IsQuestInStatus("14_guard_faith_swords", QuestStatus.InProgress))) return;

            var world = save.worldData;
            var candidates = world.GetWgoDataList(Herbert);
            var npc = candidates?.Count == 1 ? candidates[0] : null;
            var door = world.gdPointsData.GetGDPointDataById("guards_fightback_tower_enter");
            if (npc == null || door == null || npc.IsHidden || !npc.IsInteractable || npc.MovementComponent.IsMoving ||
                npc.WorldId != door.GameSceneDataId || (npc.Position - door.Position).sqrMagnitude > 1f) return;

            // Only repair the paused-at-the-door stage of the first Barracks visit.
            // Later quests can deliberately put Herbert outside.
            var previous = npc.Position;
            npc.FireEvent(EnterBarracks);
            if ((npc.Position - previous).sqrMagnitude <= 1f) return;
            Track(npc);
            log.LogInfo("Story recovery: Herbert entered the Barracks from the doorway.");
        }

        internal static void TrackSpeaker(WgoData npc)
        {
            if (HostOwnsState && LocalStoryActive) Track(npc);
        }

        private static void AfterActorAnimation(WgoData __instance, AnimationState animationState) =>
            SendCue(__instance, (int)animationState, null);

        private static void AfterActorTrigger(WgoData __instance, string triggerName)
        {
            if (!string.IsNullOrEmpty(triggerName) && triggerName.Length <= 40)
                SendCue(__instance, 0, triggerName);
        }

        private static void SendCue(WgoData npc, int animation, string trigger)
        {
            if (!HostOwnsState || !IsNpc(npc.id) || !LocalStoryActive) return;
            try
            {
                var net = NetworkManager.Singleton;
                Track(npc);
                Actor actor = actors[npc.UniqueId.Id];
                Pose cue = ReadPose(npc);
                cue.Cue = ++actor.LastCue;
                cue.Animation = animation;
                cue.Trigger = trigger;
                foreach (ulong client in CoopSession.MemberIds)
                    if (client != net.LocalClientId) Send(net, client, actor, cue);
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed) log.LogWarning("Story NPC animation: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void Track(WgoData npc)
        {
            if (npc == null || !IsStoryObject(npc.id)) return;
            Actor actor = GetOrAdd(npc.UniqueId.Id, npc.id, npc.CustomTag);
            actor.Data = npc;
            actor.Until = Time.unscaledTime + 20f;
            actor.NextSend = 0f;
            actor.PendingReplay |= CoopSceneShare.Replaying;
        }

        internal static void Reset()
        {
            actors.Clear();
            storyPaths.Clear();
            ClearReplayActors();
            nextSample = 0f;
        }

        internal static void ClearReplayActors() => replayActors.Clear();

        private static Actor GetOrAdd(string id, string definition, string tag)
        {
            if (actors.TryGetValue(id, out Actor actor)) return actor;
            if (actors.Count >= MaxActors) actors.Remove(actors.Values.OrderBy(value => value.Until).First().Id);
            actor = new Actor { Id = id, Definition = definition, Tag = tag };
            actors.Add(id, actor);
            return actor;
        }

        private static WgoData FindActor(Actor actor)
        {
            var world = MainGame.WorldData;
            if (world == null) return null;
            if (actor.Data != null && world.GetWgoData(actor.Data.UniqueId) == actor.Data) return actor.Data;
            var npc = world.GetWgoData(SGuid.Parse(actor.Id));
            if (npc?.id != actor.Definition && !string.IsNullOrEmpty(actor.Tag))
                npc = world.GetWgoDataByCustomTag(actor.Tag);
            if (npc?.id != actor.Definition)
            {
                var candidates = world.GetWgoDataList(actor.Definition);
                npc = candidates?.Count == 1 ? candidates[0] : null;
            }
            return actor.Data = npc;
        }

        private static Pose ReadPose(WgoData npc) => new Pose
        {
            Scene = npc.WorldId,
            Position = npc.Position,
            Direction = npc.MovableDirection,
            Hidden = npc.IsHidden,
            Moving = npc.MovementComponent?.IsMoving == true,
            Interactable = npc.IsInteractable,
        };

        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            float now = Time.unscaledTime;
            if (!installed || net?.IsListening != true || actors.Count == 0 || now < nextSample) return;
            // Send the host's replay poses once the replay ends. While a guest owns the
            // scene, let its native script move actors without applying cached host poses.
            if (net.IsHost ? CoopSceneShare.Replaying : LocalStoryActive && !CoopSceneShare.ViewingStory) return;
            nextSample = now + 0.25f;
            try
            {
                foreach (Actor actor in actors.Values)
                {
                    if (now > actor.Until && !actor.PendingReplay) continue;
                    WgoData npc = FindActor(actor);
                    if (npc == null) continue;
                    if (!net.IsHost && ((CoopSceneShare.Replaying && replayActors.Contains(npc)) ||
                        CoopSceneShare.MayorReplayMovesActor(npc)))
                    {
                        // Let the replay's own path callback advance its dialogue.
                        // Keep the latest host pose for when the replay releases the actor.
                        actor.PendingReplay = true;
                        continue;
                    }
                    if (actor.PendingReplay)
                    {
                        actor.PendingReplay = false;
                        actor.Until = now + (net.IsHost ? 20f : 3f);
                    }
                    if (!net.IsHost)
                    {
                        Apply(npc, actor.State);
                        continue;
                    }
                    Pose current = ReadPose(npc);
                    bool changed = !current.Matches(actor.State);
                    if (!changed && now < actor.NextSend) continue;
                    if (changed) actor.Until = Mathf.Max(actor.Until, now + 8f);
                    actor.State = current;
                    actor.NextSend = now + 1f;
                    foreach (ulong client in CoopSession.MemberIds)
                        if (client != net.LocalClientId) Send(net, client, actor, current);
                }
            }
            catch (Exception ex) { log.LogWarning("Story NPC sync: " + Plugin.Unwrap(ex).Message); }
        }

        private static void Apply(WgoData npc, Pose pose)
        {
            var world = MainGame.WorldData;
            if (world.GetGameSceneDataById(pose.Scene) == null) return;
            // Keep native callbacks during viewing. A route left behind by a replay
            // must not keep moving the NPC once the host has finished.
            if (!pose.Moving && !CoopSceneShare.ViewingStory && npc.MovementComponent?.IsMoving == true &&
                npc.MovementComponent.TypeDestination != MovementComponent.DestinationType.PointOfInterest)
                npc.MovementComponent.ForceStop();
            if (npc.WorldId != pose.Scene || (npc.Position - pose.Position).sqrMagnitude >= 0.0144f) npc.Position = pose.Position;
            if (npc.WorldId != pose.Scene) world.MoveWgoDataToAnotherGameScene(npc, pose.Scene);
            if (npc.MovableDirection != pose.Direction) npc.MovableDirection = pose.Direction;
            if (npc.IsHidden != pose.Hidden) npc.IsHidden = pose.Hidden;
            if (npc.IsInteractable != pose.Interactable) npc.IsInteractable = pose.Interactable;
        }

        internal static void SendCurrentTo(ulong client)
        {
            var net = NetworkManager.Singleton;
            if (!installed || net?.IsHost != true || CoopSceneShare.Replaying) return;
            foreach (Actor actor in actors.Values)
            {
                WgoData npc = FindActor(actor);
                if (npc != null) Send(net, client, actor, ReadPose(npc));
            }
        }

        private static void Send(NetworkManager net, ulong client, Actor actor, Pose pose)
        {
            using (var writer = new FastBufferWriter(512, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(actor.Id));
                writer.WriteValueSafe(new FixedString128Bytes(actor.Definition));
                writer.WriteValueSafe(new FixedString128Bytes(actor.Tag ?? string.Empty));
                writer.WriteValueSafe(new FixedString64Bytes(pose.Scene));
                writer.WriteValueSafe(pose.Position);
                writer.WriteValueSafe(pose.Direction);
                writer.WriteValueSafe(pose.Hidden);
                writer.WriteValueSafe(pose.Moving);
                writer.WriteValueSafe(pose.Interactable);
                writer.WriteValueSafe(pose.Cue);
                if (pose.Cue != 0)
                {
                    writer.WriteValueSafe(pose.Animation);
                    writer.WriteValueSafe(new FixedString64Bytes(pose.Trigger ?? string.Empty));
                }
                net.CustomMessagingManager.SendNamedMessage(Message, client, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!installed || net?.IsListening != true || net.IsHost || !CoopSession.Welcomed || sender != NetworkManager.ServerClientId)
                return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes id);
                reader.ReadValueSafe(out FixedString128Bytes definition);
                reader.ReadValueSafe(out FixedString128Bytes tag);
                reader.ReadValueSafe(out FixedString64Bytes scene);
                reader.ReadValueSafe(out Vector3 position);
                reader.ReadValueSafe(out Vector2 direction);
                reader.ReadValueSafe(out bool hidden);
                reader.ReadValueSafe(out bool moving);
                reader.ReadValueSafe(out bool interactable);
                reader.ReadValueSafe(out uint cue);
                if (id.Length == 0 || scene.Length == 0 || !IsStoryObject(definition.ToString()) ||
                    !(position.sqrMagnitude < 1e12f) || !(direction.sqrMagnitude <= 4f)) return;
                Actor actor = GetOrAdd(id.ToString(), definition.ToString(), tag.ToString());
                actor.State = new Pose { Scene = scene.ToString(), Position = position, Direction = direction, Hidden = hidden, Moving = moving, Interactable = interactable };
                actor.Until = Time.unscaledTime + 3f;
                if (cue != 0)
                {
                    reader.ReadValueSafe(out int animation);
                    reader.ReadValueSafe(out FixedString64Bytes trigger);
                    if (cue <= actor.LastCue) return;
                    actor.LastCue = cue;
                    DrawCue(actor, animation, trigger.ToString());
                }
            }
            catch (Exception ex) { log.LogWarning("Story NPC sync received invalid state: " + Plugin.Unwrap(ex).Message); }
        }

        private static void DrawCue(Actor actor, int state, string trigger)
        {
            if (CoopSceneShare.ViewingStory || LocalStoryActive || MainGame.PlayerData?.currentGameSceneId != actor.State.Scene) return;
            WgoData npc = FindActor(actor);
            var animation = npc == null ? null : GameScene.GetWgoViewGlobal(npc.UniqueId)?.MainWgoPart?.AnimationComponent;
            if (!animation || !animation.Animator) return;
            if (trigger.Length == 0)
            {
                if (Enum.IsDefined(typeof(AnimationState), state)) animation.SetState((AnimationState)state);
                return;
            }
            foreach (AnimatorControllerParameter parameter in animation.Animator.parameters)
            {
                if (parameter.type != AnimatorControllerParameterType.Trigger || parameter.name != trigger) continue;
                animation.SetTrigger(parameter.nameHash);
                break;
            }
        }
    }
}

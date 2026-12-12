using System;
using System.Collections.Generic;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Current pose and logical scene travel together, including when a player is idle.</summary>
    internal static class CoopSceneSync
    {
        internal const string SceneMessage = "GK2Coop.PlayerState.v7";
        private const float SendInterval = 0.08f;
        private const float IdleInterval = 1f;
        private const float SnapDistanceSquared = 16f;
        private const int MaxCarrySlots = 16;
        private const int MaxCarryBytes = 509;
        private const char CarrySeparator = ';';

        private struct Pose
        {
            internal uint Sequence;
            internal uint Warp;
            internal Vector3 Position;
            internal Vector2 Direction;
            internal AnimationState Animation;
            internal CoopPlayerActions.Frame Actions;
            internal CoopAppearanceSync.ArmorVisual Armor;
            internal string Scene;
            internal string CarriedItems;

            internal bool Matches(Pose other) =>
                Position == other.Position && Direction == other.Direction && Animation == other.Animation &&
                Actions.Matches(other.Actions) && Armor.Equals(other.Armor) && Scene == other.Scene && Warp == other.Warp &&
                CarriedItems == other.CarriedItems;
        }

        private sealed class Remote
        {
            internal Pose Latest;
            internal float ReceivedAt;
            internal PlayerPhysicalBody Body;
            internal PlayerView View;
            internal PlayerData Data;
            internal uint Applied;
            internal uint Warp;
            internal string Scene;
            internal CoopPlayerActions.Frame AppliedActions;
            internal Vector3? Target;
            internal CoopPlayerActions.Display Display = new CoopPlayerActions.Display();
            internal string OverheadShown;
            internal readonly List<Renderer> Hidden = new List<Renderer>();
        }

        private static readonly Dictionary<ulong, Remote> remotes = new Dictionary<ulong, Remote>();
        private static ManualLogSource log;
        private static Pose sent;
        private static uint localWarp;
        private static float nextPoll, nextIdle;
        private static Harmony harmony;
        private static bool patchAttempted, patched, workEventsGuarded;
        private static PlayerPhysicalBody applyingPoseBody;

        // The existing setting controls visibility. Pose updates also support servers that show
        // cross-scene players.
        internal static bool Enabled { get; set; } = true;

        internal static void Init(ManualLogSource source) => log = source;

        internal static void Install(Harmony patches) => harmony = patches;

        private static void EnsurePatched()
        {
            if (patchAttempted || harmony == null) return;
            patchAttempted = true;
            // Patching the body methods can JIT the game's player initialization. Wait until
            // loading the opening world and its normal position hooks has completed.
            try
            {
                harmony.Patch(AccessTools.Method(typeof(PlayerPhysicalBody), nameof(PlayerPhysicalBody.MoveByPosition)),
                    prefix: new HarmonyMethod(typeof(CoopSceneSync), nameof(ProxyMovePrefix)));
                harmony.Patch(AccessTools.Method(typeof(PlayerPhysicalBody), nameof(PlayerPhysicalBody.SetPosition)),
                    postfix: new HarmonyMethod(typeof(CoopSceneSync), nameof(PositionSet)));
                patched = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Player state: using native body movement: " + Plugin.Unwrap(ex).Message);
            }
            try
            {
                harmony.Patch(AccessTools.Method(typeof(PlayerView), nameof(PlayerView.SendWorkActionAnimationEvent)),
                    prefix: new HarmonyMethod(typeof(CoopSceneSync), nameof(LocalWorkEvent)));
                workEventsGuarded = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Remote work animations unavailable: " + Plugin.Unwrap(ex).Message);
            }
            CoopPlayerActions.Install(harmony, log);
        }

        // The game's callback looks up MainGame.PlayerController even on someone else's body.
        // A clip replayed for a guest must never swing the viewer's tool or spend their energy.
        private static bool LocalWorkEvent(PlayerView __instance) =>
            NetworkManager.Singleton?.IsListening != true ||
            MainGame.Instance == null || MainGame.PlayerController?.View == __instance;

        private static void PositionSet(PlayerPhysicalBody __instance)
        {
            if (!CoopPlayerContext.IsActive && NetworkManager.Singleton?.IsListening == true &&
                MainGame.Instance != null && MainGame.PlayerController != null &&
                __instance.gameObject == MainGame.PlayerController.gameObject)
            {
                localWarp++;
            }
        }

        // Native position listeners also set Walk and write the result back into PlayerData. A
        // remote body with a pose stream consumes it below without feeding presentation back.
        private static bool ProxyMovePrefix(PlayerPhysicalBody __instance) =>
            !patched || applyingPoseBody != __instance;

        private static bool Fresh(Remote remote) =>
            remote.Latest.Sequence != 0 && Time.unscaledTime - remote.ReceivedAt < 2.5f;

        internal static bool HasFreshPose(ulong clientId) =>
            patched && remotes.TryGetValue(clientId, out Remote remote) && Fresh(remote);

        internal static string SceneOf(ulong clientId)
        {
            if (NetworkManager.Singleton?.LocalClientId == clientId)
                return MainGame.Instance == null ? null : MainGame.PlayerData?.currentGameSceneId;
            return remotes.TryGetValue(clientId, out Remote remote) ? remote.Latest.Scene : null;
        }

        internal static bool TryGetLocation(ulong clientId, out string scene, out Vector3 position)
        {
            scene = null;
            position = default;
            if (NetworkManager.Singleton?.LocalClientId == clientId && MainGame.PlayerData != null)
            {
                scene = MainGame.PlayerData.currentGameSceneId;
                position = MainGame.PlayerController != null ? MainGame.PlayerController.transform.position
                    : MainGame.PlayerData.position.Value;
            }
            else if (remotes.TryGetValue(clientId, out Remote remote) && Fresh(remote))
            {
                scene = remote.Latest.Scene;
                position = remote.Latest.Position;
            }
            return !string.IsNullOrEmpty(scene);
        }

        internal static CoopAppearanceSync.ArmorVisual ArmorOf(ulong clientId) =>
            remotes.TryGetValue(clientId, out Remote remote) && Fresh(remote) ? remote.Latest.Armor : default;

        internal static bool IsElsewhere(ulong clientId)
        {
            string local = MainGame.Instance == null ? null : MainGame.PlayerData?.currentGameSceneId;
            string remote = SceneOf(clientId);
            return Enabled && !string.IsNullOrEmpty(local) && !string.IsNullOrEmpty(remote) && remote != local;
        }

        internal static bool HideNameTag(ulong clientId) =>
            CoopSession.IsServerAvatar(clientId) || (Enabled &&
                (!remotes.TryGetValue(clientId, out Remote remote) || remote.Applied == 0 ||
                remote.Scene != remote.Latest.Scene || IsElsewhere(clientId)));

        internal static string Describe()
        {
            var players = new List<string>();
            int hidden = 0;
            foreach (var entry in remotes)
            {
                if (entry.Value.Hidden.Count > 0) hidden++;
                players.Add(entry.Key + "@" + (entry.Value.Latest.Scene ?? "?"));
            }
            return "scene sync: local=" + (MainGame.Instance == null ? null : MainGame.PlayerData?.currentGameSceneId) +
                ", players=" + string.Join(",", players) + ", hidden bodies=" + hidden;
        }

        internal static void Forget(ulong clientId)
        {
            if (remotes.TryGetValue(clientId, out Remote remote))
            {
                remote.Display.Draw(remote.View, remote.Data, default);
                SetVisible(remote, true);
                remotes.Remove(clientId);
            }
        }

        internal static void ResetSession()
        {
            foreach (Remote remote in remotes.Values)
            {
                remote.Display.Draw(remote.View, remote.Data, default);
                SetVisible(remote, true);
            }
            remotes.Clear();
            CoopPlayerActions.Reset();
            sent = default;
            localWarp = 0;
            applyingPoseBody = null;
            nextPoll = nextIdle = 0f;
        }

        internal static void Update()
        {
            NetworkManager net = NetworkManager.Singleton;
            if (net == null || !net.IsListening || !net.IsHost && !(net.IsConnectedClient && CoopSession.Welcomed) ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame || MainGame.PlayerData == null)
                return;

            EnsurePatched();
            float now = Time.unscaledTime;
            if (now >= nextPoll)
            {
                nextPoll = now + SendInterval;
                try
                {
                    Publish(net, now);
                    RefreshBodies();
                }
                catch (Exception ex)
                {
                    log.LogWarning("Player state: " + Plugin.Unwrap(ex).Message);
                    nextPoll = now + IdleInterval;
                }
            }

            float blend = 1f - Mathf.Exp(-24f * Time.unscaledDeltaTime);
            foreach (Remote remote in remotes.Values)
            {
                if (remote.View && remote.Data != null)
                {
                    // A packet can arrive between placement ticks. Keep drawing the applied
                    // action while its next pose waits, without carrying it across a warp.
                    bool current = Fresh(remote) && remote.Applied != 0 &&
                        remote.Scene == MainGame.PlayerData.currentGameSceneId && remote.Scene == remote.Latest.Scene &&
                        remote.Warp == remote.Latest.Warp;
                    remote.Display.Draw(remote.View, remote.Data, current ? remote.AppliedActions : default, workEventsGuarded);
                }
                if (!remote.Target.HasValue || remote.Body == null || !remote.Body.gameObject.activeInHierarchy ||
                    remote.Body.Rb == null || !remote.Body.Rb.isKinematic || !Fresh(remote)) continue;
                Vector3 next = Vector3.Lerp(remote.Body.transform.position, remote.Target.Value, blend);
                if ((next - remote.Target.Value).sqrMagnitude < 0.0001f)
                {
                    next = remote.Target.Value;
                    remote.Target = null;
                }
                Place(remote.Body, next);
            }
        }

        internal static void SendToNewPeer(ulong peer)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (net?.IsHost != true) return;
            try
            {
                Publish(net, Time.unscaledTime, peer);
                foreach (var entry in remotes)
                    if (entry.Key != peer && Fresh(entry.Value))
                        Send(net, entry.Key, entry.Value.Latest, true, peer);
            }
            catch (Exception ex)
            {
                log.LogWarning("Player state: could not prime the joining player: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void Publish(NetworkManager net, float now, ulong? newcomer = null)
        {
            if (net.CustomMessagingManager == null || net.IsHost && net.ConnectedClientsIds.Count <= 1 ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame || MainGame.PlayerData == null)
                return;
            PlayerData local = MainGame.PlayerData;
            var controller = MainGame.PlayerController;
            var view = controller?.View;
            var movement = local.charState.Value == AnimationState.Walk ? AnimationState.Walk : AnimationState.Idle;
            var actions = CoopPlayerActions.ReadLocal(controller, movement, workEventsGuarded);
            var pose = new Pose
            {
                Sequence = sent.Sequence + 1,
                Warp = localWarp,
                Position = actions.Action == AnimationState.Climbing ? controller.PhysicalBody.Rb.position : local.position.Value,
                Direction = actions.Action == AnimationState.Idle ? local.Direction : view.GetAnimationDirection(),
                Animation = movement,
                Actions = actions,
                Armor = CoopAppearanceSync.ReadLocalArmor(controller),
                CarriedItems = PackCarriedItems(local),
                Scene = local.currentGameSceneId
            };
            if (string.IsNullOrEmpty(pose.Scene) || !ValidPosition(pose.Position)) return;
            bool transition = sent.Scene != pose.Scene || sent.Warp != pose.Warp || sent.CarriedItems != pose.CarriedItems ||
                pose.Actions.TransitionFrom(sent.Actions) || !pose.Armor.Equals(sent.Armor);
            bool heartbeat = now >= nextIdle;
            if (!transition && !heartbeat && !newcomer.HasValue && pose.Matches(sent)) return;
            Send(net, net.LocalClientId, pose, transition || heartbeat || newcomer.HasValue, newcomer);
            // A targeted primer must not consume a change or heartbeat owed to the whole party.
            if (newcomer.HasValue)
            {
                sent.Sequence = pose.Sequence;
                return;
            }
            if (heartbeat) nextIdle = now + IdleInterval;
            sent = pose;
        }

        private static void Send(NetworkManager net, ulong origin, Pose pose, bool reliable, ulong? recipient = null)
        {
            using (var writer = new FastBufferWriter(768, Allocator.Temp))
            {
                writer.WriteValueSafe(origin);
                writer.WriteValueSafe(pose.Sequence);
                writer.WriteValueSafe(pose.Warp);
                writer.WriteValueSafe(pose.Position);
                writer.WriteValueSafe(pose.Direction);
                writer.WriteValueSafe((int)pose.Animation);
                writer.WriteValueSafe(new FixedString128Bytes(pose.Scene));
                writer.WriteValueSafe(reliable);
                writer.WriteValueSafe(new FixedString512Bytes(pose.CarriedItems));
                pose.Actions.Write(writer);
                writer.WriteValueSafe(pose.Armor.Layer);
                writer.WriteValueSafe(pose.Armor.Color);
                var delivery = reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.Unreliable;
                if (!net.IsHost)
                {
                    net.CustomMessagingManager.SendNamedMessage(SceneMessage, NetworkManager.ServerClientId, writer, delivery);
                    return;
                }
                foreach (ulong peer in net.ConnectedClientsIds)
                    if (peer != net.LocalClientId && peer != origin && (!recipient.HasValue || peer == recipient.Value) && CoopSession.KnowsName(peer))
                        net.CustomMessagingManager.SendNamedMessage(SceneMessage, peer, writer, delivery);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (net == null || !net.IsListening ||
                (net.IsHost ? !CoopSession.KnowsName(sender) : sender != NetworkManager.ServerClientId)) return;
            try
            {
                reader.ReadValueSafe(out ulong origin);
                reader.ReadValueSafe(out uint sequence);
                reader.ReadValueSafe(out uint warp);
                reader.ReadValueSafe(out Vector3 position);
                reader.ReadValueSafe(out Vector2 direction);
                reader.ReadValueSafe(out int animation);
                reader.ReadValueSafe(out FixedString128Bytes sceneText);
                reader.ReadValueSafe(out bool reliable);
                reader.ReadValueSafe(out FixedString512Bytes overheadText);
                if (!CoopPlayerActions.Frame.TryRead(reader, out var actions)) return;
                reader.ReadValueSafe(out byte armorLayer);
                reader.ReadValueSafe(out byte armorColor);
                var armor = new CoopAppearanceSync.ArmorVisual { Layer = armorLayer, Color = armorColor };
                string carriedItems = overheadText.ToString();
                if (!ValidCarriedItems(carriedItems)) carriedItems = string.Empty;
                if (net.IsHost) origin = sender;
                if (origin == net.LocalClientId || origin > int.MaxValue || sequence == 0 ||
                    !ValidPosition(position) || !(direction.sqrMagnitude <= 4f) ||
                    animation != (int)AnimationState.Idle && animation != (int)AnimationState.Walk ||
                    sceneText.Length == 0 || !armor.Valid)
                    return;
                if (!remotes.TryGetValue(origin, out Remote remote))
                {
                    // A session has at most seven other players.
                    if (remotes.Count >= 7) return;
                    remote = new Remote();
                    remotes.Add(origin, remote);
                }
                if (sequence <= remote.Latest.Sequence) return;
                var pose = new Pose
                {
                    Sequence = sequence, Warp = warp, Position = position, Direction = direction,
                    Animation = (AnimationState)animation, Actions = actions, Armor = armor,
                    Scene = sceneText.ToString(), CarriedItems = carriedItems
                };
                remote.Latest = pose;
                remote.ReceivedAt = Time.unscaledTime;
                if (net.IsHost) Send(net, origin, pose, reliable);
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed)
                    log.LogWarning("Player state: could not read pose from " + sender + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool ValidPosition(Vector3 at) =>
            Mathf.Abs(at.x) <= 100000f && Mathf.Abs(at.y) <= 100000f && Mathf.Abs(at.z) <= 100000f;

        private static string PackCarriedItems(PlayerData data)
        {
            if (data.OverheadCount <= 1) return data.overheadItem?.id ?? string.Empty;
            var items = new StringBuilder();
            int bytes = 0, count = 0;
            foreach (var item in data.OverheadItems)
            {
                if (item == null || item.IsEmpty) continue;
                int length = Encoding.UTF8.GetByteCount(item.id) + (count > 0 ? 1 : 0);
                if (count >= MaxCarrySlots || bytes + length > MaxCarryBytes) break;
                if (count > 0) items.Append(CarrySeparator);
                items.Append(item.id);
                bytes += length;
                count++;
            }
            return items.ToString();
        }

        private static bool ValidCarriedItems(string packed)
        {
            if (packed.Length == 0) return true;
            if (packed.IndexOf(CarrySeparator) < 0) return CoopDropSync.IsOverheadItem(packed);
            var items = packed.Split(CarrySeparator);
            if (items.Length > MaxCarrySlots) return false;
            foreach (string item in items)
                if (!CoopDropSync.IsOverheadItem(item)) return false;
            return true;
        }

        private static void RefreshBodies()
        {
            ulong self = NetworkManager.Singleton.LocalClientId;
            foreach (PlayerPhysicalBody body in CoopBodies.All())
            {
                if (body == null || !body.gameObject.activeInHierarchy ||
                    !(CoopDiagnostics.GetMember(body, "playerData") is PlayerData data) ||
                    ReferenceEquals(data, MainGame.PlayerData) ||
                    !CoopHud.TryResolveClientId(data, out ulong clientId) || clientId == self) continue;
                if (!remotes.TryGetValue(clientId, out Remote remote))
                {
                    if (remotes.Count >= 7) continue;
                    remote = new Remote();
                    remotes.Add(clientId, remote);
                }
                PlayerView view = body.PlayerView;
                bool rebuilt = remote.Body != body || remote.View != view || !ReferenceEquals(remote.Data, data);
                if (rebuilt)
                {
                    remote.Display.Draw(remote.View, remote.Data, default);
                    SetVisible(remote, true);
                    remote.Body = body;
                    remote.View = view;
                    remote.Data = data;
                    remote.Applied = 0;
                    remote.Target = null;
                    remote.Display = new CoopPlayerActions.Display(remote.Display.PlayedCombatCue);
                }
                // Apply first so a player returning to this room becomes visible at the destination.
                bool fresh = Fresh(remote);
                if (fresh && remote.Applied != remote.Latest.Sequence && view?.PlayerAnimation != null &&
                    body.Rb != null && body.Rb.isKinematic)
                    ApplyPose(remote);
                SetVisible(remote, !HideNameTag(clientId));
            }
        }

        private static void ApplyPose(Remote remote)
        {
            Pose pose = remote.Latest;
            PlayerData data = remote.Data;
            bool snap = remote.Applied == 0 || remote.Scene != pose.Scene || remote.Warp != pose.Warp ||
                (remote.Body.transform.position - pose.Position).sqrMagnitude > SnapDistanceSquared;
            // Synchronize the game record for interaction distance checks and native listeners.
            applyingPoseBody = remote.Body;
            try
            {
                data.position.Value = pose.Position;
                data.Direction = pose.Direction;
                data.charState.Value = pose.Animation;
            }
            finally
            {
                applyingPoseBody = null;
            }
            if (remote.Applied == 0)
            {
                // Set these even if the record already held the same values before the view existed.
                remote.View.UpdateAnimationDirection(pose.Direction);
                remote.View.PlayerAnimation.SetState(pose.Animation);
            }
            if (snap)
            {
                Place(remote.Body, pose.Position);
                remote.Target = null;
            }
            else if (remote.Body.transform.position != pose.Position)
            {
                remote.Target = pose.Position;
            }
            bool carrying = !string.IsNullOrEmpty(pose.CarriedItems);
            if ((remote.OverheadShown ?? string.Empty) != pose.CarriedItems || remote.Applied == 0 && carrying)
            {
                var controller = remote.Body.GetComponent<PlayerController>();
                if (controller != null)
                {
                    if (carrying)
                    {
                        var items = new List<Item>();
                        foreach (string id in pose.CarriedItems.Split(CarrySeparator)) items.Add(new Item(id, 1));
                        controller.SetOverheadItems(items);
                    }
                    else controller.RemoveOverheadItem();
                    remote.OverheadShown = pose.CarriedItems;
                }
            }
            remote.Applied = pose.Sequence;
            remote.AppliedActions = pose.Actions;
            remote.Scene = pose.Scene;
            remote.Warp = pose.Warp;
        }

        private static void Place(PlayerPhysicalBody body, Vector3 position)
        {
            body.Rb.position = position;
            body.transform.position = position;
        }

        private static void SetVisible(Remote remote, bool visible)
        {
            if (visible)
            {
                foreach (Renderer renderer in remote.Hidden)
                    if (renderer != null) renderer.forceRenderingOff = false;
                remote.Hidden.Clear();
                return;
            }
            if (remote.Body == null) return;
            remote.Hidden.RemoveAll(renderer => renderer == null);
            foreach (Renderer renderer in remote.Body.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.forceRenderingOff) continue;
                renderer.forceRenderingOff = true;
                remote.Hidden.Add(renderer);
            }
        }
    }
}

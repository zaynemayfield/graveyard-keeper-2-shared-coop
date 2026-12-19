using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Shared world drops with host-authoritative pickup.
    ///
    /// Until now a mirrored death produced its own drop on each machine, so a single bush yielded
    /// to both players. That kept everyone unblocked but duplicated resources. Here the drop is
    /// created once, on the machine whose action caused it, and mirrored to the peer carrying the
    /// same identity. A pickup is a request: only the host credits a player and changes the drop,
    /// then sends that canonical result to every peer.
    ///
    /// Identity is the problem to solve: <c>DropData.UniqueId</c> comes from the item's
    /// <c>SGuid</c>, which is generated per machine, so the two copies would otherwise have no
    /// common name. The originating machine's id is forced onto the mirrored copy — the same
    /// approach the shipped <c>WorldDataCommand</c> takes for world objects, where the host assigns
    /// and the client adopts.
    ///
    /// While this is on, a mirrored death must not also generate its own drops, or both mechanisms
    /// would spawn one. Enabling it therefore forces <c>RemoteDeathDrops</c> off.
    /// </summary>
    internal static class CoopDropSync
    {
        internal static bool IsOverheadItem(string id) => !string.IsNullOrEmpty(id) &&
            GameBalance.Me.GetDataOrNull<ItemDef>(id)?.itemSize == ItemSize.Big;
        internal const string SpawnMessage = "GK2Coop.DropSpawn.v3";
        private const int MaxPackedDrop = 65536;
        internal const string PickupRequestMessage = "GK2Coop.DropPickupRequest.v2";
        internal const string PickupResultMessage = "GK2Coop.DropPickupResult.v2";
        internal const string MergeMessage = "GK2Coop.DropMerge.v1";
        internal const string CleanupMessage = "GK2Coop.DropCleanup.v1";

        private static ManualLogSource log;
        private static int spawnsSent;
        private static int spawnsApplied;
        private static int pickupRequestsSent;
        private static int pickupRequestsReceived;
        private static int pickupAccepted;
        private static int pickupRejected;
        private static int pickupResultsApplied;
        private static int unresolved;
        private static int outgoingSequence;
        private static readonly HashSet<string> mirrored = new HashSet<string>();
        private static readonly HashSet<string> completedPickups = new HashSet<string>();
        private static readonly Dictionary<string, float> pickupAwaitingReply = new Dictionary<string, float>();
        private const float PickupRetrySeconds = 2f;
        private const float RewardPickupSeconds = 15f;
        private const ulong NoRewardOwner = ulong.MaxValue;
        private static readonly Dictionary<string, (ulong Player, float Until)> rewardDrops = new Dictionary<string, (ulong, float)>();
        private static float nextRewardCleanup;
        private static (WgoData Source, ulong Player) rewardSource;
        private static ulong rewardOwner = NoRewardOwner;
        private static int detailedLogsLeft = 12;
        [ThreadStatic] private static Item absorbingDrop;
        private static readonly string[] TechDropIds = { "game_res_tech_red", "game_res_tech_green", "game_res_tech_blue" };
        private static readonly ConditionalWeakTable<DropView, CapsuleCollider> techDropColliders =
            new ConditionalWeakTable<DropView, CapsuleCollider>();
        private static readonly FieldInfo dropCollectedEvent = AccessTools.Field(typeof(PlayerData), nameof(PlayerData.OnDropCollected));

        internal static bool Enabled { get; set; }

        /// <summary>True while creating or removing a mirrored drop, so it cannot echo back.</summary>
        private static bool applyingRemote;
        [ThreadStatic] private static bool nativeCleanup;

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static string Describe()
        {
            return "drop sync: spawns sent=" + spawnsSent + "/applied=" + spawnsApplied +
                   ", pickup requests sent/received=" + pickupRequestsSent + "/" + pickupRequestsReceived +
                   ", accepted=" + pickupAccepted + ", rejected=" + pickupRejected +
                   ", results applied=" + pickupResultsApplied + ", merges sent/applied=" +
                   mergesSent + "/" + mergesApplied + ", unresolved=" + unresolved;
        }

        internal static void Install(Harmony harmony)
        {
            if (!Enabled)
            {
                return;
            }
            try
            {
                Type dropSystem = Plugin.FindGameType("DropSystem");
                MethodInfo intoWorld = dropSystem == null
                    ? null
                    : AccessTools.Method(dropSystem, "DropItemIntoWorld");
                if (intoWorld == null)
                {
                    log.LogWarning("DropSystem.DropItemIntoWorld not found; drops will not be shared.");
                    Enabled = false;
                    return;
                }
                harmony.Patch(intoWorld, prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(PrepareDrop)), postfix: new HarmonyMethod(
                    AccessTools.Method(typeof(CoopDropSync), nameof(DropIntoWorldPostfix))));
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.AddDropToQueue)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(QueueSharedDrop)));
                var absorb = AccessTools.Method(dropSystem, "TryAbsorbIntoNearbySmallDrop");
                if (absorb != null)
                {
                    harmony.Patch(absorb,
                        prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(BeforeAbsorb)),
                        finalizer: new HarmonyMethod(typeof(CoopDropSync), nameof(AfterAbsorb)));
                    harmony.Patch(AccessTools.Method(typeof(DropData), nameof(DropData.NotifyCountChanged)),
                        postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(AbsorbedIntoStack)));
                }
                harmony.Patch(AccessTools.Method(typeof(DropSystem), nameof(DropSystem.DropItem)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(DropQuestReward)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.MakeDrop), new[] { typeof(Item) }),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(BeginRewardDrop)),
                    finalizer: new HarmonyMethod(typeof(CoopDropSync), nameof(EndRewardDrop)));
                harmony.Patch(AccessTools.Method(typeof(TechPointsSpawner), nameof(TechPointsSpawner.CreateSpawner)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(SpawnTechPointsPrefix)));

                harmony.Patch(AccessTools.Method(typeof(BigDropInteractionHandler), nameof(BigDropInteractionHandler.Interact)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(PickUpOverhead)));
                harmony.Patch(AccessTools.Method(typeof(PlayerData), "RefreshOverheadVisuals"),
                    postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(CarryingChanged)));

                harmony.Patch(AccessTools.Method(typeof(DropSystem), nameof(DropSystem.CustomUpdate)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(BeforeNativeCleanup)),
                    finalizer: new HarmonyMethod(typeof(CoopDropSync), nameof(AfterNativeCleanup)));
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.RemoveDrop)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(BeforeCleanupRemoval)),
                    postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(AfterCleanupRemoval)));
                harmony.Patch(AccessTools.Method(typeof(CrowNest), "TryMoveIntoNestAndRemove"),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(BeforeNestCollection)),
                    postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(AfterNestCollection)));
                harmony.Patch(AccessTools.Method(typeof(WorldData), nameof(WorldData.AddWgoData), new[] { typeof(WgoData) }),
                    postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(AfterCleanupObject)));

                Type playerData = Plugin.FindGameType("PlayerData");
                harmony.Patch(AccessTools.Method(typeof(DropCollector), "TryCollectDrop"),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(CanAttractDrop)));
                harmony.Patch(AccessTools.Method(typeof(DropCollector), nameof(DropCollector.CanCollectDrop)),
                    postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(CheckPickupEligibility)));
                harmony.Patch(AccessTools.Method(typeof(DropView), nameof(DropView.MoveToCollectorTimed)),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(CanMoveTimedTechDrop)));
                harmony.Patch(AccessTools.Method(typeof(DropView), "UpdateView"),
                    postfix: new HarmonyMethod(typeof(CoopDropSync), nameof(FilterTechDropCollision)));
                harmony.Patch(AccessTools.Method(typeof(DropView), "PrepareForRelease"),
                    prefix: new HarmonyMethod(typeof(CoopDropSync), nameof(RestoreDropCollision)));
                MethodInfo collect = playerData == null ? null : AccessTools.Method(playerData, "CollectDrop");
                if (collect != null)
                {
                    harmony.Patch(collect, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(CoopDropSync), nameof(CollectDropPrefix))));
                }

                // DropCollector.CollectGameResDropsFromList calls CollectResDrop directly when a
                // resource drop has no view, which would bypass arbitration and credit both peers.
                // CollectDrop's own dispatch into it never runs, because that prefix returns false.
                MethodInfo collectRes = playerData == null ? null : AccessTools.Method(playerData, "CollectResDrop");
                if (collectRes != null)
                {
                    harmony.Patch(collectRes, prefix: new HarmonyMethod(
                        AccessTools.Method(typeof(CoopDropSync), nameof(CollectDropPrefix))));
                }

                // Drops lying near each other merge on contact: one DropView absorbs the other's
                // items and the absorbed DropData is removed. Only creation and pickup were
                // replicated, so a merge on one machine left the peer holding two separate drops
                // while this one held a single larger stack. Each machine also merges
                // independently under physics and can pick a different survivor, so the host
                // decides here exactly as it does for pickup.
                Type dropView = Plugin.FindGameType("DropView");
                MethodInfo merge = dropView == null ? null : AccessTools.Method(dropView, "Merge");
                if (merge != null)
                {
                    harmony.Patch(merge,
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(CoopDropSync), nameof(MergePrefix))),
                        postfix: new HarmonyMethod(AccessTools.Method(typeof(CoopDropSync), nameof(MergePostfix))));
                }
                else
                {
                    log.LogWarning("DropView.Merge not found; merged drops will not be replicated.");
                }
                log.LogInfo("Patched drops for sharing (spawn plus host-authoritative pickup).");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Could not patch drops: " + ex.Message);
            }
        }

        private static bool BeforeNativeCleanup(out bool __state)
        {
            __state = nativeCleanup;
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true) return true;
            // Native expiry uses the local view and drop age. The host applies both kinds
            // of cleanup before a keeper can pick up that drop.
            if (!net.IsHost) return false;
            nativeCleanup = SessionIsLive(net);
            return true;
        }

        private static void AfterNativeCleanup(bool __state) => nativeCleanup = __state;

        private static void BeforeCleanupRemoval(DropData drop, out bool __state) =>
            __state = nativeCleanup && drop != null && !drop.IsRemoving;

        private static void AfterCleanupRemoval(DropData drop, bool __state)
        {
            if (__state && drop.IsRemoving) PublishCleanup(drop, 0);
        }

        private static void BeforeNestCollection(DropData drop, out int __state) =>
            __state = nativeCleanup && drop != null ? drop.Count : 0;

        private static void AfterNestCollection(DropData drop, int __state)
        {
            // A full nest may take only part of the stack.
            if (__state <= 0 || drop.Count <= 0 || drop.Count >= __state) return;
            drop.NotifyCountChanged();
            PublishCleanup(drop, drop.Count);
        }

        private static void AfterCleanupObject(WorldData __instance, WgoData data)
        {
            if (nativeCleanup && data?.id == "body_drop_grave_object" &&
                __instance.GetWgoData(data.UniqueId) == data)
                CoopBuildSync.PublishStoryObject(data);
        }

        private static void PublishCleanup(DropData drop, int remaining)
        {
            string id = drop.UniqueId.Id;
            if (string.IsNullOrEmpty(id)) return;
            var net = NetworkManager.Singleton;
            if (!SessionIsLive(net) || !net.IsHost) return;
            try
            {
                using (var writer = new FastBufferWriter(160, Allocator.Temp))
                {
                    writer.WriteValueSafe(new FixedString128Bytes(id));
                    writer.WriteValueSafe(remaining);
                    Broadcast(net, CleanupMessage, writer);
                }
                Detail("Host cleaned up drop " + Shorten(id) + "; remaining=" + remaining + ".");
            }
            catch (Exception ex) { log.LogWarning("Could not share automatic drop cleanup: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void ReceiveCleanup(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out FixedString128Bytes id);
                reader.ReadValueSafe(out int remaining);
                if (id.Length == 0 || remaining < 0) return;
                string key = id.ToString();
                object drop = FindDrop(key) ?? MainGame.WorldData?.gameSceneDataList
                    .SelectMany(scene => scene.queuedDrops).FirstOrDefault(item => item?.UniqueId.Id == key);
                if (drop == null) return;
                if (remaining == 0) RemoveDrop(drop);
                else SetDropCount(drop, remaining);
            }
            catch (Exception ex) { log.LogWarning("Could not apply automatic drop cleanup: " + Plugin.Unwrap(ex).Message); }
        }

        // ------------------------------------------------------------------ spawn

        private static bool IsTechDrop(string itemId) => Array.IndexOf(TechDropIds, itemId) >= 0;

        internal static (WgoData Source, ulong Player) BeginRewardDrops(WgoData source, ulong? player)
        {
            var previous = rewardSource;
            var net = NetworkManager.Singleton;
            if (Enabled && source != null && player.HasValue && net?.IsHost == true && SessionIsLive(net) &&
                !CoopSession.IsServerAvatar(player.Value) && CoopSession.MemberIds.Contains(player.Value) &&
                net.ConnectedClientsIds.Count > 1)
                rewardSource = (source, player.Value);
            return previous;
        }

        internal static void RestoreRewardDrops((WgoData Source, ulong Player) previous) => rewardSource = previous;

        private static void BeginRewardDrop(WgoData __instance, Item item, out ulong __state)
        {
            __state = rewardOwner;
            rewardOwner = __instance == rewardSource.Source && __instance.Worker is not ZombieWgoData &&
                item?.Definition != null && item.Definition.itemSize != ItemSize.Big &&
                !item.id.StartsWith("game_res_", StringComparison.Ordinal) && !item.Definition.isTechPoint
                ? rewardSource.Player : NoRewardOwner;
        }

        private static void EndRewardDrop(ulong __state) => rewardOwner = __state;

        private static ulong RewardOwner(string id)
        {
            if (string.IsNullOrEmpty(id) || !rewardDrops.TryGetValue(id, out var claim)) return NoRewardOwner;
            var net = NetworkManager.Singleton;
            if (Time.unscaledTime < claim.Until && (net?.IsHost != true || net.ConnectedClientsIds.Contains(claim.Player)))
                return claim.Player;
            rewardDrops.Remove(id);
            return NoRewardOwner;
        }

        private static void RememberReward(string id, ulong player, float seconds)
        {
            float now = Time.unscaledTime;
            if (now >= nextRewardCleanup)
            {
                nextRewardCleanup = now + RewardPickupSeconds;
                foreach (string old in rewardDrops.Where(pair => pair.Value.Until <= now).Select(pair => pair.Key).ToArray())
                    rewardDrops.Remove(old);
            }
            rewardDrops[id] = (player, now + seconds);
        }

        private static bool CanPickUpReward(string id, ulong player)
        {
            ulong owner = RewardOwner(id);
            return owner == NoRewardOwner || owner == player;
        }

        private static void CheckPickupEligibility(DropView dropView, ref bool __result)
        {
            if (__result && Enabled && NetworkManager.Singleton is { IsListening: true } net)
                __result = CanAttractDrop() && CanPickUpReward(dropView?.Data?.UniqueId.Id, net.LocalClientId);
        }

        private static bool CanMoveTimedTechDrop(DropView __instance) =>
            !Enabled || !SessionIsLive(NetworkManager.Singleton) || !IsTechDrop(__instance.Data?.Id) || CanAttractDrop();

        private static void FilterTechDropCollision(DropView __instance, CapsuleCollider ___smallItemCollider)
        {
            if (!Enabled || ___smallItemCollider == null || !IsTechDrop(__instance.Data?.Id)) return;
            int excluded = ___smallItemCollider.excludeLayers;
            if ((excluded & LazyConsts.Layers.PLAYER_MASK) != 0) return;

            // Keep floor physics and the separate pickup triggers. A refused or
            // partially collected orb can become solid again under the keeper.
            techDropColliders.Add(__instance, ___smallItemCollider);
            ___smallItemCollider.excludeLayers = excluded | LazyConsts.Layers.PLAYER_MASK;
        }

        private static void RestoreDropCollision(DropView __instance)
        {
            if (!techDropColliders.TryGetValue(__instance, out CapsuleCollider collider)) return;
            techDropColliders.Remove(__instance);
            if (collider != null)
                collider.excludeLayers = (int)collider.excludeLayers & ~LazyConsts.Layers.PLAYER_MASK;
        }

        private static bool DropQuestReward(Item droppableItem, ref bool __result)
        {
            if (!Enabled || !CoopQuestSync.ApplyingRemote || !SessionIsLive(NetworkManager.Singleton) ||
                droppableItem == null || droppableItem.IsEmpty) return true;
            // The originating quest puts the reward into the shared world. Applying the
            // journal update here can still run the other quest effects. Personal starter
            // gear is granted by CoopTutorialGear through each player's inventory.
            __result = true;
            return false;
        }

        private static bool SpawnTechPointsPrefix(Vector3 pos, ref int r, ref int g, ref int b, int h)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || !SessionIsLive(netcode) || (r <= 0 && g <= 0 && b <= 0))
            {
                return true;
            }
            // A remote worker has a logical scene but its host-side controller may
            // have no loaded scene view. World drops do not need the view.
            GameSceneData scene = CoopPlayerContext.IsActive && CoopHud.TryResolveClientId(MainGame.PlayerData, out ulong actor)
                ? MainGame.WorldData?.GetGameSceneDataById(CoopSceneSync.SceneOf(actor))
                : MainGame.PlayerController?.CurrentGameScene?.GameSceneData;
            if (scene == null)
            {
                return true;
            }

            if (!CoopWorldSync.SuppressDeathDrops && !CoopCraftEndSync.Applying && !CoopQuestSync.ApplyingRemote)
            {
                PublishTechDrop(netcode, scene, pos, TechDropIds[0], r);
                PublishTechDrop(netcode, scene, pos, TechDropIds[1], g);
                PublishTechDrop(netcode, scene, pos, TechDropIds[2], b);
            }
            // Native tech orbs have no shared identity. Only the host's DropData is collectible,
            // and the existing drop messages let every peer see and request that same pickup.
            r = g = b = 0;
            return h > 0;
        }

        private static void PublishTechDrop(NetworkManager netcode, GameSceneData scene, Vector3 position,
            string itemId, int count)
        {
            if (count <= 0)
            {
                return;
            }
            var item = new Item(itemId, count);
            // A guest waits for the host to publish the drop back. This prevents pickup requests
            // from overtaking creation and leaves no local copy if the host rejects a second harvest.
            if (netcode.IsHost)
            {
                scene.AddDrop(item, position);
            }
            PublishSpawn(netcode, item, scene.id, position);
        }

        internal static void PrepareTechDropsForLoad(WorldData world, bool joiningCopy, bool hosting)
        {
            if (!Enabled || world == null || (!joiningCopy && !hosting))
            {
                return;
            }
            foreach (GameSceneData scene in world.gameSceneDataList)
            {
                // The join snapshot supplies the live drops. Remove stale copies before they
                // have views or can be picked up while the guest is still loading.
                if (joiningCopy)
                {
                    scene.droppedItems.RemoveAll(drop => IsTechDrop(drop?.Id));
                    scene.queuedDrops.RemoveAll(drop => IsTechDrop(drop?.Id));
                }
                if (scene.techPointDrops == null)
                {
                    continue;
                }
                for (int i = scene.techPointDrops.Count - 1; i >= 0; i--)
                {
                    TechPointDropData legacy = scene.techPointDrops[i];
                    if (legacy == null || (uint)legacy.type >= TechDropIds.Length)
                    {
                        continue;
                    }
                    if (!joiningCopy)
                    {
                        scene.AddDrop(new Item(TechDropIds[(int)legacy.type]), legacy.pos);
                    }
                    scene.techPointDrops.RemoveAt(i);
                }
            }
        }

        private static void DropIntoWorldPostfix(Item droppableItem, string worldId, Vector3 pos, bool __runOriginal)
        {
            if (!__runOriginal || !Enabled || applyingRemote)
            {
                return;
            }
            try
            {
                NetworkManager netcode = NetworkManager.Singleton;
                if (netcode == null || !netcode.IsListening || !netcode.IsConnectedClient)
                {
                    return;
                }
                var scene = MainGame.WorldData?.GetGameSceneDataById(worldId);
                var drop = scene?.droppedItems.Find(candidate => ReferenceEquals(candidate.Item, droppableItem));
                if (drop != null)
                    PublishSpawn(netcode, droppableItem, worldId, pos);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not report a drop: " + ex.Message);
            }
        }

        private static bool QueueSharedDrop(GameSceneData __instance, Item droppableItem, Vector3 pos)
        {
            var netcode = NetworkManager.Singleton;
            if (!Enabled || !SessionIsLive(netcode)) return true;
            if (droppableItem == null || droppableItem.Count <= 0 || !PrepareDrop(droppableItem)) return false;

            // Keep the native queued representation and preserve the item's identity until the
            // scene loads and the host can merge visible stacks.
            __instance.queuedDrops.Add(new DropData(droppableItem, pos, __instance.id));
            if (!applyingRemote)
            {
                try { PublishSpawn(netcode, droppableItem, __instance.id, pos); }
                catch (Exception ex) { log.LogWarning("Could not report a queued drop: " + ex.Message); }
            }
            return false;
        }

        private static bool PrepareDrop(Item droppableItem)
        {
            if (applyingRemote || !Enabled || !SessionIsLive(NetworkManager.Singleton) || droppableItem == null || droppableItem.IsEmpty)
                return true;
            string id = droppableItem.UniqueId.Id;
            if (droppableItem.Definition.itemSize == ItemSize.Big) return FindDrop(id) == null;
            // An item going back on the ground needs a fresh pickup if its old drop was collected.
            if (completedPickups.Contains(id)) ForceItemGuid(droppableItem, Guid.NewGuid().ToString());
            if (rewardOwner != NoRewardOwner) RememberReward(droppableItem.UniqueId.Id, rewardOwner, RewardPickupSeconds);
            return true;
        }

        private static byte[] PackDrop(Item item, out bool carriesZombie)
        {
            carriesZombie = false;
            if (item == null || item.Definition.itemSize != ItemSize.Big) return Array.Empty<byte>();
            // The item GUID also names the native zombie record. Sharing only the body item
            // leaves the other player unable to place it or assign it to work after pickup.
            var zombie = item.Definition.itemGroupIds.Contains("zombie") ? MainGame.ZombieSystemData?.GetZombie(item.UniqueId) : null;
            carriesZombie = zombie?.ZombieItem?.UniqueId.Id == item.UniqueId.Id;
            var packed = Gzip.Compress(CoopGameSerializer.Serialize(carriesZombie ? (object)zombie : item));
            if (packed.Length > MaxPackedDrop) throw new InvalidOperationException("Carried drop is too large to share.");
            return packed;
        }

        private static void WriteDropItem(FastBufferWriter writer, byte[] packed, bool carriesZombie)
        {
            writer.WriteValueSafe(packed.Length);
            if (packed.Length > 0) writer.WriteBytesSafe(packed, packed.Length);
            writer.WriteValueSafe(carriesZombie);
        }

        private static void WriteRewardOwner(FastBufferWriter writer, string id)
        {
            ulong owner = RewardOwner(id);
            if (owner == NoRewardOwner) return;
            writer.WriteValueSafe(owner);
            writer.WriteValueSafe(rewardDrops[id].Until - Time.unscaledTime);
        }

        private static void PublishSpawn(NetworkManager netcode, Item item, string worldId, Vector3 position)
        {
            if (item == null || string.IsNullOrEmpty(worldId) || string.IsNullOrEmpty(item.id) ||
                string.IsNullOrEmpty(item.UniqueId?.Id))
            {
                return;
            }
            byte[] packed = PackDrop(item, out bool carriesZombie);
            using (var writer = new FastBufferWriter(512 + packed.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(++outgoingSequence);
                writer.WriteValueSafe(new FixedString128Bytes(item.UniqueId.Id));
                writer.WriteValueSafe(new FixedString128Bytes(item.id));
                writer.WriteValueSafe(item.Count);
                writer.WriteValueSafe(new FixedString128Bytes(worldId));
                writer.WriteValueSafe(position);
                writer.WriteValueSafe(new FixedString128Bytes(CoopWorldSync.LocalDeathOrigin ?? string.Empty));
                WriteDropItem(writer, packed, carriesZombie);
                WriteRewardOwner(writer, item.UniqueId.Id);
                Broadcast(netcode, SpawnMessage, writer);
            }
            spawnsSent++;
        }

        // ------------------------------------------------------------------ merge

        private static int mergesSent;
        private static int mergesApplied;

        private static bool BeforeAbsorb(Item droppableItem, string worldId, out Item __state)
        {
            __state = absorbingDrop;
            var netcode = NetworkManager.Singleton;
            if (!Enabled || !SessionIsLive(netcode)) return true;
            // An incoming replicated drop already has an identity. Preserve it until the
            // host merges it, so every peer can resolve that merge against the same drops.
            if (!netcode.IsHost || applyingRemote) return false;
            if (RewardOwner(droppableItem?.UniqueId.Id) != NoRewardOwner) return false;
            // The native placement merge does not compare owners. Keep its ordinary stacks
            // separate while the scene contains protected output of this type.
            if (rewardDrops.Count > 0 && MainGame.WorldData?.GetGameSceneDataById(worldId)?.droppedItems.Any(drop =>
                drop?.Id == droppableItem.id && RewardOwner(drop.UniqueId.Id) != NoRewardOwner) == true) return false;
            absorbingDrop = droppableItem;
            return true;
        }

        private static void AfterAbsorb(Item __state)
        {
            absorbingDrop = __state;
        }

        private static void AbsorbedIntoStack(DropData __instance)
        {
            if (absorbingDrop == null || applyingRemote) return;
            try
            {
                // Native placement can add to an old stack before it creates a DropView.
                // Publish the new count here even when it consumed the entire incoming stack.
                SendMerge(NetworkManager.Singleton, __instance.UniqueId.Id, __instance.Count,
                    absorbingDrop.UniqueId.Id, absorbingDrop.Count);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not report a drop absorbed during placement: " + ex.Message);
            }
        }

        /// <summary>
        /// Only the host merges. A client's own merge would race the host's and could pick the
        /// other survivor, leaving the two machines with different drop identities.
        /// </summary>
        /// <summary>What a merge on the host started from: the absorbed drop and both counts.</summary>
        internal struct MergeState
        {
            internal string AbsorbedId;
            internal object Absorbed;
            internal int SurvivorBefore;
            internal int AbsorbedBefore;
        }

        private static bool MergePrefix(object __instance, object[] __args, ref MergeState __state)
        {
            __state = default(MergeState);
            if (!Enabled || applyingRemote)
            {
                return true;
            }
            NetworkManager netcode = NetworkManager.Singleton;
            if (!SessionIsLive(netcode))
            {
                return true;
            }
            if (!netcode.IsHost)
            {
                return false;
            }
            object absorbed = __args != null && __args.Length > 0 ? __args[0] : null;
            string absorbedId = ReadDropGuid(CoopDiagnostics.GetMember(absorbed, "Data") ?? absorbed);
            if (RewardOwner((__instance as DropView)?.Data?.UniqueId.Id) != NoRewardOwner ||
                RewardOwner(absorbedId) != NoRewardOwner) return false;
            __state.Absorbed = absorbed;
            __state.AbsorbedId = absorbedId;
            __state.SurvivorBefore = DropCount(__instance);
            __state.AbsorbedBefore = DropCount(absorbed);
            return true;
        }

        private static int DropCount(object view)
        {
            object data = CoopDiagnostics.GetMember(view, "Data");
            object count = data == null ? null : CoopDiagnostics.GetMember(data, "Count");
            return count == null ? -1 : Convert.ToInt32(count);
        }

        private static void MergePostfix(object __instance, MergeState __state)
        {
            if (string.IsNullOrEmpty(__state.AbsorbedId))
            {
                return;
            }
            // The game tries a merge on every physics step for drops that touch, also when they
            // cannot merge (other items). Only a merge that moved items is news: reporting every
            // try searched all drops and sent the other players a message each time, hundreds a
            // second where drops of different items lay on each other.
            if (DropCount(__instance) == __state.SurvivorBefore && DropCount(__state.Absorbed) == __state.AbsorbedBefore)
            {
                return;
            }
            string absorbedId = __state.AbsorbedId;
            try
            {
                NetworkManager netcode = NetworkManager.Singleton;
                if (!SessionIsLive(netcode) || !netcode.IsHost)
                {
                    return;
                }
                object survivor = CoopDiagnostics.GetMember(__instance, "Data");
                string survivorId = ReadDropGuid(survivor);
                if (string.IsNullOrEmpty(survivorId))
                {
                    return;
                }
                int survivorCount = Convert.ToInt32(CoopDiagnostics.GetMember(survivor, "Count"));
                // The absorbed drop is only gone when it gave up everything; a partial merge
                // leaves it in the world with a smaller stack.
                object absorbed = FindDrop(absorbedId);
                int absorbedCount = absorbed == null ? 0 : Convert.ToInt32(CoopDiagnostics.GetMember(absorbed, "Count"));

                SendMerge(netcode, survivorId, survivorCount, absorbedId, absorbedCount);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not report a drop merge: " + ex.Message);
            }
        }

        private static void SendMerge(NetworkManager netcode, string survivorId, int survivorCount, string absorbedId, int absorbedCount)
        {
            if (!SessionIsLive(netcode) || !netcode.IsHost || string.IsNullOrEmpty(survivorId) || string.IsNullOrEmpty(absorbedId))
                return;
            using (var writer = new FastBufferWriter(384, Allocator.Temp))
            {
                writer.WriteValueSafe(++outgoingSequence);
                writer.WriteValueSafe(new FixedString128Bytes(survivorId));
                writer.WriteValueSafe(survivorCount);
                writer.WriteValueSafe(new FixedString128Bytes(absorbedId));
                writer.WriteValueSafe(absorbedCount);
                Broadcast(netcode, MergeMessage, writer);
            }
            mergesSent++;
            Detail("Host merged drop " + Shorten(absorbedId) + " into " + Shorten(survivorId) +
                   "; survivor now " + survivorCount + ", absorbed " + absorbedCount + ".");
        }

        internal static void ReceiveMerge(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || netcode.IsHost ||
                senderClientId != NetworkManager.ServerClientId)
            {
                return;
            }
            try
            {
                int sequence;
                FixedString128Bytes survivorId;
                int survivorCount;
                FixedString128Bytes absorbedId;
                int absorbedCount;
                reader.ReadValueSafe(out sequence);
                reader.ReadValueSafe(out survivorId);
                reader.ReadValueSafe(out survivorCount);
                reader.ReadValueSafe(out absorbedId);
                reader.ReadValueSafe(out absorbedCount);

                applyingRemote = true;
                try
                {
                    object survivor = FindDrop(survivorId.ToString());
                    if (survivor != null)
                    {
                        SetDropCount(survivor, survivorCount);
                    }
                    object absorbed = FindDrop(absorbedId.ToString());
                    if (absorbed != null)
                    {
                        if (absorbedCount <= 0)
                        {
                            completedPickups.Add(absorbedId.ToString());
                            RemoveDrop(absorbed);
                        }
                        else
                        {
                            SetDropCount(absorbed, absorbedCount);
                        }
                    }
                    mergesApplied++;
                }
                finally
                {
                    applyingRemote = false;
                }
            }
            catch (Exception ex)
            {
                unresolved++;
                log.LogWarning("Could not apply a drop merge: " + ex.Message);
            }
        }

        internal static void ReceiveSpawn(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || !SessionIsLive(netcode) ||
                (netcode.IsHost ? senderClientId == netcode.LocalClientId : senderClientId != NetworkManager.ServerClientId))
            {
                return;
            }
            try
            {
                int sequence;
                FixedString128Bytes uniqueId;
                FixedString128Bytes itemId;
                int count;
                FixedString128Bytes worldId;
                Vector3 position;
                reader.ReadValueSafe(out sequence);
                reader.ReadValueSafe(out uniqueId);
                reader.ReadValueSafe(out itemId);
                reader.ReadValueSafe(out count);
                reader.ReadValueSafe(out worldId);
                reader.ReadValueSafe(out position);
                FixedString128Bytes origin = default;
                if (reader.Position < reader.Length)
                {
                    reader.ReadValueSafe(out origin);
                }
                byte[] packed = Array.Empty<byte>();
                if (reader.Position < reader.Length)
                {
                    reader.ReadValueSafe(out int length);
                    if (length < 0 || length > MaxPackedDrop) return;
                    packed = new byte[length];
                    if (length > 0) reader.ReadBytesSafe(ref packed, length);
                }
                reader.ReadValueSafe(out bool carriesZombie);
                if (carriesZombie && (packed.Length == 0 || count != 1 ||
                    (netcode.IsHost && !CoopSession.MemberIds.Contains(senderClientId)))) return;
                ulong rewardPlayer = NoRewardOwner;
                float claimSeconds = 0;
                if (!netcode.IsHost && reader.Position < reader.Length)
                {
                    reader.ReadValueSafe(out rewardPlayer);
                    reader.ReadValueSafe(out claimSeconds);
                }

                // Not yet in a world (connected in the main menu to copy it): the drop cannot be made here,
                // and marking it as seen made the join snapshot's copy of it be skipped later — a drop
                // the host made while a friend was joining was missing for them (found by `mix`).
                if (!InWorld())
                {
                    return;
                }
                string key = uniqueId.ToString();
                string item = itemId.ToString();
                string sceneId = worldId.ToString();
                bool techDrop = IsTechDrop(item);
                GameSceneData techScene = null;
                if (techDrop)
                {
                    techScene = MainGame.WorldData?.GetGameSceneDataById(sceneId);
                    if (string.IsNullOrEmpty(key) || count <= 0 || techScene == null ||
                        (netcode.IsHost && !CoopSession.MemberIds.Contains(senderClientId)))
                    {
                        return;
                    }
                }
                // A carried item can return to the ground with the same native identity.
                if ((!mirrored.Add(key) && !IsOverheadItem(item)) || completedPickups.Contains(key))
                {
                    return;
                }
                // The join snapshot re-sends every drop the host has. A joiner that loaded the same
                // save (or a copy of it) already has those drops under the same ids; spawning them
                // again left two of each on the ground.
                if (FindDrop(key) != null)
                {
                    return;
                }
                if (netcode.IsHost && SecondHarvest(origin.ToString(), senderClientId))
                {
                    // Another player finished the same object a moment before: theirs stands, this
                    // one is taken back from everyone (the sender has it on the ground already).
                    completedPickups.Add(key);
                    SendPickupResult(netcode, ulong.MaxValue, key, item, 0, 0, false);
                    return;
                }
                if (!SpawnMirrored(key, item, count, sceneId, position, techScene, packed, carriesZombie))
                {
                    mirrored.Remove(key);
                    return;
                }
                if (rewardPlayer != NoRewardOwner && claimSeconds > 0)
                {
                    RememberReward(key, rewardPlayer, Math.Min(claimSeconds, RewardPickupSeconds));
                    if (rewardPlayer == netcode.LocalClientId && !CoopTransfers.Busy && FindDrop(key) is DropData earned)
                    {
                        int room = LocalRoomFor(earned);
                        if (room > 0)
                        {
                            pickupAwaitingReply[key] = Time.unscaledTime + PickupRetrySeconds;
                            SendPickupRequest(netcode, key, room);
                        }
                    }
                }

                // The host is the only route between two clients: a client broadcasts only to the
                // server, so without this a drop one client creates never reaches the other.
                if (netcode.IsHost)
                {
                    using (var writer = new FastBufferWriter(512 + packed.Length, Allocator.Temp))
                    {
                        writer.WriteValueSafe(++outgoingSequence);
                        writer.WriteValueSafe(uniqueId);
                        writer.WriteValueSafe(itemId);
                        writer.WriteValueSafe(count);
                        writer.WriteValueSafe(worldId);
                        writer.WriteValueSafe(position);
                        writer.WriteValueSafe(origin);
                        WriteDropItem(writer, packed, carriesZombie);
                        foreach (ulong clientId in netcode.ConnectedClientsIds)
                        {
                            if (clientId != netcode.LocalClientId && (techDrop || clientId != senderClientId))
                            {
                                netcode.CustomMessagingManager.SendNamedMessage(
                                    SpawnMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                            }
                        }
                    }
                    spawnsSent++;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not read a mirrored drop: " + ex.Message);
            }
        }

        private static bool InWorld()
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            return mainGame != null && string.Equals(Convert.ToString(CoopDiagnostics.GetMember(mainGame, "gameState")), "InGame", StringComparison.Ordinal);
        }

        /// <summary>At the end of a session, either side: the next world copy is the truth.</summary>
        // ------------------------------------------------------------------ one harvest per object

        // Who harvested which world object, a moment ago (host only): two players finishing the
        // same bed or tree at once each ran its harvest, and both harvests were shared (found by
        // `mix` phase 2d: a ripe bed yielded twice). The first one stands.
        private const float HarvestRaceSeconds = 5f;
        private static readonly Dictionary<string, KeyValuePair<ulong, float>> harvests = new Dictionary<string, KeyValuePair<ulong, float>>();
        private static int harvestRaces;

        /// <summary>The host's own death logic of <paramref name="origin"/>: true when another player harvested it a moment ago.</summary>
        internal static bool HarvestedByAnotherJustNow(string origin)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || string.IsNullOrEmpty(origin) || netcode == null || !netcode.IsListening || !netcode.IsHost)
            {
                return false;
            }
            return SecondHarvest(origin, netcode.LocalClientId);
        }

        /// <summary>Notes who harvested <paramref name="origin"/>; true when someone else did, a moment ago.</summary>
        private static bool SecondHarvest(string origin, ulong harvester)
        {
            if (string.IsNullOrEmpty(origin))
            {
                return false;
            }
            float now = Time.unscaledTime;
            if (harvests.TryGetValue(origin, out KeyValuePair<ulong, float> first) && now - first.Value < HarvestRaceSeconds)
            {
                if (first.Key == harvester)
                {
                    return false;
                }
                if (harvestRaces++ < 6)
                {
                    log.LogInfo("Harvest: " + Shorten(origin) + " was finished by two players at once; the first harvest stands.");
                }
                return true;
            }
            if (harvests.Count > 256)
            {
                harvests.Clear();
            }
            harvests[origin] = new KeyValuePair<ulong, float>(harvester, now);
            return false;
        }

        /// <summary>
        /// A joiner attaching to the host's world: removes the drops of its copy, so that the join
        /// snapshot, which sends every drop the host has (id, count, place), is the whole truth.
        /// </summary>
        internal static void ClearForJoinSnapshot()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || !InWorld() || (netcode != null && netcode.IsHost))
            {
                return;
            }
            int removed = 0;
            applyingRemote = true;
            try
            {
                object worldData = GetWorldData();
                var scenes = worldData == null ? null : CoopDiagnostics.GetMember(worldData, "gameSceneDataList") as IEnumerable;
                if (scenes == null)
                {
                    return;
                }
                foreach (object scene in scenes)
                {
                    foreach (object drop in ToList(CoopDiagnostics.GetMember(scene, "droppedItems") as IEnumerable))
                    {
                        RemoveDrop(drop);
                        removed++;
                    }
                }
                log.LogInfo("Join: " + removed + " drop(s) of the copied world taken away; the host's join snapshot brings the current ones.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Join: could not clear the copied world's drops (" + removed + " done): " + ex.Message);
            }
            finally
            {
                applyingRemote = false;
            }
        }

        internal static void ResetSession()
        {
            harvests.Clear();
            mirrored.Clear();
            completedPickups.Clear();
            pickupAwaitingReply.Clear();
            rewardDrops.Clear();
            rewardSource = default;
            rewardOwner = NoRewardOwner;
            nextRewardCleanup = 0;
        }

        private static bool SpawnMirrored(string uniqueId, string itemId, int count, string worldId, Vector3 position,
            GameSceneData techScene, byte[] packed, bool carriesZombie)
        {
            applyingRemote = true;
            try
            {
                Item item;
                ZombieWgoData zombie = null;
                if (packed.Length > 0)
                {
                    byte[] raw = Gzip.Decompress(packed);
                    if (carriesZombie)
                    {
                        zombie = CoopGameSerializer.Deserialize(typeof(ZombieWgoData), raw) as ZombieWgoData;
                        if (zombie?.UniqueId.Id != uniqueId || zombie.Definition == null) return false;
                        item = zombie.ZombieItem;
                    }
                    else item = CoopGameSerializer.Deserialize(typeof(Item), raw) as Item;
                    if (item?.id != itemId || item.UniqueId.Id != uniqueId || item.Count != count ||
                        item.Definition.itemSize != ItemSize.Big) return false;
                    if (carriesZombie && !item.Definition.itemGroupIds.Contains("zombie")) return false;
                }
                else
                {
                    item = new Item(itemId, count);
                    ForceItemGuid(item, uniqueId);
                }

                if (techScene != null || packed.Length > 0)
                {
                    var scene = techScene ?? MainGame.WorldData?.GetGameSceneDataById(worldId);
                    if (scene == null) return false;
                    if (zombie != null && !CoopZombieSync.StoreDrop(zombie, scene.id, position)) return false;
                    if (scene.AddDrop(item, position) == null) return false;
                }
                else
                {
                    MainGame.Instance.dropSystem.DropItemAsDropView(item, worldId, position);
                }
                spawnsApplied++;
                if (detailedLogsLeft > 0)
                {
                    detailedLogsLeft--;
                    log.LogInfo("Mirrored drop " + itemId + " x" + count + " in " + worldId + ".");
                }
                return true;
            }
            catch (Exception ex)
            {
                unresolved++;
                log.LogWarning("Could not mirror a drop: " + ex.Message);
                return false;
            }
            finally
            {
                applyingRemote = false;
            }
        }

        // ------------------------------------------------------------------ pickup authority

        /// <summary>
        /// Suppresses the original local collection while sharing is active. The old void prefix
        /// announced a pickup after allowing it to credit locally, which cannot resolve a race.
        /// The host now decides whether the item is credited at all.
        /// </summary>
        // The headless host body exists for the native game, but cannot claim or attract loot.
        // Guests still use the normal authoritative pickup request.
        private static bool CanAttractDrop() => !CoopDedicatedHost.Enabled || CoopPlayerContext.IsActive;

        private static bool CollectDropPrefix(object[] __args)
        {
            if (!CanAttractDrop()) return false;
            if (!Enabled || applyingRemote)
            {
                return true;
            }
            try
            {
                NetworkManager netcode = NetworkManager.Singleton;
                if (!SessionIsLive(netcode))
                {
                    return true;
                }
                string uniqueId = ReadDropGuid(__args != null && __args.Length > 0 ? __args[0] : null);
                if (string.IsNullOrEmpty(uniqueId))
                {
                    return true;
                }
                if (!CanPickUpReward(uniqueId, netcode.LocalClientId)) return false;
                if (netcode.IsHost)
                {
                    TryHostPickup(netcode.LocalClientId, uniqueId, -1);
                }
                else
                {
                    float now = Time.unscaledTime;
                    if (completedPickups.Contains(uniqueId) ||
                        (pickupAwaitingReply.TryGetValue(uniqueId, out float deadline) && now < deadline))
                        return false;
                    // The joiner's own bag says how much fits; the host's copy of it can be behind,
                    // and a pickup the host granted beyond it was lost (`mix` phase 2c).
                    int room = LocalRoomFor(__args != null && __args.Length > 0 ? __args[0] : null);
                    if (roomNotes++ < 12) log.LogInfo("Drop pickup " + Shorten(uniqueId) + ": the own bag takes " + (room == int.MaxValue ? "all (resource)" : room < 0 ? "an unknown amount" : room.ToString()) + ".");
                    if (room == 0)
                    {
                        if (fullBagNotes++ == 0)
                        {
                            log.LogInfo("Drop pickup: no room in the bag; the drop stays where it is.");
                        }
                        return false;
                    }
                    SendPickupRequest(netcode, uniqueId, room);
                    // Several colliders can request the same drop before the host's reply arrives.
                    pickupAwaitingReply[uniqueId] = now + PickupRetrySeconds;
                }
                return false;
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not arbitrate a drop pickup: " + ex.Message);
                // A failure must not fall through to an unsynchronised second credit.
                return false;
            }
        }

        private static int fullBagNotes;
        private static int roomNotes;

        /// <summary>
        /// How much of a drop the local player's own bag takes: all of a resource drop, -1 when it
        /// cannot be told (the host's copy decides then, as before).
        /// </summary>
        private static int LocalRoomFor(object dropOrView)
        {
            try
            {
                object data = CoopDiagnostics.GetMember(dropOrView, "Data") ?? dropOrView;
                if (data == null)
                {
                    return -1;
                }
                if (Convert.ToBoolean(CoopDiagnostics.GetMember(data, "IsResDrop")))
                {
                    return int.MaxValue;
                }
                object item = CoopDiagnostics.GetMember(data, "Item");
                object localPlayer = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerData");
                object inventory = localPlayer == null ? null : CoopDiagnostics.GetMember(localPlayer, "inventory");
                if (item == null || inventory == null)
                {
                    return -1;
                }
                return GetAcceptedCount(inventory, item);
            }
            catch (Exception)
            {
                return -1;
            }
        }

        private static void SendPickupRequest(NetworkManager netcode, string uniqueId, int room)
        {
            using (var writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe(++outgoingSequence);
                writer.WriteValueSafe(new FixedString128Bytes(uniqueId));
                // Read only by 0.65.3 and later; an older host reads the two fields above.
                writer.WriteValueSafe(room);
                netcode.CustomMessagingManager.SendNamedMessage(
                    PickupRequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
            pickupRequestsSent++;
        }

        internal static void ReceivePickupRequest(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || !netcode.IsHost || senderClientId == netcode.LocalClientId)
            {
                return;
            }
            try
            {
                int sequence;
                FixedString128Bytes uniqueId;
                reader.ReadValueSafe(out sequence);
                reader.ReadValueSafe(out uniqueId);
                // How much the joiner's own bag takes; absent from a joiner before 0.65.3.
                int room = -1;
                if (reader.Position < reader.Length)
                {
                    reader.ReadValueSafe(out room);
                }
                pickupRequestsReceived++;
                TryHostPickup(senderClientId, uniqueId.ToString(), room);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not read a drop pickup request: " + ex.Message);
            }
        }

        private static bool PickUpOverhead(DropView ___drop, ref bool __result)
        {
            NetworkManager net = NetworkManager.Singleton;
            DropData data = ___drop?.Data;
            if (!Enabled || !SessionIsLive(net) || data == null || data.IsResDrop || data.Size != ItemSize.Big) return true;

            __result = false;
            if (MainGame.PlayerData?.HasFreeOverheadSlot != true) return false;
            try
            {
                if (net.IsHost) TryHostPickup(net.LocalClientId, data.UniqueId.Id, 1);
                else SendPickupRequest(net, data.UniqueId.Id, 1);
                __result = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Overhead pickup: " + Plugin.Unwrap(ex).Message);
            }
            return false;
        }

        private static void CarryingChanged(PlayerData __instance)
        {
            if (!CoopPlayerContext.IsActive && MainGame.Instance != null && __instance == MainGame.PlayerData)
                CoopPlayerProfiles.OwnInventoryChanged(__instance.inventory);
        }

        private static void TakeOverhead(NetworkManager net, ulong actor, DropData drop, int room)
        {
            var player = ResolvePlayerDataFor(actor) as PlayerData;
            bool local = actor == net.LocalClientId;
            string scene = local ? player?.currentGameSceneId : CoopSceneSync.SceneOf(actor);
            if (player == null || room < 1 || (local && !player.HasFreeOverheadSlot) ||
                scene != drop.WorldId || (player.position.Value - drop.Position).sqrMagnitude > 36f ||
                !CoopSession.MemberIds.Contains(actor) || drop.Count != 1) return;

            Item carried = drop.Item;
            byte[] packed = Gzip.Compress(CoopGameSerializer.Serialize(carried));
            if (packed.Length > 65536) return;
            MainGame.Instance.dropSystem.RemoveDrop(drop, drop.WorldId);
            if (local) player.AddOverheadItem(carried);
            // Keep item properties when the ground item moves to the carry slot.
            SendPickupResult(net, actor, carried.UniqueId.Id, carried.id, 1, 0, true, packed);
            pickupAccepted++;
        }

        private static void TryHostPickup(ulong actorClientId, string uniqueId, int joinerRoom)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (netcode == null || !netcode.IsHost || CoopSession.IsServerAvatar(actorClientId) || string.IsNullOrEmpty(uniqueId))
            {
                return;
            }
            if (!CanPickUpReward(uniqueId, actorClientId)) return;

            object drop = FindDrop(uniqueId);
            string itemId = drop == null ? string.Empty : Convert.ToString(CoopDiagnostics.GetMember(drop, "Id"));
            int remaining = drop == null ? 0 : Convert.ToInt32(CoopDiagnostics.GetMember(drop, "Count"));
            if (completedPickups.Contains(uniqueId) && drop is DropData stale)
            {
                // Release the stale particle too, otherwise its pickup trigger retries every frame.
                MainGame.Instance.dropSystem.RemoveDrop(stale, stale.WorldId);
                drop = null;
                remaining = 0;
            }
            if (completedPickups.Contains(uniqueId) || drop == null ||
                Convert.ToBoolean(CoopDiagnostics.GetMember(drop, "IsRemoving")))
            {
                pickupRejected++;
                SendPickupResult(netcode, actorClientId, uniqueId, itemId, 0, remaining, false);
                return;
            }

            if (drop is DropData carriedDrop && !carriedDrop.IsResDrop && carriedDrop.Size == ItemSize.Big)
            {
                TakeOverhead(netcode, actorClientId, carriedDrop, joinerRoom);
                return;
            }

            bool isResource = Convert.ToBoolean(CoopDiagnostics.GetMember(drop, "IsResDrop"));
            bool isTech = isResource && IsTechDrop(itemId);
            bool sharedTech = isTech && CoopSharedGems.Shared;
            object playerData = sharedTech ? MainGame.PlayerData : ResolvePlayerData(actorClientId);
            object inventory = playerData == null ? null : CoopDiagnostics.GetMember(playerData, "inventory");
            object sourceItem = CoopDiagnostics.GetMember(drop, "Item");
            // The guest's live bag can differ from the host's copy of it.
            bool joinerSaid = !isResource && joinerRoom >= 0 && actorClientId != netcode.LocalClientId;
            int requested = isResource ? remaining
                : joinerSaid ? Math.Min(remaining, joinerRoom)
                : GetAcceptedCount(inventory, sourceItem);
            int? credited = isResource ? CreditResource(playerData as PlayerData, itemId, requested)
                : CreditInventory(inventory, itemId, requested) ? requested : 0;
            // The native resource system caps the balance. Tech orbs still
            // leave the ground in full, even if none of their points fit.
            int taken = isTech && credited.HasValue ? remaining : joinerSaid ? requested : credited.GetValueOrDefault();
            if (taken <= 0)
            {
                pickupRejected++;
                SendPickupResult(netcode, actorClientId, uniqueId, itemId, 0, remaining, false);
                Detail("Host rejected pickup " + Shorten(uniqueId) + " for client " + actorClientId + ".");
                return;
            }

            remaining -= taken;
            if (remaining <= 0)
            {
                rewardDrops.Remove(uniqueId);
                completedPickups.Add(uniqueId);
                RemoveDrop(drop);
                remaining = 0;
            }
            else
            {
                SetDropCount(drop, remaining);
            }
            pickupAccepted++;
            // A personal balance is credited on the owning guest, which
            // may have spent points since the host last saw its profile.
            int added = credited.GetValueOrDefault();
            SendPickupResult(netcode, actorClientId, uniqueId, itemId, sharedTech ? added : taken, remaining, true);
            if (actorClientId == netcode.LocalClientId)
            {
                if (isResource) ApplyPickupEffects(itemId, added);
                else FinishInventoryPickup(playerData as PlayerData, itemId, taken);
                if (isTech) ShowTechPickup();
            }
            if (sharedTech && added > 0) CoopSharedGems.PublishHostBalance();
            Detail("Host accepted pickup " + Shorten(uniqueId) + " for client " + actorClientId +
                   ": " + itemId + " x" + taken + ", remaining=" + remaining + ".");
        }

        private static void SendPickupResult(NetworkManager netcode, ulong actorClientId, string uniqueId,
            string itemId, int accepted, int remaining, bool success, byte[] overhead = null)
        {
            using (var writer = new FastBufferWriter(384 + (overhead?.Length ?? 0), Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString128Bytes(uniqueId ?? string.Empty));
                writer.WriteValueSafe((int)actorClientId);
                writer.WriteValueSafe(success);
                writer.WriteValueSafe(new FixedString128Bytes(itemId ?? string.Empty));
                writer.WriteValueSafe(accepted);
                writer.WriteValueSafe(remaining);
                if (overhead != null)
                {
                    writer.WriteValueSafe(overhead.Length);
                    writer.WriteBytesSafe(overhead, overhead.Length);
                }
                foreach (ulong clientId in netcode.ConnectedClientsIds)
                {
                    if (clientId != netcode.LocalClientId)
                    {
                        // A result can remove or resize a drop, so keep it ordered with spawns and merges.
                        netcode.CustomMessagingManager.SendNamedMessage(
                            PickupResultMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    }
                }
            }
        }

        internal static void ReceivePickupResult(ulong senderClientId, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || netcode.IsHost || senderClientId != NetworkManager.ServerClientId)
            {
                return;
            }
            try
            {
                FixedString128Bytes uniqueId;
                int actorClientId;
                bool success;
                FixedString128Bytes itemId;
                int accepted;
                int remaining;
                reader.ReadValueSafe(out uniqueId);
                reader.ReadValueSafe(out actorClientId);
                reader.ReadValueSafe(out success);
                reader.ReadValueSafe(out itemId);
                reader.ReadValueSafe(out accepted);
                reader.ReadValueSafe(out remaining);

                string key = uniqueId.ToString();
                string awardedItemId = itemId.ToString();
                if (actorClientId == (int)netcode.LocalClientId || remaining <= 0)
                    pickupAwaitingReply.Remove(key);
                object localPlayerData = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerData");
                bool collectedHere = success && actorClientId == (int)netcode.LocalClientId;
                bool mine = collectedHere && accepted > 0;
                bool isTech = IsTechDrop(awardedItemId);
                if (success && IsOverheadItem(awardedItemId))
                {
                    reader.ReadValueSafe(out int length);
                    if (length <= 0 || length > 65536 || accepted != 1 || remaining != 0) return;
                    var packed = new byte[length];
                    reader.ReadBytesSafe(ref packed, length);
                    Item carried = mine ? (Item)CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(packed)) : null;
                    if (mine && (carried?.id != awardedItemId || carried.UniqueId.Id != key || carried.Count != 1)) return;
                    // A carried item may be put down again, so its identity is never a pickup tombstone.
                    if (FindDrop(key) is DropData ground) MainGame.Instance.dropSystem.RemoveDrop(ground, ground.WorldId);
                    if (mine && localPlayerData is PlayerData player &&
                        !player.TryGetOverheadItem(item => item.UniqueId.Id == key, out _))
                    {
                        player.AddOverheadItem(carried);
                        CoopPlayerProfiles.UploadNow("overhead pickup");
                    }
                    pickupResultsApplied++;
                    return;
                }

                // Where the drop lay (it is removed below): what does not fit goes back there.
                object pending = mine ? FindDrop(key) : null;
                if (mine && awardedItemId.StartsWith("game_res_", StringComparison.Ordinal))
                {
                    bool sharedTech = isTech && CoopSharedGems.Shared;
                    int? credited = sharedTech ? accepted
                        : CreditResource(localPlayerData as PlayerData, awardedItemId, accepted);
                    int added = credited.GetValueOrDefault();
                    if (!credited.HasValue || (!isTech && added < accepted))
                        PutBack(localPlayerData, pending, awardedItemId, accepted - added);
                    ApplyPickupEffects(awardedItemId, added);
                }
                else if (mine)
                {
                    // What the bag no longer takes (it filled up since asking) goes back on the
                    // ground where the player stands, for everyone, instead of being lost.
                    object inventory = CoopDiagnostics.GetMember(localPlayerData, "inventory");
                    int before = GetInventoryItemCount(inventory, awardedItemId);
                    CreditInventory(inventory, awardedItemId, accepted);
                    int collected = Math.Max(0, GetInventoryItemCount(inventory, awardedItemId) - before);
                    int left = accepted - collected;
                    if (left > 0)
                    {
                        PutBack(localPlayerData, pending, awardedItemId, left);
                    }
                    FinishInventoryPickup(localPlayerData as PlayerData, awardedItemId, collected);
                }

                object drop = FindDrop(key);
                if (success && remaining <= 0) rewardDrops.Remove(key);
                // The committed carry result clears the ground item. A losing request can
                // arrive on another channel after that same item has been dropped again.
                if (!success && drop is DropData refused && !refused.IsResDrop && refused.Size == ItemSize.Big) return;
                if (success && remaining <= 0 && isTech)
                {
                    // A result can arrive before a spawn sent on the fragmented channel.
                    completedPickups.Add(key);
                }
                if (drop != null)
                {
                    if (remaining <= 0)
                    {
                        completedPickups.Add(key);
                        RemoveDrop(drop);
                    }
                    else
                    {
                        SetDropCount(drop, remaining);
                    }
                }
                else if (success && remaining > 0)
                {
                    unresolved++;
                }
                pickupResultsApplied++;
                if (collectedHere && isTech)
                {
                    ShowTechPickup();
                }
                Detail(success
                    ? "Applied host pickup result " + Shorten(key) + ": " + itemId + " x" + accepted + ", remaining=" + remaining + "."
                    : "Host rejected pickup " + Shorten(key) + "; drop remains available.");
            }
            catch (Exception ex)
            {
                unresolved++;
                log.LogWarning("Could not apply a host pickup result: " + ex.Message);
            }
        }

        private static void ShowTechPickup()
        {
            LazyUI.Get<HUD>()?.TryTurnOnTechPointsPanel();
            LazyAudio.Play("tech_point_collect");
        }

        private static void FinishInventoryPickup(PlayerData player, string itemId, int collected)
        {
            if (collected <= 0) return;
            ApplyPickupEffects(itemId, collected);
            if (player == null || CoopDedicatedHost.Enabled) return;
            try
            {
                // Our authoritative pickup bypasses PlayerData.CollectDrop. Deliver the same
                // event so the native HUD can draw and combine receipts for the actual collector.
                if (dropCollectedEvent?.GetValue(player) is Action<List<Item>> notify)
                    notify(new List<Item> { new Item(itemId, collected) });
            }
            catch (Exception ex) { log.LogWarning("Pickup notification: " + Plugin.Unwrap(ex).Message); }
        }

        /// <summary>Run the native item expressions once, on the player who received the items.</summary>
        private static void ApplyPickupEffects(string itemId, int collected)
        {
            if (collected <= 0) return;
            var effects = GameBalance.Me?.GetDataOrNull<ItemDef>(itemId)?.onDropCollected;
            if (effects == null || effects.Count == 0) return;
            var pickedUp = new Item(itemId, collected);
            foreach (var effect in effects)
            {
                try { effect.Evaluate(pickedUp); }
                catch (Exception ex) { log.LogWarning("Pickup effect for " + itemId + ": " + Plugin.Unwrap(ex).Message); }
            }
        }

        /// <summary>A picked-up item that did not fit, dropped again at the player's feet (shared as any drop).</summary>
        private static void PutBack(object playerData, object fromDrop, string itemId, int count)
        {
            try
            {
                Type itemType = Plugin.FindGameType("Item");
                object item = Activator.CreateInstance(itemType, itemId, count);
                object dropSystem = GetDropSystem();
                MethodInfo asDropView = dropSystem == null ? null : AccessTools.Method(dropSystem.GetType(), "DropItemAsDropView");
                // Where the drop lay; at the player's feet the drop magnets of whoever stands there
                // took it at once (and a full bag kept trying).
                object at = fromDrop == null ? null : CoopDiagnostics.GetMember(fromDrop, "Position");
                var position = at is Vector3 dropAt ? dropAt : (Vector3)CoopDiagnostics.GetMember(CoopDiagnostics.GetMember(playerData, "position"), "Value");
                string worldId = fromDrop == null ? null : Convert.ToString(CoopDiagnostics.GetMember(fromDrop, "WorldId"));
                if (string.IsNullOrEmpty(worldId)) worldId = Convert.ToString(CoopDiagnostics.GetMember(playerData, "currentGameSceneId"));
                asDropView.Invoke(dropSystem, new[] { item, worldId, (object)position });
                log.LogInfo("Drop pickup: " + itemId + " x" + count + " did not fit in the bag; put back where it lay.");
            }
            catch (Exception ex)
            {
                unresolved++;
                log.LogError("Host awarded " + itemId + " x" + count + " that did not fit in the bag, and it could not be put back on the ground: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static int GetAcceptedCount(object inventory, object sourceItem)
        {
            if (inventory == null || sourceItem == null)
            {
                return 0;
            }
            object data = CoopDiagnostics.GetMember(inventory, "Data");
            MethodInfo capacity = data == null ? null : AccessTools.Method(data.GetType(), "CanAddItemCountToInventory",
                new[] { sourceItem.GetType(), typeof(bool), sourceItem.GetType(), typeof(bool) });
            if (capacity == null)
            {
                return 0;
            }
            return Math.Max(0, Convert.ToInt32(capacity.Invoke(data, new[] { sourceItem, (object)true, null, (object)false })));
        }

        private static bool CreditInventory(object inventory, string itemId, int count)
        {
            if (inventory == null || string.IsNullOrEmpty(itemId) || count <= 0)
            {
                return false;
            }
            try
            {
                Type itemType = Plugin.FindGameType("Item");
                object item = Activator.CreateInstance(itemType, itemId, count);
                MethodInfo add = AccessTools.Method(inventory.GetType(), "AddItemToInventory",
                    new[] { itemType, itemType, typeof(bool) });
                // Some inventory configurations return true from AddItemToInventory even when the
                // source item was left untouched. Treat the observed count change as the commit;
                // otherwise a full inventory can make the authoritative host delete a drop without
                // crediting its owner.
                int before = GetInventoryItemCount(inventory, itemId);
                bool reportedSuccess = add != null && Convert.ToBoolean(add.Invoke(inventory, new[] { item, null, (object)false }));
                int after = GetInventoryItemCount(inventory, itemId);
                return reportedSuccess && after - before == count;
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not credit a pickup: " + ex.Message);
                return false;
            }
        }

        private static int GetInventoryItemCount(object inventory, string itemId)
        {
            object data = inventory == null ? null : CoopDiagnostics.GetMember(inventory, "Data");
            MethodInfo getTotal = null;
            if (data != null)
            {
                foreach (MethodInfo method in data.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    if (method.Name == "GetTotalCountInInventory" && parameters.Length == 3 && parameters[0].ParameterType == typeof(string))
                    {
                        getTotal = method;
                        break;
                    }
                }
            }
            return getTotal == null ? 0 : Math.Max(0, Convert.ToInt32(getTotal.Invoke(data, new object[] { itemId, null, false })));
        }

        private static int? CreditResource(PlayerData playerData, string itemId, int count)
        {
            if (playerData == null || string.IsNullOrEmpty(itemId) || count <= 0 ||
                !itemId.StartsWith("game_res_", StringComparison.Ordinal))
            {
                return null;
            }
            try
            {
                string resourceId = itemId.Substring("game_res_".Length);
                int before = playerData.GetResInt(resourceId);
                playerData.AddRes(resourceId, count);
                return Mathf.Clamp(playerData.GetResInt(resourceId) - before, 0, count);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not credit a resource pickup: " + ex.Message);
                return null;
            }
        }

        /// <summary>The host's own record of a player's data: its own for itself, the saved client record otherwise.</summary>
        internal static object ResolvePlayerDataFor(ulong clientId) => ResolvePlayerData(clientId);

        private static object ResolvePlayerData(ulong clientId)
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            object save = mainGame == null ? null : CoopDiagnostics.GetMember(mainGame, "GameSave");
            object host = save == null ? null : CoopDiagnostics.GetMember(save, "hostPlayer");
            if (host != null && Convert.ToUInt64(CoopDiagnostics.GetMember(host, "clientId")) == clientId)
            {
                return CoopDiagnostics.GetMember(host, "playerData");
            }
            var clients = save == null ? null : CoopDiagnostics.GetMember(save, "clientPlayers") as IEnumerable;
            if (clients != null)
            {
                foreach (object client in clients)
                {
                    if (client != null && Convert.ToUInt64(CoopDiagnostics.GetMember(client, "clientId")) == clientId)
                    {
                        return CoopDiagnostics.GetMember(client, "playerData");
                    }
                }
            }
            return null;
        }

        /// <summary>
        /// Sends every drop currently lying in the world to one client, using the ordinary spawn
        /// message so the receiving side forces the same identity it would for a live drop.
        /// Drops already taken are simply absent, so no removal journal is needed.
        /// </summary>
        internal static int SendSnapshotTo(ulong clientId)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || !netcode.IsHost)
            {
                return 0;
            }
            object worldData = GetWorldData();
            var scenes = worldData == null ? null : CoopDiagnostics.GetMember(worldData, "gameSceneDataList") as IEnumerable;
            if (scenes == null)
            {
                return 0;
            }
            int count = 0;
            foreach (object scene in scenes)
            {
                foreach (object drop in SharedDropsIn(scene))
                {
                    string uniqueId = ReadDropGuid(drop);
                    object item = CoopDiagnostics.GetMember(drop, "Item");
                    string itemId = item == null ? null : Convert.ToString(CoopDiagnostics.GetMember(item, "id"));
                    string worldId = Convert.ToString(CoopDiagnostics.GetMember(drop, "WorldId"));
                    if (string.IsNullOrEmpty(uniqueId) || string.IsNullOrEmpty(itemId) || string.IsNullOrEmpty(worldId))
                    {
                        continue;
                    }
                    object rawPos = CoopDiagnostics.GetMember(drop, "Position");
                    byte[] packed = PackDrop(item as Item, out bool carriesZombie);
                    using (var writer = new FastBufferWriter(512 + packed.Length, Allocator.Temp))
                    {
                        writer.WriteValueSafe(++outgoingSequence);
                        writer.WriteValueSafe(new FixedString128Bytes(uniqueId));
                        writer.WriteValueSafe(new FixedString128Bytes(itemId));
                        writer.WriteValueSafe(Convert.ToInt32(CoopDiagnostics.GetMember(drop, "Count")));
                        writer.WriteValueSafe(new FixedString128Bytes(worldId));
                        writer.WriteValueSafe(rawPos is Vector3 ? (Vector3)rawPos : Vector3.zero);
                        writer.WriteValueSafe(new FixedString128Bytes(string.Empty));
                        WriteDropItem(writer, packed, carriesZombie);
                        WriteRewardOwner(writer, uniqueId);
                        netcode.CustomMessagingManager.SendNamedMessage(
                            SpawnMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    }
                    spawnsSent++;
                    count++;
                }
            }
            return count;
        }

        private static object FindDrop(string uniqueId)
        {
            if (string.IsNullOrEmpty(uniqueId)) return null;
            object worldData = GetWorldData();
            var scenes = worldData == null ? null : CoopDiagnostics.GetMember(worldData, "gameSceneDataList") as IEnumerable;
            if (scenes == null)
            {
                return null;
            }
            foreach (object scene in scenes)
            {
                foreach (object drop in SharedDropsIn(scene))
                {
                    if (string.Equals(ReadDropGuid(drop), uniqueId, StringComparison.Ordinal))
                    {
                        return drop;
                    }
                }
            }
            return null;
        }

        private static IEnumerable<DropData> SharedDropsIn(object scene) =>
            scene is GameSceneData data ? data.droppedItems.Concat(data.queuedDrops) : Enumerable.Empty<DropData>();

        private static void SetDropCount(object drop, int count)
        {
            object item = CoopDiagnostics.GetMember(drop, "Item");
            PropertyInfo itemCount = item == null ? null : item.GetType().GetProperty("Count",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            MethodInfo notify = drop == null ? null : AccessTools.Method(drop.GetType(), "NotifyCountChanged");
            if (itemCount == null || notify == null)
            {
                throw new MissingMemberException("DropData.Item.Count or NotifyCountChanged");
            }
            itemCount.SetValue(item, count, null);
            notify.Invoke(drop, null);
        }

        private static void RemoveDrop(object drop)
        {
            object dropSystem = GetDropSystem();
            MethodInfo remove = dropSystem == null ? null : AccessTools.Method(dropSystem.GetType(), "RemoveDrop");
            if (remove == null)
            {
                throw new MissingMethodException("DropSystem.RemoveDrop");
            }
            remove.Invoke(dropSystem, new[] { drop, CoopDiagnostics.GetMember(drop, "WorldId") });
        }

        private static string ReadDropGuid(object dropOrView)
        {
            object data = CoopDiagnostics.GetMember(dropOrView, "Data") ?? dropOrView;
            object guid = data == null ? null : CoopDiagnostics.GetMember(data, "UniqueId");
            object id = guid == null ? null : CoopDiagnostics.GetMember(guid, "Id");
            return id == null ? null : id.ToString();
        }

        private static ArrayList ToList(IEnumerable source)
        {
            var list = new ArrayList();
            foreach (object item in source)
            {
                list.Add(item);
            }
            return list;
        }

        // ------------------------------------------------------------------ helpers

        private static bool SessionIsLive(NetworkManager netcode)
        {
            return netcode != null && netcode.IsListening && netcode.IsConnectedClient;
        }

        private static void Broadcast(NetworkManager netcode, string message, FastBufferWriter writer)
        {
            if (netcode.IsHost)
            {
                foreach (ulong clientId in netcode.ConnectedClientsIds)
                {
                    if (clientId != netcode.LocalClientId)
                    {
                        netcode.CustomMessagingManager.SendNamedMessage(
                            message, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    }
                }
            }
            else
            {
                netcode.CustomMessagingManager.SendNamedMessage(
                    message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static void ForceItemGuid(object item, string uniqueId)
        {
            object guid = CoopDiagnostics.GetMember(item, "UniqueId");
            if (guid == null)
            {
                return;
            }
            PropertyInfo idProperty = guid.GetType().GetProperty("Id",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (idProperty != null && idProperty.CanWrite)
            {
                idProperty.SetValue(guid, uniqueId, null);
            }
        }

        private static object GetDropSystem()
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            return mainGame == null ? null : CoopDiagnostics.GetMember(mainGame, "dropSystem");
        }

        private static object GetWorldData()
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            object save = mainGame == null ? null : CoopDiagnostics.GetMember(mainGame, "GameSave");
            return save == null ? null : CoopDiagnostics.GetMember(save, "worldData");
        }

        private static void Detail(string message)
        {
            if (detailedLogsLeft-- > 0)
            {
                log.LogInfo(message);
            }
        }

        private static string Shorten(string id)
        {
            return string.IsNullOrEmpty(id) ? "?" : (id.Length > 8 ? id.Substring(0, 8) : id);
        }
    }
}

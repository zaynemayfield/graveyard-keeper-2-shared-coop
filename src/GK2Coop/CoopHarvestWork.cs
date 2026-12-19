using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>Share tool work and the remaining health of world barricades.</summary>
    internal static class CoopHarvestWork
    {
        internal const string Message = "GK2Coop.HarvestWork.v1";
        private const byte Hit = 0, Progress = 1;
        private static readonly Dictionary<SGuid, WgoData> partial = new Dictionary<SGuid, WgoData>();
        private static ConditionalWeakTable<WgoData, HarvestOwner> finished = new ConditionalWeakTable<WgoData, HarvestOwner>();
        private static ManualLogSource log;
        private static bool installed;
        private static HPComponent mirroredBarricadeHealth;

        private sealed class HarvestOwner
        {
            internal ulong Client;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.Method(typeof(PlayerHPActivity), nameof(PlayerHPActivity.UseTool)),
                    prefix: new HarmonyMethod(typeof(CoopHarvestWork), nameof(BeforeHit)),
                    postfix: new HarmonyMethod(typeof(CoopHarvestWork), nameof(AfterHit)));
                installed = true;
            }
            catch (Exception ex) { log.LogWarning("Harvest work unavailable: " + Plugin.Unwrap(ex).Message); }
            if (!installed) return;
            try
            {
                harmony.Patch(AccessTools.Method(typeof(WgoData), "RunLogicsAfterDeath"),
                    prefix: new HarmonyMethod(typeof(CoopHarvestWork), nameof(BeginHarvestYield)),
                    finalizer: new HarmonyMethod(typeof(CoopHarvestWork), nameof(EndHarvestYield)));
            }
            catch (Exception ex) { log.LogWarning("Harvest reward ownership unavailable: " + Plugin.Unwrap(ex).Message); }
            try
            {
                harmony.Patch(AccessTools.Method(typeof(WgoData), "HandleHpChanged"),
                    prefix: new HarmonyMethod(typeof(CoopHarvestWork), nameof(BeforeBarricadeHealth)),
                    postfix: new HarmonyMethod(typeof(CoopHarvestWork), nameof(AfterBarricadeHealth)));
            }
            catch (Exception ex) { log.LogWarning("World barricade health unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            partial.Clear();
            finished = new ConditionalWeakTable<WgoData, HarvestOwner>();
        }

        internal static bool IsHarvestDefinition(WGODef definition) => definition != null &&
            !definition.hasInfiniteHp && definition.playerHpActivityMod > 0;

        private static bool IsHarvest(WgoData wgo) => IsHarvestDefinition(wgo?.Definition) && wgo.HpComponent?.MaxHpValue > 0 &&
            !wgo.CraftComponent.HasCraftsInQueue;

        private static bool IsWorldBarricade(WgoData wgo) => wgo != null && !wgo.isTempObject &&
            wgo.Definition.interactionType == WGODef.InteractionType.Barricade && wgo.HpComponent.MaxHpValue > 0;

        private static bool CanReach(ulong sender, WgoData wgo, PlayerData player)
        {
            if (CoopCraftSync.CanReach(sender, wgo)) return true;
            if (player == null || (player.position.Value - wgo.Position).sqrMagnitude > 64f) return false;
            string scene = CoopSceneSync.SceneOf(sender);
            // These two outdoor layers stream together. Town props can be assigned to
            // the base layer even though their native work dock is in the north layer.
            if ((scene == "NorthRuinedTemple" && wgo.WorldId == "RuinedTemple") ||
                (scene == "RuinedTemple" && wgo.WorldId == "NorthRuinedTemple")) return true;
            // The prison script spawns this work object in its outdoor data layer and
            // moves it into the prison. A nearby guest can see and work on the same coffin.
            if (wgo.WorldId != "RuinedTemple") return false;
            if (scene == "Prison" && wgo.id == "intro_prison_sarcophagus_work") return true;
            // The Scout's wake-up graph stores the house debris in the outdoor data layer.
            // Match the authored points as well so saved debris with old IDs can still be worked.
            return scene == "IntroScoutBuilding" && IsScoutHouseDebris(wgo);
        }

        private static bool IsScoutHouseDebris(WgoData wgo)
        {
            string pointId = wgo.id switch
            {
                "broken_trash_03" => "intro_scout_bed_trash_01",
                "broken_trash_04" => "intro_scout_bed_trash_02",
                "broken_trash_01" => "intro_scout_bed_trash_03",
                _ => null,
            };
            if (pointId == null) return false;
            var point = MainGame.WorldData.gdPointsData.GetGDPointDataById(pointId);
            return point != null && (point.Position - wgo.Position).sqrMagnitude < 0.0625f;
        }

        private static bool BeforeHit(PlayerHPActivity __instance, PlayerData ___playerData, out ulong? __state)
        {
            __state = null;
            var net = NetworkManager.Singleton;
            WgoData wgo = __instance.WgoData;
            if (!installed || net?.IsListening != true || !IsHarvest(wgo))
                return true;
            if (!wgo.IsInteractable) return false;
            if (net.IsHost)
            {
                if (wgo.HpComponent.Hp > 0 && !wgo.HpComponent.isDeathDelayed)
                {
                    finished.Remove(wgo);
                    if (___playerData != null && CoopHud.TryResolveClientId(___playerData, out ulong client))
                        __state = client;
                }
                return true;
            }
            if (!CoopSession.Welcomed) return true;
            Send(net, NetworkManager.ServerClientId, wgo, Hit);
            return false;
        }

        private static void AfterHit(PlayerHPActivity __instance, ulong? __state)
        {
            var net = NetworkManager.Singleton;
            WgoData wgo = __instance.WgoData;
            if (!installed || net?.IsHost != true || !net.IsListening || !IsHarvest(wgo)) return;
            if (__state.HasValue && wgo.HpComponent.Hp == 0 && wgo.HpComponent.isDeathDelayed)
                finished.Add(wgo, new HarvestOwner { Client = __state.Value });
            if (IsWorldBarricade(wgo) && !CoopPartyCombat.Participating) return;
            PublishProgress(net, wgo);
        }

        private static void BeginHarvestYield(WgoData __instance, out (WgoData Source, ulong Player)? __state)
        {
            __state = null;
            // Death and custom destruction animations finish after the tool hit returns.
            if (!finished.TryGetValue(__instance, out var owner)) return;
            finished.Remove(__instance);
            __state = CoopDropSync.BeginRewardDrops(__instance, owner.Client);
        }

        private static Exception EndHarvestYield(Exception __exception, (WgoData Source, ulong Player)? __state)
        {
            if (__state.HasValue) CoopDropSync.RestoreRewardDrops(__state.Value);
            return __exception;
        }

        // A guest needs the updated bar, while the host alone runs the story's HP thresholds.
        private static bool BeforeBarricadeHealth(HPComponent component) => component != mirroredBarricadeHealth;

        private static void AfterBarricadeHealth(WgoData __instance)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true || !net.IsListening || CoopPartyCombat.Participating ||
                !IsWorldBarricade(__instance) || MainGame.WorldData?.GetWgoData(__instance.UniqueId) != __instance)
                return;
            PublishProgress(net, __instance);
        }

        private static void PublishProgress(NetworkManager net, WgoData wgo)
        {
            int hp = wgo.HpComponent.Hp;
            if (hp <= 0)
            {
                partial.Remove(wgo.UniqueId);
                CoopWorldSync.WatchHarvestCompletion(wgo);
                return;
            }
            if (hp < wgo.HpComponent.MaxHpValue) partial[wgo.UniqueId] = wgo;
            else partial.Remove(wgo.UniqueId);
            foreach (ulong client in CoopSession.MemberIds)
                if (client != net.LocalClientId) Send(net, client, wgo, Progress);
        }

        internal static void SendCurrentTo(ulong client)
        {
            var net = NetworkManager.Singleton;
            if (!installed || net?.IsHost != true) return;
            foreach (var entry in new List<KeyValuePair<SGuid, WgoData>>(partial))
            {
                WgoData wgo = entry.Value;
                if (MainGame.WorldData?.GetWgoData(entry.Key) != wgo || wgo.HpComponent.HasFullHp || wgo.HpComponent.Hp <= 0)
                {
                    partial.Remove(entry.Key);
                    continue;
                }
                Send(net, client, wgo, Progress);
            }
        }

        private static void Send(NetworkManager net, ulong client, WgoData wgo, byte kind)
        {
            using (var writer = new FastBufferWriter(224, Allocator.Temp))
            {
                writer.WriteValueSafe(kind);
                writer.WriteValueSafe(new FixedString64Bytes(wgo.UniqueId.Id));
                writer.WriteValueSafe(new FixedString128Bytes(wgo.id));
                if (kind == Progress) writer.WriteValueSafe(wgo.HpComponent.Hp);
                // Use the same ordered delivery as WgoDeath so a renewable deposit refills
                // before the receiving game applies work from its next harvest.
                var delivery = kind == Progress ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.ReliableSequenced;
                net.CustomMessagingManager.SendNamedMessage(Message, client, writer, delivery);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!installed || net?.IsListening != true ||
                (net.IsHost ? sender == net.LocalClientId || !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId))
                return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                if (kind != (net.IsHost ? Hit : Progress)) return;
                reader.ReadValueSafe(out FixedString64Bytes id);
                reader.ReadValueSafe(out FixedString128Bytes type);
                var wgo = CoopContainerSync.WorldObject(id.ToString()) as WgoData;
                bool barricade = !net.IsHost && IsWorldBarricade(wgo);
                if ((!barricade && !IsHarvest(wgo)) || wgo.id != type.ToString() || wgo.HpComponent.isDeathDelayed) return;
                if (net.IsHost)
                {
                    var player = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
                    if (!wgo.IsInteractable || !CanReach(sender, wgo, player)) return;
                    var worker = CoopToolSync.ResolveController(player);
                    if (worker == null) return;
                    CoopPlayerContext.Run(player, worker, "harvest work", () =>
                    {
                        Item tool = worker.GetToolForWorkOnCraft(wgo, null);
                        var activity = new PlayerHPActivity(player, wgo);
                        if (!tool.IsEmpty && activity.CanUseTool(tool)) activity.UseTool(tool, 1);
                    });
                    return;
                }
                reader.ReadValueSafe(out int hp);
                HPComponent health = wgo.HpComponent;
                if (hp <= 0 || hp > health.MaxHpValue || health.Hp == hp) return;
                var previousMirror = mirroredBarricadeHealth;
                if (barricade) mirroredBarricadeHealth = health;
                try
                {
                    if (hp == health.MaxHpValue) health.RestoreFullHp();
                    else if (hp < health.Hp) health.ApplyDamage(health.Hp - hp);
                    else health.AddHp(hp - health.Hp);
                }
                finally { mirroredBarricadeHealth = previousMirror; }
            }
            catch (Exception ex) { log.LogWarning("Harvest work: " + Plugin.Unwrap(ex).Message); }
        }
    }
}

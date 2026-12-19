using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>
    /// World-changing crafts finish for everyone.
    ///
    /// Repairs, cleared blockages, opened quest doors and grown crops are crafts whose recipe
    /// replaces or removes the object when it finishes (<c>CraftDef.replaceWgoId</c>). They run on
    /// each machine, so a blockage one player cleared stayed on the other player's screen, and a
    /// repair one player made was never made for the other.
    ///
    /// Every craft ends in <c>WgoData.OnCraftEnd</c>. When a replacing craft ends on one machine,
    /// that machine announces the object, what it was, and the recipe; the host passes it on. A
    /// receiving machine ends the same recipe on its copy — the same replacement, the same end
    /// scripts — unless its copy has already changed (it finished first, or the object is gone),
    /// so no machine finishes one craft twice. Host-run production stations are excluded: they are
    /// mirrored by <see cref="CoopCraftSync"/>.
    /// </summary>
    internal static class CoopCraftEndSync
    {
        internal const string EndMessage = "GK2Coop.CraftEnd.v3";
        private const int MaxGrowthBytes = 60 * 1024;
        internal const string QuarryDemolitionScript = "Building_QuarryBlock";
        private const string QuarryDemolitionCraft = "quarry_cave_blocked_work";
        private static readonly Regex ConveyorReplacementCall = new Regex(
            @"^\s*SpawnConveyorWgoOnThis\s*\(\s*""([A-Za-z0-9_]+)""\s*(?:,\s*(?:true|false)\s*)?\)\s*;?\s*$");
        private static readonly Regex WorldEventCall = new Regex(
            @"^\s*(?:WGOFireEvent|GSFireEvent)\s*\(\s*""[A-Za-z0-9_]+""\s*,\s*""[A-Za-z0-9_]+""\s*\)\s*;?\s*$");

        private static ManualLogSource log;
        private static bool applying;
        internal static bool Applying => applying;
        private static int sent;
        private static int applied;
        private static int alreadyDone;
        private static int logsLeft = 12;
        private static readonly Dictionary<string, Pending> completed = new Dictionary<string, Pending>();
        private static readonly HashSet<(string Object, string Craft)> replayedWorldEvents = new HashSet<(string, string)>();
        internal static void ResetSession() { completed.Clear(); replayedWorldEvents.Clear(); pending = null; applying = false; }
        internal static int SendSnapshotTo(ulong client)
        {
            int sent = 0;
            foreach (Pending repair in completed.Values)
            {
                if (repair.GrowthResult != null && MainGame.WorldData?.GetWgoData(repair.GrowthResult.UniqueId) != repair.GrowthResult)
                    continue;
                Send(NetworkManager.Singleton, null, repair, client);
                sent++;
            }
            return sent;
        }

        private sealed class Pending
        {
            internal string WgoId;
            internal string ObjectType;
            internal string CraftId;
            internal bool QuarryWithoutPresentation;
            internal bool RandomGrowth;
            internal WgoData GrowthResult;
        }

        [ThreadStatic] private static Pending pending;

        internal static bool Enabled { get; set; } = true;

        internal static string Describe()
        {
            return $"craft end sync: sent={sent}, applied={applied}, already done={alreadyDone}";
        }

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static void Install(Harmony harmony)
        {
            if (!Enabled)
            {
                return;
            }
            try
            {
                MethodInfo onCraftEnd = AccessTools.Method(Plugin.FindGameType("WgoData"), "OnCraftEnd", new[] { Plugin.FindGameType("CraftElementBase") });
                if (onCraftEnd == null)
                {
                    log.LogWarning("Craft end sync: WgoData.OnCraftEnd not found; world-changing crafts stay local.");
                    Enabled = false;
                    return;
                }
                harmony.Patch(onCraftEnd,
                    prefix: new HarmonyMethod(typeof(CoopCraftEndSync).GetMethod(nameof(OnCraftEndPrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(CoopCraftEndSync).GetMethod(nameof(OnCraftEndPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(AccessTools.Method(typeof(WorldData), "ReplaceWgoData"),
                    prefix: new HarmonyMethod(typeof(CoopCraftEndSync), nameof(ReplacePrefix)),
                    postfix: new HarmonyMethod(typeof(CoopCraftEndSync), nameof(CaptureGrowthResult)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(WorldData), nameof(WorldData.RemoveWgoDataFromGameScene),
                        new[] { typeof(WgoData), typeof(bool) }),
                    prefix: new HarmonyMethod(typeof(CoopCraftEndSync), nameof(KeepGrowthReplacement)));
                harmony.Patch(AccessTools.Method(typeof(CraftComponent), nameof(CraftComponent.PreFinishUpdate)),
                    prefix: new HarmonyMethod(typeof(CoopCraftEndSync), nameof(AllowGrowthCompletion)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(WgoDelayedSpawnSystem), "TrySpawn"),
                    prefix: new HarmonyMethod(typeof(CoopCraftEndSync), nameof(DiscardGuestDelayedGrowth)));
                harmony.Patch(AccessTools.Method(typeof(GlobalScriptsManager), nameof(GlobalScriptsManager.FireEvent)),
                    prefix: new HarmonyMethod(typeof(CoopCraftEndSync), nameof(QuarryPresentationPrefix)));
                log.LogInfo("Craft end sync: repairs, cleared blockages and other world-changing crafts finish for everyone.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Craft end sync disabled: " + ex.Message);
            }
        }

        private static bool QuarryPresentationPrefix(string scriptName, string eventName)
        {
            if (scriptName != QuarryDemolitionScript || eventName != "demolish" ||
                pending == null || !IsQuarryDemolition(pending.ObjectType, pending.CraftId) ||
                NetworkManager.Singleton?.IsHost != true ||
                !(FindWgo(pending.WgoId) is WgoData quarry)) return true;
            var player = MainGame.PlayerController;
            // A guest can finish the quarry from another screen. The host's native
            // presentation expects a local player and the nearby demolition view.
            if (!CoopPlayerContext.IsActive && player != null && player.PlayerData.currentGameSceneId == quarry.WorldId &&
                UnityEngine.Vector3.Distance(player.transform.position, quarry.Position) <= 8f)
                return true;
            pending.QuarryWithoutPresentation = true;
            return false;
        }

        /// <summary>Captured before the object is replaced, while it still has its old type.</summary>
        private static void OnCraftEndPrefix(object __instance, object ce)
        {
            pending = null;
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || applying || ce == null || netcode == null || !netcode.IsListening)
            {
                return;
            }
            if (CoopGardenSync.Enabled && CoopGardenSync.IsPlot(__instance as WgoData)) return;
            string craftId = Convert.ToString(CoopDiagnostics.GetMember(ce, "CraftId"));
            string objectType = Convert.ToString(CoopDiagnostics.GetMember(__instance, "id"));
            if (CoopDiagnostics.GetMember(ce, "Def") is not CraftDef def || def.GetType() != typeof(CraftDef)) return;
            bool randomGrowth = IsRandomGrowth(def);
            if (randomGrowth && !netcode.IsHost) return;
            if (!randomGrowth &&
                (!IsQuarryDemolition(objectType, craftId) && string.IsNullOrEmpty(def.replaceWgoId) &&
                    ConveyorReplacement(def.onCraftEndExpressions, out _) == null && !IsWorldEventRepair(def)))
            {
                return;
            }
            object component = CoopDiagnostics.GetMember(__instance, "CraftComponent");
            if (component != null && CoopCraftSync.IsShared(component) || IsWorldEventRepair(def) && !netcode.IsHost)
            {
                return;
            }
            pending = new Pending
            {
                WgoId = WgoId(__instance),
                ObjectType = objectType,
                CraftId = craftId,
                RandomGrowth = randomGrowth
            };
        }

        private static bool IsRandomGrowth(CraftDef recipe) => recipe?.onCraftEndExpressions?.Any(expression =>
            string.Equals(expression?.GetRawExpressionString()?.Trim().TrimEnd(';'), "Spawning()", StringComparison.Ordinal)) == true;

        private static bool AllowGrowthCompletion(CraftComponent __instance) =>
            !Enabled || NetworkManager.Singleton is not { IsListening: true, IsHost: false } ||
            !IsRandomGrowth(__instance.CurrentCraftElement?.Def as CraftDef);

        private static bool DiscardGuestDelayedGrowth(SpawnDelayedObject spawnDelayedWgo, ref bool __result)
        {
            // A copied save can already contain the host's deferred spawn. The host resolves it
            // when the area is clear and publishes the result, including to a guest who entered first.
            if (!Enabled || NetworkManager.Singleton is not { IsListening: true, IsHost: false } ||
                !IsRandomGrowth(spawnDelayedWgo?.craftElement?.Def as CraftDef)) return true;
            __result = true;
            return false;
        }

        private static void OnCraftEndPostfix()
        {
            Pending done = pending;
            pending = null;
            NetworkManager netcode = NetworkManager.Singleton;
            if (done == null || netcode == null || !netcode.IsListening)
            {
                return;
            }
            try
            {
                if (done.RandomGrowth)
                {
                    if (done.GrowthResult == null || MainGame.WorldData?.GetWgoData(done.GrowthResult.UniqueId) != done.GrowthResult) return;
                }
                if (done.QuarryWithoutPresentation && FindWgo(done.WgoId) is WgoData quarry)
                    ApplyQuarryDemolition(quarry);
                Send(netcode, null, done);
                sent++;
                if (netcode.IsHost)
                {
                    completed[done.WgoId] = done;
                    // What the craft left in the object (a garden's harvest) is rolled on each
                    // machine; the host's roll is the one everyone keeps.
                    CoopContainerSync.PublishNow(done.WgoId);
                }
                if (logsLeft > 0)
                {
                    logsLeft--;
                    log.LogInfo($"Craft end sync: {done.CraftId} finished on {done.ObjectType} {Short(done.WgoId)}; telling the other players.");
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft end sync: could not announce a finished craft: " + ex.Message);
            }
        }

        private static bool ReplacePrefix(WorldData __instance, WgoData wgoData, string newWgoId, ref WgoData __result)
        {
            if (NetworkManager.Singleton?.IsListening != true || (!applying && pending == null)) return true;
            // A repair is still the same world object. Native Replace generates a fresh random
            // GUID on each viewer, breaking later chest updates and rejoin reconciliation.
            __instance.RemoveWgoDataFromGameScene(wgoData);
            var replacement = new WgoData(newWgoId, wgoData.Position, wgoData.WorldId);
            AccessTools.Field(typeof(WgoData), "uniqueId").SetValue(replacement, wgoData.UniqueId);
            replacement.SpawnWGOComponent.SpawnStages = wgoData.SpawnWGOComponent.SpawnStages;
            __instance.AddWgoData(replacement);
            __result = replacement;
            return false;
        }

        private static void CaptureGrowthResult(WgoData wgoData, WgoData __result)
        {
            if (pending?.RandomGrowth == true && pending.WgoId == wgoData.UniqueId.Id)
                pending.GrowthResult = __result;
        }

        private static bool KeepGrowthReplacement(WgoData wgoData) =>
            pending?.GrowthResult == null || pending.GrowthResult == wgoData || pending.GrowthResult.UniqueId != wgoData.UniqueId;

        private static void Send(NetworkManager netcode, ulong? except, Pending done, ulong? only = null)
        {
            byte[] growth = done.GrowthResult == null ? Array.Empty<byte>() :
                Gzip.Compress(CoopGameSerializer.Serialize(done.GrowthResult));
            if (growth.Length > MaxGrowthBytes) throw new InvalidOperationException("Regrowth snapshot is too large.");
            using (var writer = new FastBufferWriter(384 + growth.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(done.WgoId));
                writer.WriteValueSafe(new FixedString128Bytes(done.ObjectType));
                writer.WriteValueSafe(new FixedString128Bytes(done.CraftId));
                writer.WriteValueSafe(growth.Length);
                writer.WriteBytesSafe(growth, growth.Length);
                var delivery = growth.Length == 0 ? NetworkDelivery.ReliableSequenced : NetworkDelivery.ReliableFragmentedSequenced;
                if (netcode.IsHost)
                {
                    foreach (ulong clientId in netcode.ConnectedClientsIds)
                    {
                        if (clientId != netcode.LocalClientId && clientId != except && (!only.HasValue || clientId == only.Value))
                        {
                            netcode.CustomMessagingManager.SendNamedMessage(EndMessage, clientId, writer, delivery);
                        }
                    }
                }
                else
                {
                    netcode.CustomMessagingManager.SendNamedMessage(EndMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                }
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening ||
                (netcode.IsHost ? sender == netcode.LocalClientId || !System.Linq.Enumerable.Contains(CoopSession.MemberIds, sender) : sender != NetworkManager.ServerClientId))
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes wgoText);
                reader.ReadValueSafe(out FixedString128Bytes typeText);
                reader.ReadValueSafe(out FixedString128Bytes craftText);
                reader.ReadValueSafe(out int growthLength);
                if (growthLength < 0 || growthLength > MaxGrowthBytes) return;
                var done = new Pending { WgoId = wgoText.ToString(), ObjectType = typeText.ToString(), CraftId = craftText.ToString() };
                if (growthLength > 0)
                {
                    if (!netcode.IsHost) ApplyGrowth(done, reader, growthLength);
                    return;
                }
                if (IsRandomGrowth(GameBalance.GetCraftDefBase(done.CraftId) as CraftDef)) return;
                if (netcode.IsHost)
                {
                    // Conveyor repairs go through the host's craft queue and pay there.
                    if (ConveyorRepairFor(done) != null || WorldEventRepairFor(done) != null) return;
                    completed[done.WgoId] = done;
                    Send(netcode, sender, done);
                }
                Apply(done);
                if (netcode.IsHost)
                {
                    // Also when the host had already finished it: the joiner rolled its own contents.
                    CoopContainerSync.PublishNow(done.WgoId);
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft end sync: could not apply a finished craft from " + sender + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void ApplyGrowth(Pending done, FastBufferReader reader, int length)
        {
            var world = MainGame.WorldData;
            var previous = world?.GetWgoData(SGuid.Parse(done.WgoId));
            if (previous == null || !IsRandomGrowth(GameBalance.GetCraftDefBase(done.CraftId) as CraftDef)) return;
            var stage = previous.SpawnWGOComponent?.FindStageById(done.CraftId);
            if (stage == null) return;
            var payload = new byte[length];
            reader.ReadBytesSafe(ref payload, length);
            var result = CoopGameSerializer.Deserialize(typeof(WgoData), Gzip.Decompress(payload)) as WgoData;
            if (result == null || result.UniqueId != previous.UniqueId || result.WorldId != previous.WorldId ||
                result.Position != previous.Position || !stage.variations.Any(variation => variation.wgoPartId == result.id) ||
                (previous.id == result.id && previous.CraftComponent.CurrentCraftElement?.CraftId == result.CraftComponent.CurrentCraftElement?.CraftId)) return;
            result.PrepareForGame();
            world.RemoveWgoDataFromGameScene(previous);
            world.AddWgoData(result);
            applied++;
        }

        private static void Apply(Pending done)
        {
            object wgo = FindWgo(done.WgoId);
            if (wgo == null || Convert.ToString(CoopDiagnostics.GetMember(wgo, "id")) != done.ObjectType)
            {
                // Gone, or already turned into what the other machine made of it.
                alreadyDone++;
                return;
            }
            if (IsQuarryDemolition(done.ObjectType, done.CraftId) && wgo is WgoData quarry)
            {
                ApplyQuarryDemolition(quarry);
                applied++;
                return;
            }
            if (wgo is WgoData beforeRepair && ConveyorRepairFor(done) is LazyExpression conveyorRepair)
            {
                // The host has already run the job and paid its rewards. Replay only the
                // native replacement, which also sets up the conveyor links and power.
                beforeRepair.CraftComponent.Clear();
                beforeRepair.EvaluateOnCraftEndExpressions(new List<LazyExpression> { conveyorRepair });
                applied++;
                return;
            }
            if (wgo is WgoData repaired && WorldEventRepairFor(done) is CraftDef worldEventRepair)
            {
                var key = (done.WgoId, done.CraftId);
                if (replayedWorldEvents.Contains(key)) return;
                // The host has paid and finished the job. Replay only the native event
                // calls that open or unlock the world, without paying or finishing again.
                if (HasNativeRepairEvent(worldEventRepair)) repaired.FireEvent(worldEventRepair.globalScriptOnCraftEnd);
                repaired.EvaluateOnCraftEndExpressions(worldEventRepair.onCraftEndExpressions.Where(IsWorldEventCall).ToList());
                replayedWorldEvents.Add(key);
                applied++;
                return;
            }
            object component = CoopDiagnostics.GetMember(wgo, "CraftComponent");
            Type paramsType = Plugin.FindGameType("CraftParamsData");
            object parameters = Activator.CreateInstance(paramsType, done.CraftId, wgo, Enum.ToObject(paramsType.GetNestedType("CraftParamsType"), 0), -1);
            object noRequirements = Activator.CreateInstance(typeof(List<>).MakeGenericType(Plugin.FindGameType("NeedItemData")));
            object element = Activator.CreateInstance(Plugin.FindGameType("CraftElement"), done.CraftId, 1, noRequirements, parameters);
            // What the game prepares before it finishes a craft.
            element.GetType().GetMethod("BindCraftable").Invoke(element, new[] { wgo });
            element.GetType().GetMethod("UpdateActualOutputBeforeFinish").Invoke(element, null);
            applying = true;
            try
            {
                component?.GetType().GetMethod("Clear", Type.EmptyTypes).Invoke(component, null);
                wgo.GetType().GetMethod("OnCraftEnd", new[] { Plugin.FindGameType("CraftElementBase") }).Invoke(wgo, new[] { element });
                applied++;
                if (logsLeft > 0)
                {
                    logsLeft--;
                    log.LogInfo($"Craft end sync: finished {done.CraftId} on {done.ObjectType} {Short(done.WgoId)} as another player did.");
                }
            }
            finally
            {
                applying = false;
            }
        }

        private static bool IsQuarryDemolition(string objectType, string craftId) =>
            objectType == QuarryDemolitionCraft && craftId == QuarryDemolitionCraft;

        internal static bool IsWorldEventRepair(CraftDef recipe) =>
            !recipe.isAuto && !recipe.isStarCraft && !recipe.isAutopsyCraft && !recipe.isObjDestroyCraft && !recipe.skipQueue &&
            string.IsNullOrEmpty(recipe.replaceWgoId) && recipe.outputItems?.HasOutputItems != true &&
            recipe.addItemsToWgoOnFinish?.HasOutputItems != true &&
            (HasNativeRepairEvent(recipe) || recipe.onCraftEndExpressions.Any(IsWorldEventCall));

        private static bool HasNativeRepairEvent(CraftDef recipe) => recipe.globalScriptOnCraftEnd == "repair";

        private static bool IsWorldEventCall(LazyExpression expression) =>
            WorldEventCall.IsMatch(expression?.GetRawExpressionString() ?? string.Empty);

        private static CraftDef WorldEventRepairFor(Pending done) =>
            GameBalance.Me.craftsInCache.TryGetValue(done.ObjectType, out var recipes)
                ? recipes.OfType<CraftDef>().FirstOrDefault(recipe => recipe.id == done.CraftId && IsWorldEventRepair(recipe))
                : null;

        private static LazyExpression ConveyorRepairFor(Pending done)
        {
            if (!GameBalance.Me.craftsInCache.TryGetValue(done.ObjectType, out var recipes) ||
                recipes.FirstOrDefault(recipe => recipe.id == done.CraftId) is not CraftDef craft ||
                !string.IsNullOrEmpty(craft.replaceWgoId)) return null;
            return ConveyorReplacement(craft.onCraftEndExpressions, out _);
        }

        internal static LazyExpression ConveyorReplacement(List<LazyExpression> expressions, out string definition)
        {
            definition = null;
            if (expressions == null) return null;
            foreach (LazyExpression expression in expressions)
            {
                string raw = expression?.GetRawExpressionString();
                if (raw == null || raw.IndexOf("SpawnConveyorWgoOnThis", StringComparison.Ordinal) < 0) continue;
                Match call = ConveyorReplacementCall.Match(raw);
                if (!call.Success) continue;
                definition = call.Groups[1].Value;
                return expression;
            }
            return null;
        }

        private static void ApplyQuarryDemolition(WgoData quarry)
        {
            // This craft uses an effects script rather than replaceWgoId. Share its
            // persistent changes without moving the remote player's character.
            var world = MainGame.WorldData;
            if (world == null) return;
            var blocked = world.gdPointsData.GetGDPointDataById("gd_quarry_cave_broken");
            var open = world.gdPointsData.GetGDPointDataById("gd_quarry_cave");
            if (blocked != null) blocked.Enabled = false;
            if (open != null) open.Enabled = true;
            world.RemoveWgoDataFromGameScene(quarry);
        }

        private static object FindWgo(string id)
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            object save = mainGame == null ? null : CoopDiagnostics.GetMember(mainGame, "GameSave");
            object world = save == null ? null : CoopDiagnostics.GetMember(save, "worldData");
            Type sguid = Plugin.FindGameType("SGuid");
            MethodInfo parse = AccessTools.Method(sguid, "Parse");
            MethodInfo get = world == null ? null : AccessTools.Method(world.GetType(), "GetWgoData", new[] { sguid });
            return parse == null || get == null ? null : get.Invoke(world, new[] { parse.Invoke(null, new object[] { id }) });
        }

        private static string WgoId(object wgo)
        {
            return Convert.ToString(CoopDiagnostics.GetMember(CoopDiagnostics.GetMember(wgo, "UniqueId"), "Id"));
        }

        private static string Short(string id)
        {
            return string.IsNullOrEmpty(id) ? "?" : (id.Length > 8 ? id.Substring(0, 8) : id);
        }
    }
}

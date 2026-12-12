using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using static GK2Coop.CoopWorldSettings;

namespace GK2Coop
{
    internal static class CoopFishingStock
    {
        internal const string Message = "GK2Coop.FishingStock.v1";
        private const byte Catch = 0, Stock = 1, Result = 2;
        private const int MaxSpecies = 40;
        private static readonly Dictionary<ulong, uint> lastCatch = new Dictionary<ulong, uint>();
        private static readonly Dictionary<WgoData, string> lastStock = new Dictionary<WgoData, string>();
        private static readonly Dictionary<string, WgoData[]> reservoirs = new Dictionary<string, WgoData[]>();
        private static GameSave world;
        private static uint nextCatch;
        private static bool installed;
        private static ManualLogSource log;

        private static bool Active => installed && NetworkManager.Singleton?.IsListening == true;
        private static bool Custom => Value(Option.FishStock) != 0 || Value(Option.FishHours) != 0 || Value(Option.FishRefill) != 0;
        private const string NextRefill = "gk2coop_fish_next";
        private const string SavedInterval = "gk2coop_fish_interval";
        private const string NativeStock = "gk2coop_fish_base_";

        internal static float DefaultCustomRefillDays(string reservoirId)
        {
            var native = GameBalance.Me.GetDataOrNull<GameLogicDef>(reservoirId + "_restore");
            return native != null && native.periodTime > 0f ? native.periodTime : 1f;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.Method(typeof(FishingMiniGame), "HandleSuccess"),
                    prefix: new HarmonyMethod(typeof(CoopFishingStock), nameof(BeforeCatch)),
                    finalizer: new HarmonyMethod(typeof(CoopFishingStock), nameof(AfterCatch)));
                harmony.Patch(AccessTools.Method(typeof(GameLogicData), nameof(GameLogicData.TryExecute)),
                    prefix: new HarmonyMethod(typeof(CoopFishingStock), nameof(BeforeRestock)),
                    postfix: new HarmonyMethod(typeof(CoopFishingStock), nameof(AfterRestock)));
                installed = true;
            }
            catch (Exception ex) { log.LogWarning("Fishing stock unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            world = null;
            lastCatch.Clear();
            lastStock.Clear();
            reservoirs.Clear();
            nextCatch = 0;
        }

        private static bool IsSpot(WgoData wgo) => wgo?.Definition?.interactionType == WGODef.InteractionType.Reservoir;
        private static string[] Species(WgoData spot) => FishingDef.GetAllForReservoir(spot.id)
            .Select(def => def.fishId).Distinct().OrderBy(id => id, StringComparer.Ordinal).Take(MaxSpecies).ToArray();

        private static void Load()
        {
            var save = MainGame.Instance?.GameSave;
            if (save == null || world == save) return;
            Reset();
            world = save;
            foreach (var spot in save.worldData.gameSceneDataList.SelectMany(scene => scene.wgoDataList)
                         .Where(IsSpot).GroupBy(wgo => wgo.id + "_restore"))
                reservoirs.Add(spot.Key, spot.ToArray());
        }

        private static bool BeforeCatch(FishingMiniGame __instance, WgoData ___reservoir, FishingDef ___fishingDef,
            out ((WgoData Source, ulong Player) Previous, string Fish, int Stock) __state)
        {
            bool nativeCatch = Active && IsSpot(___reservoir) && ___fishingDef != null && Hosting &&
                ___reservoir.GetGameResInt(___fishingDef.fishId) > 0;
            __state = (CoopDropSync.BeginRewardDrops(___reservoir, nativeCatch ? NetworkManager.Singleton.LocalClientId : (ulong?)null),
                nativeCatch ? ___fishingDef.fishId : null, nativeCatch ? ___reservoir.GetGameResInt(___fishingDef.fishId) : 0);
            if (!Active || !IsSpot(___reservoir) || ___fishingDef == null) return true;
            try
            {
                if (nativeCatch) return true;
                if (!Hosting && CoopSession.Welcomed)
                {
                    var net = NetworkManager.Singleton;
                    using (var writer = new FastBufferWriter(224, Allocator.Temp))
                    {
                        writer.WriteValueSafe(Catch);
                        writer.WriteValueSafe(++nextCatch);
                        writer.WriteValueSafe(new FixedString64Bytes(___reservoir.UniqueId.Id));
                        writer.WriteValueSafe(new FixedString128Bytes(___fishingDef.fishId));
                        net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                    }
                }
                else if (Hosting)
                {
                    CoopStatus.Announce(L.T("Someone caught the last fish here."), false, 4f);
                }
                __instance.FinishGame();
            }
            catch (Exception ex) { log.LogWarning("Fishing catch: " + Plugin.Unwrap(ex).Message); }
            return false;
        }

        private static void AfterCatch(WgoData ___reservoir, ((WgoData Source, ulong Player) Previous, string Fish, int Stock) __state)
        {
            CoopDropSync.RestoreRewardDrops(__state.Previous);
            if (__state.Fish != null && ___reservoir.GetGameResInt(__state.Fish) < __state.Stock)
                CoopContributionStats.RecordFish(NetworkManager.Singleton.LocalClientId, __state.Fish);
        }

        private static void BeforeRestock(GameLogicData __instance, out (WgoData spot, string fish, int count)[] __state)
        {
            __state = null;
            if (!Active || !__instance.id.EndsWith("_restore", StringComparison.Ordinal)) return;
            Load();
            if (!reservoirs.TryGetValue(__instance.id, out var spots)) return;
            __state = spots.SelectMany(spot => Species(spot).Select(fish => (spot, fish, spot.GetGameResInt(fish)))).ToArray();
        }

        private static void AfterRestock((WgoData spot, string fish, int count)[] __state)
        {
            // Clients keep the host's count. With custom stock, the host's own interval
            // also takes precedence over a native script that happens to refill earlier.
            if (__state == null || Hosting && !Custom) return;
            foreach (var entry in __state)
                if (entry.spot.GetGameResInt(entry.fish) != entry.count) entry.spot.SetGameRes(entry.fish, entry.count);
        }

        private static void Refill(WgoData spot, string[] species)
        {
            int cap = Value(Option.FishStock);
            int added = Value(Option.FishRefill);
            int hours = Value(Option.FishHours);
            float interval = hours / 24f;
            if (interval == 0f) interval = DefaultCustomRefillDays(spot.id);
            float now = world.environmentData.Day + world.environmentData.TimeOfDay;
            float due = spot.GetGameRes(NextRefill);
            if (due <= 0f || Math.Abs(spot.GetGameRes(SavedInterval) - interval) > 0.0001f)
            {
                due = now + interval;
                spot.SetGameRes(NextRefill, due);
                spot.SetGameRes(SavedInterval, interval);
            }
            foreach (string fish in species)
            {
                int current = spot.GetGameResInt(fish);
                int baseline = spot.GetGameResInt(NativeStock + fish);
                if (baseline == 0 && current > 0)
                {
                    baseline = current;
                    spot.SetGameRes(NativeStock + fish, baseline);
                }
                int target = cap > 0 ? cap : baseline;
                if (cap > 0 && current > cap) spot.SetGameRes(fish, cap);
                else if (now >= due && target > 0)
                    spot.SetGameRes(fish, added > 0 ? Math.Min(target, current + added) : target);
            }
            if (now >= due) spot.SetGameRes(NextRefill, now + interval);
        }

        internal static void Tick()
        {
            if (!Active || !Hosting || MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            Load();
            if (world == null) return;
            bool custom = Custom;
            foreach (WgoData spot in reservoirs.Values.SelectMany(group => group))
            {
                var species = Species(spot);
                if (custom) Refill(spot, species);
                else if (spot.GetGameRes(NextRefill) > 0f) spot.SetGameRes(NextRefill, 0);
                string fingerprint = string.Join(";", species.Select(fish =>
                    spot.GetGameResInt(fish).ToString() + "/" + spot.GetGameResInt(fish + "_caught")));
                if (lastStock.TryGetValue(spot, out string previous) && previous == fingerprint) continue;
                lastStock[spot] = fingerprint;
                SendStock(spot, species);
            }
        }

        internal static void SendTo(ulong peer)
        {
            if (!Active || !Hosting) return;
            Load();
            foreach (WgoData spot in reservoirs.Values.SelectMany(group => group)) SendStock(spot, Species(spot), peer);
        }

        private static void SendStock(WgoData spot, string[] species, ulong? target = null)
        {
            var net = NetworkManager.Singleton;
            using (var writer = new FastBufferWriter(96 + species.Length * 144, Allocator.Temp))
            {
                writer.WriteValueSafe(Stock);
                writer.WriteValueSafe(new FixedString64Bytes(spot.UniqueId.Id));
                writer.WriteValueSafe((byte)species.Length);
                foreach (string fish in species)
                {
                    writer.WriteValueSafe(new FixedString128Bytes(fish));
                    writer.WriteValueSafe(spot.GetGameResInt(fish));
                    writer.WriteValueSafe(spot.GetGameResInt(fish + "_caught") > 0);
                }
                foreach (ulong peer in CoopSession.MemberIds)
                    if (peer != net.LocalClientId && (!target.HasValue || target == peer))
                        net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!Active || (Hosting ? sender == net.LocalClientId || !CoopSession.MemberIds.Contains(sender)
                                    : sender != NetworkManager.ServerClientId)) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                if (Hosting && kind == Catch)
                {
                    reader.ReadValueSafe(out uint number);
                    reader.ReadValueSafe(out FixedString64Bytes id);
                    reader.ReadValueSafe(out FixedString128Bytes fish);
                    if (number == 0 || lastCatch.TryGetValue(sender, out uint seen) && seen >= number) return;
                    lastCatch[sender] = number;
                    var spot = CoopContainerSync.WorldObject(id.ToString()) as WgoData;
                    bool ok = IsSpot(spot) && CoopCraftSync.CanReach(sender, spot) && LandFish(spot, fish.ToString(), sender);
                    using (var writer = new FastBufferWriter(2, Allocator.Temp))
                    {
                        writer.WriteValueSafe(Result);
                        writer.WriteValueSafe(ok);
                        net.CustomMessagingManager.SendNamedMessage(Message, sender, writer, NetworkDelivery.ReliableSequenced);
                    }
                    if (IsSpot(spot)) SendStock(spot, Species(spot));
                }
                else if (!Hosting && kind == Stock)
                {
                    reader.ReadValueSafe(out FixedString64Bytes id);
                    reader.ReadValueSafe(out byte n);
                    var spot = CoopContainerSync.WorldObject(id.ToString()) as WgoData;
                    if (!IsSpot(spot) || n > MaxSpecies) return;
                    var allowed = Species(spot);
                    for (int i = 0; i < n; i++)
                    {
                        reader.ReadValueSafe(out FixedString128Bytes fish);
                        reader.ReadValueSafe(out int count);
                        reader.ReadValueSafe(out bool caught);
                        string key = fish.ToString();
                        if (count < 0 || count > 10000 || !allowed.Contains(key)) continue;
                        spot.SetGameRes(key, count);
                        spot.SetGameRes(key + "_caught", caught ? 1 : 0);
                    }
                }
                else if (!Hosting && kind == Result)
                {
                    reader.ReadValueSafe(out bool ok);
                    if (ok) AchievementsSystem.Instance.TriggerCountable("fish_caught");
                    else CoopStatus.Announce(L.T("That fish is no longer available."), false, 4f);
                }
            }
            catch (Exception ex) { log.LogWarning("Fishing stock: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool LandFish(WgoData spot, string fish, ulong sender)
        {
            var recipe = FishingDef.GetAllForReservoir(spot.id).FirstOrDefault(def => def.fishId == fish);
            if (recipe == null || spot.GetGameResInt(fish) <= 0) return false;
            spot.SubGameRes(fish, 1);
            spot.SetGameRes(fish + "_caught", 1);
            MainGame.Instance.GameSave.gameLogicSystemData.gameLogics.Find(logic => logic.id == spot.id + "_restore")?.Init();
            var previousDrops = CoopDropSync.BeginRewardDrops(spot, sender);
            try { spot.MakeDrop(new Item(fish, 1)); }
            finally { CoopDropSync.RestoreRewardDrops(previousDrops); }
            CoopContributionStats.RecordFish(sender, fish);
            var actor = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
            var controller = CoopToolSync.ResolveController(actor);
            if (actor != null && controller != null)
                CoopPlayerContext.Run(actor, controller, "fish catch", () => recipe.expressionsOnEnd.ForEach(expression => expression.Evaluate()));
            return true;
        }
    }
}

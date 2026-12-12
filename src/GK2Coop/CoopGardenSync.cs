using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>The host applies plot edits and publishes the native result of each crop transition.</summary>
    internal static class CoopGardenSync
    {
        internal const string PlantMessage = "GK2Coop.GardenPlant.v3";
        private const byte Edit = 0, State = 1, Refused = 2;
        private const int MaxStateBytes = 60 * 1024;
        private static readonly HashSet<SGuid> dirty = new HashSet<SGuid>();
        private static ManualLogSource log;
        private static bool applying;
        private static WorldData recoveredWorld;
        private static UIGardenBedSlot selectedSlot;
        private static string selectedPerk;
        private static int received, edited, mirrored;
        internal static bool Enabled { get; set; } = true;

        internal static void Init(ManualLogSource source) => log = source;
        internal static void Reset()
        {
            dirty.Clear();
            recoveredWorld = null;
            selectedSlot = null;
            selectedPerk = null;
        }
        internal static string Describe() => $"garden sync: requests={received}, committed={edited}, states applied={mirrored}";

        internal static bool IsPlot(WgoData bed) => bed != null &&
            (bed.id == "garden_empty" || bed.id == "vineyard_empty" ||
             bed.Definition.interactionType == WGODef.InteractionType.Garden ||
             (bed.id.EndsWith("_ready", StringComparison.Ordinal) &&
              (bed.id.StartsWith("garden_", StringComparison.Ordinal) || bed.id.StartsWith("vineyard_", StringComparison.Ordinal))));

        private static bool Live(NetworkManager net) => Enabled && net?.IsListening == true &&
            (net.IsHost || CoopSession.Welcomed);

        internal static void Install(Harmony harmony)
        {
            if (!Enabled) return;
            try
            {
                Patch(harmony, typeof(GardenInteractionHandler), nameof(GardenInteractionHandler.TryApplySeed), nameof(SeedPrefix));
                Patch(harmony, typeof(GardenInteractionHandler), nameof(GardenInteractionHandler.TryApplyFertilizer), nameof(FertilizerPrefix));
                harmony.Patch(AccessTools.Method(typeof(GardenInteractionHandler), nameof(GardenInteractionHandler.TryApplyFertilizer)),
                    postfix: new HarmonyMethod(typeof(CoopGardenSync), nameof(FertilizerApplied)));
                Patch(harmony, typeof(GardenInteractionHandler), "TryAssignPerkSlotForNewestAddedPerk", nameof(NativeSlotPrefix));
                Patch(harmony, typeof(UIGardenBedWindow), "TryApplyFertilizer", nameof(ChooseSlotPrefix));
                Patch(harmony, typeof(UIGardenBedWindow), "AddFertilizerPerk", nameof(WindowSlotPrefix));
                Patch(harmony, typeof(CraftComponent), nameof(CraftComponent.PreFinishUpdate), nameof(PreFinishPrefix));
                Patch(harmony, typeof(WorldData), nameof(WorldData.ChangeWgoData), nameof(StageChanged), postfix: true);
                Patch(harmony, typeof(WorldData), nameof(WorldData.ReplaceWgoData), nameof(StageReplaced), postfix: true);
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Garden sync disabled: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void Patch(Harmony harmony, Type type, string target, string callback, bool postfix = false)
        {
            var method = AccessTools.Method(type, target);
            if (method == null) throw new MissingMethodException(type.Name, target);
            var patch = new HarmonyMethod(typeof(CoopGardenSync), callback);
            if (postfix) harmony.Patch(method, postfix: patch);
            else harmony.Patch(method, prefix: patch);
        }

        private static bool SeedPrefix(Item seed, WgoData wgoData, ref bool __result)
        {
            var net = NetworkManager.Singleton;
            // The bed's assigned order protects it from player edits. The host's worker
            // must use the native planting path so the seeds come from the zombie's cargo.
            if (wgoData?.Worker is ZombieWgoData && Live(net)) return net.IsHost;
            return BeforeEdit(seed, wgoData, 0, ref __result);
        }

        private static bool FertilizerPrefix(Item fertilizer, WgoData wgoData, ref bool __result) =>
            BeforeEdit(fertilizer, wgoData, 0, ref __result);

        private static bool BeforeEdit(Item item, WgoData bed, byte slot, ref bool result)
        {
            if (applying || !Live(NetworkManager.Singleton) || !IsPlot(bed)) return true;
            result = Submit(item, bed, slot);
            return false;
        }

        // The authoritative edit assigns the slot. In co-op the native caller has nothing left to assign.
        private static bool NativeSlotPrefix() => !Live(NetworkManager.Singleton);

        private static void FertilizerApplied(WgoData wgoData, bool __result, bool __runOriginal)
        {
            if (__runOriginal && __result) CoopContributionStats.Fertilized(wgoData);
        }

        private static void ChooseSlotPrefix(UIGardenBedSlot gardenFertilizerSlot)
        {
            if (!Live(NetworkManager.Singleton)) return;
            selectedSlot = gardenFertilizerSlot;
            selectedPerk = gardenFertilizerSlot.PerkData?.id ?? string.Empty;
        }

        private static bool WindowSlotPrefix(UIGardenBedWindow __instance, UIItemCell cell,
            UIGardenBedSlot fertilizerSlot, UIGardenBedWindowData ___data)
        {
            if (!Live(NetworkManager.Singleton)) return true;
            string expected = ReferenceEquals(fertilizerSlot, selectedSlot) ? selectedPerk : fertilizerSlot.PerkData?.id ?? string.Empty;
            if (Submit(cell?.DisplayingItem, ___data?.WgoData, (byte)(fertilizerSlot.slotIndex + 1), expected))
            {
                selectedSlot = null;
                selectedPerk = null;
                GardenInteractionHandler.PlayPlantingFeedback();
                AccessTools.Method(typeof(UIGardenBedWindow), "EndFertilizerApply").Invoke(__instance, null);
            }
            return false;
        }

        private static bool Submit(Item item, WgoData bed, byte slot, string expectedPerk = null)
        {
            var net = NetworkManager.Singleton;
            if (!CanEdit(bed) || item == null || item.IsEmpty || slot > 3) return false;
            string priorPerk = slot == 0 ? string.Empty : PerkInSlot(bed, slot)?.id ?? string.Empty;
            if (expectedPerk != null && expectedPerk != priorPerk)
            {
                NotifyRefusal();
                return false;
            }
            if (net.IsHost) return ApplyEdit(bed, item, slot, MainGame.PlayerController, UnlockedSlots());
            if (CoopTransfers.Busy || !CoopPlayerProfiles.InventoryReady) return false;

            CoopPlayerProfiles.UploadNow("garden edit");
            using (var writer = new FastBufferWriter(352, Allocator.Temp))
            {
                writer.WriteValueSafe(Edit);
                writer.WriteValueSafe(new FixedString64Bytes(bed.UniqueId.Id));
                writer.WriteValueSafe(new FixedString128Bytes(item.id));
                writer.WriteValueSafe(slot);
                writer.WriteValueSafe(new FixedString128Bytes(priorPerk));
                net.CustomMessagingManager.SendNamedMessage(PlantMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
            return true;
        }

        private static bool CanEdit(WgoData bed) => IsPlot(bed) &&
            (bed.id == "garden_empty" || bed.id == "vineyard_empty") &&
            !bed.CraftComponent.HasCraftsInQueue && !GardenInteractionHandler.HasAssignedGardenOrder(bed);

        // These unlocks belong to the world. A host-side guest profile mirrors the bag and
        // tools but does not carry the world's farming resources.
        private static int UnlockedSlots() => Math.Min(3, MainGame.PlayerData.GetResInt("g_garden_fertilizer_slots"));

        private static bool ApplyEdit(WgoData bed, Item item, byte slot, PlayerController worker, int maxSlots)
        {
            if (!CanEdit(bed) || worker == null ||
                worker.GetMasteryLevelForTalentBranch("talent_green") <= 0 ||
                (!item.IsSeed && !item.IsFertilizer) || (item.IsSeed && slot != 0))
                return Decline("plot, worker or item is unavailable");
            var recipe = GardenInteractionHandler.TryFindGardenCraft(item, bed, false);
            if (recipe == null) return false;
            var perks = bed.ActivePerks.Where(p => p.Definition.IsFertilizerPerk).ToArray();
            PerkData replaced = null;
            if (item.IsFertilizer)
            {
                if (maxSlots < 1 || slot > maxSlots || perks.Any(p => p.Definition.fertilizerItemId == item.id))
                    return Decline($"fertilizer slot {slot} is unavailable (unlocked: {maxSlots})");
                if (slot == 0)
                {
                    for (byte i = 1; i <= maxSlots; i++)
                        if (perks.All(p => Slot(bed, p) != i)) { slot = i; break; }
                    if (slot == 0 || perks.Length >= maxSlots) return false;
                }
                else
                {
                    replaced = PerkInSlot(bed, slot);
                    if (replaced == null && perks.Length >= maxSlots) return false;
                }
            }

            bool assigned = bed.Worker == null && bed.TrySetWorker(worker);
            applying = true;
            try
            {
                if (!ReferenceEquals(bed.Worker, worker)) return Decline("native worker lookup failed");
                bool ok = item.IsSeed
                    ? GardenInteractionHandler.TryApplySeed(item, recipe, bed) && bed.CraftComponent.IsStarted
                    : GardenInteractionHandler.TryApplyFertilizer(item, recipe, bed);
                if (!ok)
                {
                    if (!CoopDiagnostics.Detailed) return false;
                    var type = item.IsSeed ? CraftParamsData.CraftParamsType.GardenPlanting : CraftParamsData.CraftParamsType.Common;
                    var needs = GardenInteractionHandler.FormNeedItems(recipe, item);
                    var parameters = new CraftParamsData(recipe.id, bed, type, item.Definition.talentValue);
                    parameters.RecalculateParams(needs, worker);
                    var element = new CraftElement(recipe.id, 1, needs, parameters);
                    return Decline($"native recipe {recipe.id}: {bed.CraftComponent.GetStartCraftStatus(element)}");
                }
                if (item.IsFertilizer)
                {
                    var added = bed.ActivePerks.FirstOrDefault(p => p.Definition.IsFertilizerPerk && !perks.Contains(p));
                    if (added != null)
                    {
                        if (replaced != null) bed.RemovePerk(replaced);
                        bed.SetGameRes(SlotKey(added), slot);
                    }
                }
                dirty.Add(bed.UniqueId);
                edited++;
                return true;
            }
            finally
            {
                applying = false;
                if (assigned) bed.ClearWorker();
            }
        }

        private static bool Decline(string reason)
        {
            if (CoopDiagnostics.Detailed) log.LogInfo("Garden edit declined: " + reason);
            return false;
        }

        private static string SlotKey(PerkData perk) => "perk_fertilize_" + perk.Definition.id;
        private static int Slot(WgoData bed, PerkData perk) => bed.GetGameResInt(SlotKey(perk));

        private static PerkData PerkInSlot(WgoData bed, byte slot) =>
            bed.ActivePerks.FirstOrDefault(perk => perk.Definition.IsFertilizerPerk && Slot(bed, perk) == slot);

        private static bool PreFinishPrefix(CraftComponent __instance)
        {
            var net = NetworkManager.Singleton;
            return !Live(net) || net.IsHost || !IsPlot(__instance.CraftableObject as WgoData);
        }

        private static void StageChanged(WgoData wgoData)
        {
            if (Enabled && NetworkManager.Singleton?.IsHost == true && IsPlot(wgoData)) dirty.Add(wgoData.UniqueId);
        }

        private static void StageReplaced(WgoData __result) => StageChanged(__result);

        internal static void RecoverPlantingOrders()
        {
            var net = NetworkManager.Singleton;
            if (!Live(net) || !net.IsHost || MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            var world = MainGame.WorldData;
            if (world == null || ReferenceEquals(recoveredWorld, world)) return;

            // Old saves can have attached crop tablets but no orders left for their empty beds.
            // Ask the game to recreate those orders using its own crop and seed requirements.
            int restored = RestorePlantingOrders(world, "garden_empty") + RestorePlantingOrders(world, "vineyard_empty");
            recoveredWorld = world;
            if (restored > 0) log.LogInfo($"Restored {restored} missing zombie planting orders.");
        }

        private static int RestorePlantingOrders(WorldData world, string plotId)
        {
            var plots = world.GetWgoDataList(plotId);
            if (plots == null) return 0;

            return plots.Count(bed => bed?.WorldZoneData != null && bed.Worker == null &&
                !bed.CraftComponent.HasCraftsInQueue && !GardenInteractionHandler.HasAssignedGardenOrder(bed) &&
                GardenInteractionHandler.TryPlacePlantOrder(bed));
        }

        internal static void Pump()
        {
            var net = NetworkManager.Singleton;
            if (dirty.Count == 0 || !Live(net) || !net.IsHost) return;
            foreach (SGuid id in dirty)
            {
                try
                {
                    WgoData bed = MainGame.WorldData?.GetWgoData(id);
                    if (IsPlot(bed)) SendState(net, bed);
                }
                catch (Exception ex) { log.LogWarning("Garden sync: " + Plugin.Unwrap(ex).Message); }
            }
            dirty.Clear();
        }

        private static void SendState(NetworkManager net, WgoData bed)
        {
            byte[] packed = Gzip.Compress(CoopGameSerializer.Serialize(bed));
            if (packed.Length > MaxStateBytes) return;
            using (var writer = new FastBufferWriter(8 + packed.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(State);
                writer.WriteValueSafe(packed.Length);
                writer.WriteBytesSafe(packed, packed.Length);
                foreach (ulong peer in CoopSession.MemberIds)
                    if (peer != net.LocalClientId)
                        net.CustomMessagingManager.SendNamedMessage(PlantMessage, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!Live(net) || (net.IsHost ? sender == net.LocalClientId || !CoopSession.MemberIds.Contains(sender)
                                         : sender != NetworkManager.ServerClientId)) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                if (net.IsHost && kind == Edit)
                {
                    reader.ReadValueSafe(out FixedString64Bytes id);
                    reader.ReadValueSafe(out FixedString128Bytes itemId);
                    reader.ReadValueSafe(out byte slot);
                    reader.ReadValueSafe(out FixedString128Bytes priorPerk);
                    var bed = CoopContainerSync.WorldObject(id.ToString()) as WgoData;
                    bool ok = false;
                    received++;
                    if (slot <= 3 && CanEdit(bed) && CoopCraftSync.CanReach(sender, bed) &&
                        (slot == 0 || (PerkInSlot(bed, slot)?.id ?? string.Empty) == priorPerk.ToString()) &&
                        !CoopTransfers.BlocksUpload(sender) && GameBalance.Me.GetDataOrNull<ItemDef>(itemId.ToString()) != null)
                    {
                        int unlockedSlots = UnlockedSlots();
                        CoopCraftSync.RunAsClient(sender, bed, "garden edit", true, () =>
                        {
                            var item = new Item(itemId.ToString(), 1);
                            ok = ApplyEdit(bed, item, slot, MainGame.PlayerController, unlockedSlots);
                        });
                    }
                    if (!ok)
                    {
                        using (var writer = new FastBufferWriter(1, Allocator.Temp))
                        {
                            writer.WriteValueSafe(Refused);
                            net.CustomMessagingManager.SendNamedMessage(PlantMessage, sender, writer, NetworkDelivery.ReliableSequenced);
                        }
                    }
                }
                else if (!net.IsHost && kind == State)
                {
                    reader.ReadValueSafe(out int length);
                    if (length <= 0 || length > MaxStateBytes) return;
                    var packed = new byte[length];
                    reader.ReadBytesSafe(ref packed, length);
                    ApplyState(CoopGameSerializer.Deserialize(typeof(WgoData), Gzip.Decompress(packed)) as WgoData);
                }
                else if (!net.IsHost && kind == Refused)
                {
                    NotifyRefusal();
                }
            }
            catch (Exception ex) { log.LogWarning("Garden sync: " + Plugin.Unwrap(ex).Message); }
        }

        private static void NotifyRefusal() =>
            CoopStatus.Announce(L.T("Could not change the garden bed. Your supplies were kept."), true);

        private static void ApplyState(WgoData state)
        {
            if (!IsPlot(state)) return;
            var world = MainGame.WorldData;
            var existing = world?.GetWgoData(state.UniqueId);
            if (!IsPlot(existing) || existing.WorldId != state.WorldId) return;
            if (existing.id == state.id)
            {
                var wanted = state.ActivePerks.Where(p => p.Definition.IsFertilizerPerk).ToArray();
                foreach (var perk in existing.ActivePerks.Where(p => p.Definition.IsFertilizerPerk).ToArray())
                    if (wanted.All(p => p.id != perk.id)) existing.RemovePerk(perk);
                foreach (var perk in wanted)
                {
                    if (!existing.HasPerk(perk.id)) existing.AddPerk(perk.id);
                    existing.SetGameRes(SlotKey(perk), Slot(state, perk));
                }
                existing.SetGameRes("seed_mastery_lock", state.GetGameResInt("seed_mastery_lock"));
                RefreshGardenWindow(existing);
            }
            else
            {
                var scene = world.GetGameSceneDataById(state.WorldId);
                if (scene == null) return;
                state.PrepareForGame();
                scene.RemoveWgoData(existing);
                world.AddWgoData(state);
            }
            mirrored++;
        }

        private static void RefreshGardenWindow(WgoData bed)
        {
            var window = LazyUI.GetWindow<UIGardenBedWindow>();
            if (window != null && window.gameObject.activeInHierarchy &&
                CoopDiagnostics.GetMember(window, "data") is UIGardenBedWindowData data && data.WgoData == bed)
            {
                data.UpdateData();
                AccessTools.Method(typeof(UIGardenBedWindow), "Redraw").Invoke(window, null);
            }
        }
    }
}

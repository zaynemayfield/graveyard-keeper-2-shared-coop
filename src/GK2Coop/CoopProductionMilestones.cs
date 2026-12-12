using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using Option = GK2Coop.CoopWorldSettings.Option;

namespace GK2Coop
{
    internal static class CoopProductionMilestones
    {
        internal const string Message = "GK2Coop.ProductionMilestones.v1";
        private const string Prefix = "gk2coop_production_";
        private enum Track { Sand, Clay, Boards, Logging, Mining, Foraging, Farming, Workshop, Count }
        internal static IReadOnlyList<(int Units, Option Setting, int Default)> Tiers { get; } = new[]
        {
            (25, Option.ProductionTier1, 5), (100, Option.ProductionTier2, 10), (250, Option.ProductionTier3, 15),
            (500, Option.ProductionTier4, 20), (1000, Option.ProductionTier5, 25)
        };
        private static readonly int Size = (int)Track.Count;
        private static readonly string[] Keys = Enumerable.Range(0, Size).Select(index => Prefix + index).ToArray();
        private static readonly int[,] remainder = new int[2, Size];
        private static readonly int[] remote = new int[Size];
        private static ManualLogSource log;
        private static bool installed, dirty;

        private static NetworkManager Net => NetworkManager.Singleton;
        private static PlayerData World => MainGame.Instance?.GameSave?.playerData;
        internal static bool Enabled => installed && Net?.IsListening == true && CoopWorldSettings.Value(Option.ProductionMilestones) != 0;
        private static bool Record => Enabled && Net.IsHost && World != null;
        private static bool ZombieBonuses => CoopWorldSettings.Value(Option.ZombieProductionBonuses) != 0;
        internal static bool IsLedgerValue(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(CraftComponent), "HandleOutput"),
                    transpiler: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(ObserveCraftOutput)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(CraftComponent), "HandleOutputConveyor"),
                    transpiler: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(ObserveCraftOutput)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(WgoData), "RunLogicsAfterDeath"),
                    prefix: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(BeforeCropHarvest)),
                    postfix: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(AfterCropHarvest)),
                    transpiler: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(ObserveHarvestOutput)));
                foreach (string work in new[] { "Sand", "Clay", "Mine", "Sawmill" })
                    harmony.Patch(AccessTools.DeclaredMethod(Plugin.FindGameType("GK2.FlowCanvasNodes.Flow_FinishZombie" + work + "Craft"), "FinishCraft"),
                        transpiler: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(ObserveZombieOutput)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerHPActivity), nameof(PlayerHPActivity.UseTool)),
                    prefix: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(BeforeHarvestHit)),
                    finalizer: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(AfterHarvestHit)),
                    transpiler: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(ScaleHarvestHit)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(WgoData), nameof(WgoData.OnCraftEnd)),
                    prefix: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(BeforeFarmFinish)),
                    postfix: new HarmonyMethod(typeof(CoopProductionMilestones), nameof(FarmFinished)));
                installed = true;
            }
            catch (Exception ex) { log.LogWarning("Production milestones unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static IEnumerable<CodeInstruction> ObserveCraftOutput(IEnumerable<CodeInstruction> code)
        {
            var original = AccessTools.Method(typeof(CraftElementBase), nameof(CraftElementBase.MakeOutput));
            var capture = AccessTools.Method(typeof(CoopProductionMilestones), nameof(CraftOutput));
            foreach (var instruction in code)
            {
                if (instruction.Calls(original))
                {
                    var station = new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    yield return station;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = capture;
                }
                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> ObserveHarvestOutput(IEnumerable<CodeInstruction> code)
            => ObserveWorldOutput(code, nameof(HarvestOutput));

        private static IEnumerable<CodeInstruction> ObserveZombieOutput(IEnumerable<CodeInstruction> code)
            => ObserveWorldOutput(code, nameof(ZombieOutput));

        private static IEnumerable<CodeInstruction> ObserveWorldOutput(IEnumerable<CodeInstruction> code, string observer)
        {
            var capture = AccessTools.Method(typeof(CoopProductionMilestones), observer);
            foreach (var instruction in code)
            {
                if (instruction.operand is System.Reflection.MethodInfo method && method.DeclaringType == typeof(OutputItems) &&
                    method.Name == nameof(OutputItems.MakeOutput))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.operand = capture;
                }
                yield return instruction;
            }
        }

        private static IEnumerable<CodeInstruction> ScaleHarvestHit(IEnumerable<CodeInstruction> code)
        {
            var original = AccessTools.Method(typeof(PlayerHPActivity), nameof(PlayerHPActivity.GetActionDamage));
            var virtualSlot = original.GetBaseDefinition();
            var scale = AccessTools.Method(typeof(CoopProductionMilestones), nameof(HarvestDamage));
            foreach (var instruction in code)
            {
                // The native hit calls the virtual slot on PlayerActivity. Other callers still see the base damage.
                if (instruction.Calls(virtualSlot) || instruction.Calls(original))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = scale;
                }
                yield return instruction;
            }
        }

        private static List<Item> CraftOutput(CraftElementBase job, CraftComponent station)
        {
            List<Item> output = job.MakeOutput();
            bool zombie = HasZombie(station);
            CoopContributionStats.CraftOutput(job, station, output,
                zombie || station.IsServicedByZombieOperator && station.Status == CraftComponentStatus.ReadyToFinishAutoCraft &&
                !CoopCraftSync.OutputActor(station.CraftableObject as WgoData).HasValue);
            if (Record && (!zombie || ZombieBonuses) && CraftTrack(job) is Track track && track != Track.Farming)
                Credit(track, output);
            return output;
        }

        private static List<Item> ZombieOutput(List<ItemCount> items, WgoData station)
        {
            List<Item> output = OutputItems.MakeOutput(items);
            CoopContributionStats.CraftOutput(station.CraftComponent.CurrentCraftElement, station.CraftComponent, output, zombie: true);
            if (Record && ZombieBonuses && CraftTrack(station.CraftComponent.CurrentCraftElement) is Track track)
                Credit(track, output);
            return output;
        }

        private static List<Item> HarvestOutput(List<ItemCount> items, WgoData resource)
        {
            List<Item> output = OutputItems.MakeOutput(items);
            var track = HarvestTrack(resource);
            if (track.HasValue && Record) Credit(track.Value, output);
            if (HarvestStat(resource, track) is CoopContributionStats.Stat stat && stat != CoopContributionStats.Stat.Crops)
                CoopContributionStats.Harvest(resource, output, stat);
            return output;
        }

        private static bool RipeCrop(WgoData resource) => CoopGardenSync.IsPlot(resource) &&
            resource.id.EndsWith("_ready", StringComparison.Ordinal) &&
            (resource.Definition.dropInventoryOnDeath || resource.Definition.deathChanceItems.HasOutput());

        private static void BeforeCropHarvest(WgoData __instance, bool ___customDeathWasTriggered, out (bool Ripe, bool Zombie) __state) =>
            __state = (!___customDeathWasTriggered && RipeCrop(__instance), __instance.Worker is ZombieWgoData);

        private static void AfterCropHarvest(WgoData __instance, (bool Ripe, bool Zombie) __state)
        {
            if (__state.Ripe) CoopContributionStats.Harvest(__instance, null, CoopContributionStats.Stat.Crops, __state.Zombie);
        }

        private static CoopContributionStats.Stat? HarvestStat(WgoData resource, Track? track)
        {
            if (RipeCrop(resource)) return CoopContributionStats.Stat.Crops;
            return track switch
            {
                Track.Sand => CoopContributionStats.Stat.Sand,
                Track.Clay => CoopContributionStats.Stat.Clay,
                Track.Logging when resource.id.StartsWith("tree_", StringComparison.Ordinal) => CoopContributionStats.Stat.Trees,
                Track.Logging => CoopContributionStats.Stat.Foraged,
                Track.Mining when resource.id.Contains("ore") || resource.id.Contains("iron") || resource.id.Contains("copper") => CoopContributionStats.Stat.Ore,
                Track.Mining => CoopContributionStats.Stat.Stone,
                Track.Foraging => CoopContributionStats.Stat.Foraged,
                _ => null
            };
        }

        private static void BeforeHarvestHit(PlayerHPActivity __instance, PlayerData ___playerData,
            out (CoopContributionStats.Hit Hit, CoopContributionStats.Hit Previous) __state)
        {
            var target = __instance.WgoData;
            var hit = HarvestStat(target, HarvestTrack(target)).HasValue ? CoopContributionStats.BeginHit(target, ___playerData) : null;
            __state = (hit, CoopContributionStats.EnterHit(hit));
        }

        private static void AfterHarvestHit((CoopContributionStats.Hit Hit, CoopContributionStats.Hit Previous) __state) =>
            CoopContributionStats.EndHit(__state.Hit, __state.Previous);

        private static void BeforeFarmFinish(WgoData __instance, out bool __state) => __state = HasZombie(__instance.CraftComponent);

        private static void FarmFinished(WgoData __instance, CraftElementBase ce, bool __state)
        {
            CoopContributionStats.PlantFinished(ce, __state);
            // A growth job turns the bed into a ripe crop. Planting and collecting the same crop don't add another credit.
            if (Record && Growing(ce) && !ce.IsFailed && (!HasZombie(__instance.CraftComponent) || ZombieBonuses))
                Credit(Track.Farming, 1);
        }

        private static int HarvestDamage(PlayerHPActivity activity, Item tool)
        {
            int native = activity.GetActionDamage(tool);
            var resource = activity.WgoData;
            return SpeedsWork ? Scale(native, resource.HpComponent.Hp, HarvestTrack(resource), zombie: false) : native;
        }

        private static Track? HarvestTrack(WgoData resource)
        {
            var definition = resource?.Definition;
            if (definition == null || definition.hasInfiniteHp || definition.playerHpActivityMod <= 0 ||
                !definition.deathChanceItems.HasOutput() || definition.interactionType == WGODef.InteractionType.Barricade ||
                resource.id.StartsWith("intro_", StringComparison.Ordinal)) return null;
            if (resource.id.StartsWith("sand_pit", StringComparison.Ordinal)) return Track.Sand;
            if (resource.id.StartsWith("clay_spot", StringComparison.Ordinal)) return Track.Clay;
            switch (definition.toolAction.actionableTool)
            {
                case ItemType.Axe: return Track.Logging;
                case ItemType.Pickaxe: return Track.Mining;
                case ItemType.Hand: case ItemType.None: return Track.Foraging;
                default: return null;
            }
        }

        private static bool Growing(CraftElementBase job) =>
            job?.ParamsData?.craftParamsType == CraftParamsData.CraftParamsType.GardenGrowing;

        private static bool HasZombie(CraftComponent station) => station?.CraftableObject?.CraftableAttachedWorker is ZombieWgoData ||
            station?.CraftableObject is WgoData { Worker: ZombieWgoData };

        private static Track? CraftTrack(CraftElementBase job)
        {
            if (Growing(job) || job?.ParamsData?.craftParamsType == CraftParamsData.CraftParamsType.GardenPlanting) return Track.Farming;
            if (job?.Def is not CraftDef recipe || recipe.isStarCraft || recipe.isAutopsyCraft || recipe.isObjDestroyCraft ||
                !string.IsNullOrEmpty(recipe.replaceWgoId) || recipe.outputItems?.HasOutputItems != true) return null;
            switch (job.CraftId)
            {
                case "sand_zombie_craft": return Track.Sand;
                case "clay_zombie_craft": return Track.Clay;
                case "wooden_plank": case "wooden_plank_saw": return Track.Boards;
                case "sawmill_wood_zombie_craft": return Track.Logging;
                case "mine_zombie_craft": case "carrier_stone_zombie_craft": case "carrier_marble_zombie_craft": return Track.Mining;
                default: return Track.Workshop;
            }
        }

        private static string Key(Track track) => Keys[(int)track];
        private static int Count(Track track) => Net.IsHost ? Math.Max(0, World?.GetResInt(Key(track)) ?? 0) : remote[(int)track];
        private static int Rate(Track track)
        {
            int count = Count(track);
            for (int i = Tiers.Count - 1; i >= 0; i--)
                if (count >= Tiers[i].Units) return CoopWorldSettings.Value(Tiers[i].Setting);
            return 0;
        }

        private static bool SpeedsWork => Record && CoopWorldSettings.Value(Option.ProductionSpeedBonuses) != 0;

        internal static float TimedFactor(CraftComponent station)
        {
            if (!SpeedsWork || (HasZombie(station) && !ZombieBonuses) ||
                CraftTrack(station.CurrentCraftElement) is not Track track) return 1f;
            return 1f + Rate(track) / 100f;
        }

        internal static int ManualTicks(CraftComponent station, int ticks)
        {
            if (!SpeedsWork || ticks <= 0 || station.Status != CraftComponentStatus.Started || station.IsWorkPausedByMove()) return ticks;
            var job = station.CurrentCraftElement;
            if (job == null || !job.IsStarted || job.ProgressTicks >= job.TotalProgressTicks) return ticks;
            return Scale(ticks, job.TotalProgressTicks - job.ProgressTicks, CraftTrack(job), HasZombie(station));
        }

        private static int Scale(int nativeTicks, int remaining, Track? track, bool zombie)
        {
            if (!SpeedsWork || nativeTicks <= 0 || nativeTicks >= remaining || !track.HasValue || zombie && !ZombieBonuses) return nativeTicks;
            int rate = Rate(track.Value);
            if (rate == 0) return nativeTicks;
            int worker = zombie ? 1 : 0;
            int index = (int)track.Value;
            // Small bonuses need to accumulate across hits and jobs to matter on short tasks.
            long scaled = (long)nativeTicks * rate + remainder[worker, index];
            remainder[worker, index] = (int)(scaled % 100);
            // Extra work belongs to this target only. The next batch still starts normally.
            return nativeTicks + (int)Math.Min(remaining - nativeTicks, scaled / 100);
        }

        private static void Credit(Track track, List<Item> output)
        {
            if (output == null) return;
            int units = output.Where(item => item != null && !item.IsEmpty && !item.id.StartsWith("game_res_", StringComparison.Ordinal))
                .Where(item => track != Track.Sand && track != Track.Clay && track != Track.Boards ||
                    item.id == (track == Track.Sand ? "sand" : track == Track.Clay ? "clay" : "wooden_plank"))
                .Sum(item => item.Count);
            Credit(track, units);
        }

        private static void Credit(Track track, int units)
        {
            if (units <= 0) return;
            World.SetResWithoutSystemsCheck(Key(track), Math.Min(1000000, Count(track) + units));
            dirty = true;
        }

        internal static void Tick()
        {
            if (!Record || !dirty) return;
            foreach (ulong peer in CoopSession.MemberIds)
                if (peer != Net.LocalClientId) SendTo(peer);
            dirty = false;
        }

        internal static void SendTo(ulong peer)
        {
            if (!installed || Net?.IsHost != true || World == null) return;
            try
            {
                using (var writer = new FastBufferWriter(Size * sizeof(int), Allocator.Temp))
                {
                    for (int i = 0; i < Size; i++) writer.WriteValueSafe(Count((Track)i));
                    Net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception ex) { log.LogWarning("Production milestone snapshot: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!installed || Net?.IsListening != true || Net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                var values = new int[Size];
                for (int i = 0; i < Size; i++)
                {
                    reader.ReadValueSafe(out values[i]);
                    if (values[i] < 0 || values[i] > 1000000) return;
                }
                values.CopyTo(remote, 0);
            }
            catch (Exception ex) { log.LogWarning("Production milestone update: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Draw(GameUiPanel panel)
        {
            if (!Enabled) return;
            panel.Space(8f);
            panel.Label(L.T("Production milestones"), GameUi.TextKind.Header);
            string[] names = { L.T("Sand dug"), L.T("Clay dug"), L.T("Boards made"), L.T("Logging"), L.T("Mining"),
                L.T("Foraging"), L.T("Crops grown"), L.T("Workshop output") };
            bool rewards = CoopWorldSettings.Value(Option.ProductionSpeedBonuses) != 0;
            for (int i = 0; i < Size; i++)
            {
                var track = (Track)i;
                int count = Count(track);
                int next = Tiers.FirstOrDefault(tier => tier.Units > count).Units;
                string progress = next == 0 ? L.F("{0} · {1} total", names[i], count) : L.F("{0} · {1}/{2}", names[i], count, next);
                panel.Label(rewards ? L.F("{0} · +{1}% speed", progress, Rate(track)) : progress);
            }
        }

        internal static void Reset()
        {
            Array.Clear(remote, 0, remote.Length);
            Array.Clear(remainder, 0, remainder.Length);
            dirty = false;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopWorldSettings
    {
        internal const string Message = "GK2Coop.WorldSettings.v8";
        private const int DefaultBeehiveMinutes = 8;
        internal enum Option
        {
            FishStock, FishHours, FishRefill, MushroomDays, BerryDays, HerbDays,
            IronDays, IronYield, TreeDays, StoneDays, ClayDays, Yield,
            CropSpeed, CraftSpeed, ManualSpeed, WorkEnergy,
            // Keep the old rest and story indexes so existing settings files and messages still load.
            HostRest, LeaderOnly, Teleport, SharedEconomy,
            InventorySlots, SprintSpeed, QuestTurnInIncrease,
            HelpWithWork, CrewOrders, ShopStockIncrease, PartyBattleDifficulty, CrewMorgue, CrewMeals,
            CrewAchievements, CrewAchievementRewards,
            ProductionMilestones, ProductionSpeedBonuses, ZombieProductionBonuses,
            ProductionTier1, ProductionTier2, ProductionTier3, ProductionTier4, ProductionTier5,
            BeehiveMinutes
        }

        private static readonly int Count = Enum.GetValues(typeof(Option)).Length;
        private static ConfigEntry<int>[] defaults;
        private static int[] local, remote;
        private static int? activeEconomy;
        private static GameSave world;
        private static string loadedSlot;
        private static ManualLogSource log;
        private static bool enabled;
        private static GameBalance resourceBalance;
        private static int nativeFishStock, nativeFishHours, customFishHours, nativeIronYield;
        private static float nativeDayMinutes;

        internal static bool Hosting => enabled && NetworkManager.Singleton?.IsListening == true && NetworkManager.Singleton.IsHost;
        private static bool Online => enabled && NetworkManager.Singleton?.IsListening == true;
        internal static string SaveFolder => CoopSaveBootstrap.SessionSaveFolder ?? Application.persistentDataPath;
        internal static string SlotName => ValidSlot(MainGame.Instance?.SaveSlotData?.slotName);
        private static string ValidSlot(string name) =>
            !string.IsNullOrEmpty(name) && name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-') ? name : null;
        internal static string RulesPath(string slot, string extension) =>
            slot == null ? null : Path.Combine(SaveFolder, "GK2Coop", "world-rules", slot + extension);
        private static string SettingsPath => RulesPath(SlotName, ".txt");
        internal static bool IsValidValue(Option option, int value) => value == Normalize(option, value);

        internal static void ApplyServerOverrides(IReadOnlyDictionary<Option, int> settings)
        {
            if (settings.Count == 0) return;
            if (!enabled || SettingsPath == null) throw new InvalidOperationException("World settings are unavailable for this save.");
            Load();
            var changed = (int[])local.Clone();
            foreach (var entry in settings) changed[(int)entry.Key] = entry.Value;
            Store(SettingsPath, changed);
        }

        private static void Store(string path, int[] changed)
        {
            WriteAtomic(path, string.Join(",", changed.Select(n => n.ToString(CultureInfo.InvariantCulture))));
            local = changed;
        }

        internal static void Install(Harmony harmony, ConfigFile config, ManualLogSource source)
        {
            log = source;
            defaults = new ConfigEntry<int>[Count];
            for (int i = 0; i < Count; i++)
            {
                Option option = (Option)i;
                defaults[i] = config.Bind("World defaults", option.ToString(), Default(option),
                    new ConfigDescription("Default value for worlds without saved settings.", new AcceptableValueRange<int>(0, Limit(option))));
            }
            try
            {
                var energy = new HarmonyMethod(typeof(CoopWorldSettings), nameof(Energy));
                harmony.Patch(AccessTools.Method(typeof(PlayerHPActivity), nameof(PlayerHPActivity.GetEnergyCostPerTick)), postfix: energy);
                harmony.Patch(AccessTools.Method(typeof(PlayerCraftActivity), nameof(PlayerCraftActivity.GetEnergyCostPerTick)), postfix: energy);
                harmony.Patch(AccessTools.Method(typeof(CraftComponent), nameof(CraftComponent.Update)),
                    prefix: new HarmonyMethod(typeof(CoopWorldSettings), nameof(TimedWork)));
                harmony.Patch(AccessTools.Method(typeof(CraftComponent), nameof(CraftComponent.UpdateManual)),
                    prefix: new HarmonyMethod(typeof(CoopWorldSettings), nameof(ManualWork)));
                enabled = true;
            }
            catch (Exception ex) { log.LogWarning("World settings unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            local = remote = null;
            activeEconomy = null;
            world = null;
            loadedSlot = null;
        }

        internal static void NewWorld(string slotName)
        {
            string slot = ValidSlot(slotName);
            if (!enabled || slot == null) return;
            try
            {
                // The game can give a new world a previously used slot name.
                string suffix = ".previous-" + Guid.NewGuid().ToString("N");
                foreach (string extension in new[] { ".txt", ".regrowth.tsv", ".stack-limits.txt" })
                {
                    string path = RulesPath(slot, extension);
                    if (File.Exists(path)) File.Move(path, path + suffix);
                }
            }
            catch (Exception ex) { log.LogWarning("Could not archive old world rules: " + Plugin.Unwrap(ex).Message); }
        }

        internal static int Limit(Option option)
        {
            switch (option)
            {
                case Option.FishStock: case Option.FishRefill: case Option.IronYield: return 40;
                case Option.FishHours: return 168;
                case Option.BeehiveMinutes: return 60;
                case Option.MushroomDays: case Option.BerryDays: case Option.HerbDays:
                case Option.IronDays: case Option.TreeDays: case Option.StoneDays: case Option.ClayDays: return 30;
                case Option.Yield: case Option.CropSpeed: case Option.CraftSpeed: case Option.ManualSpeed: return 400;
                case Option.WorkEnergy: return 200;
                case Option.InventorySlots: return 80;
                case Option.SprintSpeed: return 300;
                case Option.QuestTurnInIncrease: case Option.ShopStockIncrease: return 100;
                case Option.ProductionTier1: case Option.ProductionTier2: case Option.ProductionTier3:
                case Option.ProductionTier4: case Option.ProductionTier5: return 500;
                case Option.HelpWithWork: case Option.CrewOrders: case Option.PartyBattleDifficulty:
                case Option.CrewMorgue: case Option.CrewMeals: case Option.CrewAchievements: case Option.CrewAchievementRewards:
                case Option.ProductionMilestones: case Option.ProductionSpeedBonuses: case Option.ZombieProductionBonuses: return 1;
                default: return 2;
            }
        }

        internal static int Default(Option option) => CoopProductionMilestones.Tiers.FirstOrDefault(tier => tier.Setting == option).Default;

        private static void Load()
        {
            var loaded = MainGame.Instance?.GameSave;
            string slot = SlotName;
            if (loaded == null || loaded == world && local != null && loadedSlot == slot) return;
            world = loaded;
            loadedSlot = slot;
            try
            {
                local = ReadRules(SettingsPath);
            }
            catch (Exception ex)
            {
                local = ReadRules(null);
                log.LogWarning("Could not load world settings: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static int[] ReadRules(string path)
        {
            var values = defaults.Select((entry, index) => Normalize((Option)index, entry.Value)).ToArray();
            if (path == null || !File.Exists(path)) return values;
            var parts = File.ReadAllText(path).Split(',');
            for (int i = 0; i < Math.Min(Count, parts.Length); i++)
                if (int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                    values[i] = Normalize((Option)i, n);
            return values;
        }

        internal static int Value(Option option, bool lobby = false)
        {
            if (lobby) return Normalize(option, defaults?[(int)option].Value ?? 0);
            if (Hosting)
            {
                Load();
                return local?[(int)option] ?? 0;
            }
            return Online ? remote?[(int)option] ?? 0 : 0;
        }

        internal static int ResourceBaseline(Option option, bool lobby, int[] serverRules = null)
        {
            // Zero restores native behavior. A category without a fixed game-wide timer starts
            // at zero for editing, so the first increment sets a one-day co-op timer.
            switch (option)
            {
                case Option.BeehiveMinutes: return DefaultBeehiveMinutes;
                case Option.Yield: return 100;
                case Option.FishStock:
                case Option.FishHours:
                case Option.FishRefill:
                case Option.IronYield:
                    ReadResourceBaselines();
                    break;
                default: return 0;
            }
            int Read(Option key) => serverRules != null ? serverRules[(int)key] : Value(key, lobby);
            int capacity = Read(Option.FishStock);
            switch (option)
            {
                case Option.FishStock: return nativeFishStock;
                case Option.FishHours: return capacity > 0 || Read(Option.FishRefill) > 0 ? customFishHours : nativeFishHours;
                case Option.FishRefill:
                    if (capacity > 0) return capacity;
                    return Read(Option.FishHours) > 0 ? nativeFishStock : 1;
                default: return nativeIronYield;
            }
        }

        private static void ReadResourceBaselines()
        {
            const float defaultDayMinutes = 5f;
            float dayMinutes = MainGame.Instance?.GameSave?.environmentData?.EnvironmentEngine?.gameplayDayInMinutes ?? defaultDayMinutes;
            if (!(dayMinutes > 0f)) dayMinutes = defaultDayMinutes;
            var balance = GameBalance.Me;
            if (balance?.fishingDefs == null || balance.fishingDefs.Count == 0 ||
                balance == resourceBalance && dayMinutes == nativeDayMinutes) return;

            nativeFishStock = CommonPositiveValue(balance.fishingDefs.Select(fish => fish.baseCount));
            nativeFishHours = CommonPositiveValue(balance.fishingDefs.Select(fish => Mathf.RoundToInt(24f * fish.regenTime / dayMinutes)));
            customFishHours = CommonPositiveValue(balance.fishingDefs.Select(fish => fish.reservoirId).Distinct()
                .Select(id => Mathf.RoundToInt(24f * CoopFishingStock.DefaultCustomRefillDays(id))));
            nativeIronYield = CommonPositiveValue(new[] { "common_ores_01", "common_ores_02" }
                .SelectMany(id => NativeDrops(balance.GetDataOrNull<WGODef>(id)?.deathChanceItems))
                .Where(item => item.id == "iron_ore" || item.id == "1h_iron_ore")
                .Select(NativeDropCount));
            resourceBalance = balance;
            nativeDayMinutes = dayMinutes;
        }

        private static int CommonPositiveValue(IEnumerable<int> values) => values.Where(value => value > 0).GroupBy(value => value)
            .OrderByDescending(group => group.Count()).ThenByDescending(group => group.Key).Select(group => group.Key).FirstOrDefault();

        private static IEnumerable<ChanceOutputItem> NativeDrops(OutputItems drops) => drops == null ? Enumerable.Empty<ChanceOutputItem>()
            : drops.chanceOutputItems.Concat(drops.groupChanceOutputItems.SelectMany(group => group.chanceItems));

        private static int NativeDropCount(ChanceOutputItem item)
        {
            if (!item.HasMinValueExpression) return ReadDropCount(item.count);
            int minimum = ReadDropCount(item.minValue);
            int maximum = ReadDropCount(item.maxValue);
            return minimum > 0 && maximum >= minimum ? minimum + (maximum - minimum) / 2 : 0;
        }

        private static int ReadDropCount(LazyExpression expression)
        {
            const string miningPerk = "+PPar(\"perk_miner\")";
            string countExpression = expression?.GetRawExpressionString();
            // Use the base drop as the editing starting point. Default still uses the player's perk.
            if (countExpression?.EndsWith(miningPerk, StringComparison.Ordinal) == true)
                countExpression = countExpression.Substring(0, countExpression.Length - miningPerk.Length);
            return int.TryParse(countExpression, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) ? count : 0;
        }

        internal static bool Rule(Option option, bool fallback)
        {
            int setting = Value(option);
            return setting == 0 ? fallback : setting == 1;
        }

        internal static bool Economy(bool fallback)
        {
            if (!Hosting) return fallback;
            // Freeze the economy mode for this session. Turning an existing shared pool into
            // eight personal wallets belongs at the next session boundary.
            if (!activeEconomy.HasValue && MainGame.Instance?.GameSave != null && SlotName != null)
                activeEconomy = Value(Option.SharedEconomy);
            return !activeEconomy.HasValue || activeEconomy == 0 ? fallback : activeEconomy == 1;
        }

        internal static bool Set(Option option, int value, bool lobby)
        {
            if (!enabled || value != Normalize(option, value)) return false;
            if (lobby)
            {
                defaults[(int)option].Value = value;
                return true;
            }
            if (!Hosting) return false;
            Load();
            if (local == null) return false;
            string path = SettingsPath;
            if (path == null) return false;
            var changed = (int[])local.Clone();
            changed[(int)option] = value;
            try
            {
                Store(path, changed);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not save world settings: " + Plugin.Unwrap(ex).Message);
                CoopStatus.Announce(L.T("Could not save world settings."), true);
                return false;
            }
            Broadcast();
            if (option == Option.LeaderOnly) CoopPartyRules.BroadcastRules();
            return true;
        }

        internal static void WriteAtomic(string path, string content)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temp = path + ".tmp";
            File.WriteAllText(temp, content);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        private static void Broadcast()
        {
            foreach (ulong peer in CoopSession.MemberIds)
                if (peer != NetworkManager.Singleton.LocalClientId) SendTo(peer);
        }

        internal static void SendTo(ulong peer)
        {
            if (!Hosting) return;
            Load();
            if (local == null) return;
            using (var writer = new FastBufferWriter(Count * 4, Allocator.Temp))
            {
                for (int i = 0; i < Count; i++)
                {
                    // Guests need the host's effective travel choice, including when it comes from config.
                    int value = i == (int)Option.Teleport && local[i] == 0
                        ? CoopPartyTools.AllowPlayerTeleport ? 1 : 2
                        : local[i];
                    writer.WriteValueSafe(value);
                }
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Online || Hosting || sender != NetworkManager.ServerClientId) return;
            try
            {
                var values = new int[Count];
                for (int i = 0; i < Count; i++)
                {
                    reader.ReadValueSafe(out values[i]);
                    if (values[i] != Normalize((Option)i, values[i])) return;
                }
                remote = values;
            }
            catch (Exception ex) { log.LogWarning("Could not read world settings: " + Plugin.Unwrap(ex).Message); }
        }

        private static int Normalize(Option option, int value)
        {
            if (option == Option.SprintSpeed && value > 0 && value < 100) return 0;
            if ((option == Option.QuestTurnInIncrease || option == Option.ShopStockIncrease) &&
                (value < 0 || value > 100 || value % 25 != 0)) return 0;
            return Mathf.Clamp(value, 0, Limit(option));
        }

        internal static int IncreasePerExtraPlayer(Option option) =>
            Value(option) * Math.Max(0, CoopSession.PlayingIds.Length - 1);

        internal static float Factor(Option option)
        {
            int value = Value(option);
            return value == 0 ? 1f : value / 100f;
        }

        private static void Energy(ref float __result)
        {
            if (Online && __result > 0f) __result *= Factor(Option.WorkEnergy);
        }

        private static void TimedWork(CraftComponent __instance, ref float deltaTime)
        {
            if (!Online || !__instance.IsAutoCraftable || __instance.CurrentCraftElement == null) return;
            if (__instance.CurrentCraftElement.CraftId == "honey_home_respawn")
            {
                // Both new and existing hives already have a native refill job. Scale its clock
                // in place so a setting change keeps the progress the hive has already made.
                int minutes = Value(Option.BeehiveMinutes);
                if (minutes > 0) deltaTime *= (float)DefaultBeehiveMinutes / minutes;
                return;
            }
            if (__instance.CurrentCraftElement.ParamsData.craftParamsType == CraftParamsData.CraftParamsType.GardenGrowing)
                deltaTime *= Factor(Option.CropSpeed);
            else if (IsProductionRecipe(__instance))
                deltaTime *= Factor(Option.CraftSpeed);
            deltaTime *= CoopProductionMilestones.TimedFactor(__instance);
        }

        private static void ManualWork(CraftComponent __instance, ref int deltaTicks)
        {
            if (Online && deltaTicks > 0 && __instance.IsManualActualCraftable && IsProductionRecipe(__instance))
                deltaTicks = Math.Max(1, Mathf.RoundToInt(deltaTicks * Factor(Option.ManualSpeed)));
            deltaTicks = CoopProductionMilestones.ManualTicks(__instance, deltaTicks);
        }

        internal static bool IsProductionRecipe(CraftComponent component) =>
            component.CurrentCraftElement?.Def is CraftDef recipe &&
            !recipe.isStarCraft && !recipe.isAutopsyCraft && !recipe.isObjDestroyCraft &&
            string.IsNullOrEmpty(recipe.replaceWgoId) && recipe.outputItems?.HasOutputItems == true;
    }
}

using System;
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
        internal const string Message = "GK2Coop.WorldSettings.v2";
        internal enum Option
        {
            FishStock, FishHours, FishRefill, MushroomDays, BerryDays, HerbDays,
            IronDays, IronYield, TreeDays, StoneDays, ClayDays, Yield,
            CropSpeed, CraftSpeed, ManualSpeed, WorkEnergy, HostRest, LeaderOnly, Teleport, SharedEconomy,
            InventorySlots, SprintSpeed
        }

        private static readonly int Count = Enum.GetValues(typeof(Option)).Length;
        private static ConfigEntry<int>[] defaults;
        private static int[] local, remote;
        private static int? activeEconomy;
        private static GameSave world;
        private static string loadedSlot;
        private static ManualLogSource log;
        private static bool enabled;

        internal static bool Hosting => enabled && NetworkManager.Singleton?.IsListening == true && NetworkManager.Singleton.IsHost;
        private static bool Online => enabled && NetworkManager.Singleton?.IsListening == true;
        internal static string SaveFolder => CoopSaveBootstrap.TestSaveFolder ?? Application.persistentDataPath;
        internal static string SlotName => ValidSlot(MainGame.Instance?.SaveSlotData?.slotName);
        private static string ValidSlot(string name) =>
            !string.IsNullOrEmpty(name) && name.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-') ? name : null;
        internal static string RulesPath(string slot, string extension) =>
            slot == null ? null : Path.Combine(SaveFolder, "GK2Coop", "world-rules", slot + extension);
        private static string SettingsPath => RulesPath(SlotName, ".txt");

        internal static void Install(Harmony harmony, ConfigFile config, ManualLogSource source)
        {
            log = source;
            defaults = new ConfigEntry<int>[Count];
            for (int i = 0; i < Count; i++)
            {
                Option option = (Option)i;
                defaults[i] = config.Bind("World defaults", option.ToString(), 0,
                    new ConfigDescription("0 uses the game's or co-op's default.", new AcceptableValueRange<int>(0, Limit(option))));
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
                case Option.MushroomDays: case Option.BerryDays: case Option.HerbDays:
                case Option.IronDays: case Option.TreeDays: case Option.StoneDays: case Option.ClayDays: return 30;
                case Option.Yield: case Option.CropSpeed: case Option.CraftSpeed: case Option.ManualSpeed: return 400;
                case Option.WorkEnergy: return 200;
                case Option.InventorySlots: return 80;
                case Option.SprintSpeed: return 300;
                default: return 2;
            }
        }

        private static void Load()
        {
            var loaded = MainGame.Instance?.GameSave;
            string slot = SlotName;
            if (loaded == null || loaded == world && local != null && loadedSlot == slot) return;
            world = loaded;
            loadedSlot = slot;
            local = defaults.Select(entry => entry.Value).ToArray();
            try
            {
                string path = SettingsPath;
                if (path == null || !File.Exists(path)) return;
                var parts = File.ReadAllText(path).Split(',');
                for (int i = 0; i < Math.Min(Count, parts.Length); i++)
                    if (int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n))
                        local[i] = Normalize((Option)i, n);
            }
            catch (Exception ex) { log.LogWarning("Could not load world settings: " + Plugin.Unwrap(ex).Message); }
        }

        internal static int Value(Option option, bool lobby = false)
        {
            if (lobby) return defaults?[(int)option].Value ?? 0;
            if (Hosting)
            {
                Load();
                return local?[(int)option] ?? 0;
            }
            return Online ? remote?[(int)option] ?? 0 : 0;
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
                WriteAtomic(path, string.Join(",", changed.Select(n => n.ToString(CultureInfo.InvariantCulture))));
                local = changed;
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not save world settings: " + Plugin.Unwrap(ex).Message);
                CoopStatus.Announce(L.T("Could not save world settings."), true);
                return false;
            }
            Broadcast();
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
                for (int i = 0; i < Count; i++) writer.WriteValueSafe(local[i]);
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
            return Mathf.Clamp(value, 0, Limit(option));
        }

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
            if (!Online || !__instance.IsAutoCraftable) return;
            if (__instance.CurrentCraftElement.ParamsData.craftParamsType == CraftParamsData.CraftParamsType.GardenGrowing)
                deltaTime *= Factor(Option.CropSpeed);
            else if (IsProductionRecipe(__instance))
                deltaTime *= Factor(Option.CraftSpeed);
        }

        private static void ManualWork(CraftComponent __instance, ref int deltaTicks)
        {
            if (Online && deltaTicks > 0 && __instance.IsManualActualCraftable && IsProductionRecipe(__instance))
                deltaTicks = Math.Max(1, Mathf.RoundToInt(deltaTicks * Factor(Option.ManualSpeed)));
        }

        private static bool IsProductionRecipe(CraftComponent component) =>
            component.CurrentCraftElement?.Def is CraftDef recipe &&
            !recipe.isStarCraft && !recipe.isAutopsyCraft && !recipe.isObjDestroyCraft &&
            string.IsNullOrEmpty(recipe.replaceWgoId) && recipe.outputItems?.HasOutputItems == true;
    }
}

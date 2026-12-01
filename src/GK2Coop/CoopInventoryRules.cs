using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static GK2Coop.CoopWorldSettings;

namespace GK2Coop
{
    internal static class CoopInventoryRules
    {
        internal const string Message = "GK2Coop.StackLimits.v1";
        internal const int DefaultSlots = 20;
        internal const int MaxStack = 9999;
        internal const string CapacityAdjustment = "gk2coop_inventory_delta";
        private static readonly Dictionary<string, (ItemDef definition, int native)> catalog =
            new Dictionary<string, (ItemDef, int)>(StringComparer.Ordinal);
        private static readonly HashSet<string> overridden = new HashSet<string>(StringComparer.Ordinal);
        private static GameBalance balance;
        private static ConfigEntry<string> defaultConfig;
        private static Dictionary<string, int> local, remote, defaults;
        private static GameSave world;
        private static string loadedSlot;
        private static bool stackEnabled;
        private static ManualLogSource log;

        internal static void Install(ConfigFile config, ManualLogSource source)
        {
            log = source;
            defaultConfig = config.Bind("World defaults", "ItemStackLimits", "",
                "Per-item stack limits for new worlds.");
            var stack = new Harmony(Plugin.Id + ".stack-limits");
            try
            {
                stack.Patch(AccessTools.Method(typeof(Item), nameof(Item.CanAddItemCount), new[] { typeof(Item), typeof(int) }),
                    postfix: new HarmonyMethod(typeof(CoopInventoryRules), nameof(ClampMerge)));
                stack.Patch(AccessTools.Method(typeof(Item), nameof(Item.CanAddItemCountToInventory),
                    new[] { typeof(ItemDef), typeof(int), typeof(bool), typeof(Item), typeof(bool) }),
                    transpiler: new HarmonyMethod(typeof(CoopInventoryRules), nameof(ClampFreeSpace)));
                stack.Patch(AccessTools.Method(typeof(Item), nameof(Item.AddItemToInventory),
                    new[] { typeof(Item), typeof(List<Item>).MakeByRefType(), typeof(Item), typeof(bool) }),
                    transpiler: new HarmonyMethod(typeof(CoopInventoryRules), nameof(PreserveItemIdentities)));
                stackEnabled = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Item stack limits unavailable: " + Plugin.Unwrap(ex).Message);
                try { stack.UnpatchSelf(); }
                catch (Exception cleanup) { log.LogWarning("Item stack patch cleanup: " + Plugin.Unwrap(cleanup).Message); }
            }
            try
            {
                new Harmony(Plugin.Id + ".sprint").Patch(AccessTools.Method(typeof(PlayerPhysicalBody), nameof(PlayerPhysicalBody.MoveByDirection)),
                    prefix: new HarmonyMethod(typeof(CoopInventoryRules), nameof(BeforeMove)),
                    finalizer: new HarmonyMethod(typeof(CoopInventoryRules), nameof(AfterMove)));
            }
            catch (Exception ex) { log.LogWarning("Shift to run unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static float sprintUntil;
        private static byte sprintPace;
        internal static byte LocalWalkPace => Time.unscaledTime < sprintUntil ? sprintPace : (byte)0;

        private static void BeforeMove(PlayerPhysicalBody __instance, ref float? __state)
        {
            ApplySprint(__instance, Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift), ref __state);
            if (__state.HasValue)
            {
                sprintPace = (byte)Mathf.Clamp(Mathf.RoundToInt((Value(Option.SprintSpeed) - 100) / 10f), 0, 20);
                sprintUntil = Time.unscaledTime + 0.12f;
            }
        }

        private static void ApplySprint(PlayerPhysicalBody body, bool held, ref float? original)
        {
            if (!held ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame || MainGame.PlayerController?.PhysicalBody != body ||
                CoopPauseEntry.IsOpen || CoopSceneShare.StoryOwnsScreen) return;
            int speed = Value(Option.SprintSpeed);
            if (speed <= 100) return;
            original = body.SpeedMultiplier;
            body.SpeedMultiplier *= speed / 100f;
        }

        private static void AfterMove(PlayerPhysicalBody __instance, float? __state)
        {
            if (__state.HasValue) __instance.SpeedMultiplier = __state.Value;
        }

        internal static void ApplySlots(PlayerData player)
        {
            var data = player?.Inventory?.Data;
            if (data == null) return;
            int requested = Value(Option.InventorySlots);
            int applied = (int)player.GetRes(CapacityAdjustment);
            if (requested == 0 && applied == 0) return;
            int baseline = data.InventorySize - applied;
            int next = Math.Max(data.InventoryFillSize, Math.Max(1, baseline + (requested == 0 ? 0 : requested - DefaultSlots)));
            if (next == data.InventorySize) return;
            data.InventorySize = next;
            player.SetRes(CapacityAdjustment, next - baseline);
        }

        internal static void Tick()
        {
            if (MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            ApplySlots(MainGame.PlayerData);
            if (!Hosting) return;
            Load();
            foreach (var body in CoopBodies.All())
                if (CoopDiagnostics.GetMember(body, "playerData") is PlayerData player &&
                    !ReferenceEquals(player, MainGame.PlayerData)) ApplySlots(player);
        }

        private static void LoadCatalog()
        {
            var current = GameBalance.Me;
            if (current?.itemDefs == null || current == balance) return;
            catalog.Clear();
            overridden.Clear();
            balance = current;
            foreach (ItemDef definition in current.itemDefs)
                if (!string.IsNullOrEmpty(definition?.id)) catalog[definition.id] = (definition, definition.stackCount);
            defaults = Parse(defaultConfig.Value);
        }

        internal static IEnumerable<ItemDef> Items()
        {
            LoadCatalog();
            return catalog.Values.Select(entry => entry.definition);
        }

        internal static int NativeStack(string id) =>
            catalog.TryGetValue(id, out var entry) ? Math.Max(1, entry.native) : 1;

        internal static bool CanEdit(string id) => stackEnabled && catalog.TryGetValue(id, out var entry) &&
            entry.native > 1 && !entry.definition.hasDurability && !entry.definition.isBag &&
            !entry.definition.isQuestItem && !entry.definition.isLinkedToWgo && entry.definition.itemSize != ItemSize.Big;

        private static bool IsOverride(string id, int amount) => CanEdit(id) && amount >= 1 && amount <= MaxStack;

        internal static int StackLimit(string id, bool lobby)
        {
            LoadCatalog();
            if (!lobby && Hosting) Load();
            var rules = lobby ? defaults : Hosting ? local : remote;
            return rules != null && rules.TryGetValue(id, out int limit) ? limit : NativeStack(id);
        }

        internal static bool SetStack(string id, int amount, bool lobby)
        {
            LoadCatalog();
            if ((!lobby && !Hosting) || !IsOverride(id, amount)) return false;
            if (!lobby) Load();
            var current = lobby ? defaults : local;
            if (current == null) return false;
            var updated = new Dictionary<string, int>(current, StringComparer.Ordinal);
            if (amount == NativeStack(id)) updated.Remove(id);
            else updated[id] = amount;
            string serialized = string.Join(";", updated.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture)));
            try
            {
                if (lobby)
                {
                    defaultConfig.Value = serialized;
                    defaults = updated;
                    return true;
                }
                string path = RulesPath(SlotName, ".stack-limits.txt");
                if (path == null) return false;
                WriteAtomic(path, serialized);
                local = updated;
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not save item limits: " + Plugin.Unwrap(ex).Message);
                CoopStatus.Announce(L.T("Could not save world settings."), true);
                return false;
            }
            ApplyDefinitions(local);
            foreach (ulong idToSend in CoopSession.MemberIds)
                if (idToSend != NetworkManager.Singleton.LocalClientId) SendTo(idToSend);
            return true;
        }

        private static Dictionary<string, int> Parse(string value)
        {
            var parsed = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (string pair in value.Split(';'))
            {
                int at = pair.IndexOf('=');
                if (at <= 0 || !int.TryParse(pair.Substring(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int amount)) continue;
                string id = pair.Substring(0, at);
                if (IsOverride(id, amount)) parsed[id] = amount;
            }
            return parsed;
        }

        private static void Load()
        {
            if (!stackEnabled) return;
            LoadCatalog();
            var save = MainGame.Instance?.GameSave;
            string slot = SlotName;
            if (save == null || defaults == null || save == world && slot == loadedSlot && local != null) return;
            world = save;
            loadedSlot = slot;
            local = defaults;
            try
            {
                string path = RulesPath(slot, ".stack-limits.txt");
                if (path != null && File.Exists(path)) local = Parse(File.ReadAllText(path));
            }
            catch (Exception ex) { log.LogWarning("Could not load item limits: " + Plugin.Unwrap(ex).Message); }
            ApplyDefinitions(local);
        }

        private static void ApplyDefinitions(Dictionary<string, int> limits)
        {
            foreach (string id in overridden)
            {
                var entry = catalog[id];
                entry.definition.stackCount = entry.native;
            }
            overridden.Clear();
            if (limits == null) return;
            foreach (var limit in limits)
            {
                catalog[limit.Key].definition.stackCount = limit.Value;
                overridden.Add(limit.Key);
            }
        }

        internal static void SendTo(ulong peer)
        {
            if (!Hosting) return;
            Load();
            var rules = local ?? defaults;
            using (var writer = new FastBufferWriter(4 + (rules?.Count ?? 0) * 132, Allocator.Temp))
            {
                writer.WriteValueSafe(rules?.Count ?? 0);
                if (rules != null)
                    foreach (var entry in rules)
                    {
                        writer.WriteValueSafe(new FixedString128Bytes(entry.Key));
                        writer.WriteValueSafe(entry.Value);
                    }
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!stackEnabled || net?.IsListening != true || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                LoadCatalog();
                reader.ReadValueSafe(out int count);
                if (count < 0 || count > catalog.Count) return;
                var rules = new Dictionary<string, int>(StringComparer.Ordinal);
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out FixedString128Bytes id);
                    reader.ReadValueSafe(out int amount);
                    string key = id.ToString();
                    if (!IsOverride(key, amount)) return;
                    rules[key] = amount;
                }
                remote = rules;
                ApplyDefinitions(remote);
            }
            catch (Exception ex) { log.LogWarning("Item stack limits: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            if (local != null || remote != null) ApplyDefinitions(null);
            local = remote = null;
            world = null;
            loadedSlot = null;
        }

        private static void ClampMerge(ref int __result) => __result = Math.Max(0, __result);

        // Large stacks from before a limit change keep their contents, and contribute zero free space.
        private static IEnumerable<CodeInstruction> ClampFreeSpace(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var count = AccessTools.PropertyGetter(typeof(Item), nameof(Item.Count));
            int subtract = code.FindIndex(i => i.Calls(count));
            if (subtract < 0 || code[subtract + 1].opcode != OpCodes.Sub)
                throw new InvalidOperationException("Could not locate native free stack space.");
            code.Insert(subtract + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CoopInventoryRules), nameof(NonNegative))));
            return code;
        }

        private static int NonNegative(int amount) => Math.Max(0, amount);

        // Stackable materials capped at one still have to split with a fresh identity.
        private static IEnumerable<CodeInstruction> PreserveItemIdentities(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int stack = code.FindIndex(i => i.LoadsField(AccessTools.Field(typeof(ItemDef), nameof(ItemDef.stackCount))));
            if (stack < 0 || code[stack + 3].opcode != OpCodes.Ldc_I4_1)
                throw new InvalidOperationException("Could not locate native single-item insertion.");
            code[stack + 3].opcode = OpCodes.Ldarg_1;
            code.Insert(stack + 4, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CoopInventoryRules), nameof(SingleItemBranch))));
            return code;
        }

        private static int SingleItemBranch(Item source) =>
            catalog.TryGetValue(source.id, out var entry) && entry.native > 1 ? 0 : 1;
    }
}

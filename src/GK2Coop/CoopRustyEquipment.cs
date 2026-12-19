using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;

namespace GK2Coop
{
    internal static class CoopRustyEquipment
    {
        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            try
            {
                var handler = typeof(PlayerInventoryUIItemOpHandler);
                var check = new HarmonyMethod(typeof(CoopRustyEquipment), nameof(UseInventoryProtectionCheck));
                harmony.Patch(AccessTools.Method(handler, nameof(PlayerInventoryUIItemOpHandler.OnPlayerInvItemPressed2)), transpiler: check);
                harmony.Patch(AccessTools.Method(handler, "TryDestroyItem"), transpiler: check);
            }
            catch (Exception ex) { log.LogWarning("Rusty equipment disposal unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static IEnumerable<CodeInstruction> UseInventoryProtectionCheck(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.PropertyGetter(typeof(ItemDef), nameof(ItemDef.CanNotBeDestroyed));
            int index = code.FindIndex(instruction => instruction.Calls(original));
            if (index < 0) throw new InvalidOperationException("Could not find the native Destroy item check.");

            // Replace only the two checks used by the player's Destroy command. Item definitions
            // keep their native protection when trading, gifting, or handling quest equipment.
            code[index].opcode = OpCodes.Ldarg_0;
            code[index].operand = null;
            code.Insert(index + 1, new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(PlayerInventoryUIItemOpHandler), "playerData")));
            code.Insert(index + 2, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CoopRustyEquipment), nameof(IsProtected))));
            return code;
        }

        private static bool IsProtected(ItemDef definition, PlayerData player)
        {
            if (!definition.CanNotBeDestroyed) return false;
            if (definition.isQuestItem || definition.id is not ("axe_0" or "armor_0" or "pickaxe_0" or "hammer_0" or "shovel_0" or "sword_0"))
                return true;

            // Keep at least one usable item type available for tool and story interactions.
            return CountGear(player?.inventory?.Data, definition.type) +
                   CountGear(player?.toolBeltInventory?.Data, definition.type) < 2;
        }

        private static int CountGear(Item container, ItemType type)
        {
            if (container?.Inventory == null) return 0;
            int count = 0;
            foreach (var item in container.Inventory)
            {
                if (item == null || item.IsEmpty) continue;
                if (item.IsBag) count += CountGear(item, type);
                else if (item.Definition?.type == type && item.Definition.CanItemBeEquipped()) count += item.Count;
                if (count >= 2) return count;
            }
            return count;
        }
    }
}

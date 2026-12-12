using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Logging;
using GK2.FlowCanvasNodes;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>Only the host runs native scheduled deliveries to the shared morgue.</summary>
    internal static class CoopScheduledDeliveries
    {
        private static int regularDeliveryDay = -1;

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(GameLogicData), nameof(GameLogicData.TryExecute)),
                    transpiler: new HarmonyMethod(typeof(CoopScheduledDeliveries), nameof(GateDeliveryCondition)));
                harmony.Patch(AccessTools.Method(typeof(Flow_GetCorpseDropAmount), "GetAmount"),
                    postfix: new HarmonyMethod(typeof(CoopScheduledDeliveries), nameof(ExtraCorpses)));
            }
            catch (Exception ex) { log.LogWarning("Scheduled delivery authority unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static IEnumerable<CodeInstruction> GateDeliveryCondition(IEnumerable<CodeInstruction> instructions)
        {
            var native = AccessTools.Method(typeof(LazyExpression), nameof(LazyExpression.EvaluateChance));
            var gate = AccessTools.Method(typeof(CoopScheduledDeliveries), nameof(EvaluateDeliveryCondition));
            bool found = false;
            foreach (CodeInstruction instruction in instructions)
            {
                if (!instruction.Calls(native))
                {
                    yield return instruction;
                    continue;
                }
                // The game consumes the fire slot and advances the next due time before
                // checking its condition. Keep both steps on guests as well as the host.
                found = true;
                yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                yield return new CodeInstruction(OpCodes.Call, gate);
            }
            if (!found) throw new InvalidOperationException("Native delivery condition call was not found.");
        }

        private static bool EvaluateDeliveryCondition(LazyExpression condition, GameLogicData logic)
        {
            // These native schedules cover regular deliveries and the Nun's replacement
            // during the strike. Each can create an item and change global quest state.
            bool deliversCorpse = logic.id == "donkey" || logic.id == "nun_body_drop";
            bool accepted = (!deliversCorpse || !CoopPartyRules.IsJoiner) && condition.EvaluateChance();
            if (accepted && logic.id == "donkey" && CoopWorldSettings.Hosting)
                regularDeliveryDay = MainGame.Instance.GameSave.environmentData.Day;
            return accepted;
        }

        private static void ExtraCorpses(ref int __result)
        {
            if (!CoopWorldSettings.Hosting || CoopWorldSettings.Value(CoopWorldSettings.Option.CrewMorgue) == 0) return;
            var save = MainGame.Instance?.GameSave;
            if (save == null || save.environmentData.Day != regularDeliveryDay ||
                !save.questSystemData.questCollection.questsCache.TryGetValue("21_base_donkey_complete", out var intro) ||
                intro.status != QuestStatus.Completed) return;
            int extra = CoopSession.PlayingIds.Length - 1;
            if (extra <= 0) return;
            var morgue = MainGame.WorldData.GetWorldZoneDataById("morgue");
            if (morgue == null) return;
            int space = (int)morgue.GetTotalQuality() - MainGame.PlayerData.GetResInt("cur_bodies_count");
            __result = Math.Max(__result, Math.Min(space, __result + extra));
        }

        internal static void Reset() => regularDeliveryDay = -1;
    }
}

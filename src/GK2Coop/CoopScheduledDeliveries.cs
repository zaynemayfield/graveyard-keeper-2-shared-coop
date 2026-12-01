using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>Only the host runs native scheduled deliveries to the shared morgue.</summary>
    internal static class CoopScheduledDeliveries
    {
        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(GameLogicData), nameof(GameLogicData.TryExecute)),
                    transpiler: new HarmonyMethod(typeof(CoopScheduledDeliveries), nameof(GateDeliveryCondition)));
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
            return (!deliversCorpse || !CoopPartyRules.IsJoiner) && condition.EvaluateChance();
        }
    }
}

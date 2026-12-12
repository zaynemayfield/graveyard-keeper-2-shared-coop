using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Gives a replaced world object the same id on every machine.
    ///
    /// When a craft or a death turns one object into another — a finished crop, a tree into a
    /// stump, a broken thing into a repaired one — the game calls <c>WorldData.ReplaceWgoData</c>,
    /// which builds the new object with <c>new WgoData(...)</c> and therefore a fresh random id.
    /// Each machine that performs the replacement invents a different id for the same object, and
    /// every later sync that names objects by id (deaths, drops, containers, stations) no longer
    /// finds it. Measured with the garden beds of the day-18 save
    /// (<c>artifacts/garden-local-0.28.0</c>).
    ///
    /// The replacement's id is instead derived from the replaced object's id and the new object
    /// type, so both machines arrive at the same id whenever they perform the same replacement.
    /// Authored world-object events can also replace a prop by spawning its successor and
    /// destroying the original. Use the same identity when that event spawns a tagged successor
    /// at the original prop's position.
    /// Assign it before the constructor registers navigation holes or other state under that id.
    /// Tagged objects spawned by authored quest effects also get the same id on both peers.
    /// Active only while a co-op session is running.
    /// </summary>
    internal static class CoopStableIds
    {
        private static ManualLogSource log;
        private static (string Definition, SGuid Id) pending;
        private static WgoData replacementEventSource;
        private static (WgoData Origin, string Definition) conveyorRepair;
        private static (string Quest, string Effect) questSpawnSource;
        private sealed class TownRepair
        {
            internal WgoData Sign;
            internal int Structures;
        }
        private static TownRepair townRepair;
        private static SGuid pendingTownStructure;
        private static FieldInfo uniqueIdField;
        private static int assigned;
        private static int logsLeft = 5;

        internal static bool Enabled { get; set; } = true;

        internal static void AddCheckpointActor(WorldData world, string definition, Vector3 position, string scene)
        {
            var previous = pending;
            var id = new SGuid(DeriveKey("GK2Coop.intro-checkpoint|" + scene + "|" + definition));
            pending = (definition, id);
            try { world.AddWgoData(definition, position, scene, definition, out _); }
            finally { pending = previous; }
        }

        internal static WgoData AddStoryHarvest(string definition, string scene, Vector3 position)
        {
            var world = MainGame.WorldData;
            var id = StoryHarvestId(definition, scene, position);
            var existing = world.GetWgoData(id);
            if (existing != null) return existing;
            if (CoopWorldSync.WasDestroyed(id.Id)) return null;
            var previous = pending;
            pending = (definition, id);
            try
            {
                world.AddWgoData(definition, position, scene, string.Empty, out WgoData data, true);
                return data;
            }
            finally { pending = previous; }
        }

        internal static bool IsStoryHarvestDefinition(WGODef definition) => CoopHarvestWork.IsHarvestDefinition(definition) &&
            definition.interactionType == WGODef.InteractionType.Work && !definition.reviveOnDie;

        internal static bool IsStoryHarvest(WgoData data) => data != null && !data.isTempObject &&
            string.IsNullOrEmpty(data.CustomTag) && IsStoryHarvestDefinition(data.Definition) &&
            data.UniqueId.Equals(StoryHarvestId(data.id, data.WorldId, data.Position));

        private static SGuid StoryHarvestId(string definition, string scene, Vector3 position) => new SGuid(DeriveKey(
            FormattableString.Invariant($"GK2Coop.story-harvest|{scene}|{definition}|{position.x:R}|{position.y:R}|{position.z:R}")));

        internal static string Describe()
        {
            return $"stable ids: assigned={assigned}";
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
                uniqueIdField = AccessTools.Field(typeof(WgoData), "uniqueId");
                MethodInfo replace = AccessTools.Method(typeof(WorldData), nameof(WorldData.ReplaceWgoData), new[] { typeof(WgoData), typeof(string) });
                // The constructor every other one ends in, which makes the random id: game 1.010
                // added isTempObject to it; up to 1.007 it had four parameters.
                ConstructorInfo ctor = AccessTools.Constructor(typeof(WgoData), new[] { typeof(string), typeof(Vector3), typeof(string), typeof(string), typeof(bool) })
                    ?? AccessTools.Constructor(typeof(WgoData), new[] { typeof(string), typeof(Vector3), typeof(string), typeof(string) });
                if (replace == null || ctor == null || uniqueIdField?.FieldType != typeof(SGuid))
                {
                    log.LogWarning("Stable ids: WorldData.ReplaceWgoData or the WgoData constructor not found; replaced objects keep random ids.");
                    Enabled = false;
                    return;
                }
                harmony.Patch(ctor,
                    transpiler: new HarmonyMethod(typeof(CoopStableIds), nameof(SetConstructionId)));
                harmony.Patch(replace,
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(ReplacePrefix)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(ReplaceFinalizer)));
                harmony.Patch(AccessTools.Method(typeof(MilitaryBaseData), nameof(MilitaryBaseData.RemoveFightBuilding)),
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(ReturnFightBuildingPrefix)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(ReplaceFinalizer)));
                harmony.Patch(AccessTools.Method(typeof(WgoDataScriptsManager), nameof(WgoDataScriptsManager.FireEvent)),
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(BeginReplacementEvent)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(EndReplacementEvent)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.EvaluateOnCraftEndExpressions)),
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(BeginConveyorRepair)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(EndConveyorRepair)));
                harmony.Patch(AccessTools.Method(typeof(WorldData), nameof(WorldData.AddWgoData), new[]
                    { typeof(string), typeof(Vector3), typeof(string), typeof(string), typeof(WgoData).MakeByRefType(), typeof(bool) }),
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(SpawnReplacementPrefix)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(ReplaceFinalizer)));
                foreach (string effect in new[] { nameof(QuestData.Start), nameof(QuestData.FailedStart), nameof(QuestData.Complete) })
                {
                    harmony.Patch(AccessTools.Method(typeof(QuestData), effect),
                        prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(BeginQuestEffect)),
                        finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(EndQuestEffect)));
                }
                log.LogInfo("Stable ids: replaced world objects and tagged quest spawns get the same id on every machine.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Stable ids disabled: " + ex.Message);
            }
            if (!Enabled) return;
            try
            {
                var addStructure = AccessTools.Method(typeof(WorldData), nameof(WorldData.AddWsoData),
                    new[] { typeof(string), typeof(Vector3), typeof(string), typeof(WsoData).MakeByRefType() });
                var structureConstructor = AccessTools.Constructor(typeof(WsoData),
                    new[] { typeof(WSODef), typeof(SGuid), typeof(Vector3), typeof(string) });
                harmony.Patch(structureConstructor,
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(UseTownStructureId)));
                harmony.Patch(addStructure,
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(PrepareTownStructure)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(FinishTownStructure)));
                harmony.Patch(AccessTools.Method(typeof(TownClusterRepairWgoComponent), nameof(TownClusterRepairWgoComponent.DoRepairLogic)),
                    prefix: new HarmonyMethod(typeof(CoopStableIds), nameof(BeginTownRepair)),
                    finalizer: new HarmonyMethod(typeof(CoopStableIds), nameof(EndTownRepair)));
            }
            catch (Exception ex) { log.LogWarning("Town repair stable ids unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static void BeginTownRepair(TownClusterRepairWgoComponent __instance, out TownRepair __state)
        {
            __state = townRepair;
            var source = LazyExpressionEvaluationScope.WgoData;
            townRepair = NetworkManager.Singleton?.IsListening == true && Enabled &&
                source?.TownClusterRepairWgoComponent == __instance && !string.IsNullOrEmpty(source.UniqueId?.Id)
                ? new TownRepair { Sign = source } : null;
        }

        private static Exception EndTownRepair(Exception __exception, TownRepair __state)
        {
            townRepair = __state;
            return __exception;
        }

        private static bool PrepareTownStructure(WorldData __instance, string defId, ref string gameSceneId,
            ref WsoData wsoData, ref bool __result, out SGuid __state)
        {
            __state = pendingTownStructure;
            pendingTownStructure = null;
            var repair = townRepair;
            if (repair == null) return true;

            // Peers can complete the handoff in different rooms. The sign owns the repaired lot.
            gameSceneId = repair.Sign.WorldId;
            var id = new SGuid(DeriveKey($"GK2Coop.town|{repair.Sign.UniqueId.Id}|structure|{repair.Structures++}|{defId}"));
            wsoData = __instance.GetWsoData(id);
            if (wsoData != null)
            {
                __result = true;
                return false;
            }
            pendingTownStructure = id;
            return true;
        }

        private static void UseTownStructureId(ref SGuid newUniqueId)
        {
            if (pendingTownStructure == null) return;
            newUniqueId = pendingTownStructure;
            pendingTownStructure = null;
        }

        private static Exception FinishTownStructure(Exception __exception, SGuid __state)
        {
            pendingTownStructure = __state;
            return __exception;
        }

        private static void ReplacePrefix(WgoData wgoData, string newWgoId, out (string Definition, SGuid Id) __state)
        {
            __state = pending;
            pending = default;
            if (!Enabled || NetworkManager.Singleton?.IsListening != true ||
                string.IsNullOrEmpty(wgoData?.UniqueId?.Id)) return;
            pending = (newWgoId, new SGuid(Derive(wgoData.UniqueId.Id, newWgoId)));
        }

        private static Exception ReplaceFinalizer(Exception __exception, (string Definition, SGuid Id) __state)
        {
            pending = __state;
            return __exception;
        }

        private static void ReturnFightBuildingPrefix(WgoData building, out (string Definition, SGuid Id) __state)
        {
            // Each player runs native arena cleanup. The replacement in barracks stock
            // must keep a common identity for later placement, removal and save updates.
            ReplacePrefix(building, building?.id?.Replace("_fight", "_pre"), out __state);
        }

        private static void BeginReplacementEvent(WgoData wgoData, string eventName, out WgoData __state)
        {
            __state = replacementEventSource;
            replacementEventSource = eventName == "replace" ? wgoData : null;
        }

        private static Exception EndReplacementEvent(Exception __exception, WgoData __state)
        {
            replacementEventSource = __state;
            return __exception;
        }

        private static void BeginConveyorRepair(WgoData __instance, List<LazyExpression> onCraftEndExpressions,
            out (WgoData Origin, string Definition) __state)
        {
            __state = conveyorRepair;
            conveyorRepair = default;
            if (Enabled && NetworkManager.Singleton?.IsListening == true &&
                CoopCraftEndSync.ConveyorReplacement(onCraftEndExpressions, out string definition) != null)
                conveyorRepair = (__instance, definition);
        }

        private static Exception EndConveyorRepair(Exception __exception, (WgoData Origin, string Definition) __state)
        {
            conveyorRepair = __state;
            return __exception;
        }

        private static void BeginQuestEffect(QuestData __instance, MethodBase __originalMethod,
            out (string Quest, string Effect) __state)
        {
            __state = questSpawnSource;
            questSpawnSource = (__instance.id, __originalMethod.Name);
        }

        private static Exception EndQuestEffect(Exception __exception, (string Quest, string Effect) __state)
        {
            questSpawnSource = __state;
            return __exception;
        }

        private static bool SpawnReplacementPrefix(WorldData __instance, string wgoId, Vector3 position,
            string gameSceneId, string customTag, ref WgoData wgoData, ref bool __result,
            out (string Definition, SGuid Id) __state)
        {
            __state = pending;
            if (!Enabled || NetworkManager.Singleton?.IsListening != true) return true;

            var (repairOrigin, repairDefinition) = conveyorRepair;
            if (repairOrigin != null && wgoId == repairDefinition && gameSceneId == repairOrigin.WorldId &&
                string.IsNullOrEmpty(customTag) && position == repairOrigin.Position)
            {
                // Native repair adds the successor before it removes the source. A distinct,
                // derived identity keeps both registrations valid during that operation.
                ReplacePrefix(repairOrigin, wgoId, out __state);
                return true;
            }
            if (string.IsNullOrEmpty(customTag)) return true;

            var origin = replacementEventSource;
            if (origin != null && wgoId != origin.id && gameSceneId == origin.WorldId &&
                (position - origin.Position).sqrMagnitude <= 0.0625f)
            {
                ReplacePrefix(origin, wgoId, out __state);
                return true;
            }

            var (quest, effect) = questSpawnSource;
            if (string.IsNullOrEmpty(quest)) return true;

            string key = FormattableString.Invariant(
                $"GK2Coop.quest-spawn|{quest}|{effect}|{gameSceneId}|{customTag}|{wgoId}|{position.x:R}|{position.y:R}|{position.z:R}");
            var id = new SGuid(DeriveKey(key));
            var existing = __instance.GetWgoData(id);
            if (existing != null)
            {
                wgoData = existing;
                __result = true;
                return false;
            }

            pending = (wgoId, id);
            return true;
        }

        private static IEnumerable<CodeInstruction> SetConstructionId(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            // The field initializer may also write the id. Replace the final constructor assignment.
            int assignment = code.FindLastIndex(instruction => instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, uniqueIdField));
            if (assignment < 0) throw new InvalidOperationException("The WgoData constructor does not assign an id.");
            var loadDefinition = new CodeInstruction(OpCodes.Ldarg_1);
            loadDefinition.labels.AddRange(code[assignment].labels);
            code[assignment].labels.Clear();
            code.Insert(assignment, loadDefinition);
            code.Insert(assignment + 1, new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(CoopStableIds), nameof(ReplacementId))));
            return code;
        }

        private static SGuid ReplacementId(SGuid defaultId, string definition)
        {
            var id = pending.Id;
            if (id == null || pending.Definition != definition) return defaultId;
            pending = default;
            assigned++;
            if (logsLeft > 0)
            {
                logsLeft--;
                log.LogInfo("Stable ids: " + definition + " got world id " + id.Id + ".");
            }
            return id;
        }

        /// <summary>A name-based GUID: the same replaced object and new type always give the same id.</summary>
        internal static Guid Derive(string oldId, string newWgoId)
        {
            return DeriveKey("GK2Coop.replace|" + oldId + "|" + newWgoId);
        }

        private static Guid DeriveKey(string key)
        {
            using (MD5 md5 = MD5.Create())
            {
                byte[] hash = md5.ComputeHash(Encoding.UTF8.GetBytes(key));
                // RFC 4122 version 3 and variant bits, so it reads as an ordinary GUID.
                hash[6] = (byte)((hash[6] & 0x0F) | 0x30);
                hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
                return new Guid(hash);
            }
        }
    }
}

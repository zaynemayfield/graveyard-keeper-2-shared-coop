using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Makes crafting stations shared: the workbenches, anvils, ovens and kilns that open the
    /// game's craft window (<c>WGODef.InteractionType.Craft</c>).
    ///
    /// Before this, a joiner's craft existed on the joiner's machine only: queued there, advanced
    /// there, finished there. The host's station stayed idle (measured in
    /// <c>artifacts/craft-experiment-0.26.0</c>). Replicating the button press would not have
    /// fixed it: a craft takes its ingredients from the station, from every chest in the zone and
    /// from the local player, so two machines each running the craft would each consume.
    ///
    /// So the host is the only machine that runs these stations:
    /// <list type="bullet">
    /// <item>A joiner never changes such a station's queue itself. Adding, removing and cancelling
    /// become requests to the host, sent after a fresh upload of the joiner's inventory.</item>
    /// <item>The host queues the craft and remembers who ordered it. When the craft starts, the
    /// ingredients are taken as that player — their inventory, standing at that station — and the
    /// player is told exactly what to remove on their side.</item>
    /// <item>A joiner does not advance these stations; once a second the host sends every station
    /// whose state changed, serialized by the game's own <c>LazySerializer</c>, and the joiner
    /// loads it into its copy.</item>
    /// </list>
    /// Out of scope for now: instant crafts (<c>skipQueue</c>), gardens, graves, town repairs and
    /// other interaction types, which keep their previous behaviour.
    /// </summary>
    internal static class CoopCraftSync
    {
        internal const string RequestMessage = "GK2Coop.CraftRequest.v3";
        internal const string StateMessage = "GK2Coop.CraftState.v2";
        internal const string InventoryMessage = "GK2Coop.CraftInventory.v1";
        internal const string TakeMessage = "GK2Coop.CraftInventoryTake.v1";
        internal const string TakeResultMessage = "GK2Coop.CraftInventoryTakeResult.v1";
        internal const string ConsumeMessage = "GK2Coop.CraftConsume.v1";

        private enum Op
        {
            Add = 0,
            Remove = 1,
            Cancel = 2,
            Work = 3,
            Start = 4,
            CollectAuto = 5,
            MixAlchemy = 6,
            CollectWell = 7,
            StartQueuedAuto = 8
        }

        private sealed class Owner
        {
            internal ulong ClientId;
        }

        private struct ManualWork
        {
            internal CoopCrewAchievements.WorkAttempt Contribution;
            internal int Before;
            internal CraftElementBase Element;
            internal ulong Worker;
        }

        private static (WgoData Site, ulong Player) outputActor;

        private struct CraftRewardScope
        {
            internal (WgoData Source, ulong Player) Drops;
            internal (WgoData Site, ulong Player) Actor;
        }

        private static ManualLogSource log;
        private static bool applying;
        private static bool reentrant;
        private static float nextBroadcast;
        private static float nextWorkUpload;
        private static readonly Dictionary<string, byte[]> lastSent = new Dictionary<string, byte[]>();
        private static readonly Dictionary<string, byte[]> lastInventorySent = new Dictionary<string, byte[]>();
        private static readonly ConditionalWeakTable<object, Owner> owners = new ConditionalWeakTable<object, Owner>();
        private static readonly ConditionalWeakTable<CraftElementBase, Owner> finishers = new ConditionalWeakTable<CraftElementBase, Owner>();
        private static MethodInfo removeRequirements;
        private static Owner startingOwner;
        private static bool localPlayerWorking;
        private static int ingredientLogsLeft = 20;
        private static int requestsSent;
        private static int requestsApplied;
        private static int statesApplied;
        private static int consumedForClients;

        internal static bool Enabled { get; set; } = true;

        internal static string Describe()
        {
            return $"craft sync: requests sent={requestsSent}, applied={requestsApplied}, states applied={statesApplied}, remote ingredient takes={consumedForClients}";
        }

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static void Install(Harmony harmony)
        {
            try
            {
                Type component = Plugin.FindGameType("CraftComponent");
                Type elementBase = Plugin.FindGameType("CraftElementBase");
                if (component == null || elementBase == null)
                {
                    log.LogWarning("Craft sync: CraftComponent not found; stations stay local.");
                    Enabled = false;
                    return;
                }
                Patch(harmony, AccessTools.Method(component, "AddToQueue"), nameof(AddToQueuePrefix));
                harmony.Patch(AccessTools.Method(component, "AddToQueue"),
                    postfix: new HarmonyMethod(typeof(CoopCraftSync), nameof(ContributionQueued)));
                Patch(harmony, AccessTools.Method(component, "TryStartCraft"), nameof(TryStartPrefix));
                Patch(harmony, AccessTools.Method(component, nameof(CraftComponent.TryStartCurCraft)), nameof(StartQueuedAutoPrefix));
                Patch(harmony, AccessTools.Method(typeof(UIAlchemyWindow), "OnStartMix"), nameof(MixAlchemyPrefix));
                Patch(harmony, AccessTools.Method(component, "RemoveFromQueue"), nameof(RemoveFromQueuePrefix));
                harmony.Patch(AccessTools.Method(component, "Cancel"),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync), nameof(CancelPrefix)),
                    postfix: new HarmonyMethod(typeof(CoopCrewAchievements), nameof(CoopCrewAchievements.NoteCraftCanceled)));
                Patch(harmony, AccessTools.Method(component, "Update", new[] { typeof(float) }), nameof(SimulationPrefix));
                harmony.Patch(AccessTools.Method(component, "UpdateManual", new[] { typeof(int) }),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync), nameof(UpdateManualPrefix)),
                    finalizer: new HarmonyMethod(typeof(CoopCraftSync), nameof(UpdateManualFinalizer)));
                Patch(harmony, AccessTools.Method(component, "TryContinueFromQueue"), nameof(TryContinuePrefix));
                harmony.Patch(AccessTools.Method(typeof(CraftInteractionHandler), nameof(CraftInteractionHandler.Interact2)),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync), nameof(CollectAutoPrefix)),
                    finalizer: new HarmonyMethod(typeof(CoopCraftSync), nameof(EndCraftRewards)));
                harmony.Patch(AccessTools.Method(component, "Finish"),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync), nameof(BeginManualCraftRewards)),
                    finalizer: new HarmonyMethod(typeof(CoopCraftSync), nameof(EndCraftRewards)));
                harmony.Patch(AccessTools.Method(component, nameof(CraftComponent.ProcessInstantCraft)),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync), nameof(BeginInstantCraftRewards)),
                    finalizer: new HarmonyMethod(typeof(CoopCraftSync), nameof(EndCraftRewards)));
                harmony.Patch(AccessTools.Method(typeof(WellUpgradeInteractionHandler), nameof(WellUpgradeInteractionHandler.Interact)),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync), nameof(CollectWellPrefix)),
                    postfix: new HarmonyMethod(typeof(CoopCraftSync), nameof(CollectWellFinished)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.OnCraftEnd)),
                    postfix: new HarmonyMethod(typeof(CoopCraftSync), nameof(WellCraftFinished)));
                Patch(harmony, AccessTools.Method(elementBase, nameof(CraftElementBase.TryMergeWith)), nameof(MergeSameOwnerPrefix));
                Patch(harmony, AccessTools.Method(component, nameof(CraftComponent.GetStartCraftStatus)), nameof(OwnerStartStatusPrefix));
                MethodInfo take = Plugin.FindGameType("Inventory").GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .FirstOrDefault(m => m.Name == "RemoveItemById" && m.GetParameters().Length == 5);
                if (take == null) throw new MissingMethodException("Inventory", "RemoveItemById");
                harmony.Patch(take, postfix: new HarmonyMethod(typeof(CoopCraftSync).GetMethod(nameof(InventoryTakePostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                // Start clones the queued element and takes ingredients for the clone, so the owner is
                // carried across the call rather than looked up on the clone.
                harmony.Patch(AccessTools.Method(component, "Start", new[] { elementBase }),
                    prefix: new HarmonyMethod(typeof(CoopCraftSync).GetMethod(nameof(StartPrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(CoopCraftSync), nameof(ContributionStarted)),
                    finalizer: new HarmonyMethod(typeof(CoopCraftSync).GetMethod(nameof(StartFinalizer), BindingFlags.Static | BindingFlags.NonPublic)));
                MethodInfo playerUseTool = AccessTools.Method(Plugin.FindGameType("PlayerCraftActivity"), "UseTool");
                if (playerUseTool != null)
                {
                    harmony.Patch(playerUseTool,
                        prefix: new HarmonyMethod(typeof(CoopCraftSync).GetMethod(nameof(PlayerWorkPrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                        finalizer: new HarmonyMethod(typeof(CoopCraftSync).GetMethod(nameof(PlayerWorkFinalizer), BindingFlags.Static | BindingFlags.NonPublic)));
                }
                removeRequirements = AccessTools.Method(component, "RemoveRequirements", new[] { elementBase });
                Patch(harmony, removeRequirements, nameof(RemoveRequirementsPrefix));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.GetCraftableMultiInventory)),
                    postfix: new HarmonyMethod(typeof(CoopCraftSync), nameof(IncludeRemoteCraftInventory)));
                Patch(harmony, AccessTools.Method(typeof(ParentWorkStatusCondition), "IsInWork"), nameof(CheckParentWorkView));
                log.LogInfo("Craft sync: crafting stations are run by the host and mirrored to joiners.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Craft sync disabled: " + ex.Message);
            }
        }

        private static void Patch(Harmony harmony, MethodInfo target, string prefix)
        {
            if (target == null)
            {
                throw new MissingMethodException("CraftComponent", prefix);
            }
            harmony.Patch(target, prefix: new HarmonyMethod(typeof(CoopCraftSync).GetMethod(prefix, BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static bool CheckParentWorkView(WgoData wgoData, ref bool __result)
        {
            if (NetworkManager.Singleton?.IsListening != true || !(wgoData?.Worker is PlayerController player) ||
                player.PlayerWorkComponent == null) return true;
            // Extension visuals can update before a player has selected a work target.
            // In that interval the parent craft can run, while the extension is idle.
            var work = player.PlayerWorkComponent;
            if (work.Wgo != null && work.ToolComponent != null) return true;
            __result = false;
            return false;
        }

        // ------------------------------------------------------------------ which stations

        private static bool IsClient()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            return netcode != null && netcode.IsConnectedClient && !netcode.IsHost;
        }

        private static bool IsHostWithClients()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            return netcode != null && netcode.IsHost && netcode.IsListening && netcode.ConnectedClientsIds.Count > 1;
        }

        private sealed class Classification
        {
            internal bool Shared;
            internal float Until;
        }

        private static readonly ConditionalWeakTable<object, Classification> classified = new ConditionalWeakTable<object, Classification>();

        /// <summary>
        /// A station that opens the craft window and is not being dismantled right now. Asked on
        /// every craft update on a joiner, so the answer is kept for a few seconds per station.
        /// </summary>
        private static bool IsSharedStation(object component, out object wgoData, bool refresh = false)
        {
            wgoData = CoopDiagnostics.GetMember(component, "CraftableObject");
            Classification cached = classified.GetOrCreateValue(component);
            if (!refresh && Time.unscaledTime < cached.Until)
            {
                return cached.Shared;
            }
            cached.Shared = Classify(component, wgoData);
            cached.Until = Time.unscaledTime + 3f;
            return cached.Shared;
        }

        private static bool Classify(object component, object wgoData)
        {
            if (wgoData == null || !Plugin.FindGameType("WgoData").IsInstanceOfType(wgoData))
            {
                return false;
            }
            object definition = CoopDiagnostics.GetMember(wgoData, "Definition");
            if (IsAlchemy(wgoData as WgoData)) return true;
            if (definition == null || Convert.ToString(CoopDiagnostics.GetMember(definition, "interactionType")) != "Craft")
            {
                return false;
            }
            if (!Convert.ToBoolean(CoopDiagnostics.GetMember(component, "HasCraftsByBalance")))
            {
                return false;
            }
            // Production stations use the shared queue. Repairs and scripted changes have
            // their own completion paths.
            bool makesItems = false;
            if (CoopDiagnostics.GetMember(component, "AvailableCrafts") is System.Collections.IEnumerable recipes)
            {
                foreach (object recipe in recipes)
                {
                    if (!(recipe is CraftDef craft) || craft.GetType() != typeof(CraftDef) ||
                        !string.IsNullOrEmpty(craft.replaceWgoId) || craft.isObjDestroyCraft)
                    {
                        return false;
                    }
                    // Fuel and flask recipes put their output directly into a shared reservoir.
                    // They still have one timed job for the party to see and collect.
                    bool producesStock = craft.isFuelCraft && craft.addItemsToWgoOnFinish?.HasOutputItems == true;
                    makesItems |= craft.outputItems?.HasOutputItems == true || producesStock;
                }
            }
            object current = CoopDiagnostics.GetMember(component, "CurrentCraftElement");
            object currentDef = current == null ? null : CoopDiagnostics.GetMember(current, "Def");
            // A one-time action can produce only a quest event. Its presence in the ordinary
            // workbench menu does not make the rest of that station a local-only interaction.
            return makesItems && (currentDef == null || !Convert.ToBoolean(CoopDiagnostics.GetMember(currentDef, "isObjDestroyCraft")));
        }

        /// <summary>For diagnostics and tests: whether the host runs this station for everyone.</summary>
        internal static bool IsShared(object component)
        {
            return Enabled && component != null && IsSharedStation(component, out _);
        }

        private static bool IsWorldRecipe(CraftDefBase recipe) =>
            recipe is CraftDef craft && !craft.isAuto && !craft.isStarCraft && !craft.isAutopsyCraft &&
            !craft.skipQueue && !craft.isObjDestroyCraft &&
            (craft.needItems.Count == 0 || !string.IsNullOrEmpty(craft.replaceWgoId) ||
                CoopCraftEndSync.ConveyorReplacement(craft.onCraftEndExpressions, out _) != null ||
                CoopCraftEndSync.IsWorldEventRepair(craft));

        private static bool IsWorldJob(CraftComponent component, WgoData wgo)
        {
            if (CoopGraveSync.IsGrave(wgo) || CoopContainerSync.Enabled &&
                (CoopBodySync.IsBodyTable(wgo) || CoopBodySync.IsCrematorium(wgo))) return true;
            if (IsGardenWell(wgo) || CoopZombieSync.IsDedicatedWorkStation(wgo)) return true;
            // Repairs and blockages use normal recipes. Specialized windows can carry
            // parameters such as organ choice, individual ingredients or minigame state.
            var kind = wgo?.Definition.interactionType;
            if ((kind != WGODef.InteractionType.None && kind != WGODef.InteractionType.Work &&
                kind != WGODef.InteractionType.Craft && kind != WGODef.InteractionType.CustomInteraction) ||
                !GameBalance.Me.craftsInCache.TryGetValue(wgo.id, out var recipes))
                return false;
            return recipes.Count > 0 && recipes.All(IsWorldRecipe);
        }

        private const string WellRecharge = "well_garden_water_respawn";

        private static bool IsGardenWell(WgoData wgo) =>
            wgo?.Definition.interactionType == WGODef.InteractionType.WellUpgrade &&
            GameBalance.Me.craftsInCache.TryGetValue(wgo.id, out var recipes) && recipes.Any(recipe => recipe.id == WellRecharge);

        private static bool CollectWellPrefix(WellUpgradeInteractionHandler __instance, PlayerController interactor, ref bool __result)
        {
            if (!CoopContainerSync.Enabled || interactor != MainGame.PlayerController || !IsClient()) return true;
            var well = CoopDiagnostics.GetMember(__instance, "assignedWgo") is Wgo view ? view.Data : null;
            if (!IsGardenWell(well) || well.Inventory.Data.GetTotalCountInInventory("water") == 0) return true;
            SendRequest(Op.CollectWell, well, WellRecharge, 0, false, -1);
            __result = true;
            return false;
        }

        private static void CollectWellFinished(WellUpgradeInteractionHandler __instance, bool __result)
        {
            if (!Enabled || !__result || NetworkManager.Singleton?.IsHost != true) return;
            var well = CoopDiagnostics.GetMember(__instance, "assignedWgo") is Wgo view ? view.Data : null;
            if (IsGardenWell(well)) CoopContainerSync.PublishNow(well.UniqueId.Id);
        }

        private static void WellCraftFinished(WgoData __instance, CraftElementBase ce)
        {
            CoopCrewAchievements.NoteCraftFinished(__instance, ce);
            if (Enabled && NetworkManager.Singleton?.IsHost == true && ce?.CraftId == WellRecharge && IsGardenWell(__instance))
                CoopContainerSync.PublishNow(__instance.UniqueId.Id);
        }

        private static void IncludeRemoteCraftInventory(WgoData __instance, bool excludeWorkerInventory, ref MultiInventory __result)
        {
            if (!Enabled || !CoopPlayerContext.IsActive || NetworkManager.Singleton?.IsHost != true || excludeWorkerInventory ||
                __instance.WorldZoneData != null || __instance.Worker != null || !IsHostManaged(__instance.CraftComponent, out _))
                return;

            // Unzoned stations normally get the player's bag from an attached worker.
            // The host can charge the guest for a shared job without reserving that dock.
            var available = new MultiInventory();
            available.Add(MainGame.PlayerData.Inventory);
            available.Add(__result);
            __result = available;
        }

        private static bool IsHostManaged(CraftComponent component, out WgoData wgo, bool refresh = false)
        {
            wgo = component?.CraftableObject as WgoData;
            return wgo != null && (CoopGardenSync.Enabled && CoopGardenSync.IsPlot(wgo) ||
                Enabled && (IsSharedStation(component, out _, refresh) || IsWorldJob(component, wgo)));
        }

        private static bool JoinerMustForward(object component, out object wgoData)
        {
            wgoData = null;
            if (applying || !IsClient() || !IsHostManaged(component as CraftComponent, out WgoData wgo))
                return false;
            wgoData = wgo;
            return true;
        }

        // ------------------------------------------------------------------ joiner side

        private static bool WorkerRefused(CraftStatus status)
        {
            return status == CraftStatus.DoesntHaveRequiredTool || status == CraftStatus.NotEnoughMastery ||
                   status == CraftStatus.NotEnoughTalent || status == CraftStatus.DoesntHaveItemWithEnoughDurability;
        }

        private static bool MergeSameOwnerPrefix(CraftElementBase __instance, CraftElementBase other)
        {
            if (!Enabled || other == null || NetworkManager.Singleton?.IsHost != true) return true;
            owners.TryGetValue(__instance, out Owner first);
            owners.TryGetValue(other, out Owner second);
            return first?.ClientId == second?.ClientId;
        }

        private static bool OwnerStartStatusPrefix(CraftComponent __instance, CraftElementBase craftElement, ref MultiInventory multiInventory,
            ref CraftStatus __result)
        {
            if (!Enabled || NetworkManager.Singleton?.IsHost != true || craftElement == null || craftElement.IsStarted ||
                !owners.TryGetValue(craftElement, out Owner owner) || __instance.CraftableObject.CraftableAttachedWorker is ZombieWgoData)
                return true;

            // Unstarted work has yet to take ingredients. Let the current worker take it over.
            if (!NetworkManager.Singleton.ConnectedClientsIds.Contains(owner.ClientId)) return true;

            var player = CoopDropSync.ResolvePlayerDataFor(owner.ClientId) as PlayerData;
            if (player == null)
            {
                __result = CraftStatus.Other;
                return false;
            }
            if (CoopPlayerContext.IsActive)
            {
                if (ReferenceEquals(MainGame.PlayerData, player))
                {
                    multiInventory = null; // The caller may have built its bag list for a different player.
                    return true;
                }
                __result = CraftStatus.Other;
                return false;
            }
            CraftStatus status = CraftStatus.Other;
            RunAsClient(owner.ClientId, __instance.CraftableObject, "check queued craft", false,
                () => status = __instance.GetStartCraftStatus(craftElement));
            __result = status;
            return false;
        }

        private static bool TryStartPrefix(CraftComponent __instance, CraftElementBase craftElement, ref bool __result)
        {
            if (!JoinerMustForward(__instance, out object wgo)) return true;
            // Native TryStartCraft queues, then explicitly starts even stations normally
            // waiting for an operator. Forward that intent, not just its nested AddToQueue.
            bool canStart = !__instance.IsStarted && __instance.GetStartCraftStatus(craftElement) == CraftStatus.OK;
            __result = canStart;
            if (canStart) SendRequest(Op.Start, wgo, craftElement.CraftId, craftElement.Count, false, -1, CraftSubject((WgoData)wgo, craftElement));
            return false;
        }

        private static bool StartQueuedAutoPrefix(CraftComponent __instance, bool forceStart, IWorker starter)
        {
            // F starts a queued timed job through TryStartCurCraft. The normal client-side
            // simulation guard stops TryContinueFromQueue, so this action needs its own request.
            if (!forceStart || starter != null || !NeedsTimedStart(__instance) ||
                !JoinerMustForward(__instance, out object wgo)) return true;
            var craft = __instance.CurrentCraftElement;
            SendRequest(Op.StartQueuedAuto, wgo, craft.CraftId, craft.Count, false,
                QueueIndex(__instance, craft), CraftSubject((WgoData)wgo, craft));
            return false;
        }

        private static bool NeedsTimedStart(CraftComponent component) =>
            component?.CraftableObject is WgoData wgo && wgo.Definition.isAutoCrafter &&
            wgo.Definition.conveyorType != ConveyorElementType.Workbench &&
            !component.IsDestroyingCraftActive && component.NeedsZombieOperatorToStartCraft;

        private static bool AddToQueuePrefix(CraftComponent __instance, CraftElementBase craftElement, bool addToQueueTop, int queueIdx,
            ref CraftElementBase __result)
        {
            if (!JoinerMustForward(__instance, out object wgo))
            {
                return true;
            }
            __result = craftElement;
            // The host starts dedicated zombie jobs when it applies the worker attachment.
            if (CoopZombieSync.IsDedicatedWorkStation(wgo as WgoData)) return false;
            CraftStatus status = __instance.GetStartCraftStatus(craftElement);
            craftElement.CraftStatus = status;
            if (!WorkerRefused(status))
            {
                SendRequest(Op.Add, wgo, craftElement.CraftId, craftElement.Count, addToQueueTop, queueIdx,
                    CraftSubject((WgoData)wgo, craftElement));
            }
            return false;
        }

        private static string CraftSubject(WgoData station, CraftElementBase craft)
        {
            if (IsEmbalmRecipe(station, craft.Def))
            {
                var body = CoopBodySync.BodyIn(station);
                return body == null ? string.Empty : body.UniqueId.Id + "/" + craft.CustomItems?.FirstOrDefault()?.id;
            }
            if (IsAutopsyRecipe(station, craft.Def))
            {
                var body = CoopBodySync.BodyIn(station);
                return body == null ? string.Empty : body.UniqueId.Id + "/" +
                    (craft.CustomItems?.FirstOrDefault()?.UniqueId.Id ?? "") + "/" + (int)craft.ParamsData.selectedOrganTypeForChange;
            }
            var needs = craft.Def?.needItems;
            if (needs == null || needs.Count != craft.Requirements.Count || !needs.Any(need => need.IsGroup))
                return string.Empty;

            // Native selection resolves each group slot to a particular item and quality.
            var selections = new List<string>();
            for (int i = 0; i < needs.Count; i++)
            {
                if (needs[i].IsGroup) selections.Add(craft.Requirements[i].id);
            }
            return string.Join("/", selections);
        }

        private static void ContributionQueued(CraftComponent __instance, CraftElementBase craftElement, CraftElementBase __result)
        {
            if (ReferenceEquals(craftElement, __result) && __instance.CraftElementsQueue.Contains(craftElement) &&
                __instance.CraftableObject.CraftableAttachedWorker is not ZombieWgoData)
                CoopContributionStats.Queued(craftElement);
        }

        private static void ContributionStarted(CraftElementBase craftElement, CraftElementBase __result) =>
            CoopContributionStats.CopyStarter(craftElement, __result);

        private static bool IsAutopsyRecipe(WgoData station, CraftDefBase recipe) =>
            CoopBodySync.IsAutopsy(station) && recipe is CraftDef craft && craft.autopsyTypeCraft != AutopsyTypeCraft.None &&
            craft.autopsyTypeCraft != AutopsyTypeCraft.Embalm;

        private static bool IsEmbalmRecipe(WgoData station, CraftDefBase recipe) =>
            CoopBodySync.IsEmbalm(station) && recipe is CraftDef craft && craft.autopsyTypeCraft == AutopsyTypeCraft.Embalm;

        private static bool RemoveFromQueuePrefix(object __instance, object craftElement, bool removeEvenIfStarted)
        {
            if (!JoinerMustForward(__instance, out object wgo))
            {
                return true;
            }
            int index = QueueIndex(__instance, craftElement);
            SendRequest(Op.Remove, wgo, Convert.ToString(CoopDiagnostics.GetMember(craftElement, "CraftId")), index, removeEvenIfStarted, -1);
            return false;
        }

        private static bool CancelPrefix(object __instance)
        {
            if (!JoinerMustForward(__instance, out object wgo))
            {
                return true;
            }
            SendRequest(Op.Cancel, wgo, string.Empty, 0, false, -1);
            return false;
        }

        /// <summary>The host runs the station; the joiner shows what the host sends.</summary>
        private static bool SimulationPrefix(object __instance)
        {
            return applying || !(IsClient() && IsHostManaged(__instance as CraftComponent, out _));
        }

        /// <summary>
        /// A joiner working a station with a tool: the tick goes to the host, which runs the
        /// station. Without this a joiner's hammering advanced nothing anywhere — its own copy is
        /// not simulated, and tool-use replication is a separate, still-experimental option.
        /// </summary>
        private static bool UpdateManualPrefix(CraftComponent __instance, int deltaTicks, out ManualWork __state)
        {
            __state = default;
            if (deltaTicks > 0 && localPlayerWorking && !CoopPlayerContext.IsActive && NetworkManager.Singleton?.IsHost == true &&
                __instance is CraftComponent local && CoopBodySync.IsAutopsy(local.CraftableObject as WgoData))
                CoopBodySync.NoteWork(local.CurrentCraftElement, null);
            if (!JoinerMustForward(__instance, out object wgo))
            {
                if (deltaTicks > 0 && localPlayerWorking && !CoopPlayerContext.IsActive &&
                    NetworkManager.Singleton is { IsHost: true, IsListening: true } host &&
                    __instance is CraftComponent localCraft && IsSharedStation(localCraft, out var station))
                {
                    if (!CoopConcurrentWork.Allow(station as WgoData, host.LocalClientId)) return false;
                    __state.Contribution = CoopCrewAchievements.BeginWork(localCraft, host.LocalClientId);
                }
                var element = __instance.CurrentCraftElement;
                if (deltaTicks > 0 && (localPlayerWorking || CoopPlayerContext.IsActive) &&
                    NetworkManager.Singleton?.IsHost == true && element?.IsStarted == true &&
                    element.ProgressTicks < element.TotalProgressTicks &&
                    __instance.CraftableObject.CraftableAttachedWorker is not ZombieWgoData &&
                    CoopHud.TryResolveClientId(MainGame.PlayerData, out ulong worker))
                {
                    __state.Element = element;
                    __state.Worker = worker;
                    __state.Before = element.ProgressTicks;
                }
                return true;
            }
            // Only the local player's own tool use is this player's work. Zombies working the
            // station on this machine are a copy of the host's zombies, which already work it
            // there; forwarding their ticks would run the station twice as fast.
            if (deltaTicks > 0 && localPlayerWorking)
            {
                SendRequest(Op.Work, wgo, (__instance as CraftComponent)?.CurrentCraftElement?.CraftId, deltaTicks, false, -1);
            }
            return false;
        }

        private static Exception UpdateManualFinalizer(Exception __exception, ManualWork __state)
        {
            var element = __state.Element;
            if (__exception == null && element != null && element.ProgressTicks > __state.Before)
            {
                CoopContributionStats.Worked(element, __state.Worker);
                if (element.ProgressTicks >= element.TotalProgressTicks)
                    finishers.GetOrCreateValue(element).ClientId = __state.Worker;
            }
            CoopCrewAchievements.EndWork(__state.Contribution, failed: __exception != null);
            return __exception;
        }

        private static void BeginManualCraftRewards(CraftComponent __instance, out CraftRewardScope __state)
        {
            // Native PreFinishUpdate applies output later, after the worker's context has ended.
            var element = __instance.CurrentCraftElement;
            ulong? worker = null;
            if (element != null && finishers.TryGetValue(element, out Owner finisher))
            {
                worker = finisher.ClientId;
                finishers.Remove(element);
            }
            __state = BeginCraftRewards(__instance.CraftableObject as WgoData, worker);
        }

        private static void BeginInstantCraftRewards(ICraftable craftable, out CraftRewardScope __state)
        {
            ulong? worker = CoopHud.TryResolveClientId(MainGame.PlayerData, out ulong actor) ? actor : (ulong?)null;
            __state = BeginCraftRewards(craftable as WgoData, worker);
        }

        private static CraftRewardScope BeginCraftRewards(WgoData site, ulong? player)
        {
            var previous = new CraftRewardScope { Drops = CoopDropSync.BeginRewardDrops(site, player), Actor = outputActor };
            if (site != null && player.HasValue) outputActor = (site, player.Value);
            return previous;
        }

        private static void EndCraftRewards(CraftRewardScope __state)
        {
            outputActor = __state.Actor;
            CoopDropSync.RestoreRewardDrops(__state.Drops);
        }

        internal static ulong? OutputActor(WgoData site) => site != null && site == outputActor.Site ? outputActor.Player : (ulong?)null;

        private static void PlayerWorkPrefix()
        {
            localPlayerWorking = true;
        }

        private static Exception PlayerWorkFinalizer(Exception __exception)
        {
            localPlayerWorking = false;
            return __exception;
        }

        private static bool TryContinuePrefix(object __instance, ref bool __result)
        {
            if (applying || !(IsClient() && IsHostManaged(__instance as CraftComponent, out _)))
            {
                return true;
            }
            __result = false;
            return false;
        }

        private static bool IsReadyToCollect(WgoData wgo) =>
            wgo != null && wgo.Definition.isAutoCrafter &&
            wgo.CraftComponent.Status == CraftComponentStatus.ReadyToFinishAutoCraft &&
            wgo.CraftComponent.CurrentCraftElement != null;

        private static bool CollectAutoPrefix(CraftInteractionHandler __instance, PlayerController interactor, ref bool __result,
            out CraftRewardScope __state)
        {
            var wgo = (CoopDiagnostics.GetMember(__instance, "assignedWgo") as Wgo)?.Data;
            bool ready = interactor == MainGame.PlayerController && IsReadyToCollect(wgo);
            ulong? collector = ready && CoopHud.TryResolveClientId(interactor.PlayerData, out ulong actor) ? actor : (ulong?)null;
            __state = BeginCraftRewards(wgo, collector);
            if (!ready || !JoinerMustForward(wgo.CraftComponent, out _)) return true;

            SendRequest(Op.CollectAuto, wgo, wgo.CraftComponent.CurrentCraftElement.CraftId, 0, false, -1);
            interactor.PlayerInteractionComponent.ResetInteractionState();
            __result = true;
            return false;
        }

        private static bool IsAlchemy(WgoData station) =>
            station?.Definition?.interactionType == WGODef.InteractionType.Alchemy;

        private static bool MixAlchemyPrefix(UIAlchemyWindow __instance, UIAlchemyWindowData ___data,
            string ___mixCraftId, int ___craftCount)
        {
            WgoData station = ___data?.Wgo?.Data;
            if (!Enabled || NetworkManager.Singleton?.IsListening != true || !IsAlchemy(station)) return true;

            if (IsClient())
                SendRequest(Op.MixAlchemy, station, ___mixCraftId, ___craftCount, false, -1);
            else if (!StartAlchemyMix(station, ___mixCraftId, ___craftCount))
                return false;

            if (ReferenceEquals(station.Worker, MainGame.PlayerController)) station.ClearWorker();
            __instance.Close();
            return false;
        }

        private static bool StartAlchemyMix(WgoData station, string recipe, int count)
        {
            var component = station.CraftComponent;
            var player = MainGame.PlayerController;
            var worker = station.Worker;
            if (player == null || component.HasCraftsInQueue || string.IsNullOrEmpty(recipe) || count < 1 || count > 999 ||
                worker != null && !ReferenceEquals(worker, player)) return false;

            var mix = GameBalance.GetAlchemyMixDef(recipe);
            if (mix?.AlchemyWorkBenchCraft == null || mix.Formula == null) return false;
            var boost = mix.BoostCraft;
            if (boost != null && !station.WorkbenchExtensionsCrafts.Values.Any(crafts => crafts.Any(craft => craft.id == boost.id)))
                return false;

            var requirements = mix.ingredients.GroupBy(id => id)
                .Select(group => new NeedItemData(group.Key, count * group.Count())).ToList();
            var flasks = station.GetCraftableMultiInventory(excludeWorkerInventory: true);
            var element = new CraftElementMix(mix, new CraftParamsData(recipe, station)) { Count = count };
            bool temporaryWorker = worker == null;
            if (temporaryWorker && !station.TrySetWorker(player)) return false;
            try
            {
                var supplies = player.WorkerMultiInventory;
                if (!supplies.HasItemsById(requirements) || flasks.GetTotalCount("alchemy_flask") < count ||
                    component.GetStartCraftStatus(element) != CraftStatus.OK) return false;
                if (boost != null)
                {
                    var fuel = new CraftElement(boost.id, 1, new CraftParamsData(boost.id, station));
                    if (!component.TryStartCraft(fuel)) return false;
                    component.TryFinishCurCraft();
                }
                if (!component.TryStartCraft(element)) return false;
                supplies.RemoveItems(requirements);
                flasks.RemoveItem(new Item("alchemy_flask", count));
                return true;
            }
            finally
            {
                if (temporaryWorker) station.ClearWorker();
            }
        }

        private static void SendRequest(Op op, object wgo, string craftId, int count, bool flag, int queueIdx, string itemId = "")
        {
            NetworkManager netcode = NetworkManager.Singleton;
            // The host takes ingredients from its copy of this player; make that copy current first.
            // Same delivery channel, so the upload arrives before the request.
            if (op == Op.Add || op == Op.Start || op == Op.StartQueuedAuto || op == Op.MixAlchemy ||
                (op == Op.Work && Time.unscaledTime >= nextWorkUpload))
            {
                CoopPlayerProfiles.UploadNow("craft request");
                nextWorkUpload = Time.unscaledTime + 5f;
            }
            using (var writer = new FastBufferWriter(768, Allocator.Temp))
            {
                writer.WriteValueSafe((int)op);
                writer.WriteValueSafe(new FixedString64Bytes(WgoId(wgo)));
                writer.WriteValueSafe(new FixedString128Bytes(craftId ?? string.Empty));
                writer.WriteValueSafe(count);
                writer.WriteValueSafe(flag);
                writer.WriteValueSafe(queueIdx);
                writer.WriteValueSafe(new FixedString512Bytes(itemId ?? string.Empty));
                netcode.CustomMessagingManager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
            requestsSent++;
            if (op != Op.Work)
            {
                log.LogInfo($"Craft sync: asked the host to {op} {craftId} x{count} at {Short(WgoId(wgo))}.");
            }
        }

        internal static void ReceiveState(ulong sender, FastBufferReader reader)
        {
            if ((!Enabled && !CoopGardenSync.Enabled) || NetworkManager.Singleton == null || NetworkManager.Singleton.IsHost || sender != NetworkManager.ServerClientId)
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes wgoText);
                reader.ReadValueSafe(out FixedString128Bytes typeText);
                reader.ReadValueSafe(out int length);
                if (length <= 0 || length > 64 * 1024)
                {
                    return;
                }
                byte[] compressed = new byte[length];
                reader.ReadBytesSafe(ref compressed, length);
                object wgo = FindWgo(wgoText.ToString());
                if (!(wgo is WgoData data) || data.id != typeText.ToString()) return;
                object component = wgo == null ? null : CoopDiagnostics.GetMember(wgo, "CraftComponent");
                if (component == null)
                {
                    return;
                }
                byte[] raw = Gzip.Decompress(compressed);
                applying = true;
                try
                {
                    var craft = (CraftComponent)component;
                    var priorStatus = craft.Status;
                    var priorRecipe = craft.CurrentCraftElement?.CraftId;
                    CoopGameSerializer.LazySerializerMethod("DeserializeInto").MakeGenericMethod(component.GetType()).Invoke(null, new[] { component, raw });
                    // Rebinds every queued element to this station and refreshes the recipe cache.
                    component.GetType().GetMethod("Init").Invoke(component, new[] { wgo });
                    if (priorStatus != craft.Status || priorRecipe != craft.CurrentCraftElement?.CraftId)
                        GameScene.GetWgoViewGlobal(data.UniqueId)?.DrawWidgets();
                    RaiseProgressChanged(component);
                }
                finally
                {
                    applying = false;
                }
                statesApplied++;
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not apply a station state: " + Plugin.Unwrap(ex).Message);
            }
        }

        /// <summary>Host-owned station input and zombie output, separate from CraftComponent state.</summary>
        internal static void ReceiveInventory(ulong sender, FastBufferReader reader)
        {
            if (!Enabled || NetworkManager.Singleton == null || NetworkManager.Singleton.IsHost || sender != NetworkManager.ServerClientId)
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes wgoText);
                reader.ReadValueSafe(out int length);
                if (length <= 0 || length > 64 * 1024) return;
                byte[] compressed = new byte[length];
                reader.ReadBytesSafe(ref compressed, length);
                object wgo = FindWgo(wgoText.ToString());
                object inventory = wgo == null ? null : CoopDiagnostics.GetMember(wgo, "CraftableObjectCraftInventory");
                object data = CoopDiagnostics.GetMember(inventory, "Data");
                if (data == null) return;
                object received = CoopGameSerializer.Deserialize(data.GetType(), Gzip.Decompress(compressed));
                FieldInfo itemsField = AccessTools.Field(data.GetType(), "inventory");
                if (itemsField == null) throw new MissingFieldException(data.GetType().Name, "inventory");
                object oldItems = itemsField.GetValue(data);
                object newItems = itemsField.GetValue(received);
                applying = true;
                try
                {
                    itemsField.SetValue(data, newItems);
                    inventory.GetType().GetMethod("NotifyItemsRemoved")?.Invoke(inventory, new[] { oldItems });
                    inventory.GetType().GetMethod("NotifyItemsAdded")?.Invoke(inventory, new[] { newItems });
                }
                finally
                {
                    applying = false;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not apply station inventory: " + Plugin.Unwrap(ex).Message);
            }
        }

        /// <summary>A joiner taking completed output also removes it from the host's station.</summary>
        private static void InventoryTakePostfix(object __instance, object __result)
        {
            if (!Enabled || applying || !IsClient() || !CoopSession.Welcomed || !(__result is IEnumerable removed)) return;
            try
            {
                string stationId = null;
                foreach (KeyValuePair<string, object> station in SharedStations())
                {
                    if (!IsSharedStation(station.Value, out _)) continue;
                    object owner = CoopDiagnostics.GetMember(station.Value, "CraftableObject");
                    if (ReferenceEquals(__instance, CoopDiagnostics.GetMember(owner, "CraftableObjectCraftInventory")))
                    {
                        stationId = station.Key;
                        break;
                    }
                }
                if (stationId == null) return;
                var counts = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (object item in removed)
                {
                    string id = Convert.ToString(CoopDiagnostics.GetMember(item, "id"));
                    int count = Convert.ToInt32(CoopDiagnostics.GetMember(item, "Count"));
                    if (string.IsNullOrEmpty(id) || count <= 0) continue;
                    counts[id] = (counts.TryGetValue(id, out int prior) ? prior : 0) + count;
                }
                foreach (KeyValuePair<string, int> entry in counts)
                {
                    using (var writer = new FastBufferWriter(256, Allocator.Temp))
                    {
                        writer.WriteValueSafe(new FixedString64Bytes(stationId));
                        writer.WriteValueSafe(new FixedString128Bytes(entry.Key));
                        writer.WriteValueSafe(entry.Value);
                        NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(TakeMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not send station pickup: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void ReceiveTake(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsHost || sender == netcode.LocalClientId ||
                !netcode.ConnectedClientsIds.Contains(sender)) return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes stationText);
                reader.ReadValueSafe(out FixedString128Bytes itemText);
                reader.ReadValueSafe(out int count);
                if (count <= 0 || count > 10000) return;
                object wgo = FindWgo(stationText.ToString());
                object component = wgo == null ? null : CoopDiagnostics.GetMember(wgo, "CraftComponent");
                int actual = 0;
                if (component != null && IsSharedStation(component, out _))
                {
                    object inventory = CoopDiagnostics.GetMember(wgo, "CraftableObjectCraftInventory");
                    MethodInfo remove = inventory.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public)
                        .First(m => m.Name == "RemoveItemById" && m.GetParameters().Length == 5);
                    object removed = remove.Invoke(inventory, new object[] { itemText.ToString(), count, null, null, false });
                    if (removed is IEnumerable items)
                        foreach (object item in items) actual += Convert.ToInt32(CoopDiagnostics.GetMember(item, "Count"));
                    nextBroadcast = 0f;
                }
                SendTakeResult(netcode, sender, itemText.ToString(), count - actual);
                if (actual != count)
                    log.LogWarning($"Craft sync: station pickup conflict at {Short(stationText.ToString())}: {itemText} requested {count}, removed {actual}.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not apply station pickup from " + sender + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void SendTakeResult(NetworkManager netcode, ulong clientId, string itemId, int shortfall)
        {
            using (var writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString128Bytes(itemId));
                writer.WriteValueSafe(shortfall);
                netcode.CustomMessagingManager.SendNamedMessage(TakeResultMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        /// <summary>Remove any item the joiner took locally that the host could not grant.</summary>
        internal static void ReceiveTakeResult(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || netcode.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out FixedString128Bytes itemText);
                reader.ReadValueSafe(out int shortfall);
                if (shortfall <= 0 || shortfall > 10000) return;
                object player = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerData");
                object inventory = CoopDiagnostics.GetMember(player, "inventory");
                MethodInfo remove = inventory.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .First(m => m.Name == "RemoveItemById" && m.GetParameters().Length == 5);
                object removed = remove.Invoke(inventory, new object[] { itemText.ToString(), shortfall, null, null, false });
                int actual = 0;
                if (removed is IEnumerable items)
                    foreach (object item in items) actual += Convert.ToInt32(CoopDiagnostics.GetMember(item, "Count"));
                CoopPlayerProfiles.UploadNow("craft pickup correction");
                log.LogWarning($"Craft sync: host rejected {shortfall} {itemText} from a station pickup; removed {actual} from the local player.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not reconcile a station pickup: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void ReceiveConsume(ulong sender, FastBufferReader reader)
        {
            if ((!Enabled && !CoopGardenSync.Enabled) || NetworkManager.Singleton == null || NetworkManager.Singleton.IsHost || sender != NetworkManager.ServerClientId)
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out int count);
                var player = MainGame.PlayerData;
                var inventory = player.inventory;
                MethodInfo remove = inventory.GetType().GetMethod("RemoveItemById");
                var parts = new List<string>();
                bool updateSelectedItem = false;
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out FixedString128Bytes id);
                    reader.ReadValueSafe(out int amount);
                    string itemId = id.ToString();
                    remove.Invoke(inventory, new object[] { itemId, amount, null, null, false });
                    updateSelectedItem |= player.interactingItem?.id == itemId;
                    parts.Add(id + " x" + amount);
                }
                // The native garden interaction refreshed the held icon before the host charged the bag.
                if (updateSelectedItem && player.HasInteractingItem) player.UpdateInteractingItem();
                log.LogInfo("Craft sync: the host used " + string.Join(", ", parts.ToArray()) + " from this player's inventory.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not remove crafting ingredients: " + Plugin.Unwrap(ex).Message);
            }
        }

        // ------------------------------------------------------------------ host side

        internal static void ReceiveRequest(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if ((!Enabled && !CoopGardenSync.Enabled) || netcode == null || !netcode.IsHost || sender == netcode.LocalClientId || !CoopSession.MemberIds.Contains(sender))
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out int opValue);
                reader.ReadValueSafe(out FixedString64Bytes wgoText);
                reader.ReadValueSafe(out FixedString128Bytes craftText);
                reader.ReadValueSafe(out int count);
                reader.ReadValueSafe(out bool flag);
                reader.ReadValueSafe(out int queueIdx);
                reader.ReadValueSafe(out FixedString512Bytes itemText);
                var op = (Op)opValue;
                var wgo = FindWgo(wgoText.ToString()) as WgoData;
                var component = wgo?.CraftComponent;
                // Learning a recipe can change the station's classification before the next tick.
                bool changesQueue = op == Op.Start || op == Op.Add;
                if (!IsHostManaged(component, out _, changesQueue))
                {
                    log.LogWarning($"Craft sync: client {sender} asked to {op} at an unknown or unshared station {Short(wgoText.ToString())}.");
                    return;
                }
                string craftId = craftText.ToString();
                bool garden = CoopGardenSync.Enabled && CoopGardenSync.IsPlot(wgo);
                if (garden && op != Op.Work) return; // Plot edits use the dedicated native garden request.
                bool worldJob = garden || IsAlchemy(wgo) || !IsSharedStation(component, out _);
                if (worldJob && !CanReach(sender, wgo))
                {
                    if (CoopDiagnostics.Detailed && op != Op.Work)
                        log.LogInfo($"Craft sync: refused {op} {craftId} for client {sender} outside reach of {Short(wgoText.ToString())}.");
                    return;
                }
                switch (op)
                {
                    case Op.CollectWell:
                        if (!IsGardenWell(wgo) || !CanReach(sender, wgo)) return;
                        var water = wgo.Inventory.Data.RemoveItemFromInventoryById("water");
                        if (water == null || water.Count == 0) return;
                        wgo.MakeDrop(water);
                        CoopContainerSync.PublishNow(wgo.UniqueId.Id);
                        break;
                    case Op.MixAlchemy:
                        if (!IsAlchemy(wgo)) return;
                        bool mixed = false;
                        RunAsClient(sender, wgo, "alchemy mix", true,
                            () => mixed = StartAlchemyMix(wgo, craftId, count));
                        if (!mixed) return;
                        break;
                    case Op.Add:
                    case Op.Start:
                        if (CoopZombieSync.IsDedicatedWorkStation(wgo)) return;
                        if (CoopBodySync.IsResurrection(wgo) && craftId == CoopBodySync.ResurrectionCraft)
                        {
                            if (op != Op.Start || count != 1 || !CoopBodySync.StartPreparedResurrection(wgo)) return;
                            break;
                        }
                        var definition = GameBalance.GetCraftDefBase(craftId);
                        bool autopsy = IsAutopsyRecipe(wgo, definition);
                        bool embalm = IsEmbalmRecipe(wgo, definition);
                        bool workshopArmour = CoopConveyorSync.IsWorkshopArmour(wgo, craftId);
                        if (count < 1 || count > (worldJob ? 1 : 10000) || queueIdx < -1 || queueIdx > component.CraftElementsQueue.Count ||
                            (!autopsy && !embalm && !component.AvailableCrafts.Any(recipe => recipe.id == craftId)) ||
                            (embalm && op != Op.Start) ||
                            (workshopArmour && (count != 1 || !CanReach(sender, wgo))))
                        {
                            if (CoopDiagnostics.Detailed)
                                log.LogInfo($"Craft sync: refused {op} {craftId} for client {sender} because the recipe or queue entry is unavailable.");
                            return;
                        }
                        if (workshopArmour && (component.CurrentCraftElement?.CraftId == craftId ||
                            component.CraftElementsQueue.Any(queued => queued.CraftId == craftId)))
                        {
                            CoopConveyorSync.StartWorkshopArmourWorker(wgo);
                            return;
                        }
                        bool accepted = false;
                        RunAsClient(sender, wgo, "craft queue", false, () =>
                        {
                            string subject = itemText.ToString();
                            CraftElementBase element;
                            if (embalm)
                            {
                                var fields = subject.Split('/');
                                if (fields.Length != 2 || CoopBodySync.BodyIn(wgo)?.UniqueId.Id != fields[0]) return;
                                element = CoopBodySync.EmbalmElement(wgo, (CraftDef)definition, fields[1]);
                            }
                            else element = autopsy ? AutopsyElement(wgo, craftId, subject) : NewCraftElement(craftId, count, wgo, subject);
                            if (element == null) return;
                            owners.Add(element, new Owner { ClientId = sender });
                            var status = component.GetStartCraftStatus(element);
                            if (WorkerRefused(status) || op == Op.Start && (component.IsStarted || status != CraftStatus.OK))
                            {
                                if (CoopDiagnostics.Detailed)
                                    log.LogInfo($"Craft sync: refused {op} {craftId} for client {sender} ({status}, already started: {component.IsStarted}).");
                                return;
                            }
                            component.AddToQueue(element, flag, queueIdx);
                            if (flag || op == Op.Start) component.TryContinueFromQueue(op == Op.Start);
                            accepted = true;
                        });
                        if (!accepted) return;
                        if (workshopArmour) CoopConveyorSync.StartWorkshopArmourWorker(wgo);
                        break;
                    case Op.Remove:
                        var queue = (System.Collections.IList)CoopDiagnostics.GetMember(component, "CraftElementsQueue");
                        object target = count >= 0 && count < queue.Count && Convert.ToString(CoopDiagnostics.GetMember(queue[count], "CraftId")) == craftId
                            ? queue[count] : null;
                        if (target != null)
                        {
                            component.GetType().GetMethod("RemoveFromQueue").Invoke(component, new[] { target, (object)flag });
                        }
                        break;
                    case Op.Work:
                        if (count <= 0 || (worldJob && (craftId != component.CurrentCraftElement?.CraftId || !component.IsManualActualCraftable))) return;
                        bool ordinary = !worldJob && CoopConcurrentWork.Eligible(wgo);
                        if (ordinary && (!CoopConcurrentWork.CanReach(sender, wgo) || craftId != component.CurrentCraftElement?.CraftId)) return;
                        int ticks = worldJob || ordinary ? Math.Min(count, ConstDef.Get("max_cells_per_one_hit").IntValue) : count;
                        // Ingredients for a craft that starts on this tick are reported by the owner path.
                        RunAsClient(sender, wgo, "craft work", false, () =>
                        {
                            if ((!worldJob && !ordinary || CanUseTool(wgo, component.CurrentCraftElement?.Def)) &&
                                (!ordinary || CoopConcurrentWork.Allow(wgo, sender)))
                            {
                                if (CoopBodySync.IsAutopsy(wgo)) CoopBodySync.NoteWork(component.CurrentCraftElement, sender);
                                var work = ordinary ? CoopCrewAchievements.BeginWork(component, sender) : null;
                                bool worked = false;
                                try { component.UpdateManual(ticks); worked = true; }
                                finally { CoopCrewAchievements.EndWork(work, failed: !worked); }
                            }
                        });
                        break;
                    case Op.CollectAuto:
                        if (!CanReach(sender, wgo) || !IsReadyToCollect(wgo) ||
                            craftId != component.CurrentCraftElement.CraftId)
                            return;
                        RunAsClient(sender, wgo, "collect timed craft", false, () =>
                        {
                            // Finish from world data so the guest can collect while the host is
                            // away. Use the same output and worker operations as native Interact2.
                            bool temporaryWorker = wgo.Worker == null;
                            if (temporaryWorker) wgo.TrySetWorker(MainGame.PlayerController);
                            var reward = BeginCraftRewards(wgo, sender);
                            try
                            {
                                component.ContinueAutoCraft();
                                foreach (Item item in wgo.CraftableObjectCraftInventory.Data.RemoveAllItems())
                                    wgo.MakeDrop(item);
                                wgo.DropStoredTechPoints();
                            }
                            finally
                            {
                                EndCraftRewards(reward);
                                if (temporaryWorker) wgo.ClearWorker();
                            }
                        });
                        break;
                    case Op.StartQueuedAuto:
                        var queued = component.CurrentCraftElement;
                        if (!NeedsTimedStart(component) || !CanReach(sender, wgo) ||
                            queued.CraftId != craftId || queued.Count != count ||
                            QueueIndex(component, queued) != queueIdx || CraftSubject(wgo, queued) != itemText.ToString() ||
                            !StartQueuedAuto(netcode, wgo, queued, sender)) return;
                        break;
                    case Op.Cancel:
                        if (CoopDiagnostics.GetMember(component, "CurrentCraftElement") != null)
                        {
                            component.GetType().GetMethod("Cancel").Invoke(component, null);
                        }
                        break;
                }
                requestsApplied++;
                nextBroadcast = 0f;
                if (op != Op.Work)
                {
                    log.LogInfo($"Craft sync: {CoopSession.NameFor(sender)} {op} {craftId} x{count} at {Short(wgoText.ToString())}.");
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not apply a craft request from client " + sender + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool StartQueuedAuto(NetworkManager net, WgoData station, CraftElementBase queued, ulong starter)
        {
            // The recipe already has an owner. Starting it from another player's screen
            // must use the same supplies as starting it from the orderer's screen.
            ulong payer = owners.TryGetValue(queued, out Owner owner) ? owner.ClientId : net.LocalClientId;
            if (owner != null && !net.ConnectedClientsIds.Contains(payer)) payer = starter;
            var craft = station.CraftComponent;
            bool started = false;
            void Start()
            {
                var worker = MainGame.PlayerController;
                if (worker == null || (station.Worker != null && !ReferenceEquals(station.Worker, worker))) return;
                bool temporaryWorker = station.Worker == null;
                if (temporaryWorker && !station.TrySetWorker(worker)) return;
                try
                {
                    if (craft.CurrentCraftElement != queued || craft.GetStartCraftStatusFor(null) != CraftStatus.OK) return;
                    craft.TryStartCurCraft(forceStart: true);
                    started = craft.CurrentCraftElement?.IsStarted == true;
                }
                finally
                {
                    if (temporaryWorker) station.ClearWorker();
                }
            }
            if (payer == net.LocalClientId) Start();
            else RunAsClient(payer, station, "start queued timed craft", false, Start);
            return started;
        }

        private static CraftElementBase AutopsyElement(WgoData table, string recipeId, string subject)
        {
            var body = CoopBodySync.BodyIn(table);
            var fields = subject.Split('/');
            if (body == null || fields.Length != 3 || body.UniqueId.Id != fields[0] || table.CraftComponent.IsStarted ||
                table.CraftComponent.HasCraftsInQueue || !int.TryParse(fields[2], out int type) || !Enum.IsDefined(typeof(ItemType), type) ||
                !(GameBalance.GetCraftDefBase(recipeId) is CraftDef recipe) || recipe.autopsyTypeCraft == AutopsyTypeCraft.None) return null;
            if (recipe.autopsyTypeCraft == AutopsyTypeCraft.ExtractOrgan && !body.Inventory.Any(item => item.id == recipe.autopsyItemId)) return null;
            var craft = NewCraftElement(recipeId, 1, table);
            if (recipe.autopsyTypeCraft == AutopsyTypeCraft.PocketExtract)
            {
                var organ = body.Inventory.FirstOrDefault(item => item.UniqueId.Id == fields[1]);
                if (organ == null) return null;
                craft.SetCustomItems(new List<Item> { organ });
            }
            else if (recipe.autopsyTypeCraft == AutopsyTypeCraft.InsertOrgan || recipe.autopsyTypeCraft == AutopsyTypeCraft.ChangeOrgan)
            {
                var reagent = new Item(recipe.autopsyItemId);
                if (!CoopBodySync.CanReplaceOrgan(body, reagent, recipe.autopsyTypeCraft, out var previous)) return null;
                if (previous != null)
                {
                    if (previous.UniqueId.Id != fields[1] || (ItemType)type != reagent.Definition.type) return null;
                    craft.ParamsData.selectedOrganTypeForChange = (ItemType)type;
                    craft.SetCustomItems(new List<Item> { previous });
                }
                craft.Requirements.Add(new NeedItemData(reagent.id, 1));
                craft.ParamsData.RecalculateParams(recipe.needItems, MainGame.PlayerController);
            }
            return craft;
        }

        internal static bool CanReach(ulong sender, WgoData wgo)
        {
            var player = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
            return player != null && CoopSceneSync.SceneOf(sender) == wgo.WorldId &&
                Vector3.Distance(player.position.Value, wgo.Position) <= 8f;
        }

        private static bool CanUseTool(WgoData wgo, CraftDefBase recipe)
        {
            var worker = MainGame.PlayerController;
            return worker != null && recipe != null && (CoopGardenSync.Enabled && CoopGardenSync.IsPlot(wgo) && recipe.isStarCraft ||
                worker.GetMasteryLevelForTalentBranch(wgo.Definition.talent, recipe) >= recipe.talentLock) &&
                worker.HasToolForWork(wgo, recipe);
        }

        /// <summary>
        /// Runs a joiner's action on the host as that joiner, standing at the station, so the game
        /// checks and takes that joiner's items. With <paramref name="reportConsumption"/>, whatever
        /// left the joiner's inventory is sent back for the joiner to remove; crafts started from
        /// the queue report through <see cref="RemoveRequirementsPrefix"/> instead, so the two never
        /// both report one removal.
        /// </summary>
        internal static void RunAsClient(ulong clientId, object wgo, string label, bool reportConsumption, Action action)
        {
            object shadow = CoopDropSync.ResolvePlayerDataFor(clientId);
            NetworkManager netcode = NetworkManager.Singleton;
            if (shadow == null || netcode == null)
            {
                log.LogWarning("Craft sync: no player record for client " + clientId + "; " + label + " not applied.");
                return;
            }
            object inventory = CoopDiagnostics.GetMember(shadow, "inventory");
            Dictionary<string, int> before = reportConsumption ? Counts(inventory) : null;
            FieldInfo zoneField = AccessTools.Field(shadow.GetType(), "currentWorldZoneData");
            object previousZone = zoneField?.GetValue(shadow);
            var worker = CoopToolSync.ResolveController(shadow as PlayerData);
            if (worker == null) return;
            CoopPlayerContext.Run(shadow, worker, label + " by client " + clientId, delegate
            {
                zoneField?.SetValue(shadow, CoopDiagnostics.GetMember(wgo, "WorldZoneData"));
                try
                {
                    action();
                }
                finally
                {
                    zoneField?.SetValue(shadow, previousZone);
                }
            });
            if (!reportConsumption)
            {
                return;
            }
            Dictionary<string, int> after = Counts(inventory);
            var used = new Dictionary<string, int>();
            var list = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, int> entry in before)
            {
                after.TryGetValue(entry.Key, out int left);
                if (entry.Value > left)
                {
                    used[entry.Key] = entry.Value - left;
                    list.Add(new KeyValuePair<string, int>(entry.Key, entry.Value - left));
                }
            }
            if (list.Count > 0)
            {
                SendConsume(netcode, clientId, list);
                consumedForClients++;
            }
            log.LogInfo($"Craft sync: {label} for {CoopSession.NameFor(clientId)} at {Short(WgoId(wgo))}; used from their inventory: {Describe(used)}.");
        }

        /// <summary>
        /// A craft ordered by a joiner takes its ingredients as that joiner: their inventory, as
        /// if standing at the station (they were, when they ordered it). Whatever left their
        /// inventory is then removed on their own machine too.
        /// </summary>
        private static void StartPrefix(object craftElement)
        {
            startingOwner = craftElement != null && owners.TryGetValue(craftElement, out Owner owner) ? owner : null;
            var net = NetworkManager.Singleton;
            if (startingOwner != null && net?.IsHost == true && !net.ConnectedClientsIds.Contains(startingOwner.ClientId))
            {
                // This batch belongs to the player starting it. Route their inventory debit through the normal receipt path.
                startingOwner = CoopPlayerContext.IsActive && CoopHud.TryResolveClientId(MainGame.PlayerData, out ulong starter)
                    ? new Owner { ClientId = starter }
                    : null;
            }
            if (startingOwner != null && ingredientLogsLeft > 0)
            {
                log.LogInfo("Craft sync: starting a craft ordered by client " + startingOwner.ClientId + ".");
            }
        }

        private static Exception StartFinalizer(Exception __exception)
        {
            startingOwner = null;
            return __exception;
        }

        private static bool RemoveRequirementsPrefix(object __instance, object craftElement)
        {
            Owner owner = null;
            if (reentrant || !Enabled || craftElement == null ||
                !(owners.TryGetValue(craftElement, out owner) || (owner = startingOwner) != null))
            {
                return true;
            }
            NetworkManager netcode = NetworkManager.Singleton;
            if (netcode == null || !netcode.IsHost || owner.ClientId == netcode.LocalClientId || !System.Linq.Enumerable.Contains(netcode.ConnectedClientsIds, owner.ClientId))
            {
                return true;
            }
            object shadow = CoopDropSync.ResolvePlayerDataFor(owner.ClientId);
            object wgo = CoopDiagnostics.GetMember(__instance, "CraftableObject");
            if (shadow == null || wgo == null)
            {
                log.LogWarning("Craft sync: no player record for client " + owner.ClientId + "; ingredients come from the host's side.");
                return true;
            }
            object inventory = CoopDiagnostics.GetMember(shadow, "inventory");
            Dictionary<string, int> before = Counts(inventory);
            FieldInfo zoneField = AccessTools.Field(shadow.GetType(), "currentWorldZoneData");
            object previousZone = zoneField?.GetValue(shadow);
            Action takeIngredients = delegate
            {
                zoneField?.SetValue(shadow, CoopDiagnostics.GetMember(wgo, "WorldZoneData"));
                reentrant = true;
                try
                {
                    removeRequirements.Invoke(__instance, new[] { craftElement });
                }
                finally
                {
                    reentrant = false;
                    zoneField?.SetValue(shadow, previousZone);
                }
            };
            bool ok;
            if (CoopPlayerContext.IsActive)
            {
                // Usually the start comes from the joiner's own replicated tool use, which already
                // runs as that joiner; the context cannot be nested, and need not be.
                bool sameActor = ReferenceEquals(CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerData"), shadow);
                if (!sameActor)
                {
                    log.LogWarning("Craft sync: a craft ordered by client " + owner.ClientId + " started during another player's action; ingredients follow that player.");
                    return true;
                }
                takeIngredients();
                ok = true;
            }
            else
            {
                ok = CoopPlayerContext.Run(shadow, null, "craft for client " + owner.ClientId, takeIngredients);
            }
            if (!ok)
            {
                return true;
            }
            Dictionary<string, int> after = Counts(inventory);
            var used = new List<KeyValuePair<string, int>>();
            foreach (KeyValuePair<string, int> entry in before)
            {
                after.TryGetValue(entry.Key, out int left);
                if (entry.Value > left)
                {
                    used.Add(new KeyValuePair<string, int>(entry.Key, entry.Value - left));
                }
            }
            if (used.Count > 0)
            {
                SendConsume(netcode, owner.ClientId, used);
                consumedForClients++;
            }
            if (ingredientLogsLeft > 0)
            {
                ingredientLogsLeft--;
                var usedText = new List<string>();
                foreach (KeyValuePair<string, int> entry in used) usedText.Add(entry.Key + " x" + entry.Value);
                log.LogInfo($"Craft sync: took ingredients for client {owner.ClientId} as that player; from their inventory: " +
                            (usedText.Count == 0 ? "nothing" : string.Join(", ", usedText.ToArray())) +
                            $" (had {Describe(before)}; station/chests supplied the rest).");
            }
            return false;
        }

        private static void SendConsume(NetworkManager netcode, ulong clientId, List<KeyValuePair<string, int>> used)
        {
            using (var writer = new FastBufferWriter(64 + used.Count * 136, Allocator.Temp))
            {
                writer.WriteValueSafe(used.Count);
                foreach (KeyValuePair<string, int> entry in used)
                {
                    writer.WriteValueSafe(new FixedString128Bytes(entry.Key));
                    writer.WriteValueSafe(entry.Value);
                }
                netcode.CustomMessagingManager.SendNamedMessage(ConsumeMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        /// <summary>Driven from the plugin's one-second poll.</summary>
        internal static void Tick()
        {
            if ((!Enabled && !CoopGardenSync.Enabled) || !IsHostWithClients() || Time.unscaledTime < nextBroadcast)
            {
                return;
            }
            nextBroadcast = Time.unscaledTime + 1f;
            if (broadcastQueue.Count > 0)
            {
                return;
            }
            try
            {
                foreach (KeyValuePair<string, object> station in SharedStations())
                {
                    broadcastQueue.Enqueue(station);
                }
            }
            catch (Exception ex)
            {
                broadcastQueue.Clear();
                log.LogWarning("Craft sync: station broadcast failed: " + Plugin.Unwrap(ex).Message);
            }
        }

        // The stations to compare and send, queued once a second and worked through over the next
        // frames: serializing them all in one frame took 4 ms a second on average with three
        // joiners, up to 29 ms on a busy PC.
        private static readonly Queue<KeyValuePair<string, object>> broadcastQueue = new Queue<KeyValuePair<string, object>>();
        private static readonly long PumpBudget = System.Diagnostics.Stopwatch.Frequency / 1000;

        /// <summary>From the plugin's Update: about a millisecond of the queued stations each frame.</summary>
        internal static void Pump()
        {
            if (broadcastQueue.Count == 0)
            {
                return;
            }
            if ((!Enabled && !CoopGardenSync.Enabled) || !IsHostWithClients())
            {
                broadcastQueue.Clear();
                return;
            }
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                do
                {
                    KeyValuePair<string, object> station = broadcastQueue.Dequeue();
                    byte[] raw = Serialize(station.Value);
                    if (!lastSent.TryGetValue(station.Key, out byte[] previous) || !SameBytes(previous, raw))
                    {
                        var component = (CraftComponent)station.Value;
                        var wgo = (WgoData)component.CraftableObject;
                        SendState(NetworkManager.Singleton, null, station.Key, wgo.id, raw);
                        if (component.HasCraftsInQueue || IsSharedStation(component, out _)) lastSent[station.Key] = raw;
                        else lastSent.Remove(station.Key);
                    }
                    if (!IsSharedStation(station.Value, out _)) continue;
                    byte[] inventoryRaw = SerializeInventory(station.Value);
                    if (inventoryRaw != null && (!lastInventorySent.TryGetValue(station.Key, out byte[] priorInventory) || !SameBytes(priorInventory, inventoryRaw)))
                    {
                        lastInventorySent[station.Key] = inventoryRaw;
                        SendInventory(NetworkManager.Singleton, null, station.Key, inventoryRaw);
                    }
                }
                while (broadcastQueue.Count > 0 && System.Diagnostics.Stopwatch.GetTimestamp() - start < PumpBudget);
            }
            catch (Exception ex)
            {
                broadcastQueue.Clear();
                log.LogWarning("Craft sync: station broadcast failed: " + Plugin.Unwrap(ex).Message);
            }
        }

        /// <summary>A joiner's world is the host's save; stations changed since are sent on join.</summary>
        internal static void SendAllTo(ulong clientId)
        {
            if ((!Enabled && !CoopGardenSync.Enabled))
            {
                return;
            }
            int sent = 0;
            try
            {
                foreach (KeyValuePair<string, object> station in SharedStations())
                {
                    byte[] raw = Serialize(station.Value);
                    var wgo = (WgoData)((CraftComponent)station.Value).CraftableObject;
                    SendState(NetworkManager.Singleton, clientId, station.Key, wgo.id, raw);
                    if (!IsSharedStation(station.Value, out _)) continue;
                    byte[] inventoryRaw = SerializeInventory(station.Value);
                    if (inventoryRaw != null)
                    {
                        SendInventory(NetworkManager.Singleton, clientId, station.Key, inventoryRaw);
                    }
                    sent++;
                }
                log.LogInfo($"Craft sync: sent {sent} station states to client {clientId}.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Craft sync: could not send station states to client " + clientId + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void SendState(NetworkManager netcode, ulong? target, string wgoId, string objectType, byte[] raw)
        {
            byte[] compressed = Gzip.Compress(raw);
            if (compressed.Length > 60 * 1024)
            {
                log.LogWarning($"Craft sync: station {Short(wgoId)} state is {compressed.Length} bytes; not sent.");
                return;
            }
            using (var writer = new FastBufferWriter(224 + compressed.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(wgoId));
                writer.WriteValueSafe(new FixedString128Bytes(objectType));
                writer.WriteValueSafe(compressed.Length);
                writer.WriteBytesSafe(compressed, compressed.Length);
                foreach (ulong clientId in netcode.ConnectedClientsIds)
                {
                    if (clientId != netcode.LocalClientId && (!target.HasValue || target.Value == clientId))
                    {
                        netcode.CustomMessagingManager.SendNamedMessage(StateMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    }
                }
            }
        }

        private static byte[] SerializeInventory(object component)
        {
            object wgo = CoopDiagnostics.GetMember(component, "CraftableObject");
            object inventory = wgo == null ? null : CoopDiagnostics.GetMember(wgo, "CraftableObjectCraftInventory");
            object data = CoopDiagnostics.GetMember(inventory, "Data");
            return data == null ? null : CoopGameSerializer.Serialize(data);
        }

        private static void SendInventory(NetworkManager netcode, ulong? target, string wgoId, byte[] raw)
        {
            byte[] compressed = Gzip.Compress(raw);
            if (compressed.Length > 60 * 1024)
            {
                log.LogWarning($"Craft sync: station {Short(wgoId)} inventory is {compressed.Length} bytes; not sent.");
                return;
            }
            using (var writer = new FastBufferWriter(96 + compressed.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(wgoId));
                writer.WriteValueSafe(compressed.Length);
                writer.WriteBytesSafe(compressed, compressed.Length);
                NetworkDelivery delivery = compressed.Length > 1000 ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.ReliableSequenced;
                foreach (ulong clientId in netcode.ConnectedClientsIds)
                {
                    if (clientId != netcode.LocalClientId && (!target.HasValue || target.Value == clientId))
                    {
                        netcode.CustomMessagingManager.SendNamedMessage(InventoryMessage, clientId, writer, delivery);
                    }
                }
            }
        }

        private static IEnumerable<KeyValuePair<string, object>> SharedStations()
        {
            // Read directly, not by reflection: on the host this goes through every object of the
            // world every second.
            MainGame mainGame = MainGame.Instance;
            GameSave save = mainGame == null ? null : mainGame.GameSave;
            List<GameSceneData> scenes = save == null || save.worldData == null ? null : save.worldData.gameSceneDataList;
            if (scenes == null)
            {
                yield break;
            }
            foreach (GameSceneData scene in scenes)
            {
                if (scene == null || scene.wgoDataList == null)
                {
                    continue;
                }
                foreach (WgoData wgo in scene.wgoDataList)
                {
                    CraftComponent component = wgo == null ? null : wgo.CraftComponent;
                    if (component == null) continue;
                    if (Enabled && IsSharedStation(component, out _) ||
                        ((component.HasCraftsInQueue || lastSent.ContainsKey(wgo.UniqueId.Id)) &&
                        (CoopGardenSync.Enabled && CoopGardenSync.IsPlot(wgo) || Enabled && IsWorldJob(component, wgo))))
                    {
                        yield return new KeyValuePair<string, object>(WgoId(wgo), component);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>
        /// The element the host queues for a joiner, with the recipe's ingredients. The short
        /// constructor (id, count, params) leaves the requirement list empty, and a craft built
        /// that way consumes nothing — the first version handed joiners free crafts.
        /// </summary>
        private static CraftElement NewCraftElement(string craftId, int count, WgoData wgo, string subject = "")
        {
            var definition = GameBalance.GetCraftDefBase(craftId);
            if (definition == null) return null;
            var parameters = new CraftParamsData(craftId, wgo);
            var needs = new List<NeedItemData>(definition.needItems);
            if (subject.Length > 0)
            {
                var selections = subject.Split('/');
                int next = 0;
                for (int i = 0; i < needs.Count; i++)
                {
                    var need = needs[i];
                    if (!need.IsGroup) continue;
                    if (next == selections.Length) return null;
                    string item = selections[next++];
                    if (item == need.id) continue;
                    if (!need.TryGetGroupItemDefs(out var options) || !options.Any(option => option.id == item)) return null;
                    needs[i] = new NeedItemData(item, need.count);
                }
                if (next != selections.Length) return null;
                parameters.RecalculateParams(needs, MainGame.PlayerController);
            }
            return definition is CraftDef { isConveyorCraft: true }
                ? new ConveyorCraftElement(craftId, count, needs, parameters)
                : new CraftElement(craftId, count, needs, parameters);
        }

        private static int QueueIndex(object component, object element)
        {
            var queue = CoopDiagnostics.GetMember(component, "CraftElementsQueue") as System.Collections.IList;
            return queue == null ? -1 : queue.IndexOf(element);
        }

        private static void RaiseProgressChanged(object component)
        {
            FieldInfo handler = AccessTools.Field(component.GetType(), "OnCraftCurProgressNormalizedChanged");
            object current = CoopDiagnostics.GetMember(component, "CurrentCraftElement");
            if (handler?.GetValue(component) is Delegate callback && current != null)
            {
                callback.DynamicInvoke(Convert.ToSingle(CoopDiagnostics.GetMember(current, "ProgressTimeNormalized")));
            }
        }

        private static string Describe(Dictionary<string, int> counts)
        {
            var parts = new List<string>();
            foreach (KeyValuePair<string, int> entry in counts) parts.Add(entry.Key + " x" + entry.Value);
            return parts.Count == 0 ? "nothing" : string.Join(", ", parts.ToArray());
        }

        private static Dictionary<string, int> Counts(object inventory)
        {
            var counts = new Dictionary<string, int>();
            object data = CoopDiagnostics.GetMember(inventory, "Data");
            if (CoopDiagnostics.GetMember(data, "Inventory") is System.Collections.IEnumerable items)
            {
                foreach (object item in items)
                {
                    string id = Convert.ToString(CoopDiagnostics.GetMember(item, "id"));
                    counts.TryGetValue(id, out int existing);
                    counts[id] = existing + Convert.ToInt32(CoopDiagnostics.GetMember(item, "Count"));
                }
            }
            return counts;
        }

        private static object FindWgo(string id)
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            object save = mainGame == null ? null : CoopDiagnostics.GetMember(mainGame, "GameSave");
            object world = save == null ? null : CoopDiagnostics.GetMember(save, "worldData");
            Type sguid = Plugin.FindGameType("SGuid");
            MethodInfo parse = AccessTools.Method(sguid, "Parse");
            MethodInfo get = world == null ? null : AccessTools.Method(world.GetType(), "GetWgoData", new[] { sguid });
            return parse == null || get == null ? null : get.Invoke(world, new[] { parse.Invoke(null, new object[] { id }) });
        }

        private static string WgoId(object wgo)
        {
            return Convert.ToString(CoopDiagnostics.GetMember(CoopDiagnostics.GetMember(wgo, "UniqueId"), "Id"));
        }

        // The serializer for each station type, made once: every shared station goes through it every second.
        private static readonly Dictionary<Type, MethodInfo> serializeFor = new Dictionary<Type, MethodInfo>();

        private static byte[] Serialize(object component)
        {
            Type type = component.GetType();
            if (!serializeFor.TryGetValue(type, out MethodInfo serialize))
            {
                serialize = CoopGameSerializer.LazySerializerMethod("Serialize").MakeGenericMethod(type);
                serializeFor[type] = serialize;
            }
            return (byte[])serialize.Invoke(null, new[] { component });
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length)
            {
                return false;
            }
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] != b[i])
                {
                    return false;
                }
            }
            return true;
        }

        private static string Short(string id)
        {
            return string.IsNullOrEmpty(id) ? "?" : (id.Length > 8 ? id.Substring(0, 8) : id);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using FlowCanvas;
using GK2.FlowCanvasNodes;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopStationUpgrades
    {
        // These catalog actions have a single, observable world result. Do not replay arbitrary
        // build scripts on clients: many also advance quests, start scenes, or grant rewards.
        private static readonly Regex Replace = new Regex(@"^ReplaceWgoByIds\(""([^""]+)"",\s*""([^""]+)""\)$");
        private static readonly Regex Spawn = new Regex(@"^SpawnWgoOnGDPoint\(""([^""]+)"",\s*""([^""]+)"",\s*""([^""]+)"",\s*""""\)$");
        private static readonly Regex Change = new Regex(@"^ChangeWgo\(""([^""]+)""\)$");
        private static readonly Regex FlowEvent = new Regex(@"^GSFireEvent\(""([^""]+)"",\s*""([^""]+)""\)$");
        private static readonly Regex DisablePoint = new Regex(@"^DisableGDPointById\(""([^""]+)""\)$");
        private static readonly Regex EnablePoint = new Regex(@"^EnableGDPointById\(""([^""]+)""\)$");
        private static readonly Regex UnlockBuild = new Regex(@"^UnlockBuilding\(""([^""]+)""\)$");
        private static readonly Regex RevealTech = new Regex(@"^RevealTech\(""[^""]+""\)$");
        private static readonly Regex SetWorldParameter = new Regex(@"^SetPPar\(""g_[a-z0-9_]+"",\s*-?[0-9]+(?:\.[0-9]+)?\)$");
        private static readonly Regex Inspiration = new Regex(@"^AddInspiration\(""[^""]+"",\s*[1-9][0-9]*\)$");
        private static readonly Regex AddZoneQuality = new Regex(@"^WZAddAdditionalQuality\(""([^""]+)"",\s*-?[0-9]+\)$");
        // These particular events replace a building and update its associated world data
        // (such as church build points or garden storage's conveyor link).
        private static readonly Dictionary<(string Script, string Event), (string Before, string After)> flowReplacements =
            new Dictionary<(string, string), (string, string)>
            {
                [("Church", "upgrade_t1")] = ("church_t0", "church_t1"),
                [("Church", "upgrade_t2")] = ("church_t1", "church_t2"),
                [("Church", "upgrade_t3")] = ("church_t2", "church_t3"),
                [("Building_GardenStorage", "upgrade_2")] = ("garden_bags_storage_1", "garden_bags_storage_2"),
                [("Building_GardenStorage", "upgrade_3")] = ("garden_bags_storage_2", "garden_bags_storage_3")
            };
        private static readonly ConditionalWeakTable<GlobalFlowScript, object> worldOnlyFlows =
            new ConditionalWeakTable<GlobalFlowScript, object>();
        private static readonly HashSet<string> activeReplays = new HashSet<string>();
        private static readonly Dictionary<string, Upgrade> definitions = new Dictionary<string, Upgrade>();
        private static readonly ConditionalWeakTable<UpgradeBuildPointer, List<NeedItemData>> pointerCosts =
            new ConditionalWeakTable<UpgradeBuildPointer, List<NeedItemData>>();
        private static GameBalance catalog;
        private const string TownPurchase = "town:";
        private static ManualLogSource log;
        internal static bool Enabled { get; private set; }

        private sealed class Upgrade
        {
            internal BuildingDef Def;
            internal string Before, After, Point, Scene, SupersededBy;
            internal string Script, Event;
            internal string OldPoint, NewPoint, QualityZone;
            internal Dictionary<string, bool> AreaPoints;
            internal bool Targeted => Def.buildingMode == BuildingDef.BuildingMode.Upgrade;
            internal bool Spawns => Point != null;
            internal bool UsesBuilder => NewPoint != null || AreaPoints != null && Before == null;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(UpgradeBuildPointer), nameof(UpgradeBuildPointer.TryDoBuildAction)),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(TargetedPrefix)));
                harmony.Patch(AccessTools.Method(typeof(UIBuildingWindow), "OnBuildPressed"),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(ScriptPrefix)));
                harmony.Patch(AccessTools.Method(typeof(UITownBuildingWindow), "OnBuildPressed"),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(TownPurchasePrefix)));
                harmony.Patch(AccessTools.Method(typeof(WgoBuildPointer), nameof(WgoBuildPointer.SetTarget)),
                    postfix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(RememberPointerCosts)));
                harmony.Patch(AccessTools.Method(typeof(BuildPointer), nameof(BuildPointer.TryBuildActionInput)),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(TargetedInputPrefix)));
                harmony.Patch(AccessTools.Method(typeof(Flow_SetControlActive), "SetControl"),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(KeepControl)));
                harmony.Patch(AccessTools.Method(typeof(Flow_Fade), "DoFade"),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(KeepFade)));
                harmony.Patch(AccessTools.Method(typeof(Flow_PlaySound), "PlaySound"),
                    prefix: new HarmonyMethod(typeof(CoopStationUpgrades), nameof(KeepSound)));
                Enabled = true;
            }
            catch (Exception ex) { log.LogWarning("Station upgrades disabled: " + Plugin.Unwrap(ex).Message); }
        }

        private static void LoadCatalog()
        {
            if (ReferenceEquals(catalog, GameBalance.Me)) return;
            catalog = GameBalance.Me;
            definitions.Clear();
            foreach (BuildingDef def in catalog.buildingDefs)
            {
                var expressions = def.expressionAfterBuilding.Select(e => (e.GetRawExpressionString() ?? "").Trim().TrimEnd(';')).ToArray();
                if (def.buildingMode == BuildingDef.BuildingMode.Upgrade && expressions.Length == 1)
                {
                    Match change = Change.Match(expressions[0]);
                    if (change.Success)
                        definitions[def.id] = new Upgrade { Def = def, After = change.Groups[1].Value };
                }
                else if (def.buildingMode == BuildingDef.BuildingMode.Script && expressions.Contains($"LockBuilding(\"{def.id}\")"))
                {
                    string lockPurchase = $"LockBuilding(\"{def.id}\")";
                    if (expressions.Length == 4)
                    {
                        var oldPoint = DisablePoint.Match(expressions[0]);
                        var newPoint = EnablePoint.Match(expressions[1]);
                        var zone = AddZoneQuality.Match(expressions[3]);
                        if (oldPoint.Success && newPoint.Success && zone.Success && expressions[2] == lockPurchase)
                        {
                            definitions[def.id] = new Upgrade { Def = def, OldPoint = oldPoint.Groups[1].Value,
                                NewPoint = newPoint.Groups[1].Value, QualityZone = zone.Groups[1].Value };
                            continue;
                        }
                    }
                    if (FindAreaUpgrade(def, expressions, lockPurchase) is Upgrade area)
                    {
                        definitions[def.id] = area;
                        continue;
                    }
                    var events = expressions.Select(expression => FlowEvent.Match(expression)).Where(match => match.Success).ToArray();
                    if (events.Length == 1)
                    {
                        string script = events[0].Groups[1].Value;
                        string storyEvent = events[0].Groups[2].Value;
                        // These two flows finish synchronously. Run the original purchase on the
                        // host and publish its fixed-position spawn or same-ID upgrade.
                        if (script == "Building_CrematoriumPlace" && storyEvent == "crematorium_1_place")
                            definitions[def.id] = new Upgrade { Def = def, After = "crematorium_1",
                                Point = "crematorium_point", Scene = "RuinedTemple", SupersededBy = "crematorium_2" };
                        else if (script == "Building_CrematoriumPlace" && storyEvent == "crematorium_2_place")
                            definitions[def.id] = new Upgrade { Def = def, Before = "crematorium_1", After = "crematorium_2" };
                        else if (flowReplacements.TryGetValue((script, storyEvent), out var pair))
                            definitions[def.id] = new Upgrade { Def = def, Before = pair.Before, After = pair.After, Script = script, Event = storyEvent };
                        continue;
                    }
                    var upgrade = new Upgrade { Def = def };
                    bool supported = true;
                    foreach (string expression in expressions)
                    {
                        if (expression.StartsWith("LockBuilding(", StringComparison.Ordinal) ||
                            expression.StartsWith("UnlockBuilding(", StringComparison.Ordinal) ||
                            expression.StartsWith("SpawnFxOnGDPoint(", StringComparison.Ordinal)) continue;
                        Match replace = Replace.Match(expression);
                        Match spawn = Spawn.Match(expression);
                        if (upgrade.After != null || (!replace.Success && !spawn.Success))
                        {
                            supported = false;
                            break;
                        }
                        if (replace.Success)
                        {
                            upgrade.Before = replace.Groups[1].Value;
                            upgrade.After = replace.Groups[2].Value;
                        }
                        else
                        {
                            upgrade.After = spawn.Groups[1].Value;
                            upgrade.Point = spawn.Groups[2].Value;
                            upgrade.Scene = spawn.Groups[3].Value;
                        }
                    }
                    if (supported && upgrade.After != null) definitions[def.id] = upgrade;
                }
            }
        }

        private static Upgrade FindAreaUpgrade(BuildingDef def, string[] expressions, string lockPurchase)
        {
            var upgrade = new Upgrade { Def = def, AreaPoints = new Dictionary<string, bool>() };
            foreach (string expression in expressions)
            {
                if (expression == lockPurchase || UnlockBuild.IsMatch(expression) || RevealTech.IsMatch(expression) ||
                    SetWorldParameter.IsMatch(expression) || Inspiration.IsMatch(expression)) continue;
                var enable = EnablePoint.Match(expression);
                var disable = DisablePoint.Match(expression);
                if (enable.Success || disable.Success)
                {
                    string point = (enable.Success ? enable : disable).Groups[1].Value;
                    if (upgrade.AreaPoints.ContainsKey(point)) return null;
                    upgrade.AreaPoints.Add(point, enable.Success);
                    continue;
                }
                var replace = Replace.Match(expression);
                if (!replace.Success || upgrade.Before != null) return null;
                upgrade.Before = replace.Groups[1].Value;
                upgrade.After = replace.Groups[2].Value;
            }
            return upgrade.AreaPoints.Values.Any(enabled => enabled) ? upgrade : null;
        }

        private static bool InSession => Enabled && CoopBuildSync.Enabled && NetworkManager.Singleton?.IsListening == true;

        internal static bool WorldOnly(FlowNode node)
        {
            var script = node.graph?.agent?.GetComponent<GlobalFlowScript>();
            return script != null && worldOnlyFlows.TryGetValue(script, out _);
        }

        private static bool KeepControl(Flow_SetControlActive __instance, Flow flow, FlowOutput ___out)
        {
            if (!WorldOnly(__instance)) return true;
            ___out.Call(flow);
            return false;
        }

        private static bool KeepFade(Flow_Fade __instance, Flow flow, FlowOutput ___out, FlowOutput ___onMiddle, FlowOutput ___onFinished)
        {
            if (!WorldOnly(__instance)) return true;
            ___onMiddle?.Call(flow);
            ___out.Call(flow);
            ___onFinished.Call(flow);
            return false;
        }

        private static bool KeepSound(Flow_PlaySound __instance, Flow flow, FlowOutput ___out)
        {
            if (!WorldOnly(__instance)) return true;
            ___out.Call(flow);
            return false;
        }

        internal static void Reset() => activeReplays.Clear();

        private static bool TownPurchasePrefix(UITownBuildingWindow __instance, TownBuildingDef buildData, List<NeedItemData> needItems)
        {
            if (!InSession) return true;
            var menu = CoopDiagnostics.GetMember(__instance, "data") as UITownBuildingWindowData;
            var lot = menu?.AssignedWgo?.Data;
            if (lot?.Definition.interactionType != WGODef.InteractionType.TownBuildingPlace) return true;
            if (CoopTransfers.BeginUpgrade(lot.UniqueId.Id, TownPurchase + buildData.id, string.Empty,
                needItems.Select(need => need.id).ToArray()))
                __instance.Close();
            return false;
        }

        private static bool ScriptPrefix(UIBuildingWindow __instance, BuildData buildData, List<NeedItemData> needItems)
        {
            if (!InSession || buildData?.BuildingMode != BuildingDef.BuildingMode.Script) return true;
            LoadCatalog();
            if (!definitions.ContainsKey(buildData.Definition.id)) return true;
            var menu = CoopDiagnostics.GetMember(__instance, "data") as UIBuildingWindowData;
            if (Request(menu?.AssignedWgo?.Data, buildData.Definition, null, needItems))
                __instance.Close();
            return false;
        }

        private static bool TargetedPrefix(UpgradeBuildPointer __instance, BuildData ___buildData, bool ___shownAsActive, ref bool __result)
        {
            if (!InSession || ___buildData?.Definition == null) return true;
            LoadCatalog();
            if (!definitions.ContainsKey(___buildData.Definition.id)) return true;
            var manager = LazySingleton<BuildManager>.Instance;
            var builder = CoopDiagnostics.GetMember(manager, "currentBuildDesk") as Wgo;
            var target = manager.BuildController.CurrentFullCoverSoftHintArea?.GetComponentInParent<Wgo>();
            pointerCosts.TryGetValue(__instance, out List<NeedItemData> selected);
            __result = ___shownAsActive && target?.Data != null && Request(builder?.Data, ___buildData.Definition, target.Data, selected);
            return false;
        }

        private static bool TargetedInputPrefix(BuildPointer __instance, ref bool __result)
        {
            if (!InSession || !(__instance.PointerObject is UpgradeBuildPointer pointer) || pointer.BuildData?.Definition == null)
                return true;
            LoadCatalog();
            if (!definitions.ContainsKey(pointer.BuildData.Definition.id)) return true;
            // The native input method fires BuildBuilding as soon as the pointer returns true.
            // For a request, only the host fires it, after charging and applying the upgrade.
            __result = pointer.TryDoBuildAction();
            if (__result) LazyAudio.PlayAndForget("build_place");
            return false;
        }

        private static void RememberPointerCosts(WgoBuildPointer __instance, List<NeedItemData> itemNeeds)
        {
            if (__instance is UpgradeBuildPointer pointer)
            {
                pointerCosts.Remove(pointer);
                if (itemNeeds != null) pointerCosts.Add(pointer, itemNeeds);
            }
        }

        private static bool Request(WgoData builder, BuildingDef def, WgoData target, List<NeedItemData> selected)
        {
            return builder != null && CoopTransfers.BeginUpgrade(builder.UniqueId.Id, def.id,
                target?.UniqueId.Id ?? string.Empty, selected?.Select(need => need.id).ToArray() ?? Array.Empty<string>());
        }

        internal static bool TryPurchase(ulong sender, PlayerData actor, Inventory bag, string builderId,
            string defId, string targetId, string[] selected, out Dictionary<string, int> used)
        {
            used = new Dictionary<string, int>();
            if (!Guid.TryParse(builderId, out _)) return false;
            var save = MainGame.Instance.GameSave;
            WorldData world = save.worldData;
            var builder = world.GetWgoData(SGuid.Parse(builderId));
            if (defId == CoopMercenarySync.UnlockSquadSlot)
                return CoopMercenarySync.TryPurchaseSquadSlot(sender, actor, bag, builder, targetId, selected, used);
            if (!InSession) return false;
            LoadCatalog();
            if (defId.StartsWith(TownPurchase, StringComparison.Ordinal))
                return TryTownPurchase(sender, actor, bag, builder, defId.Substring(TownPurchase.Length), selected, used);
            if (!definitions.TryGetValue(defId, out Upgrade upgrade) || builder == null ||
                !upgrade.Def.buildsIn.Contains(builder.id) ||
                (sender == NetworkManager.ServerClientId ? actor.currentGameSceneId : CoopSceneSync.SceneOf(sender)) != builder.WorldId ||
                (actor.position.Value - builder.Position).sqrMagnitude > 24f * 24f ||
                upgrade.Def.isNeedsUnlock && !save.knowledgeSystem.unlockedBuildings.Contains(defId) ||
                save.knowledgeSystem.lockedBuildings.Contains(defId) ||
                upgrade.Def.HasLimits && upgrade.Def.currentLimitExpression.EvaluateInt() >= upgrade.Def.limitMax)
                return false;

            WgoData target;
            if (upgrade.Targeted)
            {
                if (!Guid.TryParse(targetId, out _)) return false;
                target = world.GetWgoData(SGuid.Parse(targetId));
                var view = target == null ? null : GameScene.GetWgoViewGlobal(target.UniqueId);
                if (target == null || target.id == upgrade.After || target.WorldId != builder.WorldId ||
                    target.WorldZoneData != builder.WorldZoneData || !ValidTargetArea(target, view, upgrade.Def.customBuildAreaId)) return false;
            }
            else
            {
                if (!CanRestore(world, upgrade)) return false;
                target = upgrade.UsesBuilder ? builder : upgrade.Spawns ? null : world.GetWgoData(upgrade.Before);
            }

            var inventory = new MultiInventory(bag);
            var storage = builder.WorldZoneData == null ? null : new MultiInventory(builder.WorldZoneData);
            if (storage != null) inventory.Add(storage);
            var costs = SelectCosts(upgrade.Def.needItems, selected, inventory);
            if (costs == null || !inventory.HasItemsById(costs)) return false;
            var before = costs.Select(cost => cost.id).Distinct().ToDictionary(id => id, id => bag.Data.GetTotalCountInInventory(id));

            GlobalFlowScript flow = null;
            if (upgrade.Script != null)
            {
                if (target == null || !CoopPartyRules.CanLeadStory(sender)) return false;
                var net = NetworkManager.Singleton;
                var sourceId = target.UniqueId.Id;
                flow = GlobalScriptsManager.RunFlowScript(upgrade.Script, () =>
                {
                    if (NetworkManager.Singleton != net || net?.IsHost != true || MainGame.WorldData != world) return;
                    if (HasReplacement(world, target, upgrade.After))
                        CoopBuildSync.PublishScriptUpgrade(sourceId, defId);
                    else
                        log.LogWarning("Station upgrade produced no world result: " + defId);
                });
                if (flow == null) return false;
                if (sender != NetworkManager.ServerClientId) worldOnlyFlows.Add(flow, new object());
            }

            foreach (LazyExpression expression in upgrade.Def.expressionAfterBuilding)
            {
                string raw = (expression.GetRawExpressionString() ?? "").Trim().TrimEnd(';');
                if (flow != null && FlowEvent.IsMatch(raw) || upgrade.AreaPoints != null && Inspiration.IsMatch(raw)) continue;
                if (upgrade.Targeted) expression.EvaluateBool(target);
                else expression.EvaluateBool();
            }
            WgoData result = upgrade.UsesBuilder ? builder :
                upgrade.Spawns ? FindSpawn(world, upgrade) : target?.id == upgrade.After ? target : null;
            if (upgrade.NewPoint != null && !PointState(world, upgrade, upgraded: true) ||
                upgrade.AreaPoints != null && !AreaPointsApplied(world, upgrade)) result = null;
            if (result == null && flow == null)
            {
                save.knowledgeSystem.lockedBuildings.Remove(defId);
                log.LogWarning("Station upgrade produced no world result: " + defId);
                return false;
            }

            inventory.RemoveItems(costs);
            if (upgrade.AreaPoints != null)
            {
                // Inspiration is additive. Award it once after the host commits the purchase.
                // The existing talent sync publishes the resulting state to the party.
                foreach (var expression in upgrade.Def.expressionAfterBuilding)
                    if (Inspiration.IsMatch((expression.GetRawExpressionString() ?? "").Trim().TrimEnd(';'))) expression.EvaluateBool();
            }
            foreach (var item in before)
            {
                int paid = item.Value - bag.Data.GetTotalCountInInventory(item.Key);
                if (paid > 0) used.Add(item.Key, paid);
            }
            if (storage != null)
            {
                foreach (SGuid id in builder.WorldZoneData.wgoDataList)
                {
                    var wgo = world.GetWgoData(id);
                    if (wgo != null && storage.inventoryList.Contains(wgo.Inventory))
                        CoopContainerSync.PublishNow(id.Id);
                }
            }
            if (flow != null) flow.FireEvent(upgrade.Event);
            else CoopBuildSync.PublishUpgrade(result, defId, upgrade.Spawns);
            if (CoopPartyRules.CanLeadStory(sender))
                GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.BuildBuilding, upgrade.Def.wgoId);
            log.LogInfo("Station upgrade: applied " + defId + " at " + (result ?? target).WorldId + " for " + CoopSession.NameFor(sender) + ".");
            return true;
        }

        private static bool TryTownPurchase(ulong sender, PlayerData actor, Inventory bag, WgoData lot,
            string definition, string[] selected, Dictionary<string, int> used)
        {
            if (lot == null || lot.IsHidden || !lot.IsInteractable || lot.CraftComponent.IsStarted ||
                lot.Definition.interactionType != WGODef.InteractionType.TownBuildingPlace)
                return RejectTownPurchase(definition, "the lot is unavailable");
            if ((sender == NetworkManager.ServerClientId ? actor.currentGameSceneId : CoopSceneSync.SceneOf(sender)) != lot.WorldId ||
                (actor.position.Value - lot.Position).sqrMagnitude > 12f * 12f ||
                (!CoopPartyRules.CanLeadStory(sender)))
                return RejectTownPurchase(definition, "the keeper cannot use this lot from their current position or role");

            TownBuildingDef building = lot.TownBuildingWgoComponent.GetAvailableBuildings(lot).Find(def => def.id == definition);
            if (building == null) return RejectTownPurchase(definition, "this building is unavailable at the lot");
            if (!building.dontPlaceBuildingOnWgo && lot.TownBuildingWgoComponent.SceneConfiguration == null)
                return RejectTownPurchase(definition, "the lot has no scene configuration");
            var requirements = new GameRes();
            foreach (var requirement in building.upgradeRequirements)
                requirements.Add(requirement.name, requirement.expression.EvaluateFloat());
            if (!actor.IsEnoughRes(requirements)) return RejectTownPurchase(definition, "the keeper does not meet the building requirements");

            var inventory = new MultiInventory(bag);
            var costs = SelectCosts(building.needItems, selected, inventory);
            if (costs == null) return RejectTownPurchase(definition, "the selected materials do not match the recipe");
            costs = costs.GroupBy(cost => cost.id)
                .Select(group => new NeedItemData(group.Key, group.Sum(cost => cost.GetCount()))).ToList();
            if (!inventory.HasItemsById(costs)) return RejectTownPurchase(definition, "the request does not contain enough materials");
            var before = costs.ToDictionary(cost => cost.id, cost => bag.Data.GetTotalCountInInventory(cost.id));
            string craftId = "town_building_craft:" + building.id;
            var craft = new CraftElement(craftId, 1, new CraftParamsData(craftId, lot));
            CoopBuildSync.ConstructTownBuilding(lot, craft);
            if (MainGame.WorldData.GetWgoData(lot.UniqueId) != null) return RejectTownPurchase(definition, "the native craft did not replace the lot");
            inventory.RemoveItems(costs);
            foreach (var item in before)
            {
                int paid = item.Value - bag.Data.GetTotalCountInInventory(item.Key);
                if (paid > 0) used[item.Key] = paid;
            }
            log.LogInfo("Town construction: applied " + definition + " at " + lot.id + " for " + CoopSession.NameFor(sender) + ".");
            return true;
        }

        private static bool RejectTownPurchase(string building, string reason)
        {
            if (CoopDiagnostics.Detailed) log.LogInfo("Town construction: refused " + building + " because " + reason + ".");
            return false;
        }

        private static bool ValidTargetArea(WgoData target, Wgo view, string areaId)
        {
            // The pointer validates the area on the purchasing machine. If the scene is
            // unloaded on the host, validate the native station definition from saved data.
            return view != null
                ? view.GetComponentsInChildren<BuildArea>(true).Any(area => area.Id == areaId)
                : areaId == "conveyor_starge_upgrade" && target.id == "conveyor_storage_t1";
        }

        private static List<NeedItemData> SelectCosts(List<NeedItemData> needs, string[] selected, MultiInventory inventory)
        {
            if (selected.Length != 0 && selected.Length != needs.Count) return null;
            var costs = new List<NeedItemData>();
            for (int i = 0; i < needs.Count; i++)
            {
                NeedItemData need = needs[i];
                int quantity = need.GetCount();
                string itemId = selected.Length == 0 ? need.id : selected[i];
                if (need.IsGroup)
                {
                    if (!need.TryGetGroupItemDefs(out List<ItemDef> options)) return null;
                    if (selected.Length == 0)
                        itemId = options.FirstOrDefault(option => inventory.HasItemQuantity(option.id, quantity))?.id;
                    if (!options.Any(option => option.id == itemId)) return null;
                }
                else if (itemId != need.id) return null;
                costs.Add(new NeedItemData(itemId, quantity));
            }
            return costs;
        }

        private static WgoData FindSpawn(WorldData world, Upgrade upgrade, bool includeSuccessor = false)
        {
            var point = world.gdPointsData.GetGDPointDataById(upgrade.Point);
            return point == null ? null : world.GetGameSceneDataById(upgrade.Scene)?.wgoDataList.FirstOrDefault(item =>
                (item.id == upgrade.After || includeSuccessor && item.id == upgrade.SupersededBy) &&
                (item.Position - point.Position).sqrMagnitude < 1f);
        }

        private static bool CanRestore(WorldData world, Upgrade upgrade)
        {
            if (upgrade.NewPoint != null) return PointState(world, upgrade, upgraded: false);
            if (upgrade.AreaPoints != null)
            {
                if (!AreaPointsExist(world, upgrade)) return false;
                if (upgrade.UsesBuilder) return !AreaPointsApplied(world, upgrade);
            }
            if (upgrade.Spawns)
                return world.GetGameSceneDataById(upgrade.Scene) != null &&
                    world.gdPointsData.GetGDPointDataById(upgrade.Point) != null && FindSpawn(world, upgrade, includeSuccessor: true) == null;
            return world.GetWgoData(upgrade.Before) is WgoData original && !HasReplacement(world, original, upgrade.After);
        }

        private static bool PointState(WorldData world, Upgrade upgrade, bool upgraded) =>
            world.GetWorldZoneDataById(upgrade.QualityZone) != null &&
            world.gdPointsData.GetGDPointDataById(upgrade.OldPoint)?.Enabled == !upgraded &&
            world.gdPointsData.GetGDPointDataById(upgrade.NewPoint)?.Enabled == upgraded;

        private static bool AreaPointsExist(WorldData world, Upgrade upgrade) =>
            upgrade.AreaPoints.Keys.All(point => world.gdPointsData.GetGDPointDataById(point) != null);

        private static bool AreaPointsApplied(WorldData world, Upgrade upgrade) =>
            upgrade.AreaPoints.All(point => world.gdPointsData.GetGDPointDataById(point.Key)?.Enabled == point.Value);

        private static bool HasReplacement(WorldData world, WgoData original, string definition) =>
            world.GetWgoDataList(definition).Any(item =>
                item.WorldId == original.WorldId && (item.Position - original.Position).sqrMagnitude < 1f);

        internal static void Recover(GameSave save)
        {
            if (!Enabled || !CoopBuildSync.Enabled || save == null) return;
            LoadCatalog();
            foreach (string id in save.knowledgeSystem.lockedBuildings.ToArray())
            {
                if (definitions.TryGetValue(id, out Upgrade upgrade) && !upgrade.Targeted &&
                    CanRestore(save.worldData, upgrade))
                {
                    save.knowledgeSystem.lockedBuildings.Remove(id);
                    log.LogInfo("Station upgrade: restored purchase option for " + id + ".");
                }
            }
        }

        internal static void ApplyResult(string objectId, string defId, bool spawned)
        {
            LoadCatalog();
            if (!definitions.TryGetValue(defId, out Upgrade upgrade) || !Guid.TryParse(objectId, out _)) return;
            var save = MainGame.Instance.GameSave;
            var data = save.worldData.GetWgoData(SGuid.Parse(objectId));
            if (data == null) return;
            if (upgrade.NewPoint != null)
            {
                if (spawned || !upgrade.Def.buildsIn.Contains(data.id) || !PointState(save.worldData, upgrade, upgraded: false)) return;
                foreach (var expression in upgrade.Def.expressionAfterBuilding) expression.EvaluateBool();
                return;
            }
            if (upgrade.AreaPoints != null)
            {
                bool replaced = upgrade.After != null && data.id == upgrade.After;
                if (spawned || !AreaPointsExist(save.worldData, upgrade) ||
                    (upgrade.UsesBuilder ? !upgrade.Def.buildsIn.Contains(data.id) : data.id != upgrade.Before && !replaced) ||
                    (upgrade.UsesBuilder || replaced) && AreaPointsApplied(save.worldData, upgrade) &&
                    save.knowledgeSystem.lockedBuildings.Contains(defId)) return;
                foreach (var expression in upgrade.Def.expressionAfterBuilding)
                {
                    string raw = (expression.GetRawExpressionString() ?? "").Trim().TrimEnd(';');
                    if (Inspiration.IsMatch(raw) || replaced && Replace.IsMatch(raw)) continue;
                    expression.EvaluateBool();
                }
                return;
            }
            if (upgrade.Script != null)
            {
                if (data.id != upgrade.Before || HasReplacement(save.worldData, data, upgrade.After) ||
                    !activeReplays.Add(defId)) return;
                var flow = GlobalScriptsManager.RunFlowScript(upgrade.Script, () => activeReplays.Remove(defId));
                if (flow == null)
                {
                    activeReplays.Remove(defId);
                    return;
                }
                save.knowledgeSystem.LockBuilding(defId);
                worldOnlyFlows.Add(flow, new object());
                flow.FireEvent(upgrade.Event);
                return;
            }
            if (!spawned && data.id != upgrade.After && (upgrade.Targeted || data.id == upgrade.Before))
                save.worldData.ChangeWgoData(data, upgrade.After);
            if (data.id == upgrade.After && !upgrade.Targeted)
                save.knowledgeSystem.LockBuilding(defId);
        }
    }
}

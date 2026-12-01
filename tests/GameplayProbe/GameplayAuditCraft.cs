using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string AuditCraft(string[] args)
    {
        var player = MainGame.PlayerData;
        var controller = MainGame.PlayerController;
        var rows = new StringBuilder();
        var jobs = args[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (args[1] == "balance") return AuditCraftBalance();
        if (args[1] == "trace-errors") return TraceAuditCraftErrors();
        if (args[1] == "receipts") return AuditCraftReceipts();
        if (args[1] == "arm-receipts")
        {
            ArmAuditReceipts(jobs);
            return "Armed " + jobs.Length;
        }
        if (args[1] == "supply") return SupplyAuditCrafts(jobs);
        if (args[1] == "anchor")
        {
            auditCraftAnchor = player.position.Value;
            auditCraftExtensions.Clear();
            return "Recipe audit anchor recorded";
        }
        if (args[1] == "fixture")
        {
            AppendCatalogRow(rows, "object", "station", "recipe", "result");
            for (int index = 0; index < jobs.Length; index++)
            {
                string[] pair = jobs[index].Split('=');
                var position = auditCraftAnchor + new Vector3(-3 + 2 * (index % 4), 0, 2 + 2 * (index / 4));
                if (pair[1].EndsWith("_zombie_craft", StringComparison.Ordinal))
                {
                    var scene = MainGame.WorldData.GetGameSceneDataById(player.currentGameSceneId);
                    var builderId = pair[0] == "mine_ore_coal_crafter" ? "builder_mine" :
                        pair[0] == "sawmill_wood_crafter" ? "builder_sawmill" : "builder_clay_sand";
                    var builder = MainGame.WorldData.GetWgoData(builderId);
                    var anchor = builder?.Position ?? position;
                    var zone = builder?.WorldZoneData ?? scene.worldZones.Where(candidate => candidate.IsContainer && candidate.IsActive)
                        .OrderBy(candidate => (candidate.Center - anchor).sqrMagnitude).FirstOrDefault();
                    if (zone != null) position = zone.Center;
                }
                WgoData station = null;
                try
                {
                    station = MakeAuditStation(pair[0], position, player.currentGameSceneId, pair.Length > 2 ? pair[2] : "");
                    PlaceAuditStation(controller, station);
                    var definition = GameBalance.GetCraftDefBase(pair[1]);
                    if (!string.IsNullOrEmpty(definition.extensionNeedId))
                    {
                        var extension = MakeAuditStation(definition.extensionNeedId, position + Vector3.right, player.currentGameSceneId);
                        extension.AddWorkbenchParent(station.UniqueId);
                        PlaceAuditStation(controller, extension);
                        auditCraftExtensions[station.UniqueId] = extension.UniqueId;
                        station.AddWorkbenchExtension(extension.UniqueId);
                    }
                    AppendCatalogRow(rows, station.UniqueId.Id, pair[0], pair[1], "Placed");
                }
                catch (Exception exception)
                {
                    if (station != null && MainGame.WorldData.GetWgoData(station.UniqueId) != null) RemoveAuditStation(station);
                    AppendCatalogRow(rows, "", pair[0], pair[1], exception.GetBaseException().Message);
                }
            }
            return rows.ToString().TrimEnd('\r', '\n');
        }
        AppendCatalogRow(rows, "object", "station", "recipe", "active", "status", "ticks", "total", "icon", "stock",
            "preview", "previewCount", "consumed", "result", "extension");
        foreach (string entry in jobs)
        {
            string[] pair = entry.Split('=');
            var station = MainGame.WorldData.GetWgoData(SGuid.Parse(pair[0]));
            var def = GameBalance.GetCraftDefBase(pair[1]);
            if (station == null)
            {
                AppendCatalogRow(rows, pair[0], "", pair[1], "", "", 0, 0, false, "", "", 0, "", "Missing");
                continue;
            }
            var craft = station.CraftComponent;
            var bag = player.Inventory;
            List<(string Id, int Count)> ingredients = new List<(string, int)>();
            OutputPreview preview = null;
            string consumed = "";
            string result;
            try
            {
                switch (args[1])
                {
                    case "learn":
                        MainGame.Instance.GameSave.knowledgeSystem.unlockedCrafts.Add(def.id);
                        result = craft.AvailableCrafts.Any(recipe => recipe.id == def.id) ? "Available" : "Unavailable";
                        break;
                    case "qualify":
                        controller.SetPosition(station.Position + Vector3.back);
                        QualifyAuditCraft(station, def, controller);
                        result = "Qualified";
                        break;
                    case "stock":
                        result = StockAuditCraft(station, def);
                        break;
                    case "start":
                    case "start-accounted":
                        controller.SetPosition(station.Position + Vector3.back);
                        result = StartAuditCraft(station, craft, def, controller, bag, ingredients, out consumed, args[1] == "start");
                        preview = def.GetOutputPreview(station);
                        break;
                    case "work":
                        if (craft.CurrentCraftElement?.CraftId != def.id)
                        {
                            result = "No active job";
                            break;
                        }
                        controller.SetPosition(station.Position + Vector3.back);
                        if (craft.Status == CraftComponentStatus.ReadyToFinishAutoCraft &&
                            GameScene.GetWgoViewGlobal(station.UniqueId)?.InteractionHandler is CraftInteractionHandler readyToCollect)
                        {
                            readyToCollect.HasInteraction(controller);
                            result = readyToCollect.Interact2(controller) ? "Collected" : "Collect refused";
                            break;
                        }
                        var tool = controller.GetToolForWorkOnCraft(station, def);
                        if (tool.IsEmpty)
                        {
                            result = "No tool";
                            break;
                        }
                        var energy = PlayerEnergyGameResSystem.GetSystem();
                        energy.Set(energy.Max);
                        controller.SetCraftActivity(station);
                        int hits = args.Length > 3 ? int.Parse(args[3]) : 1;
                        try
                        {
                            for (int hit = 0; hit < hits && craft.CurrentCraftElement?.CraftId == def.id; hit++)
                                controller.WorkerActivity.UseTool(tool, 1);
                        }
                        finally { controller.ClearWorkActivity(); }
                        result = "Worked";
                        break;
                    case "advance-timed":
                        if (craft.CurrentCraftElement?.CraftId != def.id)
                        {
                            result = "No active job";
                            break;
                        }
                        float timeStep = args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 1f;
                        for (int step = 0; step < 20 && craft.IsAutoCraftable && craft.Status == CraftComponentStatus.Started &&
                            !craft.HasPreFinishUpdate && craft.CurrentCraftElement?.CraftId == def.id; step++)
                            craft.Update(timeStep);
                        if (craft.HasPreFinishUpdate && craft.CurrentCraftElement?.CraftId == def.id)
                            craft.PreFinishUpdate(1f);
                        result = "Advanced";
                        break;
                    case "state":
                        result = "Present";
                        break;
                    case "remove-fixture":
                        RemoveAuditStation(station);
                        result = "Fixture removed";
                        break;
                    default:
                        throw new ArgumentException("Unknown craft audit action " + args[1]);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Craft audit {args[1]} failed for {station.id}/{def.id}: {exception}");
                result = exception.GetBaseException().Message;
            }
            var current = craft.CurrentCraftElement;
            var view = GameScene.GetWgoViewGlobal(station.UniqueId);
            bool icon = view != null && view.GetWidgetData().Any(widget => widget.GetType().Name == "UICraftHintWidgetData");
            var stock = station.CraftInventory?.Data?.Inventory;
            AppendCatalogRow(rows, pair[0], station.id, pair[1], current?.CraftId, craft.Status, current?.ProgressTicks ?? 0,
                current?.TotalProgressTicks ?? 0, icon, stock == null ? "" : string.Join(",", stock
                    .GroupBy(item => item.id).OrderBy(group => group.Key, StringComparer.Ordinal).Select(group => group.Key + ":" + group.Sum(item => item.Count))),
                preview?.itemId, preview?.count, consumed, result,
                string.IsNullOrEmpty(def.extensionNeedId) || station.AttachedWorkbenchExtensions.Any(extension =>
                    MainGame.WorldData.GetWgoData(extension)?.id == def.extensionNeedId));
        }
        return rows.ToString().TrimEnd('\r', '\n');
    }

    private static Vector3 auditCraftAnchor;
    private static readonly Dictionary<SGuid, SGuid> auditCraftExtensions = new Dictionary<SGuid, SGuid>();

    private static string TraceAuditCraftErrors()
    {
        Type harmonyType = T("HarmonyLib.Harmony"), methodType = T("HarmonyLib.HarmonyMethod");
        object harmony = Activator.CreateInstance(harmonyType, "gk2.reliability.craft-errors");
        object report = Activator.CreateInstance(methodType, typeof(GameplayProbe).GetMethod(nameof(ReportCraftError), Flags));
        var patch = harmonyType.GetMethods().Single(method => method.Name == "Patch" && method.GetParameters().Length == 5);
        foreach (var method in new[] {
            typeof(ConveyorCraftElement).GetMethod(nameof(ConveyorCraftElement.Start)),
            typeof(WgoData).GetMethod(nameof(WgoData.OnCraftStart)),
            typeof(WgoData).GetMethod(nameof(WgoData.NotifyApplyTool)),
            typeof(ConditionalDrawer).GetMethod("EvaluateByEvent", Flags),
            typeof(ConditionalDrawerRule).GetMethod("Evaluate", Flags),
            typeof(CraftComponent).GetProperty(nameof(CraftComponent.Status)).SetMethod
        })
            patch.Invoke(harmony, new[] { (object)method, null, null, null, report });
        return "Craft exception tracing active";
    }

    private static void ReportCraftError(MethodBase __originalMethod, Exception __exception)
    {
        if (__exception != null) Debug.LogWarning($"Craft audit trace in {__originalMethod.DeclaringType.Name}.{__originalMethod.Name}: {__exception}");
    }

    private static WgoData MakeAuditStation(string id, Vector3 position, string scene, string tag = "")
    {
        if (!GameBalance.Me.conveyorWgosCache.TryGetValue(id, out var definition))
            return new WgoData(id, position, scene, tag);
        return new ConveyorWgoData(definition.conveyorType, id, position, scene) { CustomTag = tag };
    }

    private static void PlaceAuditStation(PlayerController controller, WgoData station)
    {
        T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags)
            .Invoke(null, new object[] { controller.CurrentGameScene, station });
    }

    private static void RemoveAuditStation(WgoData station)
    {
        var remove = T("GK2Coop.CoopBuildSync").GetMethod("TestRemove", Flags);
        if (auditCraftExtensions.TryGetValue(station.UniqueId, out var extensionId))
        {
            var extension = MainGame.WorldData.GetWgoData(extensionId);
            if (extension != null) remove.Invoke(null, new object[] { extension });
            auditCraftExtensions.Remove(station.UniqueId);
        }
        remove.Invoke(null, new object[] { station });
    }

    private static string StockAuditCraft(WgoData station, CraftDefBase definition)
    {
        var stationNeeds = station is ConveyorWgoData && definition is CraftDef { isConveyorCraft: true }
            ? definition.needItemsFromWgo.Concat(definition.needItems).ToArray()
            : definition.needItemsFromWgo.ToArray();
        if (stationNeeds.Length == 0) return "No station stock required";
        var inventory = station.CraftableObjectInventory;
        foreach (var need in stationNeeds)
        {
            string id = AuditIngredient(need);
            int count = need.GetCount(station);
            int existing = inventory.Data.GetTotalCountInInventory(id);
            if (count > existing && !inventory.AddItemToInventory(new Item(id, count - existing)))
                return "Cannot stock " + id;
        }
        T("GK2Coop.CoopContainerSync").GetMethod("PublishNow", Flags).Invoke(null, new object[] { station.UniqueId.Id });
        return "Stocked";
    }

    private static string StartAuditCraft(WgoData station, CraftComponent craft, CraftDefBase definition,
        PlayerController controller, Inventory bag, List<(string Id, int Count)> ingredients, out string consumed, bool supply)
    {
        consumed = "";
        var recipe = craft.AvailableCrafts.FirstOrDefault(candidate => candidate.id == definition.id);
        if (recipe == null) return "Unavailable";
        QualifyAuditCraft(station, recipe, controller);
        var requirements = recipe.needItems.Select(need => need.IsGroup ? new NeedItemData(AuditIngredient(need), need.count) : need).ToList();
        bool conveyorRecipe = recipe is CraftDef { isConveyorCraft: true };
        bool conveyorStock = station is ConveyorWgoData && conveyorRecipe;
        foreach (var need in requirements)
            ingredients.Add((need.id, need.GetCount(station)));
        foreach (var group in ingredients.Where(_ => !conveyorStock).GroupBy(entry => entry.Id, StringComparer.Ordinal))
        {
            int count = group.Sum(ingredient => ingredient.Count);
            int existing = bag.Data.GetTotalCountInInventory(group.Key);
            if (count > existing && (!supply || !bag.AddItemToInventory(new Item(group.Key, count - existing))))
                return "Cannot supply " + group.Key;
        }
        var before = ingredients.Select(ingredient => ingredient.Id).Distinct(StringComparer.Ordinal)
            .ToDictionary(id => id, id => bag.Data.GetTotalCountInInventory(id), StringComparer.Ordinal);
        station.TrySetWorker(controller);
        try
        {
            var parameters = new CraftParamsData(recipe.id, station);
            parameters.RecalculateParams(requirements, controller);
            CraftElement job = conveyorRecipe
                ? new ConveyorCraftElement(recipe.id, 1, requirements, parameters)
                : new CraftElement(recipe.id, 1, requirements, parameters);
            var qualification = craft.GetStartCraftStatus(job);
            bool started = craft.TryStartCraft(job);
            consumed = string.Join(",", before.Select(ingredient =>
                ingredient.Key + ":" + (ingredient.Value - bag.Data.GetTotalCountInInventory(ingredient.Key))));
            return started ? "Started" : "Refused " + qualification;
        }
        finally { station.ClearWorker(); }
    }

    private static string AuditIngredient(NeedItemData need)
    {
        var item = need.IsGroup && need.TryGetGroupItemDefs(out var options) ? options.LastOrDefault()?.id : need.id;
        if (string.IsNullOrEmpty(item)) throw new InvalidOperationException("No native ingredient for " + need.id);
        return item;
    }

    private static void QualifyAuditCraft(WgoData station, CraftDefBase recipe, PlayerController controller)
    {
        GiveToolFor(MainGame.PlayerData, recipe, station);
        string talent = station.Definition.talent;
        int mastery = controller.GetMasteryLevelForTalentBranch(talent, recipe);
        int requirement = Math.Max(recipe.talentLock, recipe.isStarCraft ? 1 : 0);
        if (mastery < requirement && !string.IsNullOrEmpty(talent))
            MainGame.Instance.GameSave.talentSystemData.AddTalentValue(talent, requirement - mastery);
    }
}

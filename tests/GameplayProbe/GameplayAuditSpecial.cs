using System;
using System.Collections.Generic;
using System.Linq;
using LazyBearTechnology;

public sealed partial class GameplayProbe
{
    private static string AuditSpecial(string[] args)
    {
        if (args[1] == "building-catalog")
        {
            return string.Join("\n", GameBalance.Me.buildingDefs
                .Where(def => def.buildsIn.Any(builder => args.Skip(2).Contains(builder)))
                .Select(def => $"BUILD {def.id}\t{def.buildingMode}\t{def.wgoId}\t{string.Join(",", def.buildsIn)}\t" +
                    string.Join("; ", def.expressionAfterBuilding.Select(expression => expression.GetRawExpressionString()))));
        }
        if (args[1] == "autopsy-catalog")
        {
            var crafts = GameBalance.Me.craftsInCache[args[2]].OfType<CraftDef>();
            var pocket = GameBalance.GetAutopsyCraftDef(AutopsyTypeCraft.PocketExtract);
            return "Native pocket recipe " + pocket?.id + "\n" + string.Join("\n", crafts
                .Where(recipe => recipe.id.StartsWith("fake_", StringComparison.Ordinal) || recipe.id.Contains("pocket_extract"))
                .Select(recipe => $"{recipe.id}\taction={recipe.autopsyTypeCraft}\thidden={recipe.isHidden}\tduration={recipe.duration.GetRawExpressionString()}"));
        }

        var table = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
        if (table == null) return "Missing";
        var controller = MainGame.PlayerController;
        var view = GameScene.GetWgoViewGlobal(table.UniqueId);
        var component = table.CraftComponent;
        switch (args[1])
        {
            case "view":
            {
                bool hasProgress = view?.GetWidgetData().Any(widget => widget.GetType().Name == "UICraftHintWidgetData") == true;
                return $"{table.id} active={view?.gameObject.activeInHierarchy == true} " +
                       $"renderers={view?.GetComponentsInChildren<UnityEngine.Renderer>().Count(renderer => renderer.enabled) ?? 0} " +
                       $"progressWidget={hasProgress}";
            }
            case "describe":
            {
                var definition = (CraftDef)GameBalance.GetCraftDefBase(args[3]);
                return $"{table.id} handler={view?.InteractionHandler?.GetType().Name} point={table.Position} talent={table.Definition.talent} required={definition.talentLock} " +
                       $"instant={definition.skipQueue} fuel={definition.isFuelCraft} star={definition.isStarCraft} " +
                       $"needs={string.Join(",", definition.needItems.Select(need => AuditIngredient(need) + ":" + need.GetCount(table)))} " +
                       $"output={string.Join(",", definition.addItemsToWgoOnFinish.chanceOutputItems.Select(item => item.id))}";
            }
            case "interact":
            {
                var interaction = view?.InteractionHandler;
                if (interaction == null) return "No loaded interaction handler";
                interaction.OnInteractionTargetEnter(controller);
                return "Interacted " + interaction.Interact(controller);
            }
            case "collect":
                return "Collected " + (view?.InteractionHandler?.HasInteraction2(controller) == true && view.InteractionHandler.Interact2(controller));
            case "state":
                return $"{table.id} job={component.CurrentCraftElement?.CraftId ?? "none"} status={component.Status} " +
                       $"progress={component.CurrentCraftElement?.ProgressTicks ?? 0} stored={Items(table.Inventory)} craft={Items(table.CraftInventory)} " +
                       $"bodies={string.Join(",", table.Inventory.Data.Inventory.Where(item => item.Definition.itemGroupIds.Contains("body")).Select(item => $"{item.id}:{item.UniqueId.Id}"))}";
            case "resurrection-state":
            {
                var body = table.Inventory.GetItemByGroupId("body");
                var worker = body.IsEmpty ? null : MainGame.ZombieSystemData.GetZombie(body.UniqueId);
                return $"prepared={table.GetGameResInt("resurrection_prepared")} body={body.id}:{(body.IsEmpty ? "none" : body.UniqueId.Id)} " +
                       $"registered={worker != null} job={component.CurrentCraftElement?.CraftId ?? "none"} state={component.Status}";
            }
            case "insert-body":
            {
                var player = MainGame.PlayerData;
                if (!player.TryGetOverheadItem(item => item.id == "body_corpse", out var body)) return "No carried corpse";
                player.InsertOverheadItemTo(table, body);
                return "Body on table " + table.Inventory.GetItemByGroupId("body").UniqueId.Id;
            }
            case "resurrection-prepare":
            {
                var player = MainGame.PlayerData;
                var data = new UIResurrectionWindowData(table);
                var collar = GameBalance.Me.itemDefs.First(def => def.type == ItemType.Collar && def.SkullsInBorders(data.WhiteSkulls, data.RedSkulls));
                player.Inventory.AddItemToInventory(new Item(collar.id, 1));
                player.Inventory.AddItemToInventory(new Item("resurrection_liquid", 1));
                data.OnCollarPressed(null);
                LazyUI.GetWindow<UIMultiInventoryWindow>().Close();
                data.Collar = player.Inventory.Data.Inventory.First(item => item.id == collar.id);
                var canPrepare = data.CanStartResurrection();
                try { if (canPrepare) data.onPrepareResurrectionButtonPressed(); }
                finally { table.ClearWorker(); }
                return $"Resurrection prepared={canPrepare} collar={collar.id} reason={data.CantStartResurrectionReason}";
            }
            case "resurrection-start":
            {
                if (table.GetGameResInt("resurrection_prepared") == 0) return "Resurrection not prepared";
                const string recipe = "corpse_zombie_transition";
                return "Resurrection started=" + component.TryStartCraft(new CraftElement(recipe, 1, new List<NeedItemData>(), new CraftParamsData(recipe, new GameRes())));
            }
            case "well-start":
            {
                const string recipe = "well_garden_water_respawn";
                var definition = GameBalance.GetCraftDef(recipe);
                QualifyAuditCraft(table, definition, controller);
                var parameters = new CraftParamsData(recipe, table);
                parameters.RecalculateParams(definition.needItems, controller);
                var element = new CraftElement(recipe, 1, parameters);
                var status = component.GetStartCraftStatus(element);
                component.AddToQueue(element, addToQueueTop: true);
                component.TryContinueFromQueue();
                return $"Well recharge status={status} current={component.CurrentCraftElement?.CraftId} " +
                       $"needsFromWell={string.Join(",", definition.needItemsFromWgo.Select(item => item.id + ":" + item.GetCount(table)))}";
            }
            case "zombie-seed":
            {
                var body = GameBalance.Me.GetData<BodyDef>("body_zombie_test_5").GenerateItem();
                var player = MainGame.PlayerData;
                var worker = MainGame.ZombieSystemData.CreateZombieDrop("zombie", player.position.Value, player.currentGameSceneId, body);
                var branch = worker.GetTalentBranch(table.Definition.talent);
                if (branch != null) branch.curTalentValue = 20;
                var toolType = table.Definition.toolAction.actionableTool;
                var tool = GameBalance.Me.itemDefs.FirstOrDefault(item => item.type == toolType && toolType != ItemType.None && toolType != ItemType.Hand);
                if (tool != null)
                {
                    var item = new Item(tool.id, 1);
                    body.Inventory.Add(item);
                    worker.equippedHand.SetGuid(item.UniqueId);
                }
                if ((table.id == "clay_zombie_crafter" || table.id == "sand_zombie_crafter") &&
                    table.GetGDPointData("zombie_clay_sand_crafter_gd_point") == null)
                {
                    var point = new GDPointData("zombie_clay_sand_crafter_gd_point", null, table.UniqueId.GetHashCode(),
                        table.Position + UnityEngine.Vector3.right, Direction.Down, table.WorldId, isWaypoint: false, enabled: true);
                    table.gdPointsData.Add(point);
                }
                player.AddOverheadItem(body);
                return "Zombie " + worker.UniqueId.Id + " tool=" + tool?.id;
            }
            case "zombie-state":
            {
                var worker = table.Worker as ZombieWgoData;
                return $"worker={worker?.UniqueId.Id} type={worker?.ZombieType} job={component.CurrentCraftElement?.CraftId ?? "none"} " +
                       $"state={component.Status} progress={component.CurrentCraftElement?.ProgressTicks ?? 0} dockCount={view?.DockPoints?.Count} " +
                       $"stock={Items(table.Inventory)} craft={Items(table.CraftInventory)}";
            }
            case "zombie-storage":
            {
                var zone = table.WorldZoneData;
                if (zone == null) return "Missing native work zone";
                string stockId = table.id.StartsWith("stone_", StringComparison.Ordinal) ? "stone_container" :
                    table.id.StartsWith("marble_", StringComparison.Ordinal) ? "marble_container" :
                    table.id == "sawmill_wood_crafter" ? "sawmill_wood_container" : "chest_rough";
                var stock = new WgoData(stockId, zone.Center + UnityEngine.Vector3.back, table.WorldId);
                if (table.Definition.interactionType == WGODef.InteractionType.ZombieCarrier)
                {
                    var output = GameBalance.GetCraftDef(args[3]).outputItems.chanceOutputItems.First().id;
                    if (!stock.Definition.OpenInMultiInventory || !stock.Inventory.CanAddItemToInventory(new Item(output, 1)))
                        stock = new WgoData(stockId + "_conveyor", stock.Position, table.WorldId);
                }
                PlaceAuditStation(controller, stock);
                return "Storage " + stock.UniqueId.Id;
            }
            case "zombie-output":
            {
                var recipe = GameBalance.GetCraftDef(args[3]);
                var outputs = recipe.outputItems.chanceOutputItems.Select(item => item.id).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray();
                return string.Join(";", outputs.Select(id => id + ":" + (table.WorldZoneData?.MultiInventoryWgoDatas.Sum(stock => stock.Inventory.Data.GetTotalCountInInventory(id)) ?? 0)));
            }
            case "zombie-finish":
            {
                if (!(table.Worker is ZombieWgoData worker) || component.CurrentCraftElement == null) return "No live worker job";
                switch (table.Definition.interactionType)
                {
                    case WGODef.InteractionType.ZombieClay:
                    case WGODef.InteractionType.ZombieSand:
                    case WGODef.InteractionType.ZombieMine:
                    case WGODef.InteractionType.ZombieSawmill:
                        var finish = T($"GK2.FlowCanvasNodes.Flow_Finish{table.Definition.interactionType}Craft").GetMethod("FinishCraft");
                        finish.Invoke(null, new object[] { table, true });
                        break;
                    case WGODef.InteractionType.ZombieCarrier:
                        component.UpdateManual(component.CurrentCraftElement.TotalProgressTicks);
                        component.PreFinishUpdate(1f);
                        var cargo = worker.CaretakerPortableItem;
                        var storage = args.Length > 3 ? MainGame.WorldData.GetWgoData(SGuid.Parse(args[3])) : null;
                        if (!cargo.IsEmpty && storage != null && table.WorldZoneData == storage.WorldZoneData && storage.Inventory.CanAddItemToInventory(cargo))
                        {
                            // Drive the native arrival callback after the real craft produces a load.
                            // The compact fixture does not need an authored path down the scaffold.
                            var target = typeof(ZombieWgoData).GetField("quarrymanCurrentTargetUniqueId", Flags);
                            ((SGuid)target.GetValue(worker)).SetGuid(storage.UniqueId);
                            Call(worker, "QuarrymanTryPutPortableItemToInventory");
                        }
                        return $"Finished through native {table.Definition.interactionType} staging={worker.QuarrymanState} carrying={cargo.id}:{cargo.Count} " +
                               $"storage={storage?.id} stock={Items(storage?.Inventory)} zone={table.WorldZoneData?.id}";
                    default: return "Unknown zombie work station";
                }
                return $"Finished through native {table.Definition.interactionType} with {worker.UniqueId.Id}";
            }
            case "instant":
            {
                var definition = (CraftDef)GameBalance.GetCraftDefBase(args[3]);
                var handler = view?.InteractionHandler as CraftInteractionHandler;
                if (!definition.skipQueue || component == null) return "Instant station unavailable: " + view?.InteractionHandler?.GetType().Name;
                if (args.Length > 4 && args[4] == "learn") MainGame.Instance.GameSave.knowledgeSystem.unlockedCrafts.Add(definition.id);
                QualifyAuditCraft(table, definition, controller);
                var needed = definition.needItems.Select(item => item.IsGroup ? new NeedItemData(AuditIngredient(item), item.count) : item).ToList();
                var parameters = new CraftParamsData(definition.id, table);
                parameters.RecalculateParams(needed, controller);
                var job = new CraftElement(definition.id, 1, needed, parameters);
                handler?.HasInteraction(controller);
                table.TrySetWorker(controller);
                try
                {
                    job.DoBeforeStartCalculations(table);
                    var status = component.GetStartCraftStatus(job);
                    var finish = job.CanFinishCraft(table);
                    if (handler != null) Call(handler, "OnCraftPressed", job, false);
                    else if (status == CraftStatus.OK && finish == CraftStatus.OK) component.ProcessInstantCraft(table, job);
                    return $"Instant status={status} finish={finish} completed={job.Count == 0} fuel={definition.isFuelCraft} mastery={controller.GetMasteryLevelForTalentBranch(table.Definition.talent, definition)} path={(handler != null ? "button" : "native-component")}";
                }
                finally { table.ClearWorker(); }
            }
            case "corpse":
            {
                var corpse = new Item("body_corpse");
                if (args.Length > 3)
                    if (args[3] == "complete")
                        foreach (var organ in LazyConsts.MAIN_ORGANS_TYPES)
                        {
                            var definition = GameBalance.Me.itemDefs.First(item => item.type == organ && !item.isOrganMistake);
                            corpse.Inventory.Add(new Item(definition.id, 1));
                        }
                    else corpse.Inventory.Add(new Item(args[3]));
                MainGame.PlayerData.AddOverheadItem(corpse);
                return "Body " + corpse.UniqueId.Id;
            }
            default: return "Unknown special audit action";
        }
    }
}

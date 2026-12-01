using System;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string AuditEquipment(string id)
    {
        var definition = GameBalance.Me.GetDataOrNull<ItemDef>(id);
        var item = new Item(id, 1);
        var belt = MainGame.PlayerData.toolBeltInventory;
        var equipped = belt.GetItemByType(definition.type);
        var query = equipped.IsEmpty ? item : equipped;
        bool hasWear = query.TryGetProperty<DurabilitySerializedItemProperty>(out var durability);
        return $"EQUIPMENT {id} type={definition.type} worn={equipped.id} accepts={belt.Data.CanAddItemToInventory(item)} " +
            $"slots={belt.Data.InventorySize} filled={belt.Data.InventoryFillSize} entries={belt.Data.Inventory.Count} " +
            $"bag={MainGame.PlayerData.Inventory.Data.GetTotalCountInInventory(id)} durability={(hasWear ? durability.Durability.ToString("R") : "-")} " +
            $"masteryBonus={definition.talentBonus} wear={definition.durDecreaseOnUse}";
    }

    private static string AuditEquipmentUse(string[] args)
    {
        var player = MainGame.PlayerController;
        var balance = GameBalance.Me;
        if (args[1] == "routes")
        {
            var types = args[2].Split(';');
            var rows = new StringBuilder();
            AppendCatalogRow(rows, "tool", "station", "recipe", "talent");
            foreach (var pair in balance.craftsInCache)
                foreach (var craft in pair.Value.OfType<CraftDef>())
                    if (!craft.isAuto && types.Contains(craft.customItemTypeAction.ToString()))
                        AppendCatalogRow(rows, craft.customItemTypeAction, pair.Key, craft.id,
                            balance.GetDataOrNull<WGODef>(pair.Key)?.talent);
            return rows.ToString().TrimEnd();
        }

        if (args[1] == "belt")
            return "BELT " + string.Join(",", player.PlayerData.toolBeltInventory.Data.Inventory.Where(item => !item.IsEmpty)
                .Select(item => $"{item.Definition.type}:{item.id}:{item.UniqueId.Id}"));

        string id = args[2];
        var definition = balance.GetData<ItemDef>(id);
        var equipped = player.PlayerData.toolBeltInventory.GetItemByType(definition.type);
        switch (args[1])
        {
            case "read":
                var talents = definition.talentIds ?? new System.Collections.Generic.List<string>();
                return $"GEAR {id} equipped={equipped.id} type={definition.type} bonus={definition.talentBonus} " +
                    $"armor={player.PhysicalBody.ArmorValue}/{definition.quality} talents=" + string.Join(",", talents.Select(talent =>
                        $"{talent}:{player.GetMasteryLevelForTalentBranch(talent)}/{MainGame.Instance.GameSave.talentSystemData.GetTalentBranch(talent).curTalentValue}"));
            case "work":
                var station = MainGame.WorldData.GetWgoData(SGuid.Parse(args[3]));
                if (station == null) return "GEAR missing station";
                var recipe = args.Length > 4 ? GameBalance.GetCraftDefBase(args[4]) : null;
                var useTool = player.GetToolForWorkOnCraft(station, recipe);
                return $"GEAR WORK selected={useTool?.id} qualified={player.HasToolForWork(station, recipe)} " +
                    $"talent={station.Definition.talent} mastery={player.GetMasteryLevelForTalentBranch(station.Definition.talent, recipe)}";
            case "weapon":
                if (equipped.id != id) return "GEAR missing weapon";
                player.AttackComponent.EquipWeapon(equipped.Definition);
                var weapon = player.AttackComponent.weapon;
                return $"GEAR WEAPON selected={weapon?.ItemDef?.id} ranged={player.AttackComponent.IsRangedWeapon} " +
                    $"damage={weapon?.ItemDef?.damage?.EvaluateInt(player.PhysicalBody)}";
            case "weapon-off":
                player.AttackComponent.UnequipWeapon();
                return "GEAR weapon cleared";
            case "attack":
                if (player.AttackComponent.weapon?.ItemDef?.id != id) return "GEAR attack weapon mismatch";
                if (player.AttackComponent.IsRangedWeapon) player.Ssm.ForceEnterState<AttackBowDefaultPlayerState>();
                else player.Ssm.ForceEnterState<AttackSwordDefaultPlayerState>();
                return "GEAR started native attack " + id;
            case "rod":
                var rod = G(player.FishingComponent.MiniGame, "fishingRod") as ItemDef;
                return $"GEAR ROD selected={rod?.id} active={player.FishingComponent.IsMiniGameActive} bonus={rod?.talentBonus}";
            default:
                throw new ArgumentException("Unknown equipment audit operation " + args[1]);
        }
    }

    private static string AuditHarvest(string[] args)
    {
        var controller = MainGame.PlayerController;
        var rows = new StringBuilder();
        string[] ids = args[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        if (args[1] == "arm-receipts")
        {
            ArmHarvestReceipts(ids);
            return ReadHarvestReceipts();
        }
        if (args[1] == "receipts") return ReadHarvestReceipts();
        if (args[1] == "pickups") return ReadHarvestPickups();
        if (args[1] == "fixture" || args[1] == "yield-fixture")
        {
            AppendCatalogRow(rows, "object", "definition", "x", "y", "z", "world");
            for (int index = 0; index < ids.Length; index++)
            {
                var id = ids[index];
                float offset = args[1] == "yield-fixture" ? 4.5f : 2f;
                Vector3 position = MainGame.PlayerData.position.Value + new Vector3(offset + index % 3, 0, index / 3 - 2);
                var node = new WgoData(id, position, MainGame.PlayerData.currentGameSceneId);
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags)
                    .Invoke(null, new object[] { controller.CurrentGameScene, node });
                AppendCatalogRow(rows, node.UniqueId.Id, id, position.x, position.y, position.z, node.WorldId);
            }
            return rows.ToString().TrimEnd('\r', '\n');
        }
        if (args[1] == "nearby-drops")
        {
            AppendCatalogRow(rows, "drop", "id", "count", "size", "x", "y", "z");
            var scene = ids.Length == 4 ? MainGame.WorldData.GetGameSceneDataById(ids[0]) : controller.CurrentGameScene.GameSceneData;
            var center = ids.Length == 4
                ? new Vector3(float.Parse(ids[1], CultureInfo.InvariantCulture),
                    float.Parse(ids[2], CultureInfo.InvariantCulture), float.Parse(ids[3], CultureInfo.InvariantCulture))
                : MainGame.PlayerData.position.Value;
            foreach (var drop in scene.droppedItems.Concat(scene.queuedDrops).OfType<DropData>()
                .Where(drop => (drop.Position - center).sqrMagnitude <= 144f)
                .GroupBy(drop => drop.UniqueId.Id).Select(group => group.First())
                .OrderBy(drop => drop.UniqueId.Id, StringComparer.Ordinal))
            {
                AppendCatalogRow(rows, drop.UniqueId.Id, drop.Id, drop.Count, drop.Size, drop.Position.x, drop.Position.y, drop.Position.z);
            }
            return rows.ToString().TrimEnd('\r', '\n');
        }
        AppendCatalogRow(rows, "object", "definition", "hp", "maxHp", "view", "bar", "result", "deaths");
        foreach (string id in ids)
        {
            var node = MainGame.WorldData.GetWgoData(SGuid.Parse(id));
            harvestReceipts.TryGetValue(id, out var receipt);
            if (node == null)
            {
                AppendCatalogRow(rows, id, "", "", "", false, false, "Missing", receipt?.Deaths);
                continue;
            }
            string result;
            try
            {
                switch (args[1])
                {
                    case "prepare":
                        result = PrepareAuditHarvest(node, controller);
                        break;
                    case "delay-death-view":
                        var detached = GameScene.GetWgoViewGlobal(node.UniqueId);
                        if (detached == null) throw new InvalidOperationException("The fixture needs a loaded host view.");
                        detached.gameObject.SetActive(false);
                        node.SetCustomDeathMoment();
                        result = "Native death callback waiting for the view";
                        break;
                    case "hit":
                        var tool = controller.GetToolForWorkOnCraft(node, null);
                        if (tool.IsEmpty)
                        {
                            result = "No tool";
                            break;
                        }
                        var energy = PlayerEnergyGameResSystem.GetSystem();
                        energy.Set(energy.Max);
                        controller.SetHPActivity(node);
                        try
                        {
                            if (!controller.WorkerActivity.CanUseTool(tool))
                            {
                                result = "Native activity declined";
                                break;
                            }
                            controller.WorkerActivity.UseTool(tool, 1);
                        }
                        finally { controller.ClearWorkActivity(); }
                        result = "Hit";
                        break;
                    case "state":
                        result = "Present";
                        break;
                    case "remove-fixture":
                        T("GK2Coop.CoopBuildSync").GetMethod("TestRemove", Flags).Invoke(null, new object[] { node });
                        result = "Fixture removed";
                        break;
                    default:
                        throw new ArgumentException("Unknown harvest audit action " + args[1]);
                }
            }
            catch (Exception exception)
            {
                result = exception.GetBaseException().Message;
            }
            var view = GameScene.GetWgoViewGlobal(node.UniqueId);
            AppendCatalogRow(rows, id, node.id, node.HpComponent?.Hp, node.HpComponent?.MaxHpValue,
                view != null && view.gameObject.activeInHierarchy,
                view != null && view.GetWidgetData().Any(widget => widget.GetType().Name == "HpBarWidgetData"), result, receipt?.Deaths);
        }
        return rows.ToString().TrimEnd('\r', '\n');
    }

    private static string PrepareAuditHarvest(WgoData node, PlayerController controller)
    {
        string talent = node.Definition.talent;
        int required = node.Definition.MasteryLock;
        int current = controller.GetMasteryLevelForTalentBranch(talent);
        if (current < required && !string.IsNullOrEmpty(talent))
            MainGame.Instance.GameSave.talentSystemData.AddTalentValue(talent, required - current);

        var tool = controller.GetToolForWorkOnCraft(node, null);
        if (tool.IsEmpty)
        {
            var type = node.Definition.toolAction.actionableTool;
            var definition = GameBalance.Me.itemDefs.FirstOrDefault(item => item.type == type);
            if (definition != null)
                MainGame.PlayerData.EquipItem(new Item(definition.id, 1));
            tool = controller.GetToolForWorkOnCraft(node, null);
        }
        if (tool.IsEmpty) return "No tool";
        if (tool.TryGetProperty<DurabilitySerializedItemProperty>(out var durability))
            durability.Durability = 1f;
        return "Prepared " + tool.id;
    }
}

using System;
using System.Linq;
using LazyBearTechnology;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static Vector3 townAuditAnchor;

    private static string AuditTown(string[] args)
    {
        var world = MainGame.WorldData;
        var controller = MainGame.PlayerController;
        var knowledge = MainGame.Instance.GameSave.knowledgeSystem;
        switch (args[1])
        {
            case "anchor":
                townAuditAnchor = controller.PlayerData.position.Value;
                return "Town audit anchor recorded";
            case "map":
                return string.Join("\n", world.gameSceneDataList.SelectMany(scene => scene.wgoDataList)
                    .Where(lot => lot.Definition.interactionType == WGODef.InteractionType.TownBuildingPlace)
                    .OrderBy(lot => lot.id, StringComparer.Ordinal)
                    .Select(lot => $"{lot.id}\t{lot.UniqueId.Id}\t{lot.WorldId}\t{lot.IsHidden}\t{lot.TownBuildingWgoComponent?.SceneConfiguration?.tierDataList.Count ?? -1}"));
            case "allow":
                // Restore the choice for this independent trial after a previous fixture bought it.
                knowledge.lockedTownBuildings.Remove(args[2]);
                knowledge.UnlockTownBuilding(args[2]);
                return "Allowed " + args[2];
            case "place":
            {
                string station = args[2];
                var source = world.GetWgoDataList(station)?.FirstOrDefault(lot =>
                    lot.TownBuildingWgoComponent?.SceneConfiguration != null);
                if (source == null && args[4] == "prototype")
                {
                    string example = station == "t_b_signboard_yard" ? "repair_sign_1403" : "repair_sign_1102";
                    source = world.GetWgoDataList(example)?.FirstOrDefault(lot =>
                        lot.TownBuildingWgoComponent?.SceneConfiguration?.tierDataList.Count > 0);
                }
                string fixtureTag = "t_b_signboard_audit_" + args[3];
                if (args[4] == "authored")
                {
                    if (source == null) return "Missing authored lot " + station;
                    source.IsHidden = false;
                    return "Lot " + source.UniqueId.Id + " " + source.CustomTag;
                }
                if (source == null && args[4] != "prototype" && args[4] != "district") return "Missing authored template " + station;
                var position = townAuditAnchor + new Vector3(2f, 0f, 1f);
                var fixture = new WgoData(station, position, controller.CurrentGameScene.Id, fixtureTag);
                var config = new TownBuildingSceneConfiguration();
                if (station == "repair_sign_1109")
                {
                    var cluster = new TownClusterRepairWgoComponent { Id = 1109 };
                    var repair = new TownClusterData.TownClusterDataDto { id = 1109 };
                    repair.repairedWgoData.Add(new TownClusterData.ClusterWgoData
                    {
                        wgoId = "t_b_decor_3_t1", position = position + Vector3.right * 2f
                    });
                    cluster.Configurations.Add(repair);
                    fixture.TownClusterRepairWgoComponent = cluster;
                }
                if (source?.TownBuildingWgoComponent.SceneConfiguration is TownBuildingSceneConfiguration template)
                {
                    var offset = position - source.Position;
                    foreach (var tier in template.tierDataList)
                    {
                        config.tierDataList.Add(new TownBuildingTierSceneConfiguration
                        {
                            tent = AuditTownPart(tier.tent, offset), sign = AuditTownPart(tier.sign, offset),
                            yard = AuditTownPart(tier.yard, offset), decor1 = AuditTownPart(tier.decor1, offset),
                            decor2 = AuditTownPart(tier.decor2, offset), decor3 = AuditTownPart(tier.decor3, offset)
                        });
                    }
                }
                fixture.TownBuildingWgoComponent.SceneConfiguration = config;
                PlaceAuditStation(controller, fixture);
                return "Lot " + fixture.UniqueId.Id + " " + fixtureTag;
            }
            case "open":
            {
                var lot = world.GetWgoData(SGuid.Parse(args[2]));
                var view = lot == null ? null : GameScene.GetWgoViewGlobal(lot.UniqueId);
                if (view == null) return "Lot view missing";
                return $"Opened {view.InteractionHandler.Interact(controller)}";
            }
            case "payment":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UITownBuildingWindow>();
                var widgets = (System.Collections.IEnumerable)G(window, "displayedBuildItemGUIs");
                var offer = widgets.Cast<UITownBuildingWidget>().Select(widget => (UITownBuildingWidgetData)G(widget, "data"))
                    .FirstOrDefault(data => data.TownBuildingDef.id == args[2]);
                if (offer == null) return "Missing offer";
                var inventory = MainGame.PlayerData.Inventory;
                var needs = offer.GetCurrentNeedItems().GroupBy(item => item.id)
                    .Select(group => (Id: group.Key, Quantity: group.Sum(item => item.GetCount()))).ToArray();
                foreach (var need in needs)
                    if (need.Quantity > 0 && !inventory.AddItemToInventory(new Item(need.Id, need.Quantity))) return "Cannot stock " + need.Id;
                return string.Join(";", needs.Select(need => need.Id + ":" + need.Quantity));
            }
            case "near":
            {
                var lot = world.GetWgoData(SGuid.Parse(args[2]));
                if (lot == null) return "Lot missing";
                if (lot.WorldId != controller.CurrentGameScene.Id) return "Other scene " + lot.WorldId;
                controller.SetPosition(lot.Position + Vector3.back);
                return "Near " + lot.UniqueId.Id;
            }
            case "result":
            case "clean":
            {
                string marker = "_audit_" + args[2];
                var objects = world.gameSceneDataList.SelectMany(scene => scene.wgoDataList)
                    .Where(wgo => wgo.CustomTag?.EndsWith(marker, StringComparison.Ordinal) == true)
                    .OrderBy(wgo => wgo.UniqueId.Id, StringComparer.Ordinal).ToArray();
                if (args[1] == "clean")
                {
                    foreach (var item in objects) RemoveAuditStation(item);
                    return "Cleaned " + objects.Length;
                }
                return string.Join("\n", objects.Select(wgo => $"{wgo.id}|{wgo.CustomTag}|{wgo.UniqueId.Id}|{wgo.TownBuildingWgoComponent?.TownBuildingId}|" +
                    $"{wgo.MainWgoPartData?.variationId}|{wgo.LinkedFromTownBuildingUniqueId.Id}|{wgo.LinkedToTownBuildingUniqueId.Id}"));
            }
            case "district-result":
            {
                return string.Join(";", world.GetWgoDataList("t_b_decor_3_t1")?.Where(wgo => wgo.WorldId == controller.CurrentGameScene.Id &&
                    Vector3.Distance(wgo.Position, controller.PlayerData.position.Value) < 4f).Select(wgo => wgo.UniqueId.Id) ?? Enumerable.Empty<string>());
            }
            default: return "Unknown town audit action";
        }
    }

    private static TownBuildingObjectConfiguration AuditTownPart(TownBuildingObjectConfiguration source, Vector3 offset)
    {
        return new TownBuildingObjectConfiguration { wgoId = source.wgoId, scale = source.scale, position = source.position + offset };
    }
}

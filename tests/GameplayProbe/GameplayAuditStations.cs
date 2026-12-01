using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using LazyBearTechnology;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string AuditStation(string[] args)
    {
        var world = MainGame.WorldData;
        var controller = MainGame.PlayerController;
        var output = new StringBuilder();
        if (args[1] == "rally-prepare")
        {
            if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"))) ||
                Unity.Netcode.NetworkManager.Singleton?.IsHost != true)
                throw new InvalidOperationException("A private hosted game is required.");
            var barracks = MainGame.Instance.GameSave.militaryBaseData;
            var squad = barracks.fighterContainers.First(id => world.GetWgoData(id)?.MainWgoPartData.DockPointDataList.Any(dock => dock.IsOccupied) == true);
            barracks.fighterContainersSelectedForFight.Clear();
            barracks.fighterContainersSelectedForFight.Add(squad);
            LazySingleton<FightingGameController>.Instance.StartPreFight(args[2]);
            return "Prepared with native squad " + squad.Id;
        }

        if (args[1] == "rally-state")
        {
            var rallyView = GameScene.GetWgoViewGlobal(SGuid.Parse(args[2]));
            var point = rallyView?.GetComponentInChildren<FlagPlacementPoint>();
            return $"RALLY present={rallyView != null} point={point != null} " +
                $"flag={point?.FlagWgo?.Data.UniqueId.Id ?? rallyView?.Data.GameResStr.Get(FlagStandInteractionHandler.GAME_RES_STR_KEY)} " +
                $"held={controller.attachedWgo?.Data.UniqueId.Id}";
        }

        if (args[1] == "native-definitions")
        {
            var balance = GameBalance.Me;
            var locators = (System.Collections.IEnumerable)G(T("UnityEngine.AddressableAssets.Addressables"), "ResourceLocators");
            var assetKeys = new HashSet<string>(locators.Cast<object>()
                .SelectMany(locator => ((System.Collections.IEnumerable)G(locator, "Keys")).OfType<string>()),
                StringComparer.Ordinal);
            AppendCatalogRow(output, "id", "key", "keyPresent", "authoredCount", "builderRegistered", "offers", "buildsThis", "recipes", "replacement");
            var unlocks = balance.techDefs.SelectMany(tech => tech.buildingsAfterUnlock.Select(build => (Build: build, Tech: tech.id)))
                .ToLookup(unlock => unlock.Build, unlock => unlock.Tech, StringComparer.Ordinal);
            foreach (string id in args[2].Split(';'))
            {
                var definition = balance.GetDataOrNull<WGODef>(id);
                if (definition == null) continue;
                var key = WgoPartPool.GetAddressableKey(definition.ResolveAssetId(id));
                var registered = balance.buildDefsInBuilder.TryGetValue(id, out var offers);
                AppendCatalogRow(output, id, key, assetKeys.Contains(key), world.GetWgoDataList(id)?.Count ?? 0,
                    registered, registered ? string.Join(",", offers.Select(offer => offer.id)) : "",
                    string.Join(";", balance.buildingDefs.Where(build => build.wgoId == id).Select(build =>
                        $"{build.id}:mode={build.buildingMode},builders={string.Join(",", build.buildsIn)}," +
                        $"needsUnlock={build.isNeedsUnlock},tech={string.Join(",", unlocks[build.id])}")),
                    balance.craftsInCache.TryGetValue(id, out var recipes) ? string.Join(",", recipes.Select(recipe => recipe.id)) : "",
                    definition.replaceToWgoOnDie?.GetRawExpressionString());
            }
            return output.ToString().TrimEnd();
        }

        if (args[1] == "find")
        {
            var ids = new HashSet<string>(args[2].Split(';'), StringComparer.Ordinal);
            AppendCatalogRow(output, "id", "guid", "scene", "zone", "usable");
            foreach (var scene in world.gameSceneDataList)
                foreach (var station in scene.wgoDataList.Where(station => ids.Contains(station.id)))
                    AppendCatalogRow(output, station.id, station.UniqueId.Id, station.WorldId,
                        station.WorldZoneData?.id, station.IsInteractable && !station.IsHidden);
            return output.ToString().TrimEnd();
        }

        if (args[1] == "zones")
        {
            AppendCatalogRow(output, "scene", "zone", "active");
            foreach (var scene in world.gameSceneDataList)
                foreach (var zone in scene.worldZones.Where(zone => zone.id.IndexOf(args[2], StringComparison.OrdinalIgnoreCase) >= 0))
                    AppendCatalogRow(output, scene.id, zone.id, zone.IsActive);
            return output.ToString().TrimEnd();
        }

        if (args[1] == "stage-builder-offer")
        {
            if (!GameBalance.Me.buildDefsInBuilder.TryGetValue(args[2], out var offers) || !offers.Any(offer => offer.id == args[3]))
                throw new ArgumentException("The builder has no such native offer.");
            var knowledge = MainGame.Instance.GameSave.knowledgeSystem;
            knowledge.lockedBuildings.Remove(args[3]);
            knowledge.UnlockBuilding(args[3]);
            return "Unlocked offer " + args[3];
        }

        if (args[1] == "stage-sermon")
        {
            var sermon = GameBalance.Me.GetDataOrNull<SermonConfigDef>(args[2]);
            if (sermon == null) return "No native sermon " + args[2];
            var scene = controller.CurrentGameScene.GameSceneData;
            bool ready = scene.GetWorldZoneDataById(sermon.curWorldZoneId) != null && scene.GetWorldZoneDataById(sermon.attachedWorldZoneId) != null;
            if (ready) controller.PlayerData.SetRes("sermon_ready", 1f);
            return $"SERMON ready={ready} church={sermon.attachedWorldZoneId} congregation={sermon.curWorldZoneId} reward={sermon.rewardBoxId}";
        }

        if (args[1] == "zoned-fixture")
        {
            var zone = controller.CurrentGameScene.GameSceneData.worldZones.FirstOrDefault(value => value.id == args[3] && value.IsActive);
            if (zone == null) return "Missing active native zone " + args[3];
            var station = MakeAuditStation(args[2], zone.Center, controller.CurrentGameScene.Id);
            var type = station.Definition.interactionType;
            var marker = type == WGODef.InteractionType.GardenStation ? "zombie_garden_crafter_gd_point" :
                type == WGODef.InteractionType.Station || type == WGODef.InteractionType.ConveyorTransporterStation ? "zombie_porter_station_gd_point" : "";
            if (!string.IsNullOrEmpty(marker) && station.GetGDPointData(marker) == null)
                station.gdPointsData.Add(new GDPointData(marker, null, station.UniqueId.GetHashCode(),
                    zone.Center + Vector3.right, Direction.Down, station.WorldId, isWaypoint: false, enabled: true));
            PlaceAuditStation(controller, station);
            return $"Placed {station.UniqueId.Id} station={station.id} zone={station.WorldZoneData?.id} marker={marker}";
        }

        if (args[1] == "fixture")
        {
            AppendCatalogRow(output, "id", "guid", "placement");
            var ids = args[2].Split(';');
            for (int i = 0; i < ids.Length; i++)
            {
                WgoData station = null;
                try
                {
                    station = MakeAuditStation(ids[i], controller.transform.position + new Vector3(2 + i % 4, 0, 2 + i / 4),
                        controller.PlayerData.currentGameSceneId);
                    PlaceAuditStation(controller, station);
                    AppendCatalogRow(output, ids[i], station.UniqueId.Id, "Placed");
                }
                catch (Exception exception)
                {
                    if (station != null && world.GetWgoData(station.UniqueId) != null) RemoveAuditStation(station);
                    AppendCatalogRow(output, ids[i], "", exception.GetBaseException().Message);
                }
            }
            return output.ToString().TrimEnd();
        }

        var target = world.GetWgoData(SGuid.Parse(args[2]));
        if (target == null) return "Missing station";
        if (args[1] == "damage-barricade")
        {
            if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"))) ||
                Unity.Netcode.NetworkManager.Singleton?.IsHost != true)
                throw new InvalidOperationException("A private hosted game is required.");
            if (target.Definition.interactionType != WGODef.InteractionType.Barricade)
                throw new InvalidOperationException("The target must be a barricade.");
            int originalHp = target.HpComponent.Hp;
            target.HpComponent.ApplyDamage(int.Parse(args[3]));
            return $"BARRICADE {target.id} hp={originalHp}->{target.HpComponent.Hp}";
        }
        if (args[1] == "remove")
        {
            RemoveAuditStation(target);
            return "Removed";
        }

        if (args[1] == "crate-types")
            return string.Join(",", GameBalance.Me.itemDefs.Where(def => def.id.StartsWith("box_", StringComparison.Ordinal) &&
                target.Inventory.CanAddItemToInventory(def.id, 1)).Select(def => def.id));
        if (args[1] == "carry-crate")
        {
            var crate = new Item(args[3], 1);
            if (!target.Inventory.CanAddItemToInventory(crate) || !controller.PlayerData.TryAddOverheadItemNoReplace(crate))
                return "Crate refused";
            return "Carried " + crate.UniqueId.Id;
        }

        if (args[1] == "docks")
            return string.Join(",", target.MainWgoPartData.DockPointDataList.Where(dock => dock.IsOccupied).Select(dock => dock.OccupiedBy.Id));
        if (args[1] == "dock-catalog")
            return $"DOCKS total={target.MainWgoPartData.DockPointDataList.Count} capable={target.MainWgoPartData.GetDockPoints(DockPointData.Availability.OnlyNotOccupied, DockPointData.Filter.OnlyZombie).Count}";

        var view = GameScene.GetWgoViewGlobal(target.UniqueId);
        var handler = view?.InteractionHandler;
        if (args[1] == "state" || handler == null || !view.gameObject.activeInHierarchy)
            return DescribeAuditStation(target, view);
        if (args[1] != "interact") throw new ArgumentException("Unknown station audit action " + args[1]);

        var before = DescribeAuditStation(target, view);
        bool available = false;
        bool? handled = null;
        string error = "";
        try
        {
            if (controller.IsControlsEnabled && target.IsInteractable && !target.IsHidden)
            {
                controller.SetPosition(target.Position + Vector3.back);
                handler.OnInteractionTargetEnter(controller);
                available = handler.HasInteraction(controller);
                if (available) handled = handler.Interact(controller);
            }
        }
        catch (Exception exception)
        {
            error = exception.GetBaseException().ToString();
        }
        return $"available={available} handled={handled} error={error}\nbefore {before}\nafter {DescribeAuditStation(target, view)}";
    }

    private static string DescribeAuditStation(WgoData station, Wgo view)
    {
        var controller = MainGame.PlayerController;
        var windows = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
            .Where(window => window.GetType().Name.EndsWith("Window", StringComparison.Ordinal) && G(window, "IsShown") is true)
            .Select(window => window.GetType().Name).OrderBy(name => name, StringComparer.Ordinal);
        var building = LazyUI.GetWindow<UIBuildingWindow>();
        var menu = building.IsShown ? G(building, "data") as UIBuildingWindowData : null;
        var offers = menu == null ? "" : string.Join(",", menu.TabSortedBuilds.Values.SelectMany(entries => entries)
            .Select(entry => entry.Definition?.id).Where(id => !string.IsNullOrEmpty(id)).Distinct().OrderBy(id => id, StringComparer.Ordinal));
        var craft = station.CraftComponent;
        return $"{station.id} guid={station.UniqueId.Id} scene={station.WorldId} zone={station.WorldZoneData?.id} " +
            $"view={view != null && view.gameObject.activeInHierarchy} handler={view?.InteractionHandler?.GetType().Name} " +
            $"usable={station.IsInteractable && !station.IsHidden} controls={controller.IsControlsEnabled} " +
            $"flow={controller.IsControlEnabledByType(TakenControlType.ByFlow)} windows={string.Join(",", windows)} builds={offers} " +
            $"job={craft?.CurrentCraftElement?.CraftId}:{craft?.CurrentCraftElement?.ProgressTicks} " +
            $"worker={(station.Worker as ZombieWgoData)?.UniqueId.Id} stock={AuditCounts(station.Inventory.Data.Inventory
                .GroupBy(item => item.id).ToDictionary(group => group.Key, group => group.Sum(item => item.Count)))}";
    }
}

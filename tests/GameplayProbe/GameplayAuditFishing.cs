using System;
using System.Linq;
using LazyBearTechnology;

public sealed partial class GameplayProbe
{
    private static string AuditNativeFishing(string[] args)
    {
        var actor = MainGame.PlayerController;
        var window = LazyUI.GetWindow<UIFishingWindow>();
        var spot = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
        var view = spot == null ? null : GameScene.GetWgoViewGlobal(spot.UniqueId);
        var minigame = actor.FishingComponent.MiniGame;
        switch (args[1])
        {
            case "stock":
                if (spot == null) return "FISH missing reservoir";
                var species = FishingDef.GetAllForReservoir(spot.id).Select(definition => definition.fishId).Distinct().ToArray();
                if (!species.Contains(args[3])) return "FISH invalid species";
                foreach (string fish in species)
                    spot.SetGameRes(fish, fish == args[3] ? int.Parse(args[4]) : 0);
                return "FISH isolated " + args[3];
            case "open":
                if (!(view?.InteractionHandler is ReservoirInteractionHandler handler)) return "FISH no native reservoir view";
                if (actor.PlayerData.currentGameSceneId != spot.WorldId || view.DockPoints == null || view.DockPoints.Count == 0)
                    return $"FISH native dock unavailable scene={actor.PlayerData.currentGameSceneId}/{spot.WorldId}";
                var belt = actor.PlayerData.toolBeltInventory;
                if (belt.Data.GetItemByType(ItemType.FishingRod).IsEmpty)
                {
                    var rod = GameBalance.Me.itemDefs.First(item => item.type == ItemType.FishingRod);
                    belt.AddItemToInventory(new Item(rod.id, 1));
                }
                foreach (var bait in FishingDef.GetAvailableBaits(GameBalance.Me.itemDefs.Where(item => item.type == ItemType.Bait)
                    .Select(item => new Item(item.id, 1)).ToList(), FishingDef.GetAllForReservoir(spot.id)))
                    actor.PlayerData.Inventory.AddItemToInventory(bait);
                var dock = view.TryGetDockPointForWorker();
                if (dock == null) return "FISH native dock inactive";
                actor.SetPosition(dock.transform.position);
                handler.OnInteractionTargetEnter(actor);
                return "FISH interacted=" + (handler.HasInteraction(actor) && handler.Interact(actor));
            case "picker":
                var tutorial = LazyUI.GetWindow<UITutorialWindow>();
                if (tutorial.IsShown) tutorial.Close();
                return "FISH picker=" + window.IsShown;
            case "cast":
                if (args.Length > 3 && window.IsShown)
                {
                    var definition = FishingDef.GetAllForReservoir(spot.id).FirstOrDefault(fish => fish.id == args[3]);
                    if (definition == null || definition.GetDayTimeMod() <= 0f) return "FISH target outside bite time";
                    var data = G(window, "data") as UIFishingWindowData;
                    var bait = data?.BaitItems.FirstOrDefault(item => (item.id == "no_bait" || item.Count > 0) && definition.baitMod.Get(item.id) > 0f);
                    if (bait == null) return "FISH no eligible bait";
                    var target = data.BaitItems.IndexOf(bait);
                    while ((int)G(window, "selectionPointer") != target)
                    {
                        bool backwards = (int)G(window, "selectionPointer") > target;
                        if (!(bool)Call(window, "SelectNextItem", backwards)) return "FISH bait selection failed";
                    }
                }
                return "FISH cast=" + (window.IsShown && (bool)Call(window, "OnSubmitBait"));
            case "land":
                if (!actor.FishingComponent.IsMiniGameActive) return "FISH no active cast";
                Call(minigame, "HandleSuccess");
                return "FISH native catch callback";
            case "close":
                if (window.IsShown || actor.FishingComponent.IsMiniGameActive) actor.FishingComponent.StopActivity(true);
                return "FISH closed";
            case "state":
                var selected = G(minigame, "fishingDef") as FishingDef;
                return $"FISH window={window.IsShown} active={actor.FishingComponent.IsMiniGameActive} fish={selected?.fishId} recipe={selected?.id}";
            default:
                throw new ArgumentException("Unknown native fishing test action " + args[1]);
        }
    }
}

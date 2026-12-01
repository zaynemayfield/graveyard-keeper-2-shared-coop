using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public sealed partial class GameplayProbe
{
    private static string GameplayCatalog(string section)
    {
        var balance = GameBalance.Me;
        var rows = new StringBuilder();
        switch (section)
        {
            case "items":
                AppendCatalogRow(rows, "id", "type", "size", "stack", "quality", "equippable", "durable",
                    "wear", "quest", "seed", "fertilizer", "pickupEffects");
                foreach (var item in balance.itemDefs.OrderBy(item => item.id, StringComparer.Ordinal))
                {
                    AppendCatalogRow(rows, item.id, item.type, item.itemSize, item.stackCount, item.quality,
                        item.CanItemBeEquipped(), item.hasDurability, item.durDecreaseOnUse, item.isQuestItem,
                        item.isSeed, item.id != "empty" && new Item(item.id, 1).IsFertilizer,
                        item.onDropCollected?.Count ?? 0);
                }
                break;
            case "objects":
                AppendCatalogRow(rows, "id", "interaction", "hp", "workPerHit", "infiniteHp", "tool", "refills",
                    "deathDrops", "replacement", "visual", "placedIn");
                var locations = MainGame.WorldData.gameSceneDataList
                    .SelectMany(scene => scene.wgoDataList.Select(wgo => (wgo.id, Scene: scene.id)))
                    .ToLookup(entry => entry.id, entry => entry.Scene, StringComparer.Ordinal);
                foreach (var definition in balance.wgoDefs.OrderBy(definition => definition.id, StringComparer.Ordinal))
                {
                    AppendCatalogRow(rows, definition.id, definition.interactionType, definition.hp,
                        definition.playerHpActivityMod, definition.hasInfiniteHp, definition.toolAction.actionableTool,
                        definition.reviveOnDie, definition.deathChanceItems?.HasOutputItems == true,
                        definition.replaceToWgoOnDie?.GetRawExpressionString(), definition.customVisualId,
                        string.Join(",", locations[definition.id].Distinct().OrderBy(id => id, StringComparer.Ordinal)));
                }
                break;
            case "recipes":
                AppendCatalogRow(rows, "station", "id", "type", "auto", "instant", "autopsy", "replace",
                    "script", "endExpressions", "ingredients");
                foreach (var station in balance.craftsInCache.OrderBy(station => station.Key, StringComparer.Ordinal))
                {
                    foreach (var recipe in station.Value.OrderBy(recipe => recipe.id, StringComparer.Ordinal))
                    {
                        var craft = recipe as CraftDef;
                        AppendCatalogRow(rows, station.Key, recipe.id, recipe.GetType().Name, recipe.isAuto,
                            craft?.skipQueue, craft?.isAutopsyCraft, craft?.replaceWgoId, craft?.globalScriptOnCraftEnd,
                            craft == null ? "" : string.Join(";", craft.onCraftEndExpressions.Select(expr => expr.GetRawExpressionString())),
                            string.Join(",", recipe.needItems.Select(ingredient => ingredient.id)));
                    }
                }
                break;
            case "fishing":
                AppendCatalogRow(rows, "reservoir", "id", "fish");
                foreach (var spot in balance.wgoDefs.Where(definition => definition.interactionType == WGODef.InteractionType.Reservoir)
                    .OrderBy(definition => definition.id, StringComparer.Ordinal))
                {
                    foreach (var fish in FishingDef.GetAllForReservoir(spot.id).OrderBy(fish => fish.id, StringComparer.Ordinal))
                        AppendCatalogRow(rows, spot.id, fish.id, fish.fishId);
                }
                break;
            default:
                throw new ArgumentException("Unknown gameplay catalog section " + section);
        }
        return rows.ToString().TrimEnd('\r', '\n');
    }

    private static void AppendCatalogRow(StringBuilder rows, params object[] fields)
    {
        IEnumerable<string> values = fields.Select(field => Convert.ToString(field, System.Globalization.CultureInfo.InvariantCulture)
            ?.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') ?? "");
        rows.AppendLine(string.Join("\t", values));
    }
}

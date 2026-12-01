using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string AuditDrops(string[] args)
    {
        var player = MainGame.PlayerData;
        var rows = new StringBuilder();
        string[] ids = args[2].Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
        switch (args[1])
        {
            case "trace-burst":
                var trace = T("GK2Coop.CoopDropTrace");
                var collect = trace.GetMethod("CollectDropPrefix", Flags);
                int beforeBurst = (int)G(trace, "adds");
                var callArgs = new object[] { player, Array.Empty<object>() };
                for (int attempt = 0; attempt < 200; attempt++) collect.Invoke(null, callArgs);
                return "DROP-TRACE counted=" + ((int)G(trace, "adds") - beforeBurst);
            case "effects":
                AppendCatalogRow(rows, "id", "expression");
                foreach (string id in ids)
                    foreach (var effect in GameBalance.Me.GetDataOrNull<ItemDef>(id).onDropCollected)
                        AppendCatalogRow(rows, id, effect.GetRawExpressionString());
                break;
            case "effect-counter":
                if (args.Length > 3 && args[3] == "arm")
                    GameBalance.Me.GetDataOrNull<ItemDef>(ids.Single()).onDropCollected.Add(
                        LazyBearTechnology.LazyExpressionBase.ParseExpression<LazyExpression>("%gk2coop_test_drop_effect += 1"));
                return "DROP-EFFECT " + MainGame.WorldData.GetGameRes("gk2coop_test_drop_effect");
            case "unloaded-spawn":
                string world = args[3];
                if (MainGame.WorldData.LoadedScenes.Contains(world))
                    throw new InvalidOperationException("The test needs an unloaded area.");
                var queued = new Item(ids.Single(), 1);
                MainGame.Instance.dropSystem.DropItemAsDropView(queued, world, new Vector3(12, 0, 12));
                return queued.UniqueId.Id;
            case "spawn":
                AppendCatalogRow(rows, "drop", "id", "count", "status");
                for (int index = 0; index < ids.Length; index++)
                {
                    string id = ids[index];
                    var definition = GameBalance.Me.GetDataOrNull<ItemDef>(id);
                    if (definition == null)
                    {
                        AppendCatalogRow(rows, "", id, 0, "Missing definition");
                        continue;
                    }

                    int count = definition.itemSize == ItemSize.Small && definition.stackCount >= 2 ? 2 : 1;
                    var item = new Item(id, count);
                    Vector3 position = player.position.Value + new Vector3(2 + index % 4 * 0.5f, 0, (index / 4 - 2) * 0.5f);
                    try
                    {
                        MainGame.Instance.dropSystem.DropItemAsDropView(item, player.currentGameSceneId, position);
                        AppendCatalogRow(rows, item.UniqueId.Id, id, count, "Submitted");
                    }
                    catch (Exception exception)
                    {
                        AppendCatalogRow(rows, item.UniqueId.Id, id, count, exception.GetBaseException().Message);
                    }
                }
                break;
            case "ground":
                AppendCatalogRow(rows, "drop", "id", "count", "size", "view");
                var drops = AuditDropLookup(ids);
                foreach (string id in ids)
                {
                    if (!drops.TryGetValue(id, out var located))
                        continue;
                    bool view = located.Item != null && MainGame.PlayerController.CurrentGameScene.TryGetDropView(located.Item, out var dropView)
                        && dropView != null && dropView.gameObject.activeInHierarchy;
                    AppendCatalogRow(rows, id, located.Id, located.Count, located.Size, view);
                }
                break;
            case "collect":
                AppendCatalogRow(rows, "drop", "status");
                var targets = AuditDropLookup(ids);
                foreach (string id in ids)
                {
                    if (!targets.TryGetValue(id, out var drop) || drop.Item == null ||
                        !MainGame.PlayerController.CurrentGameScene.TryGetDropView(drop.Item, out var view) || view == null)
                    {
                        AppendCatalogRow(rows, id, "Missing view");
                        continue;
                    }
                    try
                    {
                        player.CollectDrop(view);
                        AppendCatalogRow(rows, id, "Submitted");
                    }
                    catch (Exception exception)
                    {
                        AppendCatalogRow(rows, id, exception.GetBaseException().Message);
                    }
                }
                break;
            case "bag":
                AppendCatalogRow(rows, "id", "count");
                foreach (string id in ids)
                    AppendCatalogRow(rows, id, player.Inventory.Data.GetTotalCountInInventory(id));
                break;
            case "discard":
                foreach (string entry in ids)
                {
                    string[] pair = entry.Split('=');
                    RemoveById(player.Inventory, pair[0], int.Parse(pair[1]));
                }
                return "Fixture items removed";
            case "clear-fixture-bag":
                player.Inventory.Clear();
                return "Private recipe inventory cleared";
            default:
                throw new ArgumentException("Unknown drop audit action " + args[1]);
        }
        return rows.ToString().TrimEnd('\r', '\n');
    }

    private static Dictionary<string, DropData> AuditDropLookup(string[] ids)
    {
        var requested = new HashSet<string>(ids, StringComparer.Ordinal);
        return MainGame.WorldData.gameSceneDataList
            .SelectMany(scene => scene.droppedItems.Concat(scene.queuedDrops))
            .OfType<DropData>()
            .Where(drop => requested.Contains(drop.UniqueId.Id))
            .GroupBy(drop => drop.UniqueId.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
    }

}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

public sealed partial class GameplayProbe
{
    private sealed class CraftReceipt
    {
        internal string Recipe;
        internal int Starts;
        internal int Finishes;
        internal readonly Dictionary<string, int> Expected = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> Paid = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> StationCost = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> Output = new Dictionary<string, int>(StringComparer.Ordinal);
        internal bool SpecialTransfer;
    }

    private static bool auditAccountingPatched;
    private static readonly Dictionary<string, CraftReceipt> auditReceipts = new Dictionary<string, CraftReceipt>(StringComparer.Ordinal);

    private static void ArmAuditReceipts(string[] jobs)
    {
        if (!auditAccountingPatched)
        {
            PatchTestPrefix(typeof(WgoData).GetMethod(nameof(WgoData.OnCraftStart)), nameof(RecordAuditCraftStart));
            PatchTestPrefix(typeof(WgoData).GetMethod(nameof(WgoData.OnCraftEnd)), nameof(RecordAuditCraftEnd));
            auditAccountingPatched = true;
        }
        auditReceipts.Clear();
        foreach (string job in jobs)
        {
            var pair = job.Split('=');
            auditReceipts.Add(pair[0], new CraftReceipt { Recipe = pair[1] });
        }
    }

    private static void RecordAuditCraftStart(WgoData __instance, CraftElementBase ce)
    {
        if (!auditReceipts.TryGetValue(__instance.UniqueId.Id, out var receipt) || receipt.Recipe != ce.CraftId) return;
        receipt.Starts++;
        foreach (var need in ce.Requirements)
            AddAuditCount(receipt.Expected, AuditIngredient(need), need.GetCount(__instance));
        foreach (var item in ce.CraftInput)
            AddAuditCount(receipt.Paid, item.id, item.Count);
        foreach (var need in ce.Def.needItemsFromWgo)
            AddAuditCount(receipt.StationCost, AuditIngredient(need), need.GetCount(__instance));
        foreach (var item in ce.PreToWgoOnStartItems)
            AddAuditCount(receipt.Output, item.itemId, item.count);
        if (ce.Def is CraftDef craft)
        {
            receipt.SpecialTransfer = craft.transferDestinationStart != TransferDestination.None ||
                craft.transferDestinationEnd != TransferDestination.None || craft.dropFromWgoItemsStart.Count != 0 ||
                craft.dropFromWgoItemsEnd.Count != 0 || craft.removeItemsFromWgo.Count != 0 ||
                !string.IsNullOrEmpty(craft.globalScriptOnCraftEnd) ||
                craft.onCraftEndExpressions.Any(expression =>
                    System.Text.RegularExpressions.Regex.IsMatch(expression.GetRawExpressionString(), "DropItem|AddItemTo|FireEvent"));
        }
    }

    private static void RecordAuditCraftEnd(WgoData __instance, CraftElementBase ce)
    {
        if (!auditReceipts.TryGetValue(__instance.UniqueId.Id, out var receipt) || receipt.Recipe != ce.CraftId) return;
        receipt.Finishes++;
        foreach (var item in ce.PreOutputItems.Concat(ce.PreToWgoOnFinishItems))
            AddAuditCount(receipt.Output, item.itemId, item.count);
    }

    private static void AddAuditCount(Dictionary<string, int> counts, string id, int amount)
    {
        if (string.IsNullOrEmpty(id) || amount == 0) return;
        counts.TryGetValue(id, out int previous);
        counts[id] = previous + amount;
    }

    private static string AuditCounts(Dictionary<string, int> counts) => string.Join(",", counts.OrderBy(pair => pair.Key, StringComparer.Ordinal)
        .Select(pair => pair.Key + ":" + pair.Value));

    private static string AuditCraftReceipts()
    {
        var rows = new StringBuilder();
        AppendCatalogRow(rows, "object", "recipe", "starts", "finishes", "expected", "paid", "stationCost", "output", "specialTransfer");
        foreach (var row in auditReceipts)
        {
            var receipt = row.Value;
            AppendCatalogRow(rows, row.Key, receipt.Recipe, receipt.Starts, receipt.Finishes, AuditCounts(receipt.Expected),
                AuditCounts(receipt.Paid), AuditCounts(receipt.StationCost), AuditCounts(receipt.Output), receipt.SpecialTransfer);
        }
        return rows.ToString().TrimEnd('\r', '\n');
    }

    private static string AuditCraftBalance()
    {
        var bag = new Dictionary<string, int>(StringComparer.Ordinal);
        var shared = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in MainGame.PlayerData.Inventory.Data.Inventory)
            AddAuditCount(bag, item.id, item.Count);
        foreach (var scene in MainGame.WorldData.gameSceneDataList)
        {
            foreach (var station in scene.wgoDataList)
            {
                if (station is ZombieWgoData) continue;
                var inventories = new[] { station.Inventory?.Data, station.CraftInventory?.Data };
                foreach (var inventory in inventories.Where(value => value != null).Distinct())
                    foreach (var item in inventory.Inventory)
                        AddAuditCount(shared, item.id, item.Count);
            }
            foreach (var drop in scene.droppedItems.Concat(scene.queuedDrops).OfType<DropData>()
                .GroupBy(item => item.UniqueId.Id, StringComparer.Ordinal).Select(group => group.First()))
                AddAuditCount(shared, drop.Id, drop.Count);
        }
        var output = new StringBuilder();
        AppendCatalogRow(output, "id", "bag", "shared");
        foreach (var id in bag.Keys.Union(shared.Keys).OrderBy(key => key, StringComparer.Ordinal))
        {
            bag.TryGetValue(id, out int localCount);
            shared.TryGetValue(id, out int sharedCount);
            AppendCatalogRow(output, id, localCount, sharedCount);
        }
        return output.ToString().TrimEnd('\r', '\n');
    }

    private static string SupplyAuditCrafts(string[] jobs)
    {
        var requirements = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string job in jobs)
        {
            var pair = job.Split('=');
            var target = MainGame.WorldData.GetWgoData(SGuid.Parse(pair[0]));
            var recipe = GameBalance.GetCraftDefBase(pair[1]);
            if (target == null) throw new InvalidOperationException("Fixture missing on buyer: " + job);
            foreach (var need in recipe.needItems)
                AddAuditCount(requirements, AuditIngredient(need), need.GetCount(target));
        }
        var bag = MainGame.PlayerData.Inventory;
        foreach (var requirement in requirements)
        {
            int missing = requirement.Value - bag.Data.GetTotalCountInInventory(requirement.Key);
            if (missing > 0 && !bag.AddItemToInventory(new Item(requirement.Key, missing)))
                throw new InvalidOperationException("Unable to supply " + requirement.Key);
        }
        return AuditCounts(requirements);
    }
}

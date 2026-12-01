using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private sealed class HarvestReceipt
    {
        internal WgoData Source;
        internal string Definition;
        internal bool Refills;
        internal int Deaths;
        internal string Successor;
        internal Action Death;
        internal readonly Dictionary<string, int> Yield = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly Dictionary<string, int> Published = new Dictionary<string, int>(StringComparer.Ordinal);
        internal readonly List<string> Stacks = new List<string>();
    }

    private static readonly Dictionary<string, HarvestReceipt> harvestReceipts = new Dictionary<string, HarvestReceipt>(StringComparer.Ordinal);
    private static PropertyInfo harvestOrigin;
    private static FieldInfo harvestAbsorbingDrop;
    private static readonly Dictionary<string, int> harvestPickups = new Dictionary<string, int>(StringComparer.Ordinal);
    private static readonly Dictionary<string, string> harvestPickupItems = new Dictionary<string, string>(StringComparer.Ordinal);
    private static Item currentHarvestAbsorption;
    private static int harvestAbsorptionRemaining;
    private static bool harvestReceiptsPatched;

    private static void ArmHarvestReceipts(string[] ids)
    {
        if (!harvestReceiptsPatched)
        {
            harvestOrigin = T("GK2Coop.CoopWorldSync").GetProperty("LocalDeathOrigin", Flags);
            var dropSync = T("GK2Coop.CoopDropSync");
            harvestAbsorbingDrop = dropSync.GetField("absorbingDrop", Flags);
            PatchTestPrefix(typeof(DropSystem).GetMethod(nameof(DropSystem.DropItem)), nameof(RecordHarvestYield));
            PatchTestPrefix(typeof(DropSystem).GetMethod(nameof(DropSystem.DropTechPoints)), nameof(RecordHarvestTech));
            PatchTestPrefix(dropSync.GetMethod("PublishSpawn", Flags), nameof(RecordHarvestPublication));
            PatchTestPrefix(typeof(DropSystem).GetMethod("TryAbsorbIntoNearbySmallDrop", Flags), nameof(RecordHarvestAbsorbStart));
            PatchTestPrefix(dropSync.GetMethod("AbsorbedIntoStack", Flags), nameof(RecordHarvestAbsorbedStack));
            PatchTestPrefix(dropSync.GetMethod("SendPickupResult", Flags), nameof(RecordHarvestPickup));
            PatchTestPrefix(typeof(WorldData).GetMethod(nameof(WorldData.ChangeWgoData)), nameof(RecordHarvestChange));
            PatchTestPostfix(typeof(WorldData).GetMethod(nameof(WorldData.ReplaceWgoData)), nameof(RecordHarvestReplacement));
            harvestReceiptsPatched = true;
        }

        foreach (var old in harvestReceipts.Values) old.Source.OnOccuredDeath -= old.Death;
        harvestReceipts.Clear();
        harvestPickups.Clear();
        harvestPickupItems.Clear();
        foreach (string id in ids)
        {
            var source = MainGame.WorldData.GetWgoData(SGuid.Parse(id));
            if (source == null) continue;
            var receipt = new HarvestReceipt { Source = source, Definition = source.id, Refills = source.Definition.reviveOnDie };
            receipt.Death = () => receipt.Deaths++;
            source.OnOccuredDeath += receipt.Death;
            harvestReceipts.Add(id, receipt);
        }
    }

    private static HarvestReceipt CurrentHarvestReceipt()
    {
        string key = (string)harvestOrigin.GetValue(null);
        return key != null && harvestReceipts.TryGetValue(key, out var receipt) ? receipt : null;
    }

    private static void RecordHarvestYield(Item droppableItem)
    {
        var receipt = CurrentHarvestReceipt();
        if (receipt == null || droppableItem == null || droppableItem.IsEmpty || droppableItem.Definition.isFuel ||
            droppableItem.Definition.isTechPoint) return;
        AddAuditCount(receipt.Yield, droppableItem.id, droppableItem.Count);
    }

    private static void RecordHarvestTech(int r, int g, int b)
    {
        var receipt = CurrentHarvestReceipt();
        if (receipt == null) return;
        AddAuditCount(receipt.Yield, "game_res_tech_red", r);
        AddAuditCount(receipt.Yield, "game_res_tech_green", g);
        AddAuditCount(receipt.Yield, "game_res_tech_blue", b);
    }

    private static void RecordHarvestPublication(Item item)
    {
        var receipt = CurrentHarvestReceipt();
        if (receipt == null || item == null || item.IsEmpty) return;
        AddAuditCount(receipt.Published, item.id, item.Count);
        receipt.Stacks.Add(item.UniqueId.Id);
    }

    private static void RecordHarvestAbsorbStart(Item droppableItem)
    {
        currentHarvestAbsorption = droppableItem;
        harvestAbsorptionRemaining = droppableItem.Count;
    }

    private static void RecordHarvestAbsorbedStack(DropData __0)
    {
        var receipt = CurrentHarvestReceipt();
        var item = harvestAbsorbingDrop.GetValue(null) as Item;
        if (receipt == null || item == null || item != currentHarvestAbsorption) return;
        AddAuditCount(receipt.Published, __0.Id, harvestAbsorptionRemaining - item.Count);
        receipt.Stacks.Add(__0.UniqueId.Id);
        harvestAbsorptionRemaining = item.Count;
    }

    private static void RecordHarvestPickup(string uniqueId, string itemId, int accepted, bool success)
    {
        if (!success || accepted <= 0 || harvestReceipts.Count == 0) return;
        AddAuditCount(harvestPickups, uniqueId, accepted);
        harvestPickupItems[uniqueId] = itemId;
    }

    private static string ReadHarvestPickups()
    {
        var rows = new StringBuilder();
        AppendCatalogRow(rows, "drop", "id", "count");
        foreach (var entry in harvestPickups)
            AppendCatalogRow(rows, entry.Key, harvestPickupItems[entry.Key], entry.Value);
        return rows.ToString().TrimEnd('\r', '\n');
    }

    private static void RecordHarvestChange(WgoData wgoData, string newWgoId)
    {
        if (wgoData != null && harvestReceipts.TryGetValue(wgoData.UniqueId.Id, out var receipt) && receipt.Definition != newWgoId)
            receipt.Successor = wgoData.UniqueId.Id;
    }

    private static void RecordHarvestReplacement(WgoData wgoData, WgoData __result)
    {
        if (wgoData != null && __result != null && harvestReceipts.TryGetValue(wgoData.UniqueId.Id, out var receipt))
            receipt.Successor = __result.UniqueId.Id;
    }

    private static string ReadHarvestReceipts()
    {
        var rows = new StringBuilder();
        AppendCatalogRow(rows, "object", "definition", "deaths", "refills", "yield", "published", "stacks", "resultId", "resultType", "resultView", "resultHp");
        foreach (var entry in harvestReceipts)
        {
            var receipt = entry.Value;
            string resultId = receipt.Successor ?? entry.Key;
            var result = MainGame.WorldData.GetWgoData(SGuid.Parse(resultId));
            var view = result == null ? null : GameScene.GetWgoViewGlobal(result.UniqueId);
            AppendCatalogRow(rows, entry.Key, receipt.Definition, receipt.Deaths, receipt.Refills,
                AuditCounts(receipt.Yield), AuditCounts(receipt.Published), string.Join(",", receipt.Stacks),
                result?.UniqueId.Id, result?.id, view != null && view.gameObject.activeInHierarchy, result?.HpComponent?.Hp);
        }
        return rows.ToString().TrimEnd('\r', '\n');
    }
}

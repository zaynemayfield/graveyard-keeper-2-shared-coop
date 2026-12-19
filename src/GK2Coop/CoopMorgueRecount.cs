using System;
using System.Collections.Generic;
using BepInEx.Logging;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>Restores slots left occupied by bodies that no longer exist in a hosted save.</summary>
    internal static class CoopMorgueRecount
    {
        internal const string BodyCount = "cur_bodies_count";
        private static ManualLogSource log;
        private static GameSave checkedSave;

        internal static void Init(ManualLogSource source) => log = source;
        internal static void Reset() => checkedSave = null;

        internal static void Tick()
        {
            var network = NetworkManager.Singleton;
            if (network?.IsHost != true || !network.IsListening || network.ConnectedClientsIds.Count > 1) return;
            var save = MainGame.Instance?.GameSave;
            if (save == null || save == checkedSave || !CoopSceneShare.CanStartQuestRecovery || GameUi.InCinematic) return;

            // The tutorial creates its own corpse and initializes this resource in scripted steps.
            // Wait until regular deliveries have been unlocked and the host has control again.
            if (!save.questSystemData.questCollection.questsCache.TryGetValue("21_base_donkey_complete", out var delivery) ||
                delivery.status != QuestStatus.Completed) return;
            checkedSave = save;
            try
            {
                int previous = save.playerData.GetResInt(BodyCount);
                if (previous <= 0 || save.worldData.GetWorldZoneDataById("morgue") == null) return;
                int occupied = CountBodies(save);
                if (occupied >= previous) return;

                save.playerData.SetResWithoutSystemsCheck(BodyCount, occupied);
                RefreshWidget();
                log.LogInfo($"Restored morgue slots: {previous} -> {occupied} occupied.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not recount the morgue: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void RefreshWidget()
        {
            if (MainGame.PlayerData?.CurrentWorldZoneData?.id == "morgue")
                GUIElements.Instance?.WorldZoneWidget?.Draw(new WorldZoneWidgetData());
        }

        private static int CountBodies(GameSave save)
        {
            var occupied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var released = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (GameSceneData scene in save.worldData.gameSceneDataList)
            {
                foreach (var drop in scene.droppedItems) AddBody(occupied, drop?.Item);
                foreach (var drop in scene.queuedDrops) AddBody(occupied, drop?.Item);
                foreach (WgoData station in scene.wgoDataList) CountStation(station, occupied, released);
            }
            foreach (var spawn in save.wgoDelayedSpawnSystemData.spawnDelayedObjects)
                CountStation(spawn?.wgoData, occupied, released);
            foreach (var drop in save.riverDropSystemData.floatingDrops) AddBody(released, drop?.item);

            foreach (var item in save.playerData.OverheadItems) AddBody(occupied, item);
            CountInventory(save.playerData.inventory, occupied);
            var stored = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            CoopPlayerProfiles.ReadRecordedBodies(stored);
            // A profile can be ahead of a reloaded world or retain a stale copy of a disposed body.
            stored.ExceptWith(released);
            occupied.UnionWith(stored);
            return occupied.Count;
        }

        private static void CountStation(WgoData station, HashSet<string> occupied, HashSet<string> released)
        {
            if (station == null) return;
            // The public properties may redirect to a different station's inventory.
            var inventory = CoopDiagnostics.GetMember(station, "inventory") as Inventory;
            var craft = CoopDiagnostics.GetMember(station, "craftInventory") as Inventory;
            if ((inventory?.Data?.Inventory?.Count ?? 0) == 0 && (craft?.Data?.Inventory?.Count ?? 0) == 0) return;
            // Burial and cremation free the slot while the corpse still belongs to the object.
            var bodies = station.id == "grave_ground" || station.id == "grave_exhume" || CoopBodySync.IsCrematorium(station)
                ? released : occupied;
            CountInventory(inventory, bodies);
            CountInventory(craft, bodies);
        }

        internal static void CountInventory(Inventory inventory, HashSet<string> bodies)
        {
            if (inventory?.Data?.Inventory is List<Item> items)
                foreach (var item in items) CountInventoryItem(item, bodies);
        }

        private static void CountInventoryItem(Item item, HashSet<string> bodies)
        {
            if (item == null || item.IsEmpty) return;
            AddBody(bodies, item);
            if (item.Inventory != null)
                foreach (var nested in item.Inventory) CountInventoryItem(nested, bodies);
        }

        internal static void AddBody(HashSet<string> bodies, Item item)
        {
            if (item == null || item.IsEmpty || item.Definition?.itemGroupIds?.Contains("corpse") != true) return;
            string id = item.UniqueId?.Id;
            if (string.IsNullOrEmpty(id)) throw new InvalidOperationException("A corpse has no persistent identifier.");
            bodies.Add(id);
        }
    }
}

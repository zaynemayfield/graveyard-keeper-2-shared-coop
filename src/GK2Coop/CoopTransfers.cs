using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    // UI transfers are requests, never speculative withdrawals from a guest's chest copy.
    // The host commits the resulting bag to the existing profile before returning a receipt.
    internal static class CoopTransfers
    {
        internal const string Message = "GK2Coop.Transfer.v4";
        internal const string RevisionMarker = "coop_transfer_revision";
        private const byte Withdraw = 0, Deposit = 1, Give = 2, Receipt = 3, Delivery = 4, Ack = 5, Upgrade = 6, UpgradeReceipt = 7, Resolve = 8, Cancelled = 9;
        private const byte CrewContribution = 10, OperatorDelivery = 11;
        internal enum ItemGrantResult { Unavailable, Full, Delivered, Partial, Stored, AlreadyOwned }
        private const float ResolveAfterSeconds = 12f;
        private const int MaxUpgradeCosts = 16;
        private const NetworkDelivery TransferDelivery = NetworkDelivery.ReliableFragmentedSequenced;
        private const int MaxBytes = 128 * 1024;
        private static ManualLogSource log;
        private static bool applying;
        [ThreadStatic] private static bool contextMenu;
        private static string pending;
        private static byte[] request;
        private static Item pendingEscrow;
        private static float retryAt, pendingSince, nextReceiptRetry;
        private static readonly HashSet<string> applyingTickets = new HashSet<string>();
        private static readonly Dictionary<string, Action> finalizing = new Dictionary<string, Action>();
        private static readonly HashSet<ulong> pendingWrites = new HashSet<ulong>();
        private static readonly HashSet<string> received = new HashSet<string>();
        private static readonly Dictionary<string, byte[]> receipts = new Dictionary<string, byte[]>();
        private static readonly Dictionary<ulong, string> locked = new Dictionary<ulong, string>();
        private static readonly Dictionary<ulong, Item> grants = new Dictionary<ulong, Item>();
        private static readonly Dictionary<ulong, Action<ItemGrantResult>> operatorDeliveries =
            new Dictionary<ulong, Action<ItemGrantResult>>();
        private static readonly Dictionary<string, int> overflowReceipts = new Dictionary<string, int>();
        private static readonly HashSet<string> committed = new HashSet<string>();
        private static bool enabled = true;
        internal static bool Busy => pending != null;
        internal static bool Applying => applying;
        internal static bool BlocksUpload(ulong id) => locked.ContainsKey(id) || pendingWrites.Contains(id);
        internal static ulong[] WaitingPlayers() => locked.Keys.Concat(pendingWrites)
            .Where(id => CoopSession.PlayingIds.Contains(id))
            .Concat(Busy ? new[] { NetworkManager.Singleton.LocalClientId } : Array.Empty<ulong>()).Distinct().ToArray();
        internal static void Init(ManualLogSource source) { log = source; }
        internal static void Reset() { pending = null; request = null; pendingEscrow = null; received.Clear(); receipts.Clear(); locked.Clear(); committed.Clear(); applyingTickets.Clear(); finalizing.Clear(); pendingWrites.Clear(); grants.Clear(); operatorDeliveries.Clear(); nextReceiptRetry = 0f; overflowReceipts.Clear(); applying = false; }
        internal static string Describe() => "transfers: waiting=" + (pending ?? "none") + ", committed=" + committed.Count + ", receipts=" + received.Count + ", profiles awaiting ack=" + locked.Count;
        internal static void Install(Harmony harmony)
        {
            try
            {
            harmony.Patch(AccessTools.Method(typeof(InventoryUIItemMoveOpHandler), "TryMoveItem"),
                prefix: new HarmonyMethod(typeof(CoopTransfers), nameof(MovePrefix)));
            harmony.Patch(AccessTools.Method(typeof(PlayerInventoryUIItemOpHandler), "FillContextPressData"),
                postfix: new HarmonyMethod(typeof(CoopTransfers), nameof(MenuPostfix)));
            harmony.Patch(AccessTools.Method(typeof(PlayerInventoryUIItemOpHandler), "OnPlayerInvItemPressed2"),
                prefix: new HarmonyMethod(typeof(CoopTransfers), nameof(ContextStart)),
                finalizer: new HarmonyMethod(typeof(CoopTransfers), nameof(ContextEnd)));
            foreach (string action in new[] { "OnPlayerInvItemPressed", "OnPlayerInvItemPressed2", "TryUnEquipItem", "TryUseItem", "TryDestroyItem" })
            {
                var method = AccessTools.Method(typeof(PlayerInventoryUIItemOpHandler), action);
                if (method != null) harmony.Patch(method, prefix: new HarmonyMethod(typeof(CoopTransfers), nameof(InventoryInput)));
            }
            harmony.Patch(AccessTools.Method(typeof(PlayerInventoryUIItemOpHandler), nameof(PlayerInventoryUIItemOpHandler.TryEquipItem)),
                prefix: new HarmonyMethod(typeof(CoopTransfers), nameof(PrepareEquipmentSlot)));
            }
            catch (Exception ex) { enabled = false; log.LogWarning("Item transfer UI disabled: " + Plugin.Unwrap(ex).Message); }
        }
        private static bool MovePrefix(UIItemCell itemCell, int count, Inventory from, Inventory to, ref bool __result)
        {
            var net = NetworkManager.Singleton;
            if (!enabled || applying || net?.IsListening != true || !CoopContainerSync.Enabled) return true;
            string source = CoopContainerSync.OwnerOf(from), target = CoopContainerSync.OwnerOf(to);
            if (net.IsHost) return true;
            if (Busy && (IsOwnBag(from) || IsOwnBag(to))) { __result = false; return false; }
            // Corpse organs and other nested inventories have native callbacks. Keep those
            // on the existing rich-container path rather than treating the table as their bag.
            bool take = source != null && ReferenceEquals(from, CoopContainerSync.InventoryOf(source)) && IsOwnBag(to);
            bool put = target != null && ReferenceEquals(to, CoopContainerSync.InventoryOf(target)) && IsOwnBag(from);
            if (!take && !put) return true;
            __result = false;
            Begin(take ? Withdraw : Deposit, take ? source : target, 0, itemCell?.DisplayingItem, count);
            return false;
        }
        private static void MenuPostfix(Item item, UIContextMenuWindowData contextMenuWindowData)
        {
            // The primary-click path invokes the first option immediately. Only append gifts
            // while constructing an explicit context menu, or a plain click could give an item away.
            if (!contextMenu || !enabled || NetworkManager.Singleton?.IsListening != true || item == null || item.IsEmpty || item.Definition.isQuestItem || item.Definition.CanNotBeDestroyed) return;
            foreach (ulong peer in CoopSession.MemberIds.Where(p => p != NetworkManager.Singleton.LocalClientId).ToArray())
            {
                ulong id = peer;
                bool near = Near(NetworkManager.Singleton.LocalClientId, id);
                contextMenuWindowData.Options.Add(new UIContextMenuWindowWidgetData(L.F("Give to {0}", CoopSession.NameFor(id)), () =>
                {
                    LazyUI.GetWindow<UIContextMenuWindow>().Close();
                    if (item.Count == 1) GiveTo(id, item, 1);
                    else LazyUI.GetWindow<UIItemCountWindow>().Open(new UIItemCountWindowData
                    {
                        Item = Item.Copy(item), Min = 1, Max = item.Count,
                        OnConfirm = amount => GiveTo(id, item, amount), IsForVendor = false,
                        OkBtnData = new UIDialogWindowData.ButtonData(null, L.T("Give"), null, true, GameKey.Select),
                        BackBtnData = new UIDialogWindowData.ButtonData(null, L.T("Cancel"), null, true, GameKey.Back)
                    });
                }, near && !Busy));
            }
        }
        private static void ContextStart() { contextMenu = true; }
        private static void ContextEnd() { contextMenu = false; }
        private static bool InventoryInput() => applying || !Busy;

        private static bool PrepareEquipmentSlot(UIItemCell cell, PlayerData ___playerData)
        {
            if (!InventoryInput()) return false;
            var item = cell?.DisplayingItem;
            if (NetworkManager.Singleton?.IsListening != true || item?.Definition?.CanItemBeEquipped() != true) return true;

            var bag = ___playerData.Inventory;
            var belt = ___playerData.toolBeltInventory;
            var type = item.Definition.type;
            var duplicates = belt.Data.Inventory.Where(gear => gear?.Definition?.CanItemBeEquipped() == true)
                .GroupBy(gear => gear.Definition.type).SelectMany(group => group.Skip(1)).ToArray();
            foreach (var gear in duplicates)
            {
                // Older saves can contain several items of one type. Keep the active one and
                // return spare equipment with its durability and identity intact.
                if (!bag.CanAddItemToInventory(gear) || !belt.RemoveItemFromInventoryByUID(gear)) continue;
                if (!bag.AddItemToInventory(gear)) belt.AddItemToInventory(gear);
            }

            // The stock action removes the new item before attempting the belt insertion.
            // Refuse a full slot or an ambiguous swap before the item can be lost.
            int equipped = belt.Data.Inventory.Count(gear => gear?.Definition?.type == type);
            return equipped == 1 || equipped == 0 && belt.CanAddItemToInventory(item);
        }

        internal static void GiveTo(ulong peer, Item item, int count) => Begin(Give, "", peer, item, count);
        internal static void Contribute(string target, Item item, int count) => Begin(CrewContribution, target, 0, item, count);
        private static bool IsOwnBag(Inventory inventory)
        {
            for (int depth = 0; inventory != null && depth < 8; depth++, inventory = inventory.ParentInventory)
                if (ReferenceEquals(inventory, MainGame.PlayerData.inventory)) return true;
            return false;
        }
        private static Item FindItem(Item container, string uid, int depth = 0)
        {
            if (container == null || depth > 8) return null;
            foreach (var entry in container.Inventory)
            {
                if (entry.UniqueId.Id == uid) return entry;
                // The native removal by UID searches root items and one level of bags.
                if (depth == 0 && entry.IsBag) { Item nested = FindItem(entry, uid, depth + 1); if (nested != null) return nested; }
            }
            return null;
        }
        private static bool Near(ulong first, ulong second)
        {
            var a = CoopDropSync.ResolvePlayerDataFor(first) as PlayerData;
            var b = CoopDropSync.ResolvePlayerDataFor(second) as PlayerData;
            return a != null && b != null && CoopSceneSync.SceneOf(first) == CoopSceneSync.SceneOf(second) && Vector3.Distance(a.position.Value, b.position.Value) <= 8f;
        }
        private static void Begin(byte kind, string owner, ulong recipient, Item item, int count)
        {
            var net = NetworkManager.Singleton;
            if (!enabled || net?.IsListening != true || Busy || (!net.IsHost && (!CoopSession.Welcomed || !CoopPlayerProfiles.InventoryReady)) || item == null || item.IsEmpty || count <= 0) return;
            count = Math.Min(10000, Math.Min(count, item.Count));
            var bag = MainGame.PlayerData.inventory;
            byte[] before = Gzip.Compress(CoopGameSerializer.Serialize(bag.Data));
            if (before.Length > MaxBytes) return;
            string ticket = Guid.NewGuid().ToString("N");
            byte[] packet;
            using (var writer = new FastBufferWriter(MaxBytes + 1024, Allocator.Temp))
            {
                writer.WriteValueSafe(kind); writer.WriteValueSafe(new FixedString64Bytes(ticket));
                writer.WriteValueSafe(new FixedString128Bytes(owner)); writer.WriteValueSafe(recipient);
                writer.WriteValueSafe(new FixedString64Bytes(item.UniqueId.Id)); writer.WriteValueSafe(new FixedString128Bytes(item.id)); writer.WriteValueSafe(count);
                writer.WriteValueSafe(MainGame.PlayerData.GetResInt(RevisionMarker));
                writer.WriteValueSafe(before.Length); writer.WriteBytesSafe(before);
                packet = writer.ToArray();
            }
            // Reserve deposits/gifts locally. The host starts from 'before' and returns any
            // unaccepted part. A disconnect restores the host's committed profile on rejoin.
            pending = ticket; request = packet;
            pendingSince = Time.unscaledTime;
            pendingEscrow = kind == Withdraw ? null : Item.Copy(item);
            if (pendingEscrow != null) pendingEscrow.Count = count;
            if (kind != Withdraw && !net.IsHost)
            {
                applying = true;
                try { bag.RemoveItemFromInventoryByUID(item, count); }
                finally { applying = false; }
            }
            if (net.IsHost) { using (var reader = new FastBufferReader(packet, Allocator.Temp)) Receive(net.LocalClientId, reader); }
            else Send(NetworkManager.ServerClientId, packet);
            retryAt = Time.unscaledTime + 3f;
        }

        internal static bool BeginUpgrade(string builder, string definition, string target, string[] selected)
        {
            var net = NetworkManager.Singleton;
            if (!enabled || net?.IsListening != true || Busy || selected.Length > MaxUpgradeCosts) return false;
            if (!net.IsHost && (!CoopSession.Welcomed || !CoopPlayerProfiles.InventoryReady)) return false;
            var bag = MainGame.PlayerData.inventory;
            byte[] before = Gzip.Compress(CoopGameSerializer.Serialize(bag.Data));
            if (before.Length > MaxBytes) return false;
            string ticket = Guid.NewGuid().ToString("N");
            using (var writer = new FastBufferWriter(before.Length + 4096, Allocator.Temp))
            {
                writer.WriteValueSafe(Upgrade);
                writer.WriteValueSafe(new FixedString64Bytes(ticket));
                writer.WriteValueSafe(new FixedString128Bytes(builder));
                writer.WriteValueSafe(0UL);
                writer.WriteValueSafe(new FixedString64Bytes(target));
                writer.WriteValueSafe(new FixedString128Bytes(definition));
                writer.WriteValueSafe(1);
                writer.WriteValueSafe(MainGame.PlayerData.GetResInt(RevisionMarker));
                writer.WriteValueSafe(before.Length);
                writer.WriteBytesSafe(before);
                writer.WriteValueSafe(selected.Length);
                foreach (string id in selected) writer.WriteValueSafe(new FixedString128Bytes(id));
                request = writer.ToArray();
            }
            pending = ticket;
            pendingSince = Time.unscaledTime;
            retryAt = Time.unscaledTime + 3f;
            if (net.IsHost)
            {
                using (var reader = new FastBufferReader(request, Allocator.Temp)) Receive(net.LocalClientId, reader);
                if (pending == ticket)
                {
                    pending = null;
                    request = null;
                    return false;
                }
            }
            else
            {
                CoopKnowledgeSync.PublishBuildingForPurchase(net, definition, TransferDelivery);
                Send(NetworkManager.ServerClientId, request);
            }
            return true;
        }
        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            float now = Time.unscaledTime;
            if (pending != null && net?.IsConnectedClient == true && !net.IsHost && now >= retryAt)
            {
                retryAt = now + 3f;
                bool resolving = now - pendingSince >= ResolveAfterSeconds;
                CoopStatus.Announce(resolving ? L.T("Checking the transfer outcome with the host…") :
                    L.T("Waiting for the host to finish the item transfer."), false, 3f);
                Send(NetworkManager.ServerClientId, resolving ? TicketMessage(Resolve, pending) : request);
            }
            if (net?.IsHost != true || !net.IsListening || now < nextReceiptRetry) return;
            nextReceiptRetry = now + 3f;
            foreach (Action finish in finalizing.Values.ToArray())
            {
                try { finish(); }
                catch (Exception ex) { log.LogWarning("Could not finish a recorded item transfer: " + Plugin.Unwrap(ex).Message); }
            }
            foreach (var wait in locked.ToArray())
            {
                string key = wait.Key + ":" + wait.Value;
                if (!net.ConnectedClientsIds.Contains(wait.Key))
                {
                    CompleteReceipt(wait.Key, wait.Value, ItemGrantResult.Stored);
                }
                else if (receipts.TryGetValue(key, out byte[] saved)) Send(wait.Key, saved);
            }
        }

        internal static void GrantItems(ulong recipient, Item grant, Action<ItemGrantResult> complete)
        {
            var net = NetworkManager.Singleton;
            var player = CoopDropSync.ResolvePlayerDataFor(recipient) as PlayerData;
            if (net?.IsHost != true || !net.IsListening || !net.ConnectedClientsIds.Contains(recipient) ||
                player?.inventory == null || BlocksUpload(recipient) || CoopSession.IsServerAvatar(recipient))
            {
                complete(ItemGrantResult.Unavailable);
                return;
            }
            bool medallion = grant.id == CoopTutorialGear.MedallionId;
            if (medallion && CoopTutorialGear.HasMedallion(player))
            {
                complete(ItemGrantResult.AlreadyOwned);
                return;
            }
            if (recipient == net.LocalClientId)
            {
                int added = AddOperatorGrant(player.inventory, grant);
                if (medallion && added > 0) CoopTutorialGear.MarkMedallionClaimed(player);
                complete(GrantResult(grant.Count, added));
                return;
            }
            if (!CoopPlayerProfiles.Enabled || CoopPlayerProfiles.IdentityFor(recipient) == null)
            {
                complete(ItemGrantResult.Unavailable);
                return;
            }

            var bag = new Inventory((Item)CoopGameSerializer.Deserialize(typeof(Item),
                CoopGameSerializer.Serialize(player.inventory.Data)));
            if (AddOperatorGrant(bag, grant) != grant.Count)
            {
                complete(ItemGrantResult.Full);
                return;
            }
            string ticket = Guid.NewGuid().ToString("N");
            int revision = CoopPlayerProfiles.StoreTransferInventory(recipient, bag);
            // The saved profile is the fallback if the recipient disconnects before applying the receipt.
            RememberReceipt(recipient, ticket, grant, Result(OperatorDelivery, ticket, grant, revision));
            operatorDeliveries.Add(recipient, complete);
            Send(recipient, receipts[recipient + ":" + ticket]);
        }

        private static ItemGrantResult GrantResult(int requested, int added) => added == requested ? ItemGrantResult.Delivered :
            added == 0 ? ItemGrantResult.Full : ItemGrantResult.Partial;

        private static int AddOperatorGrant(Inventory bag, Item grant)
        {
            if (bag.BlocksPlayerItemInsert || bag.Data.CanAddItemCountToInventory(grant, grant.Count) < grant.Count)
                return 0;

            if (grant.Definition.stackCount == 1 && grant.Count > 1)
            {
                // The native insert accepts one piece of equipment per call and keeps its identity.
                int added = 0;
                while (added < grant.Count && bag.AddItemToInventory(new Item(grant.id))) added++;
                return added;
            }

            Item copy = Item.Copy(grant);
            bag.AddItemToInventory(copy);
            return grant.Count - copy.Count;
        }

        private static void CompleteReceipt(ulong recipient, string ticket, ItemGrantResult outcome)
        {
            locked.Remove(recipient);
            grants.Remove(recipient);
            receipts.Remove(recipient + ":" + ticket);
            if (!operatorDeliveries.TryGetValue(recipient, out var confirm)) return;
            operatorDeliveries.Remove(recipient);
            confirm(outcome);
        }

        private static byte[] TicketMessage(byte kind, string ticket)
        {
            using (var writer = new FastBufferWriter(72, Allocator.Temp))
            {
                writer.WriteValueSafe(kind);
                writer.WriteValueSafe(new FixedString64Bytes(ticket));
                return writer.ToArray();
            }
        }
        private static void Send(ulong to, byte[] packet)
        {
            using (var writer = new FastBufferWriter(packet.Length, Allocator.Temp))
            { writer.WriteBytesSafe(packet); NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Message, to, writer, TransferDelivery); }
        }
        private static byte[] Result(byte kind, string ticket, Item item, int revision)
        {
            byte[] raw = Gzip.Compress(CoopGameSerializer.Serialize(item ?? Item.Empty));
            using (var writer = new FastBufferWriter(raw.Length + 100, Allocator.Temp))
            { writer.WriteValueSafe(kind); writer.WriteValueSafe(new FixedString64Bytes(ticket)); writer.WriteValueSafe(revision); writer.WriteValueSafe(raw.Length); writer.WriteBytesSafe(raw); return writer.ToArray(); }
        }
        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || (!net.IsHost && sender != NetworkManager.ServerClientId) || (net.IsHost && sender != net.LocalClientId && !CoopSession.MemberIds.Contains(sender))) return;
            try
            {
                reader.ReadValueSafe(out byte kind); reader.ReadValueSafe(out FixedString64Bytes ticketText);
                string ticket = ticketText.ToString();
                if (!Guid.TryParseExact(ticket, "N", out _)) return;
                string key = sender + ":" + ticket;
                if (kind == Resolve)
                {
                    if (!net.IsHost || sender == net.LocalClientId) return;
                    if (finalizing.TryGetValue(key, out Action finish)) { finish(); return; }
                    if (receipts.TryGetValue(key, out byte[] known)) { Send(sender, known); return; }
                    if (committed.Contains(key) || applyingTickets.Contains(key)) return;
                    // This request and its retries use the same ordered channel. Mark the
                    // outcome before replying so any later copy cannot spend the reservation.
                    committed.Add(key);
                    receipts[key] = TicketMessage(Cancelled, ticket);
                    Send(sender, receipts[key]);
                    return;
                }
                if (kind == Cancelled)
                {
                    if (net.IsHost || pending != ticket) return;
                    if (pendingEscrow != null)
                    {
                        // The items occupied this bag before the request. Keep the refund even
                        // if automatic pickups have since filled the original slot.
                        var bag = MainGame.PlayerData.inventory;
                        Item remaining = Item.Copy(pendingEscrow);
                        bag.AddItemToInventory(remaining);
                        if (!remaining.IsEmpty)
                        {
                            bag.Data.Inventory.Add(remaining);
                            AccessTools.Field(typeof(Item), "inventoryFillSize").SetValue(bag.Data, -1);
                            bag.NotifyItemsAdded(new List<Item> { remaining });
                        }
                    }
                    pending = null;
                    request = null;
                    pendingEscrow = null;
                    CoopPlayerProfiles.UploadNow("cancelled inventory transfer");
                    CoopStatus.Announce(L.T("The host cancelled the unfinished transfer."));
                    return;
                }
                if (kind == Ack)
                {
                    if (!net.IsHost || !locked.TryGetValue(sender, out string current) || current != ticket || !grants.TryGetValue(sender, out Item granted)) return;
                    reader.ReadValueSafe(out int overflow); reader.ReadValueSafe(out int bagSize);
                    if (overflow < 0 || overflow > granted.Count || bagSize < 1 || bagSize > MaxBytes) return;
                    byte[] bagBytes = new byte[bagSize]; reader.ReadBytesSafe(ref bagBytes, bagSize);
                    var acceptedBag = (Item)CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(bagBytes));
                    locked.Remove(sender);
                    try { CoopPlayerProfiles.StoreTransferInventory(sender, new Inventory(acceptedBag), false); }
                    catch { locked[sender] = ticket; throw; }
                    if (overflow > 0 && !operatorDeliveries.ContainsKey(sender))
                    {
                        var ownerData = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
                        Item drop = Item.Copy(granted); drop.Count = overflow;
                        MainGame.Instance.dropSystem.DropItem(drop, CoopSceneSync.SceneOf(sender), ownerData.position.Value);
                        log.LogInfo($"Transfer overflow: host dropped {overflow} {granted.id} for client {sender} after storing the receipt.");
                    }
                    CompleteReceipt(sender, ticket, GrantResult(granted.Count, granted.Count - overflow));
                    return;
                }
                if (kind == Receipt || kind == Delivery || kind == UpgradeReceipt || kind == OperatorDelivery)
                {
                    if (sender != NetworkManager.ServerClientId) return;
                    reader.ReadValueSafe(out int revision);
                    byte[] data = null;
                    bool purchased = false;
                    var costs = new List<KeyValuePair<string, int>>();
                    if (kind == UpgradeReceipt)
                    {
                        reader.ReadValueSafe(out purchased);
                        reader.ReadValueSafe(out int entries);
                        if (entries < 0 || entries > MaxUpgradeCosts) return;
                        for (int i = 0; i < entries; i++)
                        {
                            reader.ReadValueSafe(out FixedString128Bytes item);
                            reader.ReadValueSafe(out int amount);
                            if (amount < 1 || amount > 10000) return;
                            costs.Add(new KeyValuePair<string, int>(item.ToString(), amount));
                        }
                    }
                    else
                    {
                        reader.ReadValueSafe(out int size);
                        if (size < 1 || size > MaxBytes) return;
                        data = new byte[size];
                        reader.ReadBytesSafe(ref data, size);
                    }
                    if (!received.Contains(ticket + kind))
                    {
                        var grant = data == null ? Item.Empty : (Item)CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(data));
                        if (kind == Receipt && pending == ticket && request != null &&
                            (request[0] == Withdraw ? grant.IsEmpty : !grant.IsEmpty))
                            CoopStatus.Announce(L.T("Some items could not be transferred."), false, 5f);
                        if (kind == UpgradeReceipt && !purchased)
                            CoopStatus.Announce(L.T("Some items could not be transferred."), false, 5f);
                        applying = true;
                        try
                        {
                            foreach (var cost in costs)
                                MainGame.PlayerData.inventory.RemoveItemById(cost.Key, cost.Value);
                            if (!grant.IsEmpty)
                            {
                                var bag = MainGame.PlayerData.inventory;
                                // The host creates any overflow only after committing this receipt's
                                // bag. A local drop before that could coexist with the reconnect grant.
                                int left;
                                if (kind == OperatorDelivery)
                                {
                                    var player = MainGame.PlayerData;
                                    bool medallion = grant.id == CoopTutorialGear.MedallionId;
                                    bool alreadyOwned = medallion && CoopTutorialGear.HasMedallion(player);
                                    int added = alreadyOwned ? 0 : AddOperatorGrant(bag, grant);
                                    if (medallion && (alreadyOwned || added > 0)) CoopTutorialGear.MarkMedallionClaimed(player);
                                    left = alreadyOwned ? 0 : grant.Count - added;
                                    if (added > 0)
                                    {
                                        string name = grant.Definition.GetHeader();
                                        CoopStatus.Announce(CoopSession.IsServerAvatar(NetworkManager.ServerClientId)
                                            ? L.F("An operator gave you {0} × {1}.", added, name)
                                            : L.F("The host gave you {0} × {1}.", added, name));
                                    }
                                }
                                else
                                {
                                    var copy = Item.Copy(grant);
                                    bag.AddItemToInventory(copy, out List<Item> added);
                                    left = grant.Count - added.Sum(i => i.Count);
                                }
                                overflowReceipts[ticket + kind] = left;
                            }
                            received.Add(ticket + kind);
                            MainGame.PlayerData.SetRes(RevisionMarker, Math.Max(MainGame.PlayerData.GetResInt(RevisionMarker), revision));
                        }
                        finally { applying = false; }
                    }
                    if (pending == ticket) { pending = null; request = null; pendingEscrow = null; }
                    Item acknowledgement = (Item)CoopGameSerializer.Deserialize(typeof(Item), CoopGameSerializer.Serialize(MainGame.PlayerData.inventory.Data));
                    if (pendingEscrow != null)
                    {
                        // A gift can arrive while our own deposit is reserved. Keep that reservation
                        // in the reconnect bag until its separate request is accepted or refunded.
                        var reservedBag = new Inventory(acknowledgement);
                        if (!reservedBag.AddItemToInventory(Item.Copy(pendingEscrow))) acknowledgement.Inventory.Add(Item.Copy(pendingEscrow));
                    }
                    byte[] acknowledgedBag = Gzip.Compress(CoopGameSerializer.Serialize(acknowledgement));
                    if (acknowledgedBag.Length > MaxBytes) throw new InvalidOperationException("Transfer receipt bag exceeds the size cap");
                    overflowReceipts.TryGetValue(ticket + kind, out int overflowCount);
                    using (var writer = new FastBufferWriter(acknowledgedBag.Length + 128, Allocator.Temp))
                    { writer.WriteValueSafe(Ack); writer.WriteValueSafe(ticketText); writer.WriteValueSafe(overflowCount); writer.WriteValueSafe(acknowledgedBag.Length); writer.WriteBytesSafe(acknowledgedBag); net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer, TransferDelivery); }
                    return;
                }
                if (!net.IsHost || (kind > Give && kind != Upgrade && kind != CrewContribution)) return;
                if (finalizing.TryGetValue(key, out Action resume)) { resume(); return; }
                if (applyingTickets.Contains(key)) return;
                if (receipts.TryGetValue(key, out byte[] previous)) { if (sender != net.LocalClientId) Send(sender, previous); return; }
                if (committed.Contains(key)) return;
                if (BlocksUpload(sender)) return;
                reader.ReadValueSafe(out FixedString128Bytes owner); reader.ReadValueSafe(out ulong target);
                reader.ReadValueSafe(out FixedString64Bytes uid); reader.ReadValueSafe(out FixedString128Bytes itemId); reader.ReadValueSafe(out int count);
                reader.ReadValueSafe(out int inventoryRevision);
                reader.ReadValueSafe(out int length);
                if (count < 1 || count > 10000 || length < 1 || length > MaxBytes) return;
                byte[] packed = new byte[length]; reader.ReadBytesSafe(ref packed, length);
                var before = (Item)CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(packed));
                var actor = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
                if (actor == null) return;
                var playerBag = sender == net.LocalClientId ? actor.inventory : new Inventory(before);
                if (kind == Upgrade)
                {
                    reader.ReadValueSafe(out int entries);
                    if (entries < 0 || entries > MaxUpgradeCosts) return;
                    var selected = new string[entries];
                    for (int i = 0; i < entries; i++)
                    {
                        reader.ReadValueSafe(out FixedString128Bytes item);
                        selected[i] = item.ToString();
                    }
                    CommitUpgrade(net, sender, ticket, key, actor, playerBag, owner.ToString(), itemId.ToString(), uid.ToString(), selected, inventoryRevision);
                    return;
                }
                bool crew = kind == CrewContribution;
                Inventory worldBag = crew ? null : CoopContainerSync.InventoryOf(owner.ToString());
                var recipient = kind == Give ? CoopDropSync.ResolvePlayerDataFor(target) as PlayerData : null;
                var recipientBag = recipient == null ? null : target == net.LocalClientId ? recipient.inventory
                    : new Inventory((Item)CoopGameSerializer.Deserialize(typeof(Item), CoopGameSerializer.Serialize(recipient.inventory.Data)));
                var source = kind == Withdraw ? worldBag : playerBag;
                var destination = kind == Give ? recipientBag : kind == Withdraw ? playerBag : worldBag;
                Item found = FindItem(source?.Data, uid.ToString());
                // Compact ordinary chest snapshots recreate stack GUIDs on each peer. Stateful
                // items keep their identity; plain stacks may be selected by their item id.
                if (found == null && kind == Withdraw) found = source?.Data.Inventory.FirstOrDefault(i => i.id == itemId.ToString() && !i.IsBag && i.Inventory.Count == 0 &&
                    ((CoopDiagnostics.GetMember(i, "properties") as System.Collections.IDictionary)?.Count ?? 0) == 0);
                Item refund = Item.Empty, delivery = Item.Empty;
                int actual = 0;
                if (kind != Withdraw) { refund = found == null ? Item.Empty : Item.Copy(found); if (!refund.IsEmpty) refund.Count = Math.Min(count, found.Count); }
                int currentRevision = sender == net.LocalClientId || !CoopPlayerProfiles.Enabled ? inventoryRevision : CoopPlayerProfiles.InventoryRevision(sender);
                if (inventoryRevision != currentRevision)
                {
                    byte[] stale = Result(Receipt, ticket, refund, currentRevision);
                    receipts[key] = stale; committed.Add(key); locked[sender] = ticket; grants[sender] = refund; Send(sender, stale);
                    return;
                }
                var worldObject = crew ? null : CoopContainerSync.WorldObject(owner.ToString()) as WgoData;
                bool permitted = kind == Give ? target != sender && Near(sender, target) && !BlocksUpload(target) && found != null && !found.Definition.isQuestItem && !found.Definition.CanNotBeDestroyed
                    : CoopContainerSync.CanReach(sender, actor, worldObject, worldBag);
                if (kind != Give && !crew && CoopDiagnostics.Detailed && (!permitted || found == null || destination == null || destination.BlocksPlayerItemInsert))
                    log.LogInfo($"Container transfer check: {worldObject?.id} scene={CoopSceneSync.SceneOf(sender)}/{worldObject?.WorldId} permitted={permitted} item={found != null} destination={destination != null && !destination.BlocksPlayerItemInsert}");
                if (crew && found != null)
                {
                    int accepted = CoopCrewActivities.AcceptedContribution(sender, owner.ToString(), found.id, Math.Min(count, found.Count));
                    if (accepted > 0 && source.RemoveItemFromInventoryByUID(found, accepted))
                    {
                        actual = accepted;
                        CoopCrewActivities.RecordContribution(sender, owner.ToString(), found.id, actual);
                    }
                }
                else if (permitted && found != null && destination != null && !destination.BlocksPlayerItemInsert)
                {
                    actual = Math.Min(count, found.Count);
                    actual = Math.Min(actual, destination.Data.CanAddItemCountToInventory(found, actual));
                    if (actual > 0)
                    {
                        delivery = Item.Copy(found); delivery.Count = actual;
                        applyingTickets.Add(key);
                        applying = true;
                        try
                        {
                            Item remaining = Item.Copy(delivery);
                            destination.AddItemToInventory(remaining);
                            actual -= remaining.Count;
                            delivery.Count = actual;
                            if (actual > 0 && !source.RemoveItemFromInventoryByUID(found, actual))
                                throw new InvalidOperationException("Transferred item could not be removed from its source");
                        }
                        finally { applying = false; }
                    }
                }
                if (!refund.IsEmpty) refund.Count -= actual;
                bool remoteActor = sender != net.LocalClientId;
                bool remoteGift = kind == Give && actual > 0 && target != net.LocalClientId;
                int? actorRevision = remoteActor ? (int?)null : inventoryRevision;
                int? recipientRevision = remoteGift ? (int?)null : 0;
                Action finishTransfer = () =>
                {
                    if (!actorRevision.HasValue) actorRevision = CoopPlayerProfiles.StoreTransferInventory(sender, playerBag);
                    if (!recipientRevision.HasValue) recipientRevision = CoopPlayerProfiles.StoreTransferInventory(target, recipientBag);
                    if (kind != Give && !crew) CoopContainerSync.PublishNow(owner.ToString());
                    Item result = kind == Withdraw ? delivery : refund;
                    if (remoteActor) RememberReceipt(sender, ticket, result, Result(Receipt, ticket, result, actorRevision.Value));
                    if (remoteGift) RememberReceipt(target, ticket, delivery, Result(Delivery, ticket, delivery, recipientRevision.Value));
                    committed.Add(key);
                    finalizing.Remove(key);
                    applyingTickets.Remove(key);
                    pendingWrites.Remove(sender);
                    if (remoteGift) pendingWrites.Remove(target);
                    if (remoteActor) Send(sender, receipts[key]);
                    else
                    {
                        pending = null;
                        request = null;
                        pendingEscrow = null;
                        if (actual < count) CoopStatus.Announce(L.T("Some items could not be transferred."), false, 5f);
                    }
                    if (remoteGift) Send(target, receipts[target + ":" + ticket]);
                    log.LogInfo($"Transfer {ticket}: actor={sender} kind={kind} count={actual}/{count} target={target} owner={owner}");
                };
                if (remoteActor) pendingWrites.Add(sender);
                if (remoteGift) pendingWrites.Add(target);
                finalizing[key] = finishTransfer;
                finishTransfer();
            }
            catch (Exception ex) { log.LogWarning("Transfer refused: " + Plugin.Unwrap(ex).Message); }
        }

        private static void RememberReceipt(ulong client, string ticket, Item grant, byte[] packet)
        {
            receipts[client + ":" + ticket] = packet;
            locked[client] = ticket;
            grants[client] = grant;
        }

        private static void CommitUpgrade(NetworkManager net, ulong sender, string ticket, string key, PlayerData actor,
            Inventory bag, string builder, string definition, string target, string[] selected, int sentRevision)
        {
            bool local = sender == net.LocalClientId;
            int revision = local || !CoopPlayerProfiles.Enabled ? sentRevision : CoopPlayerProfiles.InventoryRevision(sender);
            var used = new Dictionary<string, int>();
            applyingTickets.Add(key);
            bool purchased = revision == sentRevision &&
                CoopStationUpgrades.TryPurchase(sender, actor, bag, builder, definition, target, selected, out used);
            if (local)
            {
                applyingTickets.Remove(key);
                pending = null;
                request = null;
                if (!purchased) CoopStatus.Announce(L.T("Some items could not be transferred."), false, 5f);
                return;
            }
            int? savedRevision = purchased && used.Count > 0 ? (int?)null : revision;
            Action finish = () =>
            {
                if (!savedRevision.HasValue) savedRevision = CoopPlayerProfiles.StoreTransferInventory(sender, bag);
                using (var writer = new FastBufferWriter(128 + used.Count * 136, Allocator.Temp))
                {
                    writer.WriteValueSafe(UpgradeReceipt);
                    writer.WriteValueSafe(new FixedString64Bytes(ticket));
                    writer.WriteValueSafe(savedRevision.Value);
                    writer.WriteValueSafe(purchased);
                    writer.WriteValueSafe(used.Count);
                    foreach (var item in used)
                    {
                        writer.WriteValueSafe(new FixedString128Bytes(item.Key));
                        writer.WriteValueSafe(item.Value);
                    }
                    RememberReceipt(sender, ticket, Item.Empty, writer.ToArray());
                    committed.Add(key);
                    finalizing.Remove(key);
                    applyingTickets.Remove(key);
                    pendingWrites.Remove(sender);
                    Send(sender, receipts[key]);
                }
            };
            pendingWrites.Add(sender);
            finalizing[key] = finish;
            finish();
        }
    }
}

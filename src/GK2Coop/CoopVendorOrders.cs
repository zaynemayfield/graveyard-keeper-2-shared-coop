using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopVendorOrders
    {
        internal const string Message = "GK2Coop.VendorOrders.v1";
        private const byte Select = 1, Claim = 2, Board = 3;
        private const int MaxOrders = 512;
        private static ManualLogSource log;
        private static bool installed, redraw;
        private static byte[] lastBoard;

        private static NetworkManager Net => NetworkManager.Singleton;
        private static VendorSystem Vendors => MainGame.Instance?.GameSave?.vendorSystem;
        private static bool Online => installed && CoopVendorSync.Enabled && Vendors != null && Net?.IsListening == true &&
            (Net.IsHost || Net.IsConnectedClient && CoopSession.Welcomed);

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(UIVendorOrdersWindow), "OpenSelectionWindow", new[] { typeof(UIVendorOrderWidget) }),
                    prefix: new HarmonyMethod(typeof(CoopVendorOrders), nameof(SelectOrder)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(UIVendorOrdersWindow), "OnGetOrderRewardPress"),
                    prefix: new HarmonyMethod(typeof(CoopVendorOrders), nameof(ClaimReward)));
                harmony.Patch(AccessTools.Method(typeof(VendorSystem), nameof(VendorSystem.TryResolveOrders)),
                    prefix: new HarmonyMethod(typeof(CoopVendorOrders), nameof(ResolveOnHost)),
                    postfix: new HarmonyMethod(typeof(CoopVendorOrders), nameof(Resolved)));
                installed = true;
            }
            catch (Exception ex) { log.LogWarning("Order sharing unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool SelectOrder(UIVendorOrderWidget orderWidget)
        {
            if (!Online) return true;
            if (MainGame.PlayerData.GetResInt("chalk_board_enabled") <= 0 || orderWidget?.Data == null) return false;
            int slot = orderWidget.Data.IndexInOrders;
            var picker = LazyUI.GetWindow<UIVendorOrdersSelectionWindow>();
            picker.Open(new UIVendorOrdersSelectionWindowData(() =>
            {
                var chosen = picker.SelectedWidget?.Data;
                if (chosen?.VendorOrderData != null && chosen.Vendor != null)
                    Request(Select, slot, chosen.Vendor.id, chosen.VendorOrderData.id);
            }, isAllNotInteractable: false));
            return false;
        }

        private static bool ClaimReward(UIVendorOrderWidget orderWidget)
        {
            if (!Online) return true;
            var data = orderWidget?.Data;
            if (data?.VendorOrderData != null && data.Vendor != null)
                Request(Claim, data.IndexInOrders, data.Vendor.id, data.VendorOrderData.id);
            return false;
        }

        private static void Request(byte action, int slot, string vendor, string order)
        {
            if (slot < 0 || slot >= VendorSystem.MaxOrderSlots) return;
            if (Net.IsHost)
            {
                Change(Net.LocalClientId, action, slot, vendor, order);
                return;
            }
            using var writer = new FastBufferWriter(272, Allocator.Temp);
            writer.WriteValueSafe(action);
            writer.WriteValueSafe((byte)slot);
            writer.WriteValueSafe(new FixedString128Bytes(vendor));
            writer.WriteValueSafe(new FixedString128Bytes(order));
            Net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        private static void Change(ulong sender, byte action, int slot, string vendorId, string orderId)
        {
            var vendors = Vendors;
            vendors.GetCurrentOrders(); // Native town quality controls how many slots the board has.
            var vendor = vendors.GetVendor(vendorId);
            var order = vendor?.Orders.FirstOrDefault(candidate => candidate.id == orderId);
            if (slot < vendors.currentOrders.Count && order?.Definition != null)
            {
                if (action == Select && MainGame.PlayerData.GetResInt("chalk_board_enabled") > 0 &&
                    vendors.currentOrders[slot].IsEmpty && !vendors.currentOrders.Contains(order.Guid) &&
                    order.State == VendorOrderState.Default && !order.IsFinishedThisWeek && vendor.CurTier >= order.Tier)
                {
                    vendors.currentOrders[slot] = order.Guid;
                    vendors.TryResolveOrders();
                    return;
                }
                if (action == Claim && vendors.currentOrders[slot] == order.Guid && order.State == VendorOrderState.Finished)
                {
                    // The native reward belongs to the town. Clear the slot before awarding it so
                    // two people pressing the same button cannot give the town a second reward.
                    int happiness = order.Definition.happinessReward.EvaluateInt();
                    order.MarkFinishedThisWeek();
                    order.Count = 0;
                    vendors.currentOrders[slot] = SGuid.Empty;
                    if (order.Definition.isRenewable) order.State = VendorOrderState.Default;
                    if (happiness > 0) MainGame.PlayerData.AddRes("happiness", happiness);
                    AchievementsSystem.Instance.Unlock("ach_first_town_order");
                    AchievementsSystem.Instance.TriggerCountable("order_done");
                    Resolved();
                    return;
                }
            }
            if (sender != Net.LocalClientId) SendTo(sender);
            redraw = true;
        }

        private static bool ResolveOnHost() => !Online || Net.IsHost;

        internal static void PalletChanged(WgoData pallet)
        {
            if (Online && Net.IsHost && pallet?.Definition.interactionType == WGODef.InteractionType.TownPalette)
                Vendors.TryResolveOrders();
        }

        private static void Resolved()
        {
            if (!Online || !Net.IsHost) return;
            byte[] board = Capture();
            if (board == null || lastBoard?.SequenceEqual(board) == true) return;
            lastBoard = board;
            redraw = true;
            foreach (ulong peer in CoopSession.MemberIds)
                if (peer != Net.LocalClientId) SendBoard(peer, board);
        }

        internal static void SendTo(ulong peer)
        {
            if (!Online || !Net.IsHost) return;
            byte[] board = Capture();
            if (board != null) SendBoard(peer, board);
        }

        private static byte[] Capture()
        {
            var vendors = Vendors;
            var orders = vendors.vendors.SelectMany(vendor => vendor.Orders.Select(order => (Vendor: vendor, Order: order))).ToArray();
            if (orders.Length > MaxOrders || vendors.currentOrders.Count > VendorSystem.MaxOrderSlots) return null;
            using var writer = new FastBufferWriter(48 + orders.Length * 276, Allocator.Temp);
            writer.WriteValueSafe(Board);
            writer.WriteValueSafe((ushort)orders.Length);
            foreach (var entry in orders)
            {
                writer.WriteValueSafe(new FixedString128Bytes(entry.Vendor.id));
                writer.WriteValueSafe(new FixedString128Bytes(entry.Order.id));
                writer.WriteValueSafe((byte)entry.Order.State);
                writer.WriteValueSafe(entry.Order.Count);
                writer.WriteValueSafe(entry.Order.IsFinishedOnce);
                writer.WriteValueSafe(entry.Order.IsFinishedThisWeek);
            }
            writer.WriteValueSafe((byte)vendors.currentOrders.Count);
            foreach (var slot in vendors.currentOrders)
                writer.WriteValueSafe((ushort)(slot.IsEmpty ? 0 : Array.FindIndex(orders, entry => entry.Order.Guid == slot) + 1));
            return writer.ToArray();
        }

        private static void SendBoard(ulong peer, byte[] board)
        {
            using var writer = new FastBufferWriter(board.Length, Allocator.Temp);
            writer.WriteBytesSafe(board);
            Net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Online || (Net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId)) return;
            try
            {
                reader.ReadValueSafe(out byte action);
                if (!Net.IsHost)
                {
                    if (action == Board) ApplyBoard(reader);
                    return;
                }
                if (action != Select && action != Claim) return;
                reader.ReadValueSafe(out byte slot);
                reader.ReadValueSafe(out FixedString128Bytes vendor);
                reader.ReadValueSafe(out FixedString128Bytes order);
                if (slot < VendorSystem.MaxOrderSlots) Change(sender, action, slot, vendor.ToString(), order.ToString());
            }
            catch (Exception ex) { log.LogWarning("Could not share town orders: " + Plugin.Unwrap(ex).Message); }
        }

        private static void ApplyBoard(FastBufferReader reader)
        {
            var vendors = Vendors;
            reader.ReadValueSafe(out ushort count);
            if (count > MaxOrders) return;
            var states = new (VendorOrderData Order, VendorOrderState State, int Count, bool Once, bool Week)[count];
            for (int index = 0; index < count; index++)
            {
                reader.ReadValueSafe(out FixedString128Bytes vendorId);
                reader.ReadValueSafe(out FixedString128Bytes orderId);
                reader.ReadValueSafe(out byte state);
                reader.ReadValueSafe(out int delivered);
                reader.ReadValueSafe(out bool once);
                reader.ReadValueSafe(out bool week);
                if (!Enum.IsDefined(typeof(VendorOrderState), (VendorOrderState)state) || delivered < 0) return;
                string id = orderId.ToString();
                var order = vendors.GetVendor(vendorId.ToString())?.Orders.FirstOrDefault(candidate => candidate.id == id);
                states[index] = (order, (VendorOrderState)state, delivered, once, week);
            }
            reader.ReadValueSafe(out byte slotCount);
            if (slotCount > VendorSystem.MaxOrderSlots) return;
            var slots = new List<SGuid>(slotCount);
            for (int index = 0; index < slotCount; index++)
            {
                reader.ReadValueSafe(out ushort slot);
                if (slot > count) return;
                slots.Add(slot == 0 ? SGuid.Empty : states[slot - 1].Order?.Guid ?? SGuid.Empty);
            }
            foreach (var state in states)
            {
                if (state.Order == null) continue;
                if (state.Once && !state.Order.IsFinishedOnce) state.Order.State = VendorOrderState.Finished;
                state.Order.State = state.State;
                state.Order.Count = state.Count;
                if (state.Week) state.Order.MarkFinishedThisWeek();
                else state.Order.ResetFinishedThisWeek();
            }
            vendors.currentOrders = slots;
            redraw = true;
        }

        internal static void Tick()
        {
            if (!redraw || !Online || LazyUI.GetWindow<UIVendorOrdersSelectionWindow>().IsShown) return;
            redraw = false;
            UIVendorOrdersWorldWidget.RefreshViews();
            var board = LazyUI.GetWindow<UIVendorOrdersWindow>();
            if (board.IsShown) board.Redraw();
        }

        internal static void Reset()
        {
            lastBoard = null;
            redraw = false;
        }
    }
}

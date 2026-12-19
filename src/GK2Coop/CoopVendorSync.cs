using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopVendorSync
    {
        internal const string VendorMessage = "GK2Coop.Vendor.v2";
        private const byte Request = 1, Grant = 2, Busy = 3, Release = 4, Commit = 5, Stock = 6;
        private const int MaximumStockBytes = 512 * 1024;

        private sealed class ShopWindow
        {
            internal Trading Trading;
            internal UIVendorWindowData Data;
            internal Action Closed;
            internal string Vendor;
            internal uint Ticket;
            internal float RequestedAt;
        }

        private sealed class Shop
        {
            internal ulong Owner;
            internal uint Ticket;
            internal int DaysToRestock;
        }

        private static ManualLogSource log;
        private static readonly Dictionary<string, Shop> shops = new();
        private static readonly Dictionary<string, byte[]> lastSeen = new();
        private static ConditionalWeakTable<UIVendorWindowData, ShopWindow> prepared = new();
        private static readonly AccessTools.FieldRef<Vendor, List<VendorOrderData>> Orders =
            AccessTools.FieldRefAccess<Vendor, List<VendorOrderData>>("orders");
        private static ShopWindow pending;
        private static ShopWindow open;
        private static uint ticket;
        private static int checkSlice;
        private static bool buildingWindow;
        private static bool openingWindow;

        internal static bool Enabled { get; set; } = true;
        private static NetworkManager Net => NetworkManager.Singleton;
        private static VendorSystem Vendors => MainGame.Instance?.GameSave?.vendorSystem;
        private static bool Online => Enabled && Net?.IsListening == true &&
            (Net.IsHost || Net.IsConnectedClient && CoopSession.Welcomed);

        internal static void Init(ManualLogSource source) => log = source;
        internal static string Describe() => $"vendor sync: reserved={shops.Count}, waiting={pending != null}, open={open?.Vendor ?? "-"}";

        internal static void Install(Harmony harmony)
        {
            if (!Enabled) return;
            try
            {
                harmony.Patch(AccessTools.Method(typeof(VendorSystem), nameof(VendorSystem.PrepareForGame)),
                    postfix: new HarmonyMethod(typeof(CoopVendorSync), nameof(RestoreVendorCapacity)));
                harmony.Patch(AccessTools.Method(typeof(Trading), nameof(Trading.FillVendorWindowData)),
                    prefix: new HarmonyMethod(typeof(CoopVendorSync), nameof(PrepareWindow)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(UIVendorWindow), nameof(UIVendorWindow.Open)),
                    prefix: new HarmonyMethod(typeof(CoopVendorSync), nameof(OpenWindow)));
                harmony.Patch(AccessTools.Method(typeof(Trading), "DoAcceptDeal"),
                    prefix: new HarmonyMethod(typeof(CoopVendorSync), nameof(BeforeAccept)),
                    postfix: new HarmonyMethod(typeof(CoopVendorSync), nameof(Accepted)));
                harmony.Patch(AccessTools.Method(typeof(Vendor), nameof(Vendor.OnEndOfDay)),
                    prefix: new HarmonyMethod(typeof(CoopVendorSync), nameof(Restock)));
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("Vendor sync: " + Plugin.Unwrap(ex).Message); }
        }

        private static void RestoreVendorCapacity(VendorSystem __instance)
        {
            foreach (var vendor in __instance.vendors) RestoreStockCapacity(vendor);
        }

        private static void RestoreStockCapacity(Vendor vendor)
        {
            var stock = vendor?.Inventory?.Data;
            // Native vendor inventories grow as they buy new goods. A saved shop can lose
            // this property and refuse new stacks even while it has enough money.
            if (stock != null && !stock.HasProperty<AutoExpandSerializedItemProperty>())
                stock.AddProperty(new AutoExpandSerializedItemProperty());
        }

        private static bool PrepareWindow(Trading __instance, UIVendorWindowData vendorWindowData, string vendorId, Action onClosed)
        {
            if (!string.IsNullOrEmpty(vendorId)) RestoreStockCapacity(Vendors?.GetVendor(vendorId));
            if (!Online || buildingWindow || string.IsNullOrEmpty(vendorId)) return true;
            prepared.Remove(vendorWindowData);
            prepared.Add(vendorWindowData, new ShopWindow
            {
                Trading = __instance, Data = vendorWindowData, Closed = onClosed,
                Vendor = vendorId, Ticket = ++ticket, RequestedAt = Time.unscaledTime
            });
            return false;
        }

        private static bool OpenWindow(UIVendorWindow __instance, UIVendorWindowData data)
        {
            if (!Online || openingWindow || data == null || !prepared.TryGetValue(data, out var window)) return true;
            prepared.Remove(data);
            if (pending != null || open != null)
            {
                Decline(window);
                return false;
            }
            if (!Net.IsHost)
            {
                pending = window;
                Send(NetworkManager.ServerClientId, Request, window.Vendor, window.Ticket);
                return false;
            }
            if (Reserve(Net.LocalClientId, window.Vendor, window.Ticket))
                Show(__instance, window);
            else Decline(window);
            return false;
        }

        private static void Show(UIVendorWindow ui, ShopWindow window)
        {
            if (Vendors?.GetVendor(window.Vendor) == null)
            {
                Close(window);
                return;
            }
            buildingWindow = openingWindow = true;
            open = window;
            try
            {
                window.Trading.FillVendorWindowData(window.Data, window.Vendor, () => Close(window));
                ui.Open(window.Data);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not open reserved shop: " + Plugin.Unwrap(ex).Message);
                if (window.Data.OnWindowClosed != null) window.Data.OnWindowClosed();
                else Close(window);
            }
            finally { buildingWindow = openingWindow = false; }
        }

        private static void Decline(ShopWindow window)
        {
            CoopStatus.Announce(L.T("This shop is busy. Try again when the other player finishes."));
            window.Closed?.Invoke();
        }

        private static void Close(ShopWindow window)
        {
            if (ReferenceEquals(open, window)) open = null;
            try
            {
                if (!Online) return;
                if (Net.IsHost) Free(window.Vendor, Net.LocalClientId, window.Ticket);
                else Send(NetworkManager.ServerClientId, Release, window.Vendor, window.Ticket);
            }
            finally { window.Closed?.Invoke(); }
        }

        private static bool Reserve(ulong owner, string id, uint token)
        {
            if (Vendors?.GetVendor(id) == null || shops.ContainsKey(id) || shops.Values.Any(shop => shop.Owner == owner))
                return false;
            shops.Add(id, new Shop { Owner = owner, Ticket = token });
            return true;
        }

        private static bool Owns(string id, ulong owner, uint token) =>
            shops.TryGetValue(id, out var shop) && shop.Owner == owner && shop.Ticket == token;

        private static void Free(string id, ulong owner, uint token)
        {
            if (!Owns(id, owner, token)) return;
            int deferred = shops[id].DaysToRestock;
            shops.Remove(id);
            var vendor = Vendors?.GetVendor(id);
            if (vendor == null) return;
            for (int day = 0; day < deferred; day++) vendor.OnEndOfDay();
            Share(vendor);
        }

        private static bool Restock(Vendor __instance)
        {
            RestoreStockCapacity(__instance);
            if (!Online) return true;
            // Connected guests get the host's daily stock, including restocks during an open shop.
            if (!Net.IsHost) return false;
            if (!shops.TryGetValue(__instance.id, out var shop)) return true;
            shop.DaysToRestock++;
            return false;
        }

        private static void BeforeAccept(Trading __instance, out bool __state)
        {
            __state = Online && open?.Trading == __instance && open.Data.Vendor != null &&
                open.Data.ApplyButtonInteractableCondition();
        }

        private static void Accepted(Trading __instance, bool __state)
        {
            if (!__state || !Online || open?.Trading != __instance || open.Data.CancelButtonInteractableCondition()) return;
            try
            {
                if (Net.IsHost) Share(open.Data.Vendor);
                else
                {
                    Send(NetworkManager.ServerClientId, Commit, open.Vendor, open.Ticket, Serialize(open.Data.Vendor));
                    CoopPlayerProfiles.UploadNow("vendor deal");
                }
            }
            catch (Exception ex) { log.LogWarning("Could not share vendor deal: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Share(object value)
        {
            if (!Online || !Net.IsHost || value is not Vendor vendor) return;
            byte[] stock = Serialize(vendor);
            lastSeen[vendor.id] = stock;
            foreach (ulong peer in CoopSession.MemberIds)
                if (peer != Net.LocalClientId && !(shops.TryGetValue(vendor.id, out var lease) && lease.Owner == peer))
                    Send(peer, Stock, vendor.id, 0, stock);
        }

        internal static void Tick()
        {
            if (!Online) return;
            try
            {
                if (pending != null && Time.unscaledTime - pending.RequestedAt > 8f)
                {
                    var expired = pending;
                    pending = null;
                    Send(NetworkManager.ServerClientId, Release, expired.Vendor, expired.Ticket);
                    Decline(expired);
                }
                if (!Net.IsHost) return;
                foreach (var entry in shops.Where(entry => !Net.ConnectedClientsIds.Contains(entry.Value.Owner)).ToArray())
                    Free(entry.Key, entry.Value.Owner, entry.Value.Ticket);
                if (Net.ConnectedClientsIds.Count < 2 || Vendors == null) return;
                int slice = checkSlice++ % 5;
                int index = 0;
                foreach (var vendor in Vendors.vendors)
                {
                    if (index++ % 5 != slice || shops.ContainsKey(vendor.id)) continue;
                    var raw = Serialize(vendor);
                    if (lastSeen.TryGetValue(vendor.id, out var previous) && raw.SequenceEqual(previous)) continue;
                    Share(vendor);
                }
            }
            catch (Exception ex) { log.LogWarning("Vendor sync: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            shops.Clear();
            prepared = new();
            lastSeen.Clear();
            pending = open = null;
        }

        private static void Send(ulong recipient, byte operation, string id, uint token, byte[] raw = null)
        {
            byte[] compressed = raw == null ? Array.Empty<byte>() : Gzip.Compress(raw);
            if (compressed.Length > MaximumStockBytes) throw new InvalidOperationException("Shop contents are too large.");
            using var writer = new FastBufferWriter(160 + compressed.Length, Allocator.Temp);
            writer.WriteValueSafe(operation);
            writer.WriteValueSafe(new FixedString128Bytes(id));
            writer.WriteValueSafe(token);
            writer.WriteValueSafe(compressed.Length);
            if (compressed.Length != 0) writer.WriteBytesSafe(compressed, compressed.Length);
            // A commit must arrive before its matching release, regardless of packet size.
            Net.CustomMessagingManager.SendNamedMessage(VendorMessage, recipient, writer, NetworkDelivery.ReliableFragmentedSequenced);
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Online || (Net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId)) return;
            try
            {
                reader.ReadValueSafe(out byte operation);
                reader.ReadValueSafe(out FixedString128Bytes vendorId);
                reader.ReadValueSafe(out uint token);
                reader.ReadValueSafe(out int size);
                if (size < 0 || size > MaximumStockBytes) return;
                string id = vendorId.ToString();
                var vendor = Vendors?.GetVendor(id);
                if (vendor == null) return;
                if (Net.IsHost)
                {
                    if (operation == Request && size == 0)
                    {
                        if (Reserve(sender, id, token))
                        {
                            try { Send(sender, Grant, id, token, Serialize(vendor)); }
                            catch { Free(id, sender, token); throw; }
                        }
                        else Send(sender, Busy, id, token);
                    }
                    else if (operation == Release && size == 0) Free(id, sender, token);
                    else if (operation == Commit && size > 0 && Owns(id, sender, token))
                    {
                        var orders = Orders(vendor);
                        try { Apply(vendor, reader, size); }
                        finally { Orders(vendor) = orders; }
                        Share(vendor);
                    }
                    return;
                }
                if (operation == Stock && size > 0 && open?.Vendor != id) Apply(vendor, reader, size);
                else if ((operation == Grant || operation == Busy) && pending?.Vendor == id && pending.Ticket == token)
                {
                    var window = pending;
                    pending = null;
                    if (operation == Grant && size > 0)
                    {
                        try { Apply(vendor, reader, size); }
                        catch { Close(window); throw; }
                        Show(LazyUI.GetWindow<UIVendorWindow>(), window);
                    }
                    else Decline(window);
                }
            }
            catch (Exception ex) { log.LogWarning("Vendor sync: " + Plugin.Unwrap(ex).Message); }
        }

        private static byte[] Serialize(Vendor vendor) => (byte[])CoopGameSerializer.LazySerializerMethod("Serialize")
            .MakeGenericMethod(typeof(Vendor)).Invoke(null, new object[] { vendor });

        private static void Apply(Vendor vendor, FastBufferReader reader, int size)
        {
            byte[] compressed = new byte[size];
            reader.ReadBytesSafe(ref compressed, size);
            CoopGameSerializer.LazySerializerMethod("DeserializeInto").MakeGenericMethod(typeof(Vendor))
                .Invoke(null, new object[] { vendor, Gzip.Decompress(compressed) });
            RestoreStockCapacity(vendor);
        }
    }
}

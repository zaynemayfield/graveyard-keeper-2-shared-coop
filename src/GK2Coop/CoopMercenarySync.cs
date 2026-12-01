using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using FlowCanvas;
using GK2.FlowCanvasNodes;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopMercenarySync
    {
        internal const string Message = "GK2Coop.Mercenary.v2";
        internal const string UnlockSquadSlot = "unlock_squad_slot";
        private const string Quartermaster = "npc_prapor";
        private const string SquadShield = "shield_squad";
        private const int MaxSquadSlots = 4;

        private const byte Snapshot = 0;
        private const byte Paid = 1;
        private const byte Upgrade = 2;

        private static ManualLogSource log;
        internal static bool Enabled { get; private set; }
        private static bool applying, continuingPurchase;

        private static MilitaryBaseData Data => MainGame.Instance?.GameSave?.militaryBaseData;

        internal static void Init(ManualLogSource source) => log = source;

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.PropertySetter(typeof(MilitaryBaseData), nameof(MilitaryBaseData.IsMercenaryPayed)),
                    postfix: new HarmonyMethod(typeof(CoopMercenarySync), nameof(PaymentChanged)));
                harmony.Patch(AccessTools.Method(typeof(MilitaryBaseData), nameof(MilitaryBaseData.AssignMercenariesPaymentId)),
                    postfix: new HarmonyMethod(typeof(CoopMercenarySync), nameof(OfferChanged)));
                harmony.Patch(AccessTools.Method(typeof(MilitaryBaseData), nameof(MilitaryBaseData.UpgradeFighterContainers)),
                    postfix: new HarmonyMethod(typeof(CoopMercenarySync), nameof(SquadSlotsChanged)));
                harmony.Patch(AccessTools.Method(typeof(UIMultiAnswerOption), nameof(UIMultiAnswerOption.OnItemPress)),
                    prefix: new HarmonyMethod(typeof(CoopMercenarySync), nameof(BuySquadSlot)) { priority = Priority.Low });
                harmony.Patch(AccessTools.Method(typeof(Flow_UpgradeFighterContainers), "UpgradeFighterContainers"),
                    prefix: new HarmonyMethod(typeof(CoopMercenarySync), nameof(SkipPurchasedUpgrade)));
                Enabled = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Mercenary sync disabled: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void PaymentChanged(MilitaryBaseData __instance) => Report(__instance, Paid, __instance.PaidPaymentId);

        private static void OfferChanged(MilitaryBaseData __instance, string __0) => Report(__instance, Upgrade, __0);

        private static WgoData NextSquadSlot(MilitaryBaseData data) =>
            data == null || data.IsMaxFighterContainers ? null :
                MainGame.WorldData?.GetWgoData("fighter_container_place_" + (data.fighterContainers.Count + 1));

        internal static bool MeetsSharedAnswerRequirements(string answer) =>
            !Enabled || answer != UnlockSquadSlot || NextSquadSlot(Data) != null;

        private static bool BuySquadSlot(UIMultiAnswerOption __instance, UIMultiAnswer ___multiAnswer, bool ___forceSelectionNoHandle)
        {
            if (!Enabled || NetworkManager.Singleton?.IsListening != true || ___forceSelectionNoHandle ||
                CoopSceneShare.Replaying || __instance.AnswerId != UnlockSquadSlot) return true;
            if (!__instance.AcceptsChoice) return false;
            var vendor = MainGame.WorldData?.GetWgoData(Quartermaster);
            var slot = NextSquadSlot(Data);
            if (vendor == null || slot == null ||
                !CoopTransfers.BeginUpgrade(vendor.UniqueId.Id, UnlockSquadSlot, slot.UniqueId.Id, Array.Empty<string>()))
                return false;
            // The receipt owns the cost and world change. The authored answer can still
            // finish talking, including in another player's replay.
            continuingPurchase = true;
            try { ___multiAnswer.OnAnswerSelect(UnlockSquadSlot); }
            finally { continuingPurchase = false; }
            return false;
        }

        private static bool SkipPurchasedUpgrade(Flow flow, FlowOutput ___out)
        {
            if (!Enabled || NetworkManager.Singleton?.IsListening != true ||
                !(continuingPurchase || CoopSceneShare.Replaying)) return true;
            ___out.Call(flow);
            return false;
        }

        internal static bool TryPurchaseSquadSlot(ulong sender, PlayerData actor, Inventory bag, WgoData vendor,
            string target, string[] selected, Dictionary<string, int> used)
        {
            var data = Data;
            var slot = NextSquadSlot(data);
            if (!Enabled || vendor?.id != Quartermaster || vendor.IsHidden || !vendor.IsInteractable ||
                (sender == NetworkManager.ServerClientId ? actor.currentGameSceneId : CoopSceneSync.SceneOf(sender)) != vendor.WorldId ||
                (actor.position.Value - vendor.Position).sqrMagnitude > 12f * 12f ||
                (sender != NetworkManager.ServerClientId && CoopPartyRules.LeaderOnly) ||
                slot == null || slot.UniqueId.Id != target || selected.Length != 0 ||
                !bag.Data.HasItemQuantityInInventory(SquadShield, 1)) return false;

            data.UpgradeFighterContainers();
            if (!data.fighterContainers.Contains(slot.UniqueId)) return false;
            new MultiInventory(bag).RemoveItems(new List<NeedItemData> { new NeedItemData(SquadShield, 1) });
            used[SquadShield] = 1;
            return true;
        }

        private static void SquadSlotsChanged(MilitaryBaseData __instance) => Report(__instance, Snapshot, null);

        private static void Report(MilitaryBaseData data, byte change, string id)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || applying || data != Data || net == null || !net.IsListening) return;
            try
            {
                if (net.IsHost)
                    SendToGuests(net);
                else if (net.IsConnectedClient && CoopSession.Welcomed && !CoopPartyRules.LeaderOnly && KnownOffer(id))
                {
                    using (var writer = new FastBufferWriter(160, Allocator.Temp))
                    {
                        writer.WriteValueSafe(change);
                        writer.WriteValueSafe(new FixedString128Bytes(id));
                        net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Mercenary sync could not report the contract: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool KnownOffer(string id) =>
            !string.IsNullOrEmpty(id) && GameBalance.Me.GetDataOrNull<MercenariesDef>(id) != null;

        private static bool ValidOffer(string id) => string.IsNullOrEmpty(id) || KnownOffer(id);

        internal static void SendTo(ulong client)
        {
            var net = NetworkManager.Singleton;
            var data = Data;
            if (!Enabled || data == null || net == null || !net.IsHost) return;
            using (var writer = new FastBufferWriter(448, Allocator.Temp))
            {
                writer.WriteValueSafe(Snapshot);
                writer.WriteValueSafe(data.IsMercenaryPayed);
                writer.WriteValueSafe(new FixedString128Bytes(data.MercenariesPaymentId ?? string.Empty));
                writer.WriteValueSafe(new FixedString128Bytes(data.ItemPaymentId ?? string.Empty));
                writer.WriteValueSafe(new FixedString128Bytes(data.PaidPaymentId ?? string.Empty));
                writer.WriteValueSafe((byte)data.fighterContainers.Count);
                net.CustomMessagingManager.SendNamedMessage(Message, client, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static void SendToGuests(NetworkManager net)
        {
            foreach (ulong client in CoopSession.MemberIds)
                if (client != net.LocalClientId) SendTo(client);
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            var data = Data;
            if (!Enabled || data == null || net == null || !net.IsListening) return;
            if (net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte change);
                applying = true;
                if (net.IsHost)
                {
                    if (CoopPartyRules.LeaderOnly || change != Paid && change != Upgrade) return;
                    reader.ReadValueSafe(out FixedString128Bytes offer);
                    string id = offer.ToString();
                    if (!KnownOffer(id)) return;
                    if (change == Paid)
                    {
                        if (!data.IsMercenaryPayed && (id == data.MercenariesPaymentId || id == data.ItemPaymentId))
                            ApplyPayment(data, true, id);
                    }
                    else
                        data.AssignMercenariesPaymentId(id);
                    SendToGuests(net);
                    return;
                }
                if (change != Snapshot) return;
                reader.ReadValueSafe(out bool paid);
                reader.ReadValueSafe(out FixedString128Bytes moneyOffer);
                reader.ReadValueSafe(out FixedString128Bytes itemOffer);
                reader.ReadValueSafe(out FixedString128Bytes contract);
                reader.ReadValueSafe(out byte squadSlots);
                string moneyId = moneyOffer.ToString(), itemId = itemOffer.ToString(), contractId = contract.ToString();
                if (squadSlots > MaxSquadSlots || !ValidOffer(moneyId) || !ValidOffer(itemId) || !ValidOffer(contractId)) return;
                if (moneyId != data.MercenariesPaymentId) data.AssignMercenariesPaymentId(moneyId);
                if (itemId != data.ItemPaymentId) data.AssignMercenariesPaymentId(itemId);
                ApplyPayment(data, paid, contractId);
                while (data.fighterContainers.Count < squadSlots)
                {
                    int before = data.fighterContainers.Count;
                    data.UpgradeFighterContainers();
                    if (data.fighterContainers.Count == before) break;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Barracks sync could not apply the state: " + Plugin.Unwrap(ex).Message);
            }
            finally
            {
                applying = false;
            }
        }

        private static void ApplyPayment(MilitaryBaseData data, bool paid, string contract)
        {
            if (paid) data.RememberPaidPayment(string.IsNullOrEmpty(contract) ? null : contract);
            if (data.IsMercenaryPayed != paid) data.IsMercenaryPayed = paid;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Option = GK2Coop.CoopWorldSettings.Option;

namespace GK2Coop
{
    internal static class CoopQuestCosts
    {
        // Only native dialogue prices for audited, repeatable goods.
        private static readonly HashSet<string> ScalableQuestIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "9_village_brothers_pottery", "10_village_food_samples", "12_village_boat_wood",
            "36_port_trademaster_lenses", "39_village_frill_bring", "40_village_fishing_bring",
            "41_forest_bonfire_food", "42_crossroad_nun_writing", "65_doctor_lacquer_give",
            "67_port_incense_give", "73_crossroad_better_upgraded", "73_crossroad_better_upgraded_t2",
            "87_doctor_linda_notebook", "99_workshop_repair_material_1", "99_workshop_repair_material_2",
            "102_town_captain_beer", "103_workshop_steel_give", "128_foundry_wine_bring",
            "134_history_keeper_beer", "135_town_fisher_fish_good", "135_town_fisher_fish_sea",
            "135_town_fisher_fish_myst", "136_guards_discount_wine", "139_town_homobonus_bottle",
            "144_crossroad_home_improve", "146_stilt_master_materials", "160_linda_palace_bottles",
            "160_linda_palace_chocolate", "162_village_pardon_ink", "163_village_fish_bring"
        };

        internal const string Message = "GK2Coop.QuestHandIn.v1";
        private const float ReplyTimeout = 8f;
        private enum Operation : byte { Request, Release, Granted, Busy, Closed, PriceChanged }

        private static ManualLogSource log;
        private static bool enabled;
        private static AccessTools.FieldRef<UIMultiAnswer, bool> menuInteractable;
        private static uint nextRequest;
        private static Attempt pending, resuming;
        private static ConditionalWeakTable<AnswerData, Quote> quotes = new ConditionalWeakTable<AnswerData, Quote>();
        private static readonly Dictionary<string, Claim> claims = new Dictionary<string, Claim>(StringComparer.Ordinal);

        private sealed class Quote
        {
            internal string QuestId, Phrase;
            internal int Multiplier;
        }

        private sealed class Attempt
        {
            internal UIMultiAnswerOption Button;
            internal Quote Quote;
            internal uint Id;
            internal float Deadline;
            internal bool EnteredNativeAnswer;
        }

        private sealed class Claim
        {
            internal ulong Player;
            internal uint Request;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            if (!CoopQuestSync.Enabled) return;
            try
            {
                menuInteractable = AccessTools.FieldRefAccess<UIMultiAnswer, bool>("interactable");
                harmony.Patch(AccessTools.Method(typeof(QuestFinishCheck), nameof(QuestFinishCheck.GetAnswerDataByReqs)),
                    postfix: new HarmonyMethod(typeof(CoopQuestCosts), nameof(QuotePrice)));
                enabled = true;
            }
            catch (Exception ex) { log.LogWarning("Could not install quest hand-ins: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool Active => enabled && NetworkManager.Singleton is { IsListening: true, IsConnectedClient: true };

        private static int Multiplier() => 100 + CoopWorldSettings.IncreasePerExtraPlayer(Option.QuestTurnInIncrease);

        private static QuestData Quest(string id)
        {
            var quests = MainGame.Instance?.GameSave?.questSystemData?.questCollection?.questsCache;
            return quests != null && quests.TryGetValue(id, out var quest) ? quest : null;
        }

        private static bool Supported(QuestFinishCheck check) => check != null && check.hasTrigger &&
            check.triggerType == GlobalEventsSystem.Event.Type.MultiAnswerSay &&
            !string.IsNullOrEmpty(check.phrase) && check.triggerId == check.phrase && check.condExpressions?.Count == 0;

        private static bool IsOrdinaryGood(ItemCount item) => item != null && item.count > 0 &&
            !string.IsNullOrEmpty(item.itemId) && GameBalance.Me.GetDataOrNull<ItemDef>(item.itemId) is
                { itemSize: ItemSize.Small, type: ItemType.None, isQuestItem: false };

        private static void QuotePrice(QuestFinishCheck __instance, AnswerData __result)
        {
            if (!Active || !Supported(__instance) ||
                GameBalance.Me?.questDefByReqPhrase.TryGetValue(__instance.phrase, out var definition) != true ||
                !ScalableQuestIds.Contains(definition.id) || !ReferenceEquals(definition.finishCheck, __instance)) return;

            var cost = __result?.costRes;
            if (cost?.items == null || cost.items.Count == 0 || cost.gameRes?.List?.Count > 0 ||
                !cost.items.All(IsOrdinaryGood) ||
                cost.items.Select(item => item.itemId).Distinct().Count() != cost.items.Count) return;

            int multiplier = Multiplier();
            if (multiplier != 100)
            {
                // Each native ItemCount points into GameBalance. Copy before changing the price.
                cost.items = cost.items.Select(item =>
                    new ItemCount(item.itemId, (int)(((long)item.count * multiplier + 99) / 100))).ToList();
            }
            quotes.Add(__result, new Quote { QuestId = definition.id, Phrase = __instance.phrase, Multiplier = multiplier });
        }

        internal static bool IsOpen(AnswerData answer) =>
            !Active || answer == null || !quotes.TryGetValue(answer, out var quote) ||
            Quest(quote.QuestId)?.status == QuestStatus.InProgress;

        internal static bool IsQuoted(AnswerData answer) => Active && answer != null && quotes.TryGetValue(answer, out _);

        internal static bool CanPress(UIMultiAnswerOption button, AnswerVisualData visual, UIMultiAnswer menu, bool interactable)
        {
            if (!Active || visual?.answerData == null || !quotes.TryGetValue(visual.answerData, out var quote) ||
                visual.id != quote.Phrase) return true;
            if (!interactable || menu == null || !menuInteractable(menu) || !button.isActiveAndEnabled || !button.Available ||
                Quest(quote.QuestId)?.status != QuestStatus.InProgress ||
                CoopPartyRules.RestrictsGuestStory) return false;

            if (resuming != null)
            {
                if (resuming.Button != button || resuming.Quote != quote || resuming.EnteredNativeAnswer) return false;
                resuming.EnteredNativeAnswer = true;
                return true;
            }

            var net = NetworkManager.Singleton;
            if (net.IsHost)
            {
                var result = Reserve(net.LocalClientId, quote.QuestId, 0, quote.Multiplier);
                if (result == Operation.Granted) return true;
                Explain(result);
                return false;
            }

            if (pending != null) return false;
            uint request = ++nextRequest;
            try
            {
                pending = new Attempt { Button = button, Quote = quote, Id = request, Deadline = Time.realtimeSinceStartup + ReplyTimeout };
                Send(NetworkManager.ServerClientId, Operation.Request, quote.QuestId, request, quote.Multiplier);
            }
            catch (Exception ex)
            {
                pending = null;
                log.LogWarning("Could not request quest hand-in: " + Plugin.Unwrap(ex).Message);
                CoopStatus.Announce(L.T("The server didn’t reply. Try again."), true);
            }
            return false;
        }

        private static Operation Reserve(ulong player, string id, uint request, int multiplier)
        {
            var quest = Quest(id);
            if (quest?.status != QuestStatus.InProgress || !Supported(quest.Definition?.finishCheck))
                return Operation.Closed;
            if (claims.ContainsKey(id)) return Operation.Busy;
            if (multiplier != Multiplier()) return Operation.PriceChanged;
            claims.Add(id, new Claim { Player = player, Request = request });
            if (CoopDiagnostics.Detailed) log.LogInfo($"Quest hand-in {id}: granted to player {player} at {multiplier}%.");
            return Operation.Granted;
        }

        internal static bool CanReceiveCompletion(ulong player, string quest) =>
            !claims.TryGetValue(quest, out var claim) || claim.Player == player;

        private static void Explain(Operation result)
        {
            if (result == Operation.Busy)
                CoopStatus.Announce(L.T("Another player is handing in this quest."), true);
            if (result == Operation.PriceChanged)
                CoopStatus.Announce(L.T("The quest price changed. Reopen the dialogue."), true);
        }

        private static void Send(ulong player, Operation op, string id, uint request, int multiplier = 0)
        {
            using (var writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)op);
                writer.WriteValueSafe(new FixedString128Bytes(id));
                writer.WriteValueSafe(request);
                writer.WriteValueSafe(multiplier);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Message, player, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Active) return;
            var net = NetworkManager.Singleton;
            if (net.IsHost ? !CoopSession.IsKnownGuest(sender) || !CoopPartyRules.CanLeadStory(sender) : sender != NetworkManager.ServerClientId)
                return;
            try
            {
                reader.ReadValueSafe(out byte encoded);
                reader.ReadValueSafe(out FixedString128Bytes questId);
                reader.ReadValueSafe(out uint request);
                reader.ReadValueSafe(out int multiplier);
                var op = (Operation)encoded;
                string id = questId.ToString();
                if (!ScalableQuestIds.Contains(id) || request == 0) return;

                if (net.IsHost)
                {
                    if (op == Operation.Request)
                        Send(sender, Reserve(sender, id, request, multiplier), id, request);
                    else if (op == Operation.Release && claims.TryGetValue(id, out var claim) &&
                        claim.Player == sender && claim.Request == request)
                        claims.Remove(id);
                    return;
                }

                if (op < Operation.Granted || op > Operation.PriceChanged) return;
                if (pending == null || pending.Id != request || pending.Quote.QuestId != id)
                {
                    if (op == Operation.Granted) Send(sender, Operation.Release, id, request);
                    return;
                }

                Attempt attempt = pending;
                pending = null;
                if (op != Operation.Granted)
                {
                    Explain(op);
                    return;
                }

                resuming = attempt;
                try
                {
                    if (attempt.Button != null && attempt.Button.isActiveAndEnabled &&
                        Time.realtimeSinceStartup < attempt.Deadline)
                        attempt.Button.OnItemPress();
                }
                finally
                {
                    resuming = null;
                    // Only release an authorization that has never reached native payment.
                    if (!attempt.EnteredNativeAnswer) Send(sender, Operation.Release, id, request);
                }
            }
            catch (Exception ex) { log.LogWarning("Could not process quest hand-in: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Tick()
        {
            if (!Active) return;
            var net = NetworkManager.Singleton;
            if (net.IsHost)
            {
                if (claims.Count == 0) return;
                foreach (var entry in claims.Where(entry => Quest(entry.Key)?.status != QuestStatus.InProgress ||
                    !net.ConnectedClientsIds.Contains(entry.Value.Player)).ToArray())
                    claims.Remove(entry.Key);
            }
            else if (pending != null && Time.realtimeSinceStartup >= pending.Deadline)
            {
                var expired = pending;
                pending = null;
                CoopStatus.Announce(L.T("The server didn’t reply. Try again."), true);
                try { Send(NetworkManager.ServerClientId, Operation.Release, expired.Quote.QuestId, expired.Id); }
                catch (Exception ex) { log.LogWarning("Could not release quest hand-in: " + Plugin.Unwrap(ex).Message); }
            }
        }

        internal static void Reset()
        {
            pending = resuming = null;
            nextRequest = 0;
            claims.Clear();
            quotes = new ConditionalWeakTable<AnswerData, Quote>();
        }
    }
}

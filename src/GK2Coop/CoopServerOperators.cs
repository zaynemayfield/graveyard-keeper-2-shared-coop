using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static GK2Coop.CoopWorldSettings;

namespace GK2Coop
{
    internal static class CoopServerOperators
    {
        internal const string RequestMessage = "GK2Coop.OperatorRequest.v3";
        internal const string StateMessage = "GK2Coop.OperatorState.v5";
        private enum Action { Authenticate, Pair, Save, Setting, Stack, Kick, Stop, GiveItems, ContinueScene, RecoverGate, RegroupParty, RecoverQuest, AssignStoryLeader, CheckMarkers, StackMultiplier, StackAmount, GrantZombiePoints }
        private enum Result { Challenge, Accepted, Denied, Revoked, SaveQueued, Saved, AccessChanged, StopQueued,
            ItemsDelivered, ItemsFull, ItemsPartial, ItemsStored, SceneAdvanced, ChoiceRequired, SceneUnavailable,
            GateRecovered, GateUnavailable, RegroupSent, LandingUnavailable, QuestAdvanced, QuestChanged,
            QuestNeedsObjective, QuestNeedsMorgue, QuestBusy, MarkerCheckSent, MarkerCheckUnavailable, ItemsAlreadyOwned,
            ItemsPlaced, ItemsPartlyPlaced, ItemsNotPlaced }
        [Flags]
        internal enum Permission : byte
        {
            None = 0, Save = 1, WorldSettings = 2, ManagePlayers = 4, StopServer = 8, GiveItems = 16,
            StoryRecovery = 32, GrantZombiePoints = 64,
            Standard = Save | WorldSettings | ManagePlayers, All = Standard | StopServer | GiveItems | StoryRecovery | GrantZombiePoints
        }
        internal enum RequestStatus { Ready, Sending, Queued, Declined, TimedOut }
        private const int MaxOperators = 32;
        private const int MaxPinnedItems = 1024;
        private const int MaxNearbyItems = 16;

        private sealed class Operator
        {
            internal string Label;
            internal byte[] Key;
            internal Permission Access;
        }

        private sealed class Peer
        {
            internal string Nonce = RandomHex();
            internal string OperatorId;
            internal int Sequence;
            internal float NextAttempt;
        }

        private static readonly Dictionary<string, Operator> operators = new Dictionary<string, Operator>(StringComparer.Ordinal);
        private static readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
        private static readonly HashSet<string> remotePinnedItems = new HashSet<string>(StringComparer.Ordinal);
        private static ManualLogSource log;
        private static string path, serverId, pairingCode, pairingLabel;
        private static DateTime pairingExpires;
        private static Permission pairingAccess;

        private static string remoteServer, remoteNonce;
        private static byte[] clientKey, pendingKey;
        private static ulong pinnedMask;
        private static int sequence, pendingSequence;
        private static Action pendingAction;
        private static float pendingUntil;
        private static bool pairingDeclined, saveDeclined, saveQueued, stopDeclined, stopQueued;
        private static Result? itemGrantResult, storyResult;
        private static Result? markerResult;
        private static Result? zombieGrantResult;
        private static bool hostGrantPending;
        internal static bool Available => remoteNonce != null;
        internal static Permission Access { get; private set; }
        internal static bool IsOperator => Access != Permission.None;
        internal static bool CanSave => HasAccess(Access, Permission.Save);
        internal static bool CanEditWorld => HasAccess(Access, Permission.WorldSettings);
        internal static bool CanManagePlayers => HasAccess(Access, Permission.ManagePlayers);
        internal static bool CanStop => HasAccess(Access, Permission.StopServer);
        internal static bool CanUseHostTools => NetworkManager.Singleton is { IsHost: true, IsListening: true } &&
            !CoopDedicatedHost.Enabled && MainGame.Instance?.gameState == MainGame.GameState.InGame;
        internal static bool CanGiveItems => CanUseHostTools || HasAccess(Access, Permission.GiveItems);
        internal static bool CanGrantZombiePoints => CoopZombieProgress.Available &&
            (CanUseHostTools || HasAccess(Access, Permission.GrantZombiePoints));
        internal static bool CanRecoverStory => CanUseHostTools || HasAccess(Access, Permission.StoryRecovery);
        internal static bool RequestInFlight => pendingKey != null && Time.unscaledTime < pendingUntil;
        internal static void ClearZombieGrantFeedback() => zombieGrantResult = null;
        internal static string ZombieGrantFeedback
        {
            get
            {
                if (pendingAction == Action.GrantZombiePoints && pendingKey != null)
                    return RequestInFlight ? L.T("Waiting for the server…") : L.T("The server did not answer. Check the world before trying again.");
                if (zombieGrantResult == Result.Accepted) return L.T("Zombie points granted.");
                return zombieGrantResult == Result.Denied ? L.T("Could not grant zombie points.") : null;
            }
        }

        internal static bool GrantZombiePoints(string id, int red, int green, int blue)
        {
            if (!CanGrantZombiePoints || RequestInFlight || !CoopZombieProgress.CanGrant(CoopZombieProgress.Find(id), red, green, blue))
                return false;
            zombieGrantResult = null;
            if (!CanUseHostTools) return Send(Action.GrantZombiePoints, clientKey, option: red, amount: green, target: (ulong)blue, item: id);
            bool granted = CoopZombieProgress.Grant(id, red, green, blue);
            zombieGrantResult = granted ? Result.Accepted : Result.Denied;
            return granted;
        }
        internal static bool ItemGrantBusy => hostGrantPending || RequestInFlight;
        internal static string MarkerFeedback
        {
            get
            {
                if (!CanRecoverStory) return L.T("Story recovery permission is required.");
                if (!CoopStoryMarkers.Available) return L.T("The marker check is unavailable. It requires quest syncing.");
                if (pendingAction == Action.CheckMarkers && pendingKey != null)
                    return RequestInFlight ? L.T("Waiting for the server…") : L.T("The server did not answer. Check the world before trying again.");
                if (markerResult == Result.Denied) return L.T("Story recovery permission is required.");
                if (markerResult == Result.MarkerCheckUnavailable) return L.T("The server could not check markers.");
                return CoopStoryMarkers.CheckReport ?? (markerResult == Result.MarkerCheckSent ? L.T("Marker check sent to everyone.") : null);
            }
        }
        internal static RequestStatus PairStatus => Status(Action.Pair, pairingDeclined);
        internal static RequestStatus SaveStatus => saveQueued ? RequestStatus.Queued : Status(Action.Save, saveDeclined);
        internal static RequestStatus StopStatus => stopQueued ? RequestStatus.Queued : Status(Action.Stop, stopDeclined);
        internal static string ItemGrantFeedback
        {
            get
            {
                if (hostGrantPending) return L.T("Waiting for the player’s inventory…");
                if (pendingAction == Action.GiveItems && pendingKey != null)
                    return RequestInFlight ? L.T("Waiting for the server…") :
                        L.T("Delivery is unconfirmed. Check with the player before sending again.");
                switch (itemGrantResult)
                {
                    case Result.ItemsDelivered: return L.T("Items delivered to the player’s backpack.");
                    case Result.ItemsFull: return L.T("The player’s backpack does not have enough room.");
                    case Result.ItemsPartial: return L.T("Only some items fit. Check the player’s backpack.");
                    case Result.ItemsStored: return L.T("The items were saved for the player’s next join.");
                    case Result.ItemsAlreadyOwned: return L.T("The player already has the Inquisitor’s Medallion.");
                    case Result.ItemsPlaced: return L.T("Items placed beside the player.");
                    case Result.ItemsPartlyPlaced: return L.T("Only some items were placed beside the player.");
                    case Result.ItemsNotPlaced: return L.T("Could not place items beside the player.");
                    case Result.Denied: return L.T("Could not give items. Check that the player is connected and ready.");
                    default: return null;
                }
            }
        }
        internal static string StoryFeedback
        {
            get
            {
                if (pendingAction >= Action.ContinueScene && pendingAction <= Action.RecoverQuest && pendingKey != null)
                    return RequestInFlight ? L.T("Waiting for the server…") : L.T("The server did not answer. Check the world before trying again.");
                switch (storyResult)
                {
                    case Result.SceneAdvanced: return L.T("The server advanced the dialogue.");
                    case Result.ChoiceRequired: return L.T("A player must make the dialogue choice or pay the cost.");
                    case Result.SceneUnavailable: return L.T("There is no server dialogue ready to continue.");
                    case Result.GateRecovered: return L.T("Gate quest advanced. Finish the crossroads scene before regrouping.");
                    case Result.GateUnavailable: return L.T("Gate recovery is available only after the first battle and before the gate quest is complete.");
                    case Result.RegroupSent: return L.T("Regroup sent. Busy players will travel when they are free.");
                    case Result.LandingUnavailable: return L.T("Finish the current scene first. A completed scene must provide a destination.");
                    case Result.QuestAdvanced: return L.T("Quest step advanced. You can regroup after its scene ends.");
                    case Result.QuestChanged: return L.T("This quest step has already changed.");
                    case Result.QuestNeedsObjective: return L.T("Finish the original objective, choice or payment in the game.");
                    case Result.QuestNeedsMorgue: return CanUseHostTools
                        ? L.T("Place the body on the tutorial autopsy table and stand nearby.")
                        : L.T("Place the body on the tutorial autopsy table and have a player stand nearby.");
                    case Result.QuestBusy: return L.T("Quest recovery is busy. Let the current scene or travel finish and try again.");
                    case Result.Denied: return L.T("Story recovery permission is required.");
                    default: return null;
                }
            }
        }

        private static RequestStatus Status(Action action, bool declined)
        {
            if (pendingKey != null && pendingAction == action)
                return RequestInFlight ? RequestStatus.Sending : RequestStatus.TimedOut;
            return declined ? RequestStatus.Declined : RequestStatus.Ready;
        }
        internal static bool CanEdit(Option option) => CanEditWorld && (pinnedMask & (1UL << (int)option)) == 0 && IsLive(option);
        internal static bool CanEdit(string item) => CanEditWorld && !remotePinnedItems.Contains(item);
        private static bool IsLive(Option option) => option != Option.HostRest && option != Option.SharedEconomy;
        private static bool HasAccess(Permission access, Permission required) => required != Permission.None && (access & required) == required;
        private static bool ValidAccess(Permission access) => access != Permission.None && (access & ~Permission.All) == 0;

        private static bool TryReadAccess(string field, out Permission access)
        {
            bool parsed = byte.TryParse(field, out byte mask);
            access = (Permission)mask;
            return parsed && ValidAccess(access);
        }

        internal static void Init(string config, ManualLogSource source)
        {
            path = config;
            log = source;
            try
            {
                if (!File.Exists(path + ".operators"))
                {
                    serverId = RandomHex();
                    Store(operators);
                    return;
                }

                string[] rows = File.ReadAllLines(path + ".operators");
                if (rows.Length == 0 || rows.Length > MaxOperators + 1 || !IsHex(rows[0]))
                    throw new InvalidDataException("Invalid operators file.");
                foreach (string row in rows.Skip(1))
                {
                    var fields = row.Split('|');
                    Permission access = Permission.Standard;
                    if ((fields.Length != 3 && fields.Length != 4) || !IsHex(fields[0]) || !ValidLabel(fields[1]) ||
                        fields.Length == 4 && !TryReadAccess(fields[3], out access))
                        throw new InvalidDataException("Invalid operator record.");
                    byte[] key = Convert.FromBase64String(fields[2]);
                    if (key.Length != 32 || KeyId(key) != fields[0]) throw new InvalidDataException("Invalid operator credential.");
                    operators.Add(fields[0], new Operator { Label = fields[1], Key = key, Access = access });
                }
                serverId = rows[0];
            }
            catch (Exception ex)
            {
                serverId = null;
                operators.Clear();
                log.LogWarning("Server operator administration is unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void Tick()
        {
            if (serverId == null) return;
            if (pairingCode != null && DateTime.UtcNow >= pairingExpires) ClearPairing();
            string commandPath = path + ".operator-command";
            try
            {
                if (!File.Exists(commandPath)) return;
                string[] fields = File.ReadAllText(commandPath).TrimEnd().Split('|');
                File.Delete(commandPath);
                if (fields.Length < 3 || fields[0] != CoopDedicatedHost.InstanceId) return;
                if (fields.Length == 5 && fields[1] == "grant" && IsHex(fields[2]) && ValidLabel(fields[3]) &&
                    TryReadAccess(fields[4], out var grantAccess))
                {
                    pairingCode = fields[2];
                    pairingLabel = fields[3];
                    pairingAccess = grantAccess;
                    pairingExpires = DateTime.UtcNow.AddMinutes(10);
                    log.LogInfo("Owner enabled operator pairing for " + pairingLabel + " for 10 minutes.");
                }
                else if (fields.Length == 3 && fields[1] == "revoke" && IsHex(fields[2]))
                {
                    Revoke(fields[2]);
                }
                else if (fields.Length == 4 && fields[1] == "permissions" && IsHex(fields[2]) &&
                    TryReadAccess(fields[3], out var updatedAccess))
                {
                    ChangeAccess(fields[2], updatedAccess);
                }
            }
            catch (Exception ex) { log.LogWarning("Could not process operator administration: " + Plugin.Unwrap(ex).Message); }
        }

        private static void Revoke(string id)
        {
            if (!operators.TryGetValue(id, out var entry)) return;
            var updated = new Dictionary<string, Operator>(operators, StringComparer.Ordinal);
            updated.Remove(id);
            Store(updated);
            operators.Remove(id);
            foreach (var pair in peers)
            {
                if (pair.Value.OperatorId != id) continue;
                pair.Value.OperatorId = null;
                SendResult(pair.Key, pair.Value, Result.Revoked, pair.Value.Sequence, entry.Key);
            }
            log.LogInfo("Owner revoked operator " + entry.Label + " [" + id + "].");
        }

        private static void ChangeAccess(string id, Permission access)
        {
            if (!operators.TryGetValue(id, out var entry) || entry.Access == access) return;
            var updated = new Dictionary<string, Operator>(operators, StringComparer.Ordinal)
            {
                [id] = new Operator { Label = entry.Label, Key = entry.Key, Access = access }
            };
            Store(updated);
            log.LogInfo("Owner changed operator " + entry.Label + " [" + id + "] permissions from " + entry.Access + " to " + access + ".");
            operators[id] = updated[id];
            foreach (var pair in peers)
            {
                if (pair.Value.OperatorId == id)
                    SendResult(pair.Key, pair.Value, Result.AccessChanged, pair.Value.Sequence, entry.Key, access);
            }
        }

        private static void Store(Dictionary<string, Operator> entries)
        {
            var rows = entries.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "|" + pair.Value.Label + "|" + Convert.ToBase64String(pair.Value.Key) + "|" + (byte)pair.Value.Access);
            CoopWorldSettings.WriteAtomic(path + ".operators", serverId + "\n" + string.Join("\n", rows));
        }

        private static void ClearPairing()
        {
            pairingCode = null;
            pairingLabel = null;
            pairingAccess = Permission.None;
        }

        internal static void Forget(ulong id)
        {
            peers.Remove(id);
            if (CoopDedicatedHost.Enabled) CoopDedicatedHost.ForgetOperatorSave(id);
        }

        internal static void Reset()
        {
            peers.Clear();
            remotePinnedItems.Clear();
            remoteServer = remoteNonce = null;
            pendingKey = clientKey = null;
            sequence = pendingSequence = 0;
            pinnedMask = 0;
            pairingDeclined = saveDeclined = saveQueued = stopDeclined = stopQueued = false;
            itemGrantResult = storyResult = markerResult = zombieGrantResult = null;
            hostGrantPending = false;
            Access = Permission.None;
        }

        internal static void Offer(ulong id)
        {
            if (serverId == null || peers.ContainsKey(id)) return;
            var peer = new Peer();
            peers.Add(id, peer);
            var items = CoopDedicatedHost.PinnedItems;
            int count = Math.Min(items.Count, MaxPinnedItems);
            using (var writer = new FastBufferWriter(164 + count * 132, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)Result.Challenge);
                writer.WriteValueSafe(new FixedString64Bytes(serverId));
                writer.WriteValueSafe(new FixedString64Bytes(peer.Nonce));
                writer.WriteValueSafe(CoopDedicatedHost.PinnedOptions);
                writer.WriteValueSafe(count);
                foreach (var item in items.Take(count)) writer.WriteValueSafe(new FixedString128Bytes(item));
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(
                    StateMessage, id, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static bool Pair(string code)
        {
            if (!Available || IsOperator || !IsPairingCode(code)) return false;
            pairingDeclined = false;
            return Send(Action.Pair, DeriveKey(code, remoteServer));
        }

        internal static bool IsPairingCode(string code) => IsHex(code);

        internal static bool Save()
        {
            if (!CanSave || saveQueued || stopQueued) return false;
            saveDeclined = false;
            return Send(Action.Save, clientKey);
        }
        internal static bool Stop()
        {
            if (!CanStop || stopQueued) return false;
            stopDeclined = false;
            return Send(Action.Stop, clientKey);
        }
        internal static bool Kick(ulong target) => CanManagePlayers && Send(Action.Kick, clientKey, target: target);
        internal static bool AssignStoryLeader(ulong target) =>
            CanManagePlayers && Send(Action.AssignStoryLeader, clientKey, target: target);
        internal static bool ContinueScene() => CanRecoverStory && Send(Action.ContinueScene, clientKey);
        internal static bool RecoverGate() => CanRecoverStory && Send(Action.RecoverGate, clientKey);
        internal static bool RecoverQuest(string quest, QuestStatus status)
        {
            if (!CanRecoverStory || string.IsNullOrEmpty(quest) ||
                Encoding.UTF8.GetByteCount(quest) > FixedString128Bytes.UTF8MaxLengthInBytes) return false;
            if (!CanUseHostTools) return Send(Action.RecoverQuest, clientKey, option: (int)status, item: quest);
            var net = NetworkManager.Singleton;
            storyResult = null;
            CoopQuestRecovery.Request(net.LocalClientId, quest, status,
                () => net == NetworkManager.Singleton && CanUseHostTools, outcome =>
                {
                    storyResult = QuestResult(outcome);
                    if (outcome == CoopQuestRecovery.Outcome.Advanced)
                        Plugin.Instance.LogSource.LogInfo("The host advanced quest step " + quest + ".");
                });
            return true;
        }

        internal static bool RegroupParty()
        {
            if (!CanRecoverStory) return false;
            if (!CanUseHostTools) return Send(Action.RegroupParty, clientKey);
            bool regrouped = CoopSceneShare.RegroupParty();
            storyResult = regrouped ? Result.RegroupSent : Result.LandingUnavailable;
            return regrouped;
        }
        internal static bool CheckMarkers()
        {
            if (!CanRecoverStory || !CoopStoryMarkers.Available || !Send(Action.CheckMarkers, clientKey)) return false;
            markerResult = null;
            CoopStoryMarkers.ClearReport();
            return true;
        }
        internal static void ClearItemGrantFeedback() => itemGrantResult = null;

        internal static bool IsGrantable(ItemDef item) => item != null && !string.IsNullOrEmpty(item.id) &&
            !item.id.StartsWith("test_", StringComparison.OrdinalIgnoreCase) &&
            Encoding.UTF8.GetByteCount(item.id) <= FixedString128Bytes.UTF8MaxLengthInBytes &&
            !item.isBag && !item.isLinkedToWgo &&
            (DropsNearby(item) ? !item.isFuel && !item.isTechPoint && item.itemGroupIds?.Contains("body") != true : item.stackCount > 0) &&
            (item.id == CoopTutorialGear.MedallionId || item.id == "dynamite" || !item.isQuestItem && !item.CanNotBeDestroyed);

        internal static bool DropsNearby(ItemDef item) => item?.itemSize == ItemSize.Big;

        internal static int MaxGrantQuantity(ItemDef item) => item?.id == CoopTutorialGear.MedallionId ? 1 :
            DropsNearby(item) ? MaxNearbyItems : CoopInventoryRules.MaxStack;

        internal static bool GiveItems(ulong target, string item, int quantity)
        {
            if (!CanGiveItems || ItemGrantBusy || !CoopSession.PlayingIds.Contains(target)) return false;
            var definition = GameBalance.Me?.GetDataOrNull<ItemDef>(item);
            if (!IsGrantable(definition) || quantity < 1 || quantity > MaxGrantQuantity(definition)) return false;
            if (!CanUseHostTools) return Send(Action.GiveItems, clientKey, amount: quantity, target: target, item: item);
            hostGrantPending = true;
            itemGrantResult = null;
            try
            {
                DeliverItems(target, definition, quantity, outcome =>
                {
                    hostGrantPending = false;
                    itemGrantResult = outcome;
                    Plugin.Instance.LogSource.LogInfo("The host requested " + quantity + " " + item + " for player " + target + ". Delivery result: " + outcome + ".");
                });
            }
            catch (Exception ex)
            {
                hostGrantPending = false;
                itemGrantResult = Result.Denied;
                Plugin.Instance.LogSource.LogWarning("Host item grant failed: " + Plugin.Unwrap(ex).Message);
            }
            return true;
        }
        internal static bool SetOption(Option option, int value) =>
            CanEdit(option) && Send(Action.Setting, clientKey, option: (int)option, amount: value);
        internal static bool SetStack(string item, int value) =>
            CanEdit(item) && Send(Action.Stack, clientKey, amount: value, item: item);
        internal static bool SetStackMultiplier(int multiplier) =>
            CanEditWorld && Send(Action.StackMultiplier, clientKey, amount: multiplier);
        internal static bool SetAllStacks(int amount) =>
            CanEditWorld && Send(Action.StackAmount, clientKey, amount: amount);

        private static bool Send(Action action, byte[] key, int option = 0, int amount = 0, ulong target = 0, string item = "")
        {
            var net = NetworkManager.Singleton;
            if (net?.IsConnectedClient != true || net.IsHost || key == null ||
                RequestInFlight) return false;
            int current = ++sequence;
            string id = KeyId(key);
            using (var writer = new FastBufferWriter(320, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)action);
                writer.WriteValueSafe(current);
                writer.WriteValueSafe(option);
                writer.WriteValueSafe(amount);
                writer.WriteValueSafe(target);
                writer.WriteValueSafe(new FixedString128Bytes(item));
                writer.WriteValueSafe(new FixedString64Bytes(id));
                writer.WriteValueSafe(new FixedString64Bytes(Sign(key, remoteServer, remoteNonce, net.LocalClientId,
                    "request", (byte)action, current, option, amount, target, item)));
                net.CustomMessagingManager.SendNamedMessage(RequestMessage, NetworkManager.ServerClientId,
                    writer, NetworkDelivery.ReliableSequenced);
            }
            pendingKey = key;
            pendingAction = action;
            pendingSequence = current;
            pendingUntil = Time.unscaledTime + (action == Action.GiveItems || action == Action.RecoverQuest ? 22f : 5f);
            return true;
        }

        internal static void ReceiveRequest(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!CoopDedicatedHost.Enabled || net?.IsListening != true || !net.IsHost ||
                sender == NetworkManager.ServerClientId || !CoopSession.IsKnownGuest(sender) ||
                !net.ConnectedClientsIds.Contains(sender) || !peers.TryGetValue(sender, out var peer) ||
                Time.unscaledTime < peer.NextAttempt) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                reader.ReadValueSafe(out int current);
                reader.ReadValueSafe(out int option);
                reader.ReadValueSafe(out int amount);
                reader.ReadValueSafe(out ulong target);
                reader.ReadValueSafe(out FixedString128Bytes itemName);
                reader.ReadValueSafe(out FixedString64Bytes credentialId);
                reader.ReadValueSafe(out FixedString64Bytes proof);
                var action = (Action)kind;
                if (!Enum.IsDefined(typeof(Action), action) || current <= peer.Sequence) return;
                string item = itemName.ToString();
                string id = credentialId.ToString();
                bool pairing = action == Action.Pair;
                bool authenticating = action == Action.Authenticate;
                byte[] key;
                if (pairing)
                {
                    peer.NextAttempt = Time.unscaledTime + 0.75f;
                    key = pairingCode != null && DateTime.UtcNow < pairingExpires ? DeriveKey(pairingCode, serverId) : null;
                }
                else
                {
                    if (authenticating) peer.NextAttempt = Time.unscaledTime + 0.75f;
                    if (!authenticating && peer.OperatorId != id) return;
                    key = operators.TryGetValue(id, out var entry) ? entry.Key : null;
                }
                if (key == null || KeyId(key) != id || !CheckProof(proof.ToString(),
                    Sign(key, serverId, peer.Nonce, sender, "request", kind, current, option, amount, target, item)))
                {
                    if (pairing || authenticating) SendResult(sender, peer, Result.Denied, current, null);
                    return;
                }

                peer.Sequence = current;
                if (pairing || authenticating)
                {
                    if (peer.OperatorId != null || peers.Values.Any(other => other.OperatorId == id) ||
                        pairing && (operators.Count >= MaxOperators || operators.ContainsKey(id)))
                    {
                        SendResult(sender, peer, Result.Denied, current, key);
                        return;
                    }

                    if (pairing)
                    {
                        var newOperator = new Operator { Label = pairingLabel, Key = key, Access = pairingAccess };
                        var updated = new Dictionary<string, Operator>(operators, StringComparer.Ordinal) { [id] = newOperator };
                        Store(updated);
                        operators.Add(id, newOperator);
                        ClearPairing();
                        log.LogInfo("Paired operator " + Actor(sender, id) + ".");
                    }
                    peer.OperatorId = id;
                    peer.NextAttempt = 0f;
                    SendResult(sender, peer, Result.Accepted, current, key, operators[id].Access);
                    return;
                }
                if (action == Action.GiveItems)
                {
                    GiveItemsToPlayer(net, sender, peer, id, current, target, item, amount, key);
                    return;
                }
                if (action == Action.RecoverQuest)
                {
                    RecoverQuestStep(net, sender, peer, id, current, item, option, key);
                    return;
                }
                var result = Execute(net, sender, id, action, option, amount, target, item);
                SendResult(sender, peer, result, current, key);
            }
            catch (Exception ex)
            {
                log.LogWarning("Server operator request failed: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void GiveItemsToPlayer(NetworkManager net, ulong sender, Peer peer, string id, int current,
            ulong target, string item, int quantity, byte[] key)
        {
            var definition = GameBalance.Me?.GetDataOrNull<ItemDef>(item);
            if (!HasAccess(operators[id].Access, Permission.GiveItems) || !CoopSession.IsKnownGuest(target) ||
                !net.ConnectedClientsIds.Contains(target) || !IsGrantable(definition) ||
                quantity < 1 || quantity > MaxGrantQuantity(definition))
            {
                SendResult(sender, peer, Result.Denied, current, key);
                return;
            }

            string actor = Actor(sender, id);
            string recipient = SafeName(target);
            DeliverItems(target, definition, quantity, outcome =>
            {
                log.LogInfo(actor + " requested " + quantity + " " + item + " for guest " + target +
                    " (" + recipient + "). Delivery result: " + outcome + ".");
                if (net.ConnectedClientsIds.Contains(sender) && peer.OperatorId == id)
                    SendResult(sender, peer, outcome, current, key);
            });
        }

        private static void DeliverItems(ulong target, ItemDef item, int quantity, Action<Result> complete)
        {
            if (DropsNearby(item))
                complete(PlaceItemsNearby(target, item.id, quantity));
            else
                CoopTransfers.GrantItems(target, new Item(item.id, quantity), outcome => complete(ItemResult(outcome)));
        }

        private static Result PlaceItemsNearby(ulong target, string id, int quantity)
        {
            if (!CoopDropSync.Enabled || !CoopSceneSync.TryGetLocation(target, out string sceneId, out Vector3 position) ||
                !(position.sqrMagnitude <= 1e12f)) return Result.ItemsNotPlaced;
            var scene = MainGame.WorldData?.GetGameSceneDataById(sceneId);
            var drops = MainGame.Instance?.dropSystem;
            if (scene == null || drops == null) return Result.ItemsNotPlaced;

            int placed = 0;
            Item item = null;
            try
            {
                const int perRing = 8;
                for (int i = 0; i < quantity; i++)
                {
                    float angle = (i % perRing) * (2f * Mathf.PI / perRing);
                    float radius = 0.85f + 0.5f * (i / perRing);
                    Vector3 point = position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
                    item = new Item(id, 1);
                    if (drops.DropItem(item, sceneId, point)) placed++;
                    item = null;
                }
            }
            catch (Exception ex)
            {
                // The native drop can already be registered when a view callback fails.
                if (item != null && scene.droppedItems.Concat(scene.queuedDrops).Any(drop => ReferenceEquals(drop?.Item, item))) placed++;
                log.LogWarning("Could not place every granted item: " + Plugin.Unwrap(ex).Message);
            }
            return placed == quantity ? Result.ItemsPlaced : placed == 0 ? Result.ItemsNotPlaced : Result.ItemsPartlyPlaced;
        }

        private static Result ItemResult(CoopTransfers.ItemGrantResult outcome) => outcome switch
        {
            CoopTransfers.ItemGrantResult.Delivered => Result.ItemsDelivered,
            CoopTransfers.ItemGrantResult.Full => Result.ItemsFull,
            CoopTransfers.ItemGrantResult.Partial => Result.ItemsPartial,
            CoopTransfers.ItemGrantResult.Stored => Result.ItemsStored,
            CoopTransfers.ItemGrantResult.AlreadyOwned => Result.ItemsAlreadyOwned,
            _ => Result.Denied,
        };

        private static void RecoverQuestStep(NetworkManager net, ulong sender, Peer peer, string id, int current,
            string quest, int phase, byte[] key)
        {
            bool Authorized() => net == NetworkManager.Singleton && net.ConnectedClientsIds.Contains(sender) &&
                peers.TryGetValue(sender, out var connected) && connected == peer && peer.OperatorId == id &&
                operators.TryGetValue(id, out var entry) && HasAccess(entry.Access, Permission.StoryRecovery);

            if (!Authorized())
            {
                SendResult(sender, peer, Result.Denied, current, key);
                return;
            }
            if (phase != (int)QuestStatus.InProgress && phase != (int)QuestStatus.Awaiting)
            {
                SendResult(sender, peer, Result.QuestChanged, current, key);
                return;
            }
            CoopQuestRecovery.Request(sender, quest, (QuestStatus)phase, Authorized, outcome =>
            {
                if (!net.ConnectedClientsIds.Contains(sender) || peer.OperatorId != id) return;
                if (outcome == CoopQuestRecovery.Outcome.Advanced)
                    log.LogInfo(Actor(sender, id) + " advanced quest step " + quest + ".");
                SendResult(sender, peer, Authorized() ? QuestResult(outcome) : Result.Denied, current, key);
            });
        }

        private static Result QuestResult(CoopQuestRecovery.Outcome outcome) => outcome switch
        {
            CoopQuestRecovery.Outcome.Advanced => Result.QuestAdvanced,
            CoopQuestRecovery.Outcome.Changed => Result.QuestChanged,
            CoopQuestRecovery.Outcome.NeedsObjective => Result.QuestNeedsObjective,
            CoopQuestRecovery.Outcome.NeedsMorgue => Result.QuestNeedsMorgue,
            _ => Result.QuestBusy,
        };

        private static Result Execute(NetworkManager net, ulong sender, string id, Action action,
            int option, int amount, ulong target, string item)
        {
            Permission required;
            switch (action)
            {
                case Action.Save: required = Permission.Save; break;
                case Action.Setting:
                case Action.Stack:
                case Action.StackAmount:
                case Action.StackMultiplier: required = Permission.WorldSettings; break;
                case Action.Kick:
                case Action.AssignStoryLeader: required = Permission.ManagePlayers; break;
                case Action.Stop: required = Permission.StopServer; break;
                case Action.GrantZombiePoints: required = Permission.GrantZombiePoints; break;
                case Action.ContinueScene:
                case Action.RecoverGate:
                case Action.CheckMarkers:
                case Action.RegroupParty: required = Permission.StoryRecovery; break;
                default: return Result.Denied;
            }
            if (!HasAccess(operators[id].Access, required)) return Result.Denied;
            string actor = Actor(sender, id);
            switch (action)
            {
                case Action.GrantZombiePoints:
                    if (target > CoopZombieProgress.MaxGrant || !CoopZombieProgress.Grant(item, option, amount, (int)target))
                        return Result.Denied;
                    log.LogInfo(actor + " granted zombie points to " + item + ".");
                    return Result.Accepted;
                case Action.ContinueScene:
                    var advance = CoopSceneShare.ContinueServerScene();
                    if (advance == CoopSceneShare.OperatorSceneAdvance.ChoiceRequired) return Result.ChoiceRequired;
                    if (advance != CoopSceneShare.OperatorSceneAdvance.Advanced) return Result.SceneUnavailable;
                    log.LogInfo(actor + " advanced the server dialogue.");
                    return Result.SceneAdvanced;
                case Action.RecoverGate:
                    if (!CoopSceneShare.RecoverTownGate(net)) return Result.GateUnavailable;
                    log.LogInfo(actor + " recovered the town gate quest.");
                    return Result.GateRecovered;
                case Action.RegroupParty:
                    if (!CoopSceneShare.RegroupParty()) return Result.LandingUnavailable;
                    log.LogInfo(actor + " requested a party regroup at the last completed scene.");
                    return Result.RegroupSent;
                case Action.CheckMarkers:
                    if (!CoopStoryMarkers.CheckOnServer(net)) return Result.MarkerCheckUnavailable;
                    log.LogInfo(actor + " checked completed story markers.");
                    return Result.MarkerCheckSent;
                case Action.Save:
                    if (!CoopDedicatedHost.QueueOperatorSave(sender)) return Result.Denied;
                    log.LogInfo(actor + " queued a world save.");
                    return Result.SaveQueued;
                case Action.Stop:
                    if (!CoopDedicatedHost.QueueOperatorStop()) return Result.Denied;
                    log.LogInfo(actor + " queued a server stop after saving.");
                    return Result.StopQueued;
                case Action.Setting:
                    var setting = (Option)option;
                    if (!Enum.IsDefined(typeof(Option), setting) || !IsLive(setting) ||
                        (CoopDedicatedHost.PinnedOptions & (1UL << option)) != 0 || !IsValidValue(setting, amount))
                        return Result.Denied;
                    if (setting == Option.LeaderOnly && (CoopSceneShare.ServerStoryActive ||
                        CoopPartyCombat.Participating || CoopQuestRecovery.Pending)) return Result.Denied;
                    int before = Value(setting);
                    if (!Set(setting, amount, lobby: false)) return Result.Denied;
                    log.LogInfo(actor + " changed " + setting + " from " + before + " to " + amount + ".");
                    return Result.Accepted;
                case Action.Stack:
                    if (CoopDedicatedHost.PinnedItems.Contains(item) || !CoopInventoryRules.CanEdit(item))
                        return Result.Denied;
                    int previous = CoopInventoryRules.StackLimit(item, lobby: false);
                    if (!CoopInventoryRules.SetStack(item, amount, lobby: false)) return Result.Denied;
                    log.LogInfo(actor + " changed " + item + " stack limit from " + previous + " to " + amount + ".");
                    return Result.Accepted;
                case Action.StackMultiplier:
                    if (!CoopInventoryRules.SetStackMultiplier(amount, lobby: false)) return Result.Denied;
                    log.LogInfo(actor + " applied a " + amount + "x multiplier to editable stack limits.");
                    return Result.Accepted;
                case Action.StackAmount:
                    if (!CoopInventoryRules.SetAllStacks(amount, lobby: false)) return Result.Denied;
                    log.LogInfo(actor + " set editable stack limits to " + amount + ".");
                    return Result.Accepted;
                case Action.Kick:
                    if (target == sender || target == NetworkManager.ServerClientId || !CoopSession.IsKnownGuest(target) ||
                        !net.ConnectedClientsIds.Contains(target)) return Result.Denied;
                    log.LogInfo(actor + " removed guest " + target + " (" + SafeName(target) + ").");
                    net.DisconnectClient(target, "A server operator removed you from the game.");
                    return Result.Accepted;
                case Action.AssignStoryLeader:
                    if (!CoopPartyRules.AssignStoryLeader(target)) return Result.Denied;
                    log.LogInfo(actor + " assigned " + SafeName(target) + " as story leader.");
                    return Result.Accepted;
                default: return Result.Denied;
            }
        }

        private static string SafeName(ulong id) =>
            new string(CoopSession.NameFor(id).Where(c => !char.IsControl(c)).ToArray());

        private static string Actor(ulong sender, string id) =>
            "Operator " + operators[id].Label + " [" + id + ", guest " + sender + " (" + SafeName(sender) + ")]";

        internal static void Saved(ulong sender)
        {
            if (!peers.TryGetValue(sender, out var peer) || peer.OperatorId == null ||
                !operators.TryGetValue(peer.OperatorId, out var entry)) return;
            log.LogInfo("Completed the world save requested by " + Actor(sender, peer.OperatorId) + ".");
            try { SendResult(sender, peer, Result.Saved, peer.Sequence, entry.Key); }
            catch (Exception ex) { log.LogWarning("Could not report the completed save to guest " + sender + ": " + Plugin.Unwrap(ex).Message); }
        }

        private static void SendResult(ulong recipient, Peer peer, Result result, int current, byte[] key,
            Permission access = Permission.None)
        {
            using (var writer = new FastBufferWriter(73, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)result);
                writer.WriteValueSafe(current);
                writer.WriteValueSafe((byte)access);
                writer.WriteValueSafe(new FixedString64Bytes(key == null ? "" :
                    Sign(key, serverId, peer.Nonce, recipient, "response", (byte)result, current, (byte)access, 0, 0, "")));
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(StateMessage, recipient, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void ReceiveState(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                var result = (Result)kind;
                if (result == Result.Challenge)
                {
                    ReceiveChallenge(reader);
                    return;
                }
                if (!Available || !Enum.IsDefined(typeof(Result), result)) return;
                reader.ReadValueSafe(out int current);
                reader.ReadValueSafe(out byte mask);
                reader.ReadValueSafe(out FixedString64Bytes proof);
                var access = (Permission)mask;
                if (result == Result.AccessChanged)
                {
                    if (ValidAccess(access) && ValidResponse(clientKey, result, current, access, proof.ToString()))
                    {
                        Access = access;
                        storyResult = markerResult = zombieGrantResult = null;
                    }
                    return;
                }
                if (result == Result.Revoked || result == Result.Saved)
                {
                    if (!ValidResponse(clientKey, result, current, access, proof.ToString())) return;
                    if (result == Result.Saved)
                    {
                        saveQueued = false;
                        saveDeclined = false;
                        if (pendingAction == Action.Save && current == pendingSequence) pendingKey = null;
                        if (!CoopPauseEntry.ShowingServerAdministration)
                            CoopStatus.Announce(L.T("World saved just now"));
                    }
                    else
                    {
                        Access = Permission.None;
                        pairingDeclined = saveDeclined = saveQueued = stopDeclined = stopQueued = false;
                        clientKey = pendingKey = null;
                        RemoveClientKey();
                        CoopStatus.Announce(L.T("Server operator access removed."), true);
                    }
                    return;
                }
                if (pendingKey == null || current != pendingSequence) return;
                bool signed = ValidResponse(pendingKey, result, current, access, proof.ToString());
                if (!signed && !(result == Result.Denied &&
                    (pendingAction == Action.Authenticate || pendingAction == Action.Pair))) return;
                var key = pendingKey;
                pendingKey = null;
                if (pendingAction == Action.GiveItems)
                {
                    itemGrantResult = result;
                    if (!CoopPauseEntry.ShowingServerAdministration)
                        CoopStatus.Announce(ItemGrantFeedback, result == Result.Denied || result == Result.ItemsFull ||
                            result == Result.ItemsNotPlaced || result == Result.ItemsPartlyPlaced);
                }
                else if (pendingAction == Action.GrantZombiePoints)
                {
                    zombieGrantResult = result;
                    if (!CoopPauseEntry.ShowingServerAdministration) CoopStatus.Announce(ZombieGrantFeedback, result != Result.Accepted);
                }
                else if (pendingAction >= Action.ContinueScene && pendingAction <= Action.RecoverQuest)
                {
                    storyResult = result;
                    if (!CoopPauseEntry.ShowingServerAdministration && StoryFeedback is string feedback)
                        CoopStatus.Announce(feedback, result == Result.Denied);
                }
                else if (pendingAction == Action.CheckMarkers)
                    markerResult = result;
                else if (pendingAction == Action.AssignStoryLeader)
                {
                    CoopStatus.Announce(result == Result.Accepted ? L.T("Story leader updated.") :
                        L.T("Could not change the story leader. Finish the current scene or battle first."), result != Result.Accepted);
                }
                else if (result == Result.Accepted && (pendingAction == Action.Pair || pendingAction == Action.Authenticate))
                {
                    if (!ValidAccess(access)) return;
                    Access = access;
                    clientKey = key;
                    if (pendingAction == Action.Pair)
                    {
                        SaveClientKey(key);
                        if (!CoopPauseEntry.ShowingServerAdministration)
                            CoopStatus.Announce(L.T("Server operator access granted."));
                    }
                }
                else if (result == Result.SaveQueued)
                {
                    saveQueued = true;
                    if (!CoopPauseEntry.ShowingServerAdministration)
                        CoopStatus.Announce(L.T("Server save queued."));
                }
                else if (result == Result.StopQueued)
                {
                    stopQueued = true;
                    if (!CoopPauseEntry.ShowingServerAdministration)
                        CoopStatus.Announce(L.T("Saving before shutdown…"));
                }
                else if (result == Result.Denied && pendingAction != Action.Authenticate)
                {
                    if (pendingAction == Action.Pair) pairingDeclined = true;
                    if (pendingAction == Action.Save) saveDeclined = true;
                    if (pendingAction == Action.Stop) stopDeclined = true;
                    if (!CoopPauseEntry.ShowingServerAdministration ||
                        pendingAction != Action.Pair && pendingAction != Action.Save && pendingAction != Action.Stop)
                        CoopStatus.Announce(L.T("The server declined the request."), true);
                }
            }
            catch (Exception ex) { Plugin.Instance?.LogSource.LogWarning("Server operator status: " + Plugin.Unwrap(ex).Message); }
        }

        private static void ReceiveChallenge(FastBufferReader reader)
        {
            if (Available) return;
            reader.ReadValueSafe(out FixedString64Bytes id);
            reader.ReadValueSafe(out FixedString64Bytes nonce);
            reader.ReadValueSafe(out ulong mask);
            reader.ReadValueSafe(out int count);
            if (!IsHex(id.ToString()) || !IsHex(nonce.ToString()) || count < 0 || count > MaxPinnedItems) return;
            var items = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out FixedString128Bytes item);
                items.Add(item.ToString());
            }
            remoteServer = id.ToString();
            remoteNonce = nonce.ToString();
            pinnedMask = mask;
            remotePinnedItems.UnionWith(items);
            byte[] key = ReadClientKey();
            if (key != null) Send(Action.Authenticate, key);
        }

        private static string CredentialPath => Path.Combine(Paths.ConfigPath, "GK2Coop", "operator-credentials", remoteServer + ".key");

        private static byte[] ReadClientKey()
        {
            try
            {
                if (!File.Exists(CredentialPath)) return null;
                byte[] encrypted = Convert.FromBase64String(File.ReadAllText(CredentialPath));
                byte[] key = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                return key.Length == 32 ? key : null;
            }
            catch (Exception ex) { Plugin.Instance?.LogSource.LogWarning("Could not read the local operator credential: " + Plugin.Unwrap(ex).Message); return null; }
        }

        private static void SaveClientKey(byte[] key)
        {
            try
            {
                var encrypted = ProtectedData.Protect(key, null, DataProtectionScope.CurrentUser);
                CoopWorldSettings.WriteAtomic(CredentialPath, Convert.ToBase64String(encrypted));
            }
            catch (Exception ex)
            {
                Plugin.Instance?.LogSource.LogWarning("Could not save the local operator credential: " + Plugin.Unwrap(ex).Message);
                CoopStatus.Announce(L.T("Operator access is available for this connection only."), true);
            }
        }

        private static void RemoveClientKey()
        {
            try { File.Delete(CredentialPath); }
            catch (Exception ex) { Plugin.Instance?.LogSource.LogWarning("Could not remove the local operator credential: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool ValidResponse(byte[] key, Result result, int current, Permission access, string proof) =>
            key != null && CheckProof(proof, Sign(key, remoteServer, remoteNonce, NetworkManager.Singleton.LocalClientId,
                "response", (byte)result, current, (byte)access, 0, 0, ""));

        private static bool CheckProof(string received, string expected)
        {
            if (received.Length != expected.Length) return false;
            int difference = 0;
            for (int i = 0; i < expected.Length; i++) difference |= received[i] ^ expected[i];
            return difference == 0;
        }

        private static string Sign(byte[] key, string server, string nonce, ulong peer, string direction,
            byte action, int current, int option, int amount, ulong target, string item)
        {
            using (var bytes = new MemoryStream())
            using (var writer = new BinaryWriter(bytes, Encoding.UTF8))
            using (var mac = new HMACSHA256(key))
            {
                writer.Write("GK2Coop operator v1");
                writer.Write(direction);
                writer.Write(server);
                writer.Write(nonce);
                writer.Write(peer);
                writer.Write(action);
                writer.Write(current);
                writer.Write(option);
                writer.Write(amount);
                writer.Write(target);
                writer.Write(item);
                return Convert.ToBase64String(mac.ComputeHash(bytes.ToArray()));
            }
        }

        private static byte[] DeriveKey(string code, string id)
        {
            using (var mac = new HMACSHA256(Encoding.ASCII.GetBytes(code)))
                return mac.ComputeHash(Encoding.ASCII.GetBytes("GK2Coop pairing v1 " + id));
        }

        private static string KeyId(byte[] key)
        {
            using (var hash = SHA256.Create()) return Hex(hash.ComputeHash(key));
        }

        private static string Hex(byte[] bytes) =>
            BitConverter.ToString(bytes, 0, 16).Replace("-", "").ToLowerInvariant();

        internal static string RandomHex()
        {
            var bytes = new byte[16];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Hex(bytes);
        }

        private static bool IsHex(string text) => text != null && Regex.IsMatch(text, "\\A[0-9a-f]{32}\\z");
        internal static bool ValidLabel(string label) => Regex.IsMatch(label, "\\A[A-Za-z0-9][A-Za-z0-9 _.-]{0,39}\\z");
    }
}

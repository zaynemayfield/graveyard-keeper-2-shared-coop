using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>
    /// World values in the player's resource store are the same for everyone.
    ///
    /// The game keeps the player's wallet and energy in the same <c>GameRes</c> store as values
    /// that belong to the world: village and NPC reputation, the congregation (<c>global_ppl</c>),
    /// <c>happiness</c>, <c>sermon_ready</c>, body counts, farming modifiers, tutorial availability.
    /// Those changed only on the machine where something happened — a sermon, a reputation reward —
    /// so the two worlds drifted apart.
    ///
    /// Each machine compares the store with what it last saw every couple of seconds and sends
    /// changed world values. The host accepts a guest's change against the value it observed
    /// and returns the resulting value to everyone, including the guest who submitted it.
    /// Left out: each player's own values (<see cref="CoopPlayerProfiles.PersonalResources"/>,
    /// stamina), derived zone ratings, and the action gems, which <see cref="CoopSharedGems"/>
    /// pools separately. Town quality is a stored value. The host adds each paid change and sends
    /// the resulting total so both shops and story requirements read the same native value.
    /// </summary>
    internal static class CoopWorldResSync
    {
        internal const string WorldResMessage = "GK2Coop.WorldRes.v3";
        private const string TownQualityKey = "wz_town";

        private static ManualLogSource log;
        private static readonly Dictionary<string, float> seen = new Dictionary<string, float>();
        private static object baselineOf;
        private static float nextCheck;
        private static int sent;
        private static int applied;
        private static int conflicts;
        private static bool townQualityHooked;
        private static bool applyingTownQuality;

        private readonly struct Change
        {
            internal readonly string Key;
            internal readonly float Previous;
            internal readonly float Value;

            internal Change(string key, float previous, float value)
            {
                Key = key;
                Previous = previous;
                Value = value;
            }
        }

        internal static bool Enabled { get; set; } = true;

        internal static string Describe()
        {
            return "world values sync: sent=" + sent + ", applied=" + applied + ", conflicts=" + conflicts;
        }

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static bool SharesTownQuality => Enabled && townQualityHooked;

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.PropertySetter(typeof(TownSystem), nameof(TownSystem.Quality)),
                    prefix: new HarmonyMethod(typeof(CoopWorldResSync), nameof(TownQualityPrefix)));
                townQualityHooked = true;
            }
            catch (Exception ex) { log.LogWarning("Town quality sync unavailable: " + Plugin.Unwrap(ex).Message); }
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(PrayerStandInteractionHandler), nameof(PrayerStandInteractionHandler.Interact)),
                    prefix: new HarmonyMethod(typeof(CoopWorldResSync), nameof(HasSermonZones)));
            }
            catch (Exception ex) { log.LogWarning("Sermon stand compatibility hook unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool HasSermonZones(Wgo ___assignedWgo, PlayerController interactor)
        {
            if (NetworkManager.Singleton?.IsListening != true || ___assignedWgo == null ||
                MainGame.PlayerData.GetRes("sermon_ready") < 1f) return true;
            var sermon = GameBalance.Me.GetDataOrNull<SermonConfigDef>(___assignedWgo.Id);
            if (sermon == null) return true;
            // A shared sermon-ready value can reach a stand whose authored zones are absent.
            var scene = MainGame.WorldData.GetGameSceneDataById(interactor.PlayerData.currentGameSceneId);
            return scene?.GetWorldZoneDataById(sermon.curWorldZoneId) != null &&
                scene.GetWorldZoneDataById(sermon.attachedWorldZoneId) != null;
        }

        private static bool TownQualityPrefix(TownSystem __instance, int value)
        {
            var net = NetworkManager.Singleton;
            if (!SharesTownQuality || applyingTownQuality || net?.IsListening != true ||
                (!net.IsHost && !CoopSession.Welcomed) || __instance != MainGame.Instance?.GameSave?.townSystem) return true;

            // The copy applying someone else's quest must not count its population reward again.
            if (CoopQuestSync.ApplyingRemote) return false;
            if (net.IsHost) return true;
            if (CoopSceneShare.Replaying) return false;

            int previous = __instance.Quality;
            if (previous != value)
            {
                try { Send(net, NetworkManager.ServerClientId, new List<Change> { new Change(TownQualityKey, previous, value) }); }
                catch (Exception ex) { log.LogWarning("Town quality sync could not share a change: " + Plugin.Unwrap(ex).Message); }
            }
            return false;
        }

        private static bool IsWorldValue(string type)
        {
            if (type == TownQualityKey) return SharesTownQuality;
            if (string.IsNullOrEmpty(type) || type.StartsWith("wz_", StringComparison.Ordinal) || type == "stamina" ||
                type == CoopSaveBootstrap.SavedOutsideRest || CoopCrewAchievements.IsLedgerValue(type) ||
                CoopProductionMilestones.IsLedgerValue(type) || CoopSharedGems.IsGem(type))
            {
                return false;
            }
            return Array.IndexOf(CoopPlayerProfiles.PersonalResources, type) < 0;
        }

        /// <summary>Driven from the plugin's one-second poll.</summary>
        internal static void Tick()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || (!netcode.IsHost && !CoopSession.Welcomed))
            {
                seen.Clear();
                baselineOf = null;
                return;
            }
            if (UnityEngine.Time.unscaledTime < nextCheck)
            {
                return;
            }
            nextCheck = UnityEngine.Time.unscaledTime + 2f;
            try
            {
                SendChanges(netcode);
            }
            catch (Exception ex)
            {
                log.LogWarning("World values sync: " + Plugin.Unwrap(ex).Message);
                nextCheck = UnityEngine.Time.unscaledTime + 30f;
            }
        }

        /// <summary>Host: every world value, to a player who just joined.</summary>
        internal static void SendAllTo(ulong clientId)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            object res = Store();
            if (!Enabled || netcode == null || !netcode.IsHost || res == null)
            {
                return;
            }
            try
            {
                Send(netcode, clientId, Read(res).Select(value => new Change(value.Key, value.Value, value.Value)).ToList());
            }
            catch (Exception ex)
            {
                log.LogWarning("World values sync: could not send the host's values to client " + clientId + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void SendChanges(NetworkManager netcode)
        {
            object res = Store();
            if (res == null)
            {
                return;
            }
            if (!ReferenceEquals(baselineOf, res))
            {
                Rebaseline(res);
                return;
            }
            var changes = new List<Change>();
            foreach (KeyValuePair<string, float> value in Read(res))
            {
                if (value.Key == TownQualityKey && !netcode.IsHost) continue;
                if (!seen.TryGetValue(value.Key, out float previous) || previous != value.Value)
                {
                    seen[value.Key] = value.Value;
                    changes.Add(new Change(value.Key, previous, value.Value));
                }
            }
            if (changes.Count == 0)
            {
                return;
            }
            Send(netcode, netcode.IsHost ? (ulong?)null : NetworkManager.ServerClientId, changes);
            log.LogInfo("World values sync: shared " + Preview(changes) + ".");
        }

        private static void Send(NetworkManager netcode, ulong? target, List<Change> values)
        {
            var text = new StringBuilder();
            foreach (Change value in values)
            {
                text.Append(value.Key).Append('\t').Append(value.Previous.ToString("R", CultureInfo.InvariantCulture))
                    .Append('\t').Append(value.Value.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            }
            byte[] compressed = Gzip.Compress(Encoding.UTF8.GetBytes(text.ToString()));
            using (var writer = new FastBufferWriter(16 + compressed.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(compressed.Length);
                writer.WriteBytesSafe(compressed, compressed.Length);
                // A join snapshot and later confirmations must arrive in the same order.
                const NetworkDelivery delivery = NetworkDelivery.ReliableFragmentedSequenced;
                if (target.HasValue)
                {
                    netcode.CustomMessagingManager.SendNamedMessage(WorldResMessage, target.Value, writer, delivery);
                }
                else
                {
                    foreach (ulong clientId in netcode.ConnectedClientsIds)
                    {
                        if (clientId != netcode.LocalClientId)
                        {
                            netcode.CustomMessagingManager.SendNamedMessage(WorldResMessage, clientId, writer, delivery);
                        }
                    }
                }
            }
            sent += values.Count;
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening)
            {
                return;
            }
            if (netcode.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out int length);
                if (length <= 0 || length > 256 * 1024)
                {
                    return;
                }
                byte[] compressed = new byte[length];
                reader.ReadBytesSafe(ref compressed, length);
                var values = new List<Change>();
                foreach (string line in Encoding.UTF8.GetString(Gzip.Decompress(compressed)).Split('\n'))
                {
                    string[] fields = line.Split('\t');
                    if (fields.Length == 3 && IsWorldValue(fields[0]) && TryReadValue(fields[1], out float previous) &&
                        TryReadValue(fields[2], out float value))
                    {
                        values.Add(new Change(fields[0], previous, value));
                    }
                }
                object res = Store();
                if (res == null || values.Count == 0)
                {
                    return;
                }
                // Our own unsent changes first, so recording the received values cannot swallow them.
                if (ReferenceEquals(baselineOf, res))
                {
                    SendChanges(netcode);
                }
                var confirmed = netcode.IsHost ? new List<Change>(values.Count) : null;
                int changed = Apply(res, values, confirmed);
                if (confirmed != null)
                {
                    Send(netcode, null, confirmed);
                }
                if (changed > 0)
                {
                    applied += changed;
                    log.LogInfo("World values sync: applied " + Preview(confirmed ?? values) + " from " + (sender == NetworkManager.ServerClientId ? "the host" : "client " + sender) + ".");
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("World values sync: could not apply values from " + sender + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        /// <summary>
        /// Written raw, then each value's resource system set silently to refresh its listeners —
        /// the same path player profiles use, since going through <c>GameRes.Set</c> clamps against
        /// balance expressions that can throw mid-update.
        /// </summary>
        private static bool TryReadValue(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            !float.IsNaN(value) && !float.IsInfinity(value);

        private static int Apply(object res, List<Change> values, List<Change> confirmed)
        {
            Type resType = res.GetType();
            MethodInfo setRaw = resType.GetMethod("SetWithoutSystemsCheck", new[] { typeof(string), typeof(float) });
            MethodInfo getRaw = resType.GetMethod("GetWithoutSystemsCheck", new[] { typeof(string), typeof(float) });
            MethodInfo getSystem = resType.GetMethod("GetSystem", new[] { typeof(string) });
            int changed = 0;
            foreach (Change change in values)
            {
                if (change.Key == TownQualityKey)
                {
                    if (ApplyTownQuality(change, confirmed)) changed++;
                    continue;
                }
                float current = Convert.ToSingle(getRaw.Invoke(res, new object[] { change.Key, 0f }));
                float value = change.Value;
                if (confirmed != null)
                {
                    if (current != change.Previous && current != value)
                    {
                        // A local scene can reset a shared value while a guest is still
                        // finishing its earlier step. Keep the host's newer value.
                        conflicts++;
                        if (CoopDiagnostics.Detailed)
                            log.LogInfo("World values sync: kept " + change.Key + "=" + current + " over a change based on " + change.Previous + ".");
                        value = current;
                    }
                    confirmed.Add(new Change(change.Key, current, value));
                }
                seen[change.Key] = value;
                if (current == value)
                {
                    continue;
                }
                setRaw.Invoke(res, new object[] { change.Key, value });
                try
                {
                    object system = getSystem?.Invoke(res, new object[] { change.Key });
                    system?.GetType().GetMethod("Set", new[] { typeof(float), typeof(bool) })?.Invoke(system, new object[] { value, false });
                }
                catch (Exception)
                {
                    setRaw.Invoke(res, new object[] { change.Key, value });
                }
                if (change.Key == CoopMorgueRecount.BodyCount) CoopMorgueRecount.RefreshWidget();
                changed++;
            }
            return changed;
        }

        private static bool ApplyTownQuality(Change change, List<Change> confirmed)
        {
            var town = MainGame.Instance?.GameSave?.townSystem;
            if (town == null || !IsInteger(change.Previous) || !IsInteger(change.Value)) return false;
            int current = town.Quality;
            // Requests carry the change paid by this keeper. Independent purchases can start
            // from the same total. Receipts always carry the host's new total.
            long result = confirmed == null ? (long)change.Value : current + ((long)change.Value - (long)change.Previous);
            if (result < int.MinValue || result > int.MaxValue) return false;
            int value = (int)result;
            confirmed?.Add(new Change(TownQualityKey, current, value));
            seen[TownQualityKey] = value;
            if (value == current) return false;
            applyingTownQuality = true;
            try { town.Quality = value; }
            finally { applyingTownQuality = false; }
            return true;
        }

        private static bool IsInteger(float value) =>
            value >= int.MinValue && (double)value <= int.MaxValue && value == Math.Truncate(value);

        private static void Rebaseline(object res)
        {
            seen.Clear();
            foreach (KeyValuePair<string, float> value in Read(res))
            {
                seen[value.Key] = value.Value;
            }
            baselineOf = res;
        }

        private static IEnumerable<KeyValuePair<string, float>> Read(object res)
        {
            if (SharesTownQuality && MainGame.Instance?.GameSave?.townSystem is TownSystem town)
                yield return new KeyValuePair<string, float>(TownQualityKey, town.Quality);
            MethodInfo getRaw = res.GetType().GetMethod("GetWithoutSystemsCheck", new[] { typeof(string), typeof(float) });
            if (CoopDiagnostics.GetMember(res, "TypesList") is IEnumerable types)
            {
                foreach (object type in new List<object>(Cast(types)))
                {
                    string name = Convert.ToString(type);
                    if (name != TownQualityKey && IsWorldValue(name))
                    {
                        yield return new KeyValuePair<string, float>(name, Convert.ToSingle(getRaw.Invoke(res, new object[] { name, 0f })));
                    }
                }
            }
        }

        private static IEnumerable<object> Cast(IEnumerable values)
        {
            foreach (object value in values)
            {
                yield return value;
            }
        }

        private static object Store()
        {
            object player = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerData");
            return player == null ? null : CoopDiagnostics.GetMember(player, "res");
        }

        private static string Preview(List<Change> values)
        {
            var parts = new List<string>();
            for (int i = 0; i < values.Count && i < 5; i++)
            {
                parts.Add(values[i].Key + "=" + values[i].Value.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(", ", parts.ToArray()) + (values.Count > 5 ? ", … (" + values.Count + ")" : string.Empty);
        }
    }
}

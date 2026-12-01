using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GK2Coop
{
    internal static class CoopIncidentTimeline
    {
        internal const string Message = "GK2Coop.IncidentTimeline.v1";
        private const int WindowSeconds = 60;
        private const int StateInterval = 5;
        private const int HistoryLimit = 256;
        private const int BatchLimit = 64;
        private const int DepartedLimit = 16;
        private const int TextBytes = 480;
        private static readonly Queue<Entry> local = new Queue<Entry>();
        private static readonly Dictionary<ulong, Peer> peers = new Dictionary<ulong, Peer>();
        private static ManualLogSource log;
        private static float nextState;
        private static float nextMarker;
        private static float retryAt;

        private sealed class Entry
        {
            internal DateTime At;
            internal string Text;
        }

        private sealed class Peer
        {
            internal string Name, State;
            internal DateTime LastSeen;
            internal DateTime? Left;
            internal readonly Queue<Entry> Events = new Queue<Entry>();
        }

        internal static void Init(ManualLogSource source) { log = source; }

        internal static void ResetSession()
        {
            local.Clear();
            peers.Clear();
            nextState = nextMarker = retryAt = 0;
        }

        internal static void Record(string text)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || (!net.IsHost && !CoopLogRelay.Enabled)) return;
            Remember(local, DateTime.UtcNow, SingleLine(text));
        }

        private static string SingleLine(string text) =>
            CoopSessionDiagnostics.LimitUtf8(text.Replace('\r', ' ').Replace('\n', ' '), TextBytes, keepTail: false);

        private static void Remember(Queue<Entry> entries, DateTime at, string text)
        {
            while (entries.Count > 0 && (entries.Count >= HistoryLimit || entries.Peek().At < at.AddSeconds(-WindowSeconds)))
                entries.Dequeue();
            entries.Enqueue(new Entry { At = at, Text = text });
        }

        internal static void MarkF9()
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || Time.realtimeSinceStartup < nextMarker) return;
            nextMarker = Time.realtimeSinceStartup + 1f;
            if (net.IsHost)
            {
                Record("Host pressed F9");
            }
            else if (CoopLogRelay.Enabled)
            {
                Record("Guest pressed F9 — " + DescribeState());
                SendPending(net);
            }
        }

        internal static void PeerLeft(ulong id)
        {
            Record("Guest " + id + " (" + CoopRecovery.Name(id) + ") disconnected");
            if (!peers.TryGetValue(id, out Peer peer)) return;
            peer.Left = DateTime.UtcNow;
            foreach (var older in peers.Where(pair => pair.Value.Left.HasValue)
                .OrderByDescending(pair => pair.Value.Left).Skip(DepartedLimit).ToArray())
                peers.Remove(older.Key);
        }

        internal static void Forget(ulong id) => peers.Remove(id);

        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            if (Time.realtimeSinceStartup >= retryAt &&
                (local.Count > 0 || Time.realtimeSinceStartup >= nextState)) SendPending(net);
        }

        internal static void SendPending(NetworkManager net)
        {
            if (net == null || net.IsHost || !net.IsConnectedClient || !CoopSession.Welcomed || !CoopLogRelay.Enabled) return;
            nextState = Time.realtimeSinceStartup + StateInterval;
            try
            {
                DateTime now = DateTime.UtcNow;
                DateTime earliest = now.AddSeconds(-WindowSeconds);
                Entry[] events = local.Where(entry => entry.At >= earliest)
                    .Reverse().Take(BatchLimit).Reverse().ToArray();
                using (var writer = new FastBufferWriter(512 + events.Length * 512, Allocator.Temp))
                {
                    WriteText(writer, SingleLine(DescribeState()));
                    writer.WriteValueSafe(events.Length);
                    foreach (Entry entry in events)
                    {
                        // Relative age aligns events to the host clock even when PC clocks disagree.
                        writer.WriteValueSafe((int)Math.Max(0, (now - entry.At).TotalMilliseconds));
                        WriteText(writer, entry.Text);
                    }
                    net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer,
                        NetworkDelivery.ReliableFragmentedSequenced);
                }
                local.Clear();
                retryAt = 0;
            }
            catch (Exception ex)
            {
                retryAt = Time.realtimeSinceStartup + StateInterval;
                log.LogWarning("Could not send incident timeline: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static string DescribeState()
        {
            var game = MainGame.Instance;
            var controller = game == null ? null : MainGame.PlayerController;
            return "Scene: " + SceneManager.GetActiveScene().name + "; " + CoopDiagnostics.DescribeControlLocks(controller) +
                "; game: " + game?.gameState + "; connection: " + CoopStatus.Phase + "; " + CoopSceneShare.DescribeIncident();
        }

        private static void WriteText(FastBufferWriter writer, string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            writer.WriteValueSafe(bytes.Length);
            writer.WriteBytesSafe(bytes);
        }

        private static string ReadText(FastBufferReader reader)
        {
            reader.ReadValueSafe(out int length);
            if (length < 0 || length > TextBytes) throw new InvalidDataException("text size out of bounds");
            byte[] bytes = new byte[length];
            reader.ReadBytesSafe(ref bytes, length);
            return SingleLine(Encoding.UTF8.GetString(bytes));
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true || sender == net.LocalClientId || !CoopSession.IsKnownGuest(sender)) return;
            try
            {
                string state = ReadText(reader);
                reader.ReadValueSafe(out int count);
                if (count < 0 || count > BatchLimit) throw new InvalidDataException("event count out of bounds");
                DateTime now = DateTime.UtcNow;
                var events = new List<Entry>(count);
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out int age);
                    if (age < 0 || age > WindowSeconds * 1000) throw new InvalidDataException("event age out of bounds");
                    events.Add(new Entry { At = now.AddMilliseconds(-age), Text = ReadText(reader) });
                }
                if (reader.Position != reader.Length) throw new InvalidDataException("unexpected timeline data");
                if (!peers.TryGetValue(sender, out Peer peer)) peers[sender] = peer = new Peer();
                peer.Name = CoopRecovery.Name(sender);
                peer.State = state;
                peer.LastSeen = now;
                peer.Left = null;
                foreach (Entry entry in events) Remember(peer.Events, entry.At, entry.Text);
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not read incident timeline: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static string BuildReport(DateTime requestedAt)
        {
            DateTime earliest = requestedAt.AddSeconds(-WindowSeconds);
            var events = local.Where(entry => entry.At >= earliest).Select(entry => (entry.At, Player: "Host", entry.Text)).ToList();
            foreach (var pair in peers)
            {
                string player = "Guest " + pair.Key + " (" + pair.Value.Name + ")";
                events.AddRange(pair.Value.Events.Where(entry => entry.At >= earliest).Select(entry => (entry.At, player, entry.Text)));
            }
            return "Incident timeline — host clock (UTC). Guest times estimated from event age and packet arrival.\n" +
                "Window starts at " + earliest.ToString("O") + "; host F9 at " + requestedAt.ToString("O") + ".\n\n" +
                string.Join("\n", events.OrderBy(entry => entry.At).Select(entry => Format(entry.At) + " [" + entry.Player + "] " + entry.Text));
        }

        internal static IEnumerable<(ulong Id, string Report)> CachedReports(CoopSessionDiagnostics.Collection collection)
        {
            foreach (var pair in peers.OrderBy(pair => pair.Key))
            {
                Peer peer = pair.Value;
                collection.Guests.TryGetValue(pair.Key, out var guest);
                if (guest?.Snapshot != null || (!peer.Left.HasValue && guest == null)) continue;
                string reason = peer.Left.HasValue
                    ? "Disconnected: " + peer.Left.Value.ToString("O")
                    : "No fresh snapshot: " + guest.Status;
                yield return (pair.Key, "Player: " + peer.Name + "\n" + reason +
                    "\nLast received (not live): " + peer.LastSeen.ToString("O") + "\n" + peer.State +
                    "\n\nLast recorded events:\n" + string.Join("\n", peer.Events
                        .Where(entry => entry.At >= peer.LastSeen.AddSeconds(-WindowSeconds))
                        .OrderBy(entry => entry.At).Select(entry => Format(entry.At) + " " + entry.Text)));
            }
        }

        private static string Format(DateTime at) => at.ToString("HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopSessionDiagnostics
    {
        internal const string SnapshotMessage = "GK2Coop.DiagnosticSnapshot.v1";
        private const byte Request = 0, Snapshot = 1, Declined = 2, Unavailable = 3;
        private const int GuestLogBytes = 32 * 1024;
        private const int GuestSnapshotBytes = 12 * 1024;
        private const int MaxPackedBytes = 80 * 1024;
        private const int MaxUnpackedBytes = GuestSnapshotBytes + GuestLogBytes * 2 + 64;
        private const float ReplySeconds = 8f;
        private static ManualLogSource log;
        private static int nextId, queuedRequest;
        private static float nextGuestCapture;
        private static Collection active;

        internal sealed class Guest
        {
            internal string Name;
            internal string Status;
            internal string Snapshot;
            internal string PluginLog, UnityLog;
        }

        internal sealed class Collection
        {
            internal int Id;
            internal float Deadline;
            internal DateTime Utc;
            internal string HostSnapshot, HostPluginLog, HostUnityLog;
            internal readonly SortedDictionary<ulong, Guest> Guests = new SortedDictionary<ulong, Guest>();

            internal string Describe()
            {
                return "Host F9 collection #" + Id + " requested at " + Utc.ToString("O") + "\n" +
                    (Guests.Count == 0 ? "No connected guests." :
                        string.Join("\n", Guests.Select(entry => "Guest " + entry.Key + " (" + entry.Value.Name + "): " + entry.Value.Status)));
            }
        }

        internal static void Init(ManualLogSource source) { log = source; }

        internal static void Begin(string hostSnapshot)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || !net.IsHost || active != null) return;
            var collection = new Collection
            {
                Id = ++nextId,
                Deadline = Time.realtimeSinceStartup + ReplySeconds,
                Utc = DateTime.UtcNow,
                HostSnapshot = CoopRecovery.DescribeSession() + hostSnapshot,
                HostPluginLog = CoopRecovery.Tail(CoopRecovery.PluginLogPath),
                HostUnityLog = CoopRecovery.Tail(Application.consoleLogPath),
            };
            var members = new HashSet<ulong>(CoopSession.MemberIds);
            foreach (ulong id in net.ConnectedClientsIds)
            {
                if (id == net.LocalClientId) continue;
                collection.Guests[id] = new Guest
                {
                    Name = CoopRecovery.Name(id),
                    Status = members.Contains(id) ? null : "still joining; snapshot not requested",
                };
            }
            active = collection;
            log.LogInfo("Host F9 collection #" + collection.Id + ": requesting guest snapshots.");
            using (var writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(Request);
                writer.WriteValueSafe(collection.Id);
                foreach (var entry in collection.Guests)
                {
                    if (entry.Value.Status != null) continue;
                    try
                    {
                        net.CustomMessagingManager.SendNamedMessage(SnapshotMessage, entry.Key, writer, NetworkDelivery.ReliableSequenced);
                    }
                    catch (Exception ex) { entry.Value.Status = "request failed: " + Plugin.Unwrap(ex).Message; }
                }
            }
            Tick();
        }

        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            if (queuedRequest != 0 && Time.realtimeSinceStartup >= nextGuestCapture &&
                net?.IsListening == true && !net.IsHost && CoopSession.Welcomed)
            {
                int request = queuedRequest;
                queuedRequest = 0;
                nextGuestCapture = Time.realtimeSinceStartup + 2f;
                Answer(net, request);
            }
            if (active == null) return;
            foreach (var entry in active.Guests)
            {
                if (entry.Value.Status != null) continue;
                if (net?.IsListening != true || !net.IsHost || !net.ConnectedClientsIds.Contains(entry.Key))
                    entry.Value.Status = "disconnected before replying";
                else if (Time.realtimeSinceStartup >= active.Deadline)
                    entry.Value.Status = "no response before timeout";
            }
            if (active.Guests.Values.All(guest => guest.Status != null)) Finish();
        }

        internal static void ResetSession()
        {
            queuedRequest = 0;
            nextGuestCapture = 0f;
            if (active == null) return;
            foreach (Guest guest in active.Guests.Values)
                if (guest.Status == null) guest.Status = "session ended before reply";
            Finish();
        }

        private static void Finish()
        {
            Collection collection = active;
            active = null;
            log.LogInfo(collection.Describe());
            CoopRecovery.WriteReport(collection);
        }

        private static void Answer(NetworkManager net, int request)
        {
            try
            {
                if (!CoopLogRelay.Enabled) { Reply(net, request, Declined, null); return; }
                // The timeline and snapshot use the same reliable delivery, so the host receives
                // any pending timeline events before it finishes the ZIP.
                CoopIncidentTimeline.SendPending(net);
                string snapshot = LimitUtf8(CoopRecovery.DescribeSession() + Plugin.Instance.CaptureDiagnosticReport(), GuestSnapshotBytes, keepTail: false);
                string pluginLog = LimitUtf8(CoopRecovery.Tail(CoopRecovery.PluginLogPath, GuestLogBytes), GuestLogBytes, keepTail: true);
                string unityLog = LimitUtf8(CoopRecovery.Tail(Application.consoleLogPath, GuestLogBytes), GuestLogBytes, keepTail: true);
                log.LogInfo("Guest snapshot for host F9 #" + request + ":\n" + snapshot);
                using (var output = new MemoryStream())
                {
                    using (var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true))
                    {
                        writer.Write(snapshot);
                        writer.Write(pluginLog);
                        writer.Write(unityLog);
                    }
                    Reply(net, request, Snapshot, Gzip.Compress(output.ToArray()));
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not send the host an F9 snapshot: " + Plugin.Unwrap(ex).Message);
                try { Reply(net, request, Unavailable, null); }
                catch (Exception) { /* The connection may already be gone. */ }
            }
        }

        private static void Reply(NetworkManager net, int id, byte kind, byte[] packed)
        {
            using (var writer = new FastBufferWriter(16 + (packed?.Length ?? 0), Allocator.Temp))
            {
                writer.WriteValueSafe(kind);
                writer.WriteValueSafe(id);
                if (packed != null)
                {
                    writer.WriteValueSafe(packed.Length);
                    writer.WriteBytesSafe(packed);
                }
                net.CustomMessagingManager.SendNamedMessage(SnapshotMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true) return;
            Guest guest = null;
            if (net.IsHost)
            {
                if (active == null || !active.Guests.TryGetValue(sender, out guest) || guest.Status != null) return;
            }
            else if (sender != NetworkManager.ServerClientId || !CoopSession.Welcomed) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                reader.ReadValueSafe(out int id);
                if (!net.IsHost)
                {
                    if (kind != Request || id <= 0) return;
                    queuedRequest = id;
                    return;
                }
                if (id != active.Id) return;
                switch (kind)
                {
                    case Declined:
                        CoopIncidentTimeline.Forget(sender);
                        guest.Status = "log sharing disabled by guest";
                        break;
                    case Unavailable:
                        guest.Status = "guest could not capture diagnostics";
                        break;
                    case Snapshot:
                        reader.ReadValueSafe(out int length);
                        if (length <= 0 || length > MaxPackedBytes) throw new InvalidDataException("snapshot size out of bounds");
                        byte[] packed = new byte[length];
                        reader.ReadBytesSafe(ref packed, length);
                        using (var input = new BinaryReader(new MemoryStream(Gzip.Decompress(packed, MaxUnpackedBytes)), Encoding.UTF8))
                        {
                            string snapshot = input.ReadString();
                            string pluginLog = input.ReadString();
                            string unityLog = input.ReadString();
                            if (Encoding.UTF8.GetByteCount(snapshot) > GuestSnapshotBytes ||
                                Encoding.UTF8.GetByteCount(pluginLog) > GuestLogBytes || Encoding.UTF8.GetByteCount(unityLog) > GuestLogBytes ||
                                input.BaseStream.Position != input.BaseStream.Length)
                                throw new InvalidDataException("snapshot sections out of bounds");
                            guest.Snapshot = snapshot;
                            guest.PluginLog = pluginLog;
                            guest.UnityLog = unityLog;
                        }
                        guest.Status = "received";
                        log.LogInfo("[guest " + sender + " F9 #" + id + "] " + guest.Name + "\n" + guest.Snapshot);
                        break;
                    default:
                        guest.Status = "invalid diagnostic reply";
                        break;
                }
            }
            catch (Exception ex)
            {
                if (guest != null) guest.Status = "invalid diagnostic reply";
                log.LogWarning("Could not read a session diagnostic message: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static string LimitUtf8(string text, int maxBytes, bool keepTail)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text ?? string.Empty);
            if (bytes.Length <= maxBytes) return text ?? string.Empty;
            if (keepTail)
            {
                int start = bytes.Length - maxBytes;
                while ((bytes[start] & 0xc0) == 0x80) start++;
                return Encoding.UTF8.GetString(bytes, start, bytes.Length - start);
            }
            int end = maxBytes;
            while ((bytes[end] & 0xc0) == 0x80) end--;
            return Encoding.UTF8.GetString(bytes, 0, end);
        }
    }
}

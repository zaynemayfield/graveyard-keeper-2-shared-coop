using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Streams the client's plugin log to the host over the session that is already open, so the
    /// host's own log file contains both sides of a test. Without this, reading the guest's
    /// diagnostics means a manual file transfer out of the VM for every single change.
    ///
    /// Keep the guest's recent lines while its co-op handshake is in progress.
    /// </summary>
    internal static class CoopLogRelay
    {
        internal const string LogMessage = "GK2Coop.Log.v1";

        // Bound per-second traffic while letting a guest catch up after a busy join or cutscene.
        private const int MaxBatchBytes = 3600;
        private const int MaxBatchLines = 24;
        private const int MaxQueuedLines = 600;
        private const int MaxLineBytes = 480;

        private static ManualLogSource log;
        private static readonly Queue<string> pending = new Queue<string>();
        private static float nextSendWarning;
        private static int droppedLines;
        private static bool subscribed;

        internal static bool Enabled { get; set; }

        internal static void Init(ManualLogSource source)
        {
            log = source;
            if (subscribed || source == null)
            {
                return;
            }
            source.LogEvent += OnLogEvent;
            subscribed = true;
        }

        internal static void Shutdown()
        {
            if (subscribed && log != null)
            {
                log.LogEvent -= OnLogEvent;
                subscribed = false;
            }
            ResetSession();
        }

        internal static void ResetSession()
        {
            lock (pending)
            {
                pending.Clear();
                droppedLines = 0;
            }
            nextSendWarning = 0f;
        }

        private static void OnLogEvent(object sender, LogEventArgs args)
        {
            if (!Enabled || args == null || args.Data == null)
            {
                return;
            }
            var net = NetworkManager.Singleton;
            if (net?.IsClient != true || net.IsHost)
            {
                return;
            }
            string line = DateTime.UtcNow.ToString("HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + " " +
                args.Level + ": " + args.Data.ToString().Replace("\r\n", " | ").Replace('\n', ' ').Replace('\r', ' ');
            if (Encoding.UTF8.GetByteCount(line) > MaxLineBytes)
                line = CoopSessionDiagnostics.LimitUtf8(line, MaxLineBytes - 3, keepTail: false) + "…";
            lock (pending)
            {
                if (pending.Count >= MaxQueuedLines)
                {
                    pending.Dequeue();
                    droppedLines++;
                }
                pending.Enqueue(line);
            }
        }

        /// <summary>Driven from the plugin's one-second poll.</summary>
        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net == null || net.IsHost || !net.IsConnectedClient || !CoopSession.Welcomed ||
                net.CustomMessagingManager == null)
            {
                return;
            }

            try
            {
                List<string> batch;
                lock (pending)
                {
                    if (pending.Count == 0) return;
                    batch = new List<string>(MaxBatchLines);
                    int bytes = sizeof(int);
                    if (droppedLines > 0)
                    {
                        string notice = "Warning: " + droppedLines + " relayed log lines were dropped (queue full).";
                        batch.Add(notice);
                        bytes += Encoding.UTF8.GetByteCount(notice) + sizeof(int);
                        droppedLines = 0;
                    }
                    while (pending.Count > 0 && batch.Count < MaxBatchLines)
                    {
                        int cost = Encoding.UTF8.GetByteCount(pending.Peek()) + sizeof(int);
                        if (bytes + cost > MaxBatchBytes) break;
                        batch.Add(pending.Dequeue());
                        bytes += cost;
                    }
                }

                using (var writer = new FastBufferWriter(MaxBatchBytes, Allocator.Temp))
                {
                    writer.WriteValueSafe(batch.Count);
                    foreach (string line in batch)
                    {
                        writer.WriteValueSafe(new FixedString512Bytes(line));
                    }
                    net.CustomMessagingManager.SendNamedMessage(
                        LogMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                }
            }
            catch (Exception ex)
            {
                if (Time.unscaledTime >= nextSendWarning)
                {
                    nextSendWarning = Time.unscaledTime + 10f;
                    log.LogWarning("Could not relay a guest log batch: " + Plugin.Unwrap(ex).Message);
                }
            }
        }

        /// <summary>Host side: write the client's lines into this machine's log.</summary>
        internal static void Receive(ulong senderClientId, FastBufferReader reader)
        {
            if (NetworkManager.Singleton == null || !NetworkManager.Singleton.IsHost)
            {
                return;
            }
            try
            {
                int count;
                reader.ReadValueSafe(out count);
                if (count <= 0 || count > MaxBatchLines)
                {
                    return;
                }
                for (int index = 0; index < count; index++)
                {
                    FixedString512Bytes line;
                    reader.ReadValueSafe(out line);
                    log.LogInfo("[guest " + senderClientId + "] " + line);
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not read relayed guest log lines: " + Plugin.Unwrap(ex).Message);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using BepInEx;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    // Read the existing owners and queues. Recovery never completes a quest or refunds items.
    internal static class CoopRecovery
    {
        internal static string LastReport { get; private set; }
        internal static string LastError { get; private set; }
        private static float refreshAt;
        private static string[] lines = Array.Empty<string>();
        private static Dictionary<string, float> waitStarts = new Dictionary<string, float>();
        internal static void Reset() { lines = Array.Empty<string>(); refreshAt = 0; waitStarts.Clear(); }
        internal static void Tick()
        {
            if (NetworkManager.Singleton?.IsHost == true && NetworkManager.Singleton.IsListening)
                lines = StatusLines();
        }
        internal static string Name(ulong id) => CoopSession.NameFor(id).Replace("<", "").Replace(">", "").Replace('\n', ' ').Replace('\r', ' ');
        private static string Elapsed(Dictionary<string, float> current, string key, string label)
        {
            float now = Time.unscaledTime;
            if (!waitStarts.TryGetValue(key, out float start)) start = now;
            current[key] = start;
            return L.F("{0} ({1} s)", label, Mathf.FloorToInt(Mathf.Max(0f, now - start)));
        }
        internal static string[] StatusLines()
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true) return Array.Empty<string>();
            var result = new List<string>();
            var waits = new Dictionary<string, float>();
            string Names(string operation, IEnumerable<ulong> ids) => string.Join(", ", ids.Select(id => Elapsed(waits, operation + id, Name(id))));
            string owners = CoopSceneShare.SceneControllers();
            result.Add(string.IsNullOrEmpty(owners) ? L.T("No shared scene") : L.F("Scene controller: {0}", owners));
            string copying = CoopSaveBootstrap.OutboundStatus();
            if (!string.IsNullOrEmpty(copying)) result.Add(Elapsed(waits, "world" + CoopSaveBootstrap.CopyingPlayer, copying));
            ulong[] queue = CoopSaveBootstrap.QueuedPlayers();
            foreach (ulong id in net.ConnectedClientsIds)
            {
                int position = Array.IndexOf(queue, id) + 1;
                string status = id == net.LocalClientId || CoopPartyTools.HasPresence(id) ? L.T("Connected")
                    : Elapsed(waits, "join" + id, position > 0 ? L.F("Queue position {0}", position) : L.T("Joining or loading"));
                result.Add(L.F("{0}: {1}", Name(id), status));
            }
            string transfers = Names("transfer", CoopTransfers.WaitingPlayers());
            string battle = Names("battle", CoopPartyCombat.WaitingPlayers());
            string sleepers = Names("sleep", CoopSleepSync.WaitingPlayers(false));
            string energy = Names("energy", CoopSleepSync.WaitingPlayers(true));
            if (transfers.Length > 0) result.Add(L.F("Waiting for item receipts: {0}", transfers));
            if (battle.Length > 0) result.Add(L.F("Waiting for battle entry: {0}", battle));
            if (sleepers.Length > 0) result.Add(L.F("Waiting for sleep: {0}", sleepers));
            else if (energy.Length > 0) result.Add(L.F("Waiting for energy: {0}", energy));
            if (owners.Length == 0 && waits.Count == 0) result.Add(L.T("No pending operations"));
            waitStarts = waits;
            return result.ToArray();
        }
        internal static void Draw(GameUiPanel panel)
        {
            if (Time.unscaledTime >= refreshAt) { refreshAt = Time.unscaledTime + 1f; lines = StatusLines(); }
            foreach (string line in lines) panel.Label(line);
            if (CoopSceneShare.CanReleaseView && panel.Button(L.T("Release my scene view"))) CoopSceneShare.ReleaseView();
            if (panel.Button(L.T("Unstuck: return home"))) CoopPartyTools.Unstuck();
            if (panel.Button(L.T("Export diagnostics"))) Export();
            DrawExportResult(panel);
        }
        internal static void DrawExportResult(GameUiPanel panel)
        {
            if (LastReport != null)
            {
                panel.Label(L.F("Diagnostics saved: {0}", LastReport), GameUi.TextKind.Hint);
                if (panel.Button(L.T("Open diagnostics folder")))
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = DiagnosticsFolder,
                            UseShellExecute = true,
                        })?.Dispose();
                    }
                    catch (Exception ex) { CoopStatus.Announce(L.F("Could not open the diagnostics folder: {0}", Plugin.Unwrap(ex).Message), true); }
                }
                if (panel.Button(L.T("Copy report path")))
                {
                    GUIUtility.systemCopyBuffer = LastReport;
                    CoopStatus.Announce(L.T("Report path copied."));
                }
            }
            if (LastError != null) panel.Label(L.F("Could not export diagnostics: {0}", LastError), GameUi.TextKind.Hint);
        }
        internal static string Export() => WriteReport(null);

        internal static string DescribeSession()
        {
            return "UTC: " + DateTime.UtcNow.ToString("O") + "\nMod: " + Plugin.Version + "\nProtocol: " + CoopSession.ProtocolVersion +
                "\nStatus: " + CoopStatus.Phase + " " + CoopStatus.Detail + "\n" + string.Join("\n", StatusLines()) + "\n";
        }

        internal static string WriteReport(CoopSessionDiagnostics.Collection collection)
        {
            string temporary = null;
            try
            {
                LastError = null;
                string snapshot = collection?.HostSnapshot ?? (DescribeSession() + Plugin.Instance.CaptureDiagnosticReport());
                string folder = DiagnosticsFolder;
                Directory.CreateDirectory(folder);
                string destination = Path.Combine(folder, "GK2Coop-" + Plugin.Version + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".zip");
                temporary = destination + ".tmp";
                using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
                {
                    Add(zip, "session.txt", collection == null ? snapshot : snapshot + "\n\n" + collection.Describe() + "\n");
                    Add(zip, "BepInEx-recent.log", collection?.HostPluginLog ?? Tail(PluginLogPath));
                    Add(zip, "Unity-recent.log", collection?.HostUnityLog ?? Tail(Application.consoleLogPath));
                    if (collection != null)
                    {
                        Add(zip, "timeline.txt", CoopIncidentTimeline.BuildReport(collection.Utc));
                        foreach (var cached in CoopIncidentTimeline.CachedReports(collection))
                            Add(zip, "guests/guest-" + cached.Id + "/last-known.txt", cached.Report);
                        foreach (var guest in collection.Guests)
                        {
                            if (guest.Value.Snapshot == null) continue;
                            string folderName = "guests/guest-" + guest.Key + "/";
                            Add(zip, folderName + "session.txt", "Player: " + guest.Value.Name + "\n" + guest.Value.Snapshot);
                            Add(zip, folderName + "BepInEx-recent.log", guest.Value.PluginLog);
                            Add(zip, folderName + "Unity-recent.log", guest.Value.UnityLog);
                        }
                    }
                }
                File.Move(temporary, destination);
                LastReport = destination;
                CoopStatus.Announce(L.F("Diagnostics saved: {0}", destination), false, 8f);
                return destination;
            }
            catch (Exception ex)
            {
                LastError = Plugin.Unwrap(ex).Message;
                try { if (temporary != null && File.Exists(temporary)) File.Delete(temporary); } catch { }
                CoopStatus.Announce(L.F("Could not export diagnostics: {0}", LastError), true, 8f);
                return null;
            }
        }
        private static void Add(ZipArchive zip, string name, string content)
        {
            using (var writer = new StreamWriter(zip.CreateEntry(name, System.IO.Compression.CompressionLevel.Fastest).Open(), new UTF8Encoding(false))) writer.Write(content);
        }
        internal static string PluginLogPath => Path.Combine(Path.GetDirectoryName(Paths.ConfigPath), "LogOutput.log");
        private static string DiagnosticsFolder => Path.Combine(Path.GetDirectoryName(Paths.ConfigPath), "GK2Coop-Diagnostics");

        internal static string Tail(string path, int maxBytes = 256 * 1024)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return "Log not available.";
                using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new BinaryReader(input))
                {
                    long end = input.Length;
                    bool truncated = end > maxBytes;
                    input.Position = Math.Max(0, end - maxBytes);
                    byte[] tail = reader.ReadBytes((int)(end - input.Position));
                    int start = truncated ? Array.IndexOf(tail, (byte)'\n') + 1 : 0;
                    return Encoding.UTF8.GetString(tail, start, tail.Length - start).TrimStart('\uFEFF');
                }
            }
            catch (Exception ex) { return "Log unavailable: " + Plugin.Unwrap(ex).Message; }
        }
    }
}

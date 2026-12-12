using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Local owner controls. The child remains the authority for saves and shutdown.</summary>
    internal static class CoopDedicatedLauncher
    {
        internal sealed class Settings
        {
            internal string Slot, Port, Bind, Autosave, BackupInterval, BackupRetention;
            internal bool PauseWhenEmpty;
        }

        internal sealed class Status
        {
            internal string State, Instance, Slot, Endpoint, Detail;
            internal bool Active, CanCommand;
        }

        internal static string Root => Path.Combine(CoopSaveBootstrap.TestSaveFolder ?? Application.persistentDataPath,
            "GK2Coop", "dedicated");
        internal static string ConfigPath => Path.Combine(Root, "GK2Server.cfg");
        internal static string WorldPath(string slot) => Path.Combine(Root, "worlds", slot);
        internal static bool Supported => Application.platform == RuntimePlatform.WindowsPlayer;

        internal static Settings ReadSettings()
        {
            var config = new ConfigFile(ConfigPath, false) { SaveOnConfigSet = false };
            string Read(string key, string fallback) => config.Bind("Server", key, fallback).Value;
            return new Settings
            {
                Slot = Read("SaveSlot", ""),
                Port = Read("Port", "8889"),
                Bind = Read("ListenAddress", "0.0.0.0"),
                Autosave = Read("AutosaveSeconds", "300"),
                BackupInterval = Read("BackupSeconds", "1800"),
                BackupRetention = Read("BackupRetention", "12"),
                PauseWhenEmpty = Read("PauseWhenEmpty", "true") != "false"
            };
        }

        internal static bool HasCopy(string slot) => CoopSaveBootstrap.IsHostSaveName(slot) &&
            File.Exists(Path.Combine(WorldPath(slot), slot + ".dat")) &&
            File.Exists(Path.Combine(WorldPath(slot), slot + ".info"));

        internal static void PrepareCopy(string slot)
        {
            if (!CoopSaveBootstrap.IsHostSaveName(slot)) throw new InvalidOperationException(L.T("Choose a saved game first."));
            if (HasCopy(slot)) return;
            string target = WorldPath(slot);
            if (Directory.Exists(target)) throw new IOException(L.T("The server copy is incomplete."));
            string stage = target + ".import-" + Guid.NewGuid().ToString("N");
            Directory.CreateDirectory(stage);
            try
            {
                string source = SaveSystem.SaveFolder;
                Copy(source, stage, slot + ".dat", required: true);
                Copy(source, stage, slot + ".info", required: true);
                foreach (string extension in new[] { ".txt", ".stack-limits.txt", ".regrowth.tsv" })
                    Copy(CoopWorldSettings.SaveFolder, stage, "GK2Coop/world-rules/" + slot + extension);
                string profiles = CoopSaveBootstrap.SessionSaveFolder ?? Paths.ConfigPath;
                string relative = "GK2Coop/players/" + slot;
                string profileFolder = Path.Combine(profiles, relative);
                if (Directory.Exists(profileFolder))
                    foreach (string file in Directory.EnumerateFiles(profileFolder))
                        if (Regex.IsMatch(Path.GetFileName(file), @"\A[0-9a-f]{32}\.(dat|txt)\z"))
                            Copy(profiles, stage, relative + "/" + Path.GetFileName(file));
                Directory.Move(stage, target);
            }
            finally { if (Directory.Exists(stage)) Directory.Delete(stage, recursive: true); }
        }

        private static void Copy(string source, string target, string relative, bool required = false)
        {
            string from = Path.Combine(source, relative);
            if (!required && !File.Exists(from)) return;
            string to = Path.Combine(target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            File.Copy(from, to);
        }

        internal static void Start(Settings settings)
        {
            Directory.CreateDirectory(Root);
            using (new FileStream(ConfigPath + ".menu-lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            {
                if (ReadStatus().Active) throw new InvalidOperationException(L.T("The server is already running."));
                if (!TryNumber(settings.Port, 1, ushort.MaxValue, out int port))
                    throw new ArgumentException(L.T("Enter a port from 1 to 65535."));
                if (!TryNumber(settings.Autosave, 0, int.MaxValue, out int autosave) ||
                    !TryNumber(settings.BackupInterval, 0, int.MaxValue, out int backup) ||
                    !TryNumber(settings.BackupRetention, 1, 100, out int keep))
                    throw new ArgumentException(L.T("Enter valid save and backup settings."));
                string address = settings.Bind.Trim();
                if (address.Length == 0) address = "0.0.0.0";
                if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                    throw new ArgumentException(L.T("Enter a local IPv4 address."));
                if (File.Exists(ConfigPath + ".restoring")) throw new IOException(L.T("Complete the backup restore before starting the server."));
                PrepareCopy(settings.Slot);
                string directory = CoopDedicatedRuntime.Prepare(Path.GetDirectoryName(Application.dataPath),
                    Path.GetFileName(Application.dataPath), Root);
                string executable = Path.Combine(directory, "GraveyardKeeper2.exe");
                if (!File.Exists(executable)) throw new FileNotFoundException("GraveyardKeeper2.exe", executable);
                string config = FormattableString.Invariant(
                    $"[Server]\nSaveSlot = {settings.Slot}\nDataDirectory = worlds/{settings.Slot}\nListenAddress = {ip}\nPort = {port}\nPauseWhenEmpty = {settings.PauseWhenEmpty.ToString().ToLowerInvariant()}\nAutosaveSeconds = {autosave}\nBackupSeconds = {backup}\nBackupRetention = {keep}\n");
                using (new FileStream(ConfigPath + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                {
                    CoopWorldSettings.WriteAtomic(ConfigPath, config);
                    File.Delete(ConfigPath + ".status");
                }
                var start = new ProcessStartInfo(executable,
                    $"-batchmode -nographics -gk2-server \"{ConfigPath}\" -logFile \"{ConfigPath}.unity.log\"")
                {
                    WorkingDirectory = directory,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                foreach (string key in start.EnvironmentVariables.Keys.Cast<string>().ToArray())
                    if (key.StartsWith("DOORSTOP_", StringComparison.OrdinalIgnoreCase) ||
                        key.StartsWith("GK2COOP_TEST_", StringComparison.OrdinalIgnoreCase))
                        start.EnvironmentVariables.Remove(key);
                using (var child = Process.Start(start))
                {
                    if (child == null) throw new IOException(L.T("Could not start the dedicated server."));
                    CoopWorldSettings.WriteAtomic(ConfigPath + ".launch",
                        FormattableString.Invariant($"{child.Id}\n{child.StartTime.ToUniversalTime().Ticks}"));
                }
            }
        }

        private static bool TryNumber(string input, int min, int max, out int value) =>
            int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= min && value <= max;

        private static string[] ReadLines(string path)
        {
            if (!File.Exists(path)) return Array.Empty<string>();
            using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var reader = new StreamReader(file))
                return reader.ReadToEnd().Replace("\r", "").Split('\n');
        }

        private static bool IsRunning(int pid, long started)
        {
            try
            {
                using (var child = Process.GetProcessById(pid))
                    return !child.HasExited && child.ProcessName == "GraveyardKeeper2" &&
                        child.StartTime.ToUniversalTime().Ticks == started;
            }
            catch (ArgumentException) { return false; }
            catch (InvalidOperationException) { return false; }
        }

        private static bool IsLocked()
        {
            string path = ConfigPath + ".lock";
            if (!File.Exists(path)) return false;
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None)) return false;
            }
            catch (IOException) { return File.Exists(path); }
        }

        internal static Status ReadStatus()
        {
            var launch = ReadLines(ConfigPath + ".launch");
            bool launched = launch.Length == 2 && int.TryParse(launch[0], out int pid) &&
                long.TryParse(launch[1], out long started) && IsRunning(pid, started);
            bool locked = IsLocked();
            var rows = ReadLines(ConfigPath + ".status");
            if (rows.Length >= 5 && Guid.TryParseExact(rows[1], "N", out _))
            {
                string state = rows[0];
                bool active = launched || locked;
                return new Status
                {
                    State = active || state == "stopped" || state == "failed" ? state : "offline",
                    Instance = rows[1], Slot = rows[2], Endpoint = rows[4],
                    Detail = rows.Length > 5 ? rows[5] : null,
                    Active = active, CanCommand = locked && (state == "ready" || state == "saving" || state == "saved")
                };
            }
            return new Status { State = locked || launched ? "loading" : launch.Length != 0 ? "failed" : "offline", Active = locked || launched };
        }

        internal static void Command(string action, string operatorRequest = null)
        {
            Status status = ReadStatus();
            if (!status.CanCommand) throw new InvalidOperationException(L.T("Wait until the server is ready."));
            string file = ConfigPath + (operatorRequest == null ? ".command" : ".operator-command");
            string body = status.Instance + (operatorRequest == null ? " " + action : "|" + operatorRequest);
            if (File.Exists(file)) throw new IOException(L.T("Wait for the previous request to finish."));
            string temporary = file + "." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(temporary, body);
                File.Move(temporary, file);
            }
            finally { File.Delete(temporary); }
        }

        internal static IEnumerable<(string Id, string Label, CoopServerOperators.Permission Access)> Operators()
        {
            foreach (string line in ReadLines(ConfigPath + ".operators").Skip(1))
            {
                var fields = line.Split('|');
                if (fields.Length == 3 && Guid.TryParseExact(fields[0], "N", out _))
                    yield return (fields[0], fields[1], CoopServerOperators.Permission.Standard);
                else if (fields.Length == 4 && Guid.TryParseExact(fields[0], "N", out _) &&
                    byte.TryParse(fields[3], out byte access))
                    yield return (fields[0], fields[1], (CoopServerOperators.Permission)access);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using BepInEx.Configuration;
using BepInEx.Logging;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Unattended startup and local administration of the retail game's host.</summary>
    internal static class CoopDedicatedHost
    {
        private const string ConfigArgument = "-gk2-server";
        private static ManualLogSource log;
        private static string configPath, slot, pendingCommand;
        private static int autosaveSeconds;
        private static bool pauseWhenEmpty, loadStarted, ready;
        private static bool saveAfterRest;
        private static bool backupRequested;
        private static bool closingKeeperWindow;
        private static float startupDeadline, nextSave, nextCommandRetry;
        private static FileStream configLock, saveLock;
        private static readonly Dictionary<CoopWorldSettings.Option, int> overrides =
            new Dictionary<CoopWorldSettings.Option, int>();
        private static string stackLimits;
        private static readonly string instance = Guid.NewGuid().ToString("N");
        private static readonly HashSet<ulong> operatorSaveRequests = new HashSet<ulong>();
        internal static string InstanceId => instance;
        internal static ulong PinnedOptions => overrides.Keys.Aggregate(0UL, (mask, option) => mask | (1UL << (int)option));
        internal static HashSet<string> PinnedItems { get; } = new HashSet<string>(StringComparer.Ordinal);

        internal static bool Enabled { get; private set; }
        internal static bool Idle { get; private set; }
        internal static string DataDirectory { get; private set; }
        internal static string ListenAddress { get; private set; }
        internal static ushort Port { get; private set; }

        internal static bool Init(ManualLogSource source)
        {
            var args = Environment.GetCommandLineArgs();
            int index = Array.IndexOf(args, ConfigArgument);
            if (index < 0) return true;
            Enabled = true;
            log = source;
            try
            {
                if (index + 1 >= args.Length) throw new ArgumentException("Specify a config file after " + ConfigArgument + ".");
                configPath = Path.GetFullPath(args[index + 1]);
                if (!File.Exists(configPath)) throw new FileNotFoundException("Server config was not found.", configPath);
                configLock = Lock(configPath + ".lock");
                if (File.Exists(configPath + ".restoring"))
                    throw new InvalidOperationException("A backup restore was interrupted. Complete the restore before starting the server.");
                var config = new ConfigFile(configPath, false) { SaveOnConfigSet = false };
                slot = config.Bind("Server", "SaveSlot", "").Value.Trim();
                if (!CoopSaveBootstrap.IsHostSaveName(slot)) throw new ArgumentException("Set SaveSlot to an existing host slot such as Steam_1.");
                string bind = config.Bind("Server", "ListenAddress", "0.0.0.0").Value.Trim();
                if (!IPAddress.TryParse(bind, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork)
                    throw new ArgumentException("Server ListenAddress must be a local IPv4 address.");
                ListenAddress = ip.ToString();
                Port = (ushort)ReadServerNumber(config, "Port", 8889, 1, ushort.MaxValue);
                string folder = config.Bind("Server", "DataDirectory", "").Value.Trim();
                if (folder.Length != 0)
                {
                    DataDirectory = Path.GetFullPath(Path.IsPathRooted(folder) ? folder :
                        Path.Combine(Path.GetDirectoryName(configPath), folder));
                    if (!Directory.Exists(DataDirectory)) throw new DirectoryNotFoundException("Server data directory was not found.");
                }
                autosaveSeconds = ReadServerNumber(config, "AutosaveSeconds", 300, 0, int.MaxValue);
                int backupSeconds = ReadServerNumber(config, "BackupSeconds", 1800, 0, int.MaxValue);
                int backupRetention = ReadServerNumber(config, "BackupRetention", 12, 1, 100);
                CoopServerBackups.Init(configPath + ".backups", slot, backupSeconds, backupRetention, source);
                string pause = config.Bind("Server", "PauseWhenEmpty", "true").Value.Trim();
                if (!bool.TryParse(pause, out pauseWhenEmpty))
                    throw new ArgumentException("[Server] PauseWhenEmpty must be true or false.");
                foreach (CoopWorldSettings.Option option in Enum.GetValues(typeof(CoopWorldSettings.Option)))
                {
                    if (option == CoopWorldSettings.Option.HostRest) continue;
                    string text = config.Bind("World", option.ToString(), "").Value.Trim();
                    if (text.Length == 0) continue;
                    if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int number) ||
                        !CoopWorldSettings.IsValidValue(option, number))
                        throw new ArgumentException("Invalid value for [World] " + option + ": " + text);
                    overrides.Add(option, number);
                }
                stackLimits = config.Bind("World", "StackLimits", "").Value.Trim();
                CoopServerOperators.Init(configPath, source);
                Application.quitting += ReleaseLocks;
                startupDeadline = Time.realtimeSinceStartup + 180f;
                WriteStatus("loading");
                log.LogInfo("GK2 server loading save slot " + slot + ".");
                return true;
            }
            catch (Exception ex)
            {
                Fail(ex);
                return false;
            }
        }

        private static FileStream Lock(string path) =>
            new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        private static int ReadServerNumber(ConfigFile config, string key, int fallback, int min, int max)
        {
            // BepInEx falls back on malformed typed values. An unattended server must report those
            // errors instead of silently using a different port or save interval.
            string text = config.Bind("Server", key, fallback.ToString(CultureInfo.InvariantCulture)).Value.Trim();
            if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value) ||
                value < min || value > max)
                throw new ArgumentException("[Server] " + key + " must be an integer from " + min + " to " + max + ".");
            return value;
        }

        internal static void LoadSelectedSave()
        {
            if (loadStarted || MainGame.Instance?.gameState != MainGame.GameState.MainMenu ||
                LazyUI.GetWindow<UIMainMenuWindow>()?.isActiveAndEnabled != true) return;
            try
            {
                string folder = SaveSystem.SaveFolder;
                if (DataDirectory != null && !string.Equals(Path.GetFullPath(folder).TrimEnd('\\', '/'),
                    DataDirectory.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The game did not switch to the configured server data directory.");
                if (!File.Exists(Path.Combine(folder, slot + ".dat")) || !File.Exists(Path.Combine(folder, slot + ".info")))
                    throw new FileNotFoundException("Both save files for slot " + slot + " must exist in " + folder + ".");
                try { saveLock = Lock(Path.Combine(folder, "." + slot + ".gk2server.lock")); }
                catch (IOException ex)
                {
                    throw new IOException("Could not lock save slot " + slot + ". Check whether another server is using it. " + ex.Message, ex);
                }
                var selected = SaveSystem.SaveSlotDataList.FirstOrDefault(s => s?.slotName == slot);
                if (selected == null || selected.IsDemoSlotDeleted || !SaveSystem.CanLoadSaveSlot(selected))
                    throw new InvalidOperationException("The game cannot load slot " + slot + ".");
                loadStarted = true;
                CoopMenu.LoadWorldFromMenu(selected, null, Fail);
            }
            catch (Exception ex) { Fail(ex); }
        }

        internal static void PrepareWorld()
        {
            if (!loadStarted || MainGame.Instance?.SaveSlotData?.slotName != slot)
                throw new InvalidOperationException("The selected server slot was not loaded.");
            // A pre-spawn tutorial save reloads at the map origin and gives every new
            // guest the same invisible character. The native prison opening normally
            // moves the player away from the origin before the world can be played.
            var player = MainGame.PlayerData;
            float distanceFromOrigin = player.position.Value.sqrMagnitude;
            bool beforePrisonSpawn = distanceFromOrigin < 0.25f &&
                (string.IsNullOrEmpty(player.currentGameSceneId) || player.currentGameSceneId == "RuinedTemple") &&
                !MainGame.Instance.GameSave.questSystemData.questCollection.quests.Any(
                    quest => quest.id == "1_intro_prison_start" && quest.status == QuestStatus.Completed);
            if (beforePrisonSpawn)
                throw new InvalidOperationException("This save was made before the player spawned in the prison. " +
                    "Start a new game, finish the prison opening dialogue, save, and select that save for the server.");
            CoopInventoryRules.ApplyServerStackLimits(stackLimits, validateOnly: true);
            CoopWorldSettings.ApplyServerOverrides(overrides);
            CoopInventoryRules.ApplyServerStackLimits(stackLimits, validateOnly: false);
            if (stackLimits.Length != 0)
                foreach (string entry in stackLimits.Split(';'))
                    PinnedItems.Add(entry.Split('=')[0].Trim());
        }

        internal static void MarkReady()
        {
            ready = true;
            nextSave = Time.realtimeSinceStartup + autosaveSeconds;
            WriteStatus("ready");
            log.LogInfo("GK2 server ready on " + ListenAddress + ":" + Port + ". Save slot: " + slot +
                ". Game " + Application.version + ", Shared Co-op " + Plugin.Version + ".");
        }

        internal static void Tick()
        {
            if (!Enabled || configLock == null) return;
            try
            {
                float now = Time.realtimeSinceStartup;
                if (!ready)
                {
                    if (now >= startupDeadline) throw new TimeoutException("The server did not finish loading within three minutes.");
                    return;
                }
                if (NetworkManager.Singleton?.IsHost != true || !NetworkManager.Singleton.IsListening)
                    throw new InvalidOperationException("The server listener stopped.");
                bool wantIdle = pauseWhenEmpty && CoopSession.PlayingIds.Length == 0;
                if (wantIdle != Idle)
                {
                    Idle = wantIdle;
                    MainGame.UpdateManager.SetTimeSpeedMultiplier(Idle ? 0f : 1f);
                    log.LogInfo(Idle ? "GK2 server paused the empty world." : "GK2 server resumed the world.");
                }

                DismissKeeperWindows();
                CoopServerOperators.Tick();
                ReadCommand();
                if (pendingCommand != null)
                {
                    if (now >= nextCommandRetry)
                    {
                        nextCommandRetry = now + 5f;
                        if (TrySave())
                        {
                            bool stop = pendingCommand == "stop";
                            pendingCommand = null;
                            nextSave = now + autosaveSeconds;
                            WriteStatus(stop ? "stopped" : "saved", CoopServerBackups.LastError);
                            if (stop) Application.Quit();
                        }
                    }
                    return;
                }
                if ((saveAfterRest || autosaveSeconds > 0) && now >= nextSave)
                    nextSave = now + (TrySave() ? autosaveSeconds : 10f);
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void DismissKeeperWindows()
        {
            // These windows explain the game to the local keeper. On a dedicated server
            // there is nobody to dismiss them, and the leftover UI lock can suspend work.
            var tutorial = LazyUI.GetWindow<UITutorialWindow>();
            var character = LazyUI.GetWindow<CharacterWindow>();
            if (tutorial?.IsShown == true)
            {
                closingKeeperWindow = true;
                tutorial.Close();
            }
            if (character?.IsShown == true)
            {
                closingKeeperWindow = true;
                character.Close();
            }
            var keeper = MainGame.PlayerController;
            if (!closingKeeperWindow || keeper == null || LazyWindowsStackController.HasAnyModalWindowOpened) return;
            closingKeeperWindow = false;
            if (!keeper.IsControlEnabledByType(TakenControlType.ByUI))
                keeper.SetControlTakenType(TakenControlType.ByUI, true);
        }

        internal static void RequestRestSave()
        {
            saveAfterRest = true;
            nextSave = Time.realtimeSinceStartup;
        }

        internal static bool QueueOperatorSave(ulong sender)
        {
            if (!ready || pendingCommand == "stop") return false;
            if (pendingCommand == null) QueueCommand("save");
            operatorSaveRequests.Add(sender);
            return true;
        }

        internal static void ForgetOperatorSave(ulong sender) => operatorSaveRequests.Remove(sender);

        internal static bool QueueOperatorStop()
        {
            if (!ready || pendingCommand == "stop") return false;
            QueueCommand("stop");
            return true;
        }

        private static bool TrySave()
        {
            if (CoopSceneShare.ServerStoryActive || CoopQuestRecovery.Pending || CoopSleepSync.Resting || !CoopSaveBootstrap.SaveUnattendedWorld()) return false;
            saveAfterRest = false;
            CoopServerBackups.AfterSave(SaveSystem.SaveFolder, CoopWorldSettings.SaveFolder,
                CoopSaveBootstrap.SessionSaveFolder ?? BepInEx.Paths.ConfigPath, backupRequested);
            backupRequested = false;
            foreach (ulong id in operatorSaveRequests) CoopServerOperators.Saved(id);
            operatorSaveRequests.Clear();
            return true;
        }

        private static void ReadCommand()
        {
            string commandPath = configPath + ".command";
            if (!File.Exists(commandPath)) return;
            string[] command = File.ReadAllText(commandPath).Trim().Split(' ');
            File.Delete(commandPath);
            if (command.Length != 2 || command[0] != instance ||
                (command[1] != "save" && command[1] != "stop" && command[1] != "backup")) return;
            if (command[1] == "backup") backupRequested = true;
            if (pendingCommand == "stop") return;
            QueueCommand(command[1] == "stop" ? "stop" : "save");
        }

        private static void QueueCommand(string command)
        {
            pendingCommand = command;
            nextCommandRetry = 0;
            WriteStatus(pendingCommand == "stop" ? "stopping" : "saving");
        }

        private static void WriteStatus(string state, string detail = null)
        {
            CoopWorldSettings.WriteAtomic(configPath + ".status", state + "\n" + instance + "\n" + slot + "\n" +
                System.Diagnostics.Process.GetCurrentProcess().Id + "\n" + ListenAddress + ":" + Port + "\n" +
                (detail?.Replace('\r', ' ').Replace('\n', ' ') ?? "") + "\n");
        }

        internal static void Fail(Exception error)
        {
            string detail = Plugin.Unwrap(error).Message;
            log.LogError("GK2 server: " + detail);
            if (configLock != null)
            {
                try { WriteStatus("failed", detail); }
                catch (Exception ex) { log.LogWarning("Could not write server status: " + ex.Message); }
            }
            ReleaseLocks();
            Application.Quit(1);
        }

        private static void ReleaseLocks()
        {
            saveLock?.Dispose();
            saveLock = null;
            configLock?.Dispose();
            configLock = null;
        }
    }
}

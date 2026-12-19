using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    // Shared rest ends at full energy; each player can leave their bed.
    internal static class CoopSleepSync
    {
        internal const string SleepMessage = "GK2Coop.Sleep.v3";
        internal const string NightMessage = "GK2Coop.Night.v3";
        internal const string StatusMessage = "GK2Coop.SleepStatus.v1";
        internal static bool Enabled { get; set; } = true;
        internal static ConfigEntry<string> HostNightRule { get; set; }
        private static readonly Dictionary<ulong, bool> clientsAsleep = new Dictionary<ulong, bool>();
        private static ManualLogSource log;
        private static bool reportedAsleep, hostReportedAsleep, fastNight, settingSpeed, finishing;
        private static readonly Dictionary<ulong, bool> clientsFull = new Dictionary<ulong, bool>();
        private static bool reportedFull, forceRequested, hostRuleSuspended;
        private enum RestPhase : byte { Waiting, Resting, Completed, PutToBed }
        private static byte statusAsleep, statusTotal;
        private static bool statusResting;
        private static ulong[] statusPending = Array.Empty<ulong>();
        private static readonly GameUiPanel panel = new GameUiPanel("GK2Coop.Sleep") { PadNavigation = true, Modal = true };
        private static MethodInfo setSpeed;
        private static EnergySystem storySleeper;
        private static string lastSleepState;
        private static float nextSleepReport;
        internal static bool Resting => fastNight;
        private static bool HostSleepPassesNight => !CoopDedicatedHost.Enabled && CoopWorldSettings.Rule(CoopWorldSettings.Option.HostRest,
            string.Equals(HostNightRule?.Value, "Host", StringComparison.OrdinalIgnoreCase));
        private static bool InSession => Enabled && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && MainGame.PlayerData != null;
        private static bool LocalFull() => (NetworkManager.Singleton?.IsHost == true || !CoopPlayerProfiles.Enabled || CoopPlayerProfiles.Ready) && PlayerEnergyGameResSystem.GetSystem()?.HasMax() == true;
        private static bool LocalAsleep() => MainGame.PlayerData?.energySystem?.IsSleeping ?? false;
        internal static string StatusText()
        {
            if (!InSession || storySleeper != null || statusAsleep == 0) return null;
            ulong local = NetworkManager.Singleton.LocalClientId;
            string names = string.Join(", ", statusPending.Select(id => id == local ? CoopSession.LocalName : CoopSession.NameFor(id)));
            if (statusResting && names.Length > 0) return L.F("Restoring energy for {0}", names);
            string count = L.F("{0} of {1} asleep", statusAsleep, statusTotal);
            return names.Length == 0 ? count : count + " · " + L.F("Waiting for {0}", names);
        }
        internal static ulong[] WaitingPlayers(bool energy)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true || (!LocalAsleep() && !clientsAsleep.Any(p => p.Value && CoopSession.MemberIds.Contains(p.Key)))) return Array.Empty<ulong>();
            return CoopSession.PlayingIds.Where(id => energy
                ? (id == net.LocalClientId ? LocalAsleep() && !LocalFull() : clientsAsleep.TryGetValue(id, out bool asleep) && asleep && (!clientsFull.TryGetValue(id, out bool full) || !full))
                : (id == net.LocalClientId ? !LocalAsleep() : !clientsAsleep.TryGetValue(id, out bool sleepingOther) || !sleepingOther)).ToArray();
        }

        internal static void Init(ManualLogSource source) { log = source; }
        internal static string Describe()
        {
            var energy = MainGame.PlayerData?.energySystem;
            var clock = MainGame.Instance?.GameSave?.environmentData;
            string members = NetworkManager.Singleton?.IsHost == true
                ? string.Join(", ", CoopSession.PlayingIds.Select(id => CoopSession.NameFor(id) + "=" +
                    (id == NetworkManager.Singleton.LocalClientId ? LocalAsleep() ? "asleep" : "awake" :
                    clientsAsleep.TryGetValue(id, out bool bed) ? bed ? "asleep" : "awake" : "not reported")))
                : "host decides";
            return "sleep sync: " + (fastNight ? "resting" : "waiting") + ", local asleep=" + LocalAsleep() +
                ", full=" + (InSession && LocalFull()) + ", transition=" + (energy?.IsInTransitionBetweenSleep ?? false) + ", scripted=" + (storySleeper != null) +
                ", rule=" + HostNightRule?.Value + ", day=" + clock?.Day + ", time=" + clock?.TimeOfDay.ToString("F4") +
                ", members=[" + members + "]";
        }
        internal static void Install(Harmony harmony)
        {
            try
            {
                setSpeed = AccessTools.Method(typeof(UpdateManager), "SetTimeSpeedMultiplier", new[] { typeof(float) });
                harmony.Patch(setSpeed, prefix: new HarmonyMethod(typeof(CoopSleepSync), nameof(SetSpeedPrefix)));
                harmony.Patch(AccessTools.Method(typeof(EnergySystem), "StartSleeping"), prefix: new HarmonyMethod(typeof(CoopSleepSync), nameof(StartSleepPrefix)));
                harmony.Patch(AccessTools.Method(typeof(EnergySystem), "RestoreEnergyWhileSleeping"), prefix: new HarmonyMethod(typeof(CoopSleepSync), nameof(RestorePrefix)));
                harmony.Patch(AccessTools.Method(typeof(EnergySystem), "StopSleeping"), prefix: new HarmonyMethod(typeof(CoopSleepSync), nameof(StopPrefix)),
                    postfix: new HarmonyMethod(typeof(CoopSleepSync), nameof(StopPostfix)));
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("Sleep sync disabled: " + Plugin.Unwrap(ex).Message); }
        }

        private static void StartSleepPrefix(EnergySystem __instance, Action onSleepEndedByEnergyCallback, ref bool sleepWithMaxEnergy)
        {
            if (!InSession) return;
            // The tutorial's history scene sleeps before its flow can release the viewers.
            // They cannot get into beds while watching, so a party vote here deadlocks the story.
            string story = CoopSceneShare.SleepScript(onSleepEndedByEnergyCallback);
            if (!string.IsNullOrEmpty(story) && !CoopSceneShare.ViewingStory)
            {
                storySleeper = __instance;
                log.LogInfo("Sleep sync: scripted sleep started in " + story + "; using the game's normal completion callback.");
                return;
            }
            // Rested players can still get into bed and vote for the night.
            sleepWithMaxEnergy = true;
            log.LogInfo("Sleep sync: bed requested; rule=" + HostNightRule?.Value + ".");
        }
        private static bool RestorePrefix(EnergySystem __instance, float dayDeltaTime)
        {
            if (!InSession || ReferenceEquals(storySleeper, __instance)) return true;
            PlayerEnergyGameResSystem.GetSystem()?.Add(dayDeltaTime * 400f);
            ClearFatigue(__instance);
            return false; // The host waits for every sleeper's full-energy report.
        }
        private static void ClearFatigue(EnergySystem energy)
        {
            if (PlayerEnergyGameResSystem.GetSystem()?.HasMax() != true) return;
            // Vanilla clears this perk when energy fills, before it ends sleep.
            if (MainGame.Instance.GameSave.perkSystemData.HasPerk("lack_of_sleep_debuff"))
            {
                energy.DeactivateLackOfSleep();
                PlayerInsanityGameResSystem.GetSystem()?.Add(-20f);
            }
        }
        private static Action TakeCallback(EnergySystem energy)
        {
            var field = AccessTools.Field(typeof(EnergySystem), "onSleepEndedByEnergyCallback");
            var callback = field.GetValue(energy) as Action;
            field.SetValue(energy, null);
            return callback;
        }
        private static bool StopPrefix(EnergySystem __instance)
        {
            if (!InSession || ReferenceEquals(storySleeper, __instance)) return true;
            if (!__instance.IsSleeping) return false;
            if (!finishing)
            {
                if (NetworkManager.Singleton.IsHost) PauseRest(true);
                else SendSleep(false, false, true);
                log.LogInfo("Sleep sync: local player cancelled sleep.");
            }
            return true;
        }
        private static void StopPostfix(EnergySystem __instance)
        {
            if (ReferenceEquals(storySleeper, __instance) && !__instance.IsSleeping)
            {
                storySleeper = null;
                log.LogInfo("Sleep sync: scripted sleep finished; the story can continue.");
            }
            else if (InSession && !finishing && !__instance.IsSleeping)
            {
                SetSpeed(1f);
                TakeCallback(__instance)?.Invoke();
                reportedAsleep = reportedFull = false;
                panel.Hide();
            }
        }
        internal static void Update()
        {
            var energy = MainGame.PlayerData?.energySystem;
            if (!InSession || storySleeper != null || !LocalAsleep() || energy.IsInTransitionBetweenSleep || CoopSceneShare.ViewingStory)
            { panel.Hide(); return; }
            bool wake = Input.GetKeyDown(KeyCode.Escape);
            if (GameUi.Ready && panel.Begin(L.T("Sleep"), Vector2.zero, 300f))
            {
                panel.Window.anchorMin = panel.Window.anchorMax = new Vector2(0.5f, 0f);
                panel.Window.pivot = new Vector2(0.5f, 0f);
                panel.Window.anchoredPosition = new Vector2(0f, 35f);
                panel.Window.SetAsLastSibling();
                string status = StatusText();
                if (status != null) panel.Label(status);
                wake |= panel.Button(L.T("Wake up"));
                panel.End();
                wake |= panel.BackPressed() || panel.CloseClicked();
            }
            if (wake) CancelSleep();
        }
        internal static bool CanCancelSleep => InSession && storySleeper == null &&
            MainGame.PlayerData?.energySystem is EnergySystem energy && energy.IsSleeping && !energy.IsInTransitionBetweenSleep;

        internal static bool InPartyBed => InSession && storySleeper == null &&
            MainGame.PlayerData?.energySystem is EnergySystem energy && (energy.IsSleeping || energy.IsInTransitionBetweenSleep);

        internal static void CancelSleep()
        {
            if (CanCancelSleep) MainGame.PlayerData.energySystem.StopSleeping();
        }
        private static void SetSpeedPrefix(ref float value)
        {
            if (CoopDedicatedHost.Idle) value = 0f;
            else if (InSession && storySleeper == null && !settingSpeed && value > 1f) value = 1f;
        }

        internal static void Tick()
        {
            if (!InSession) { ResetSession(); return; }
            var net = NetworkManager.Singleton;
            bool asleep = LocalAsleep();
            if (storySleeper != null && !storySleeper.IsSleeping && !storySleeper.IsInTransitionBetweenSleep) storySleeper = null;
            if (!asleep) RestoreScoutWakeMotion();
            string state = "asleep=" + asleep + ", scripted=" + (storySleeper != null) + ", fast=" + fastNight + ", votes=" + clientsAsleep.Count(p => p.Value);
            if (state != lastSleepState || (CoopDiagnostics.Detailed && Time.unscaledTime >= nextSleepReport))
            {
                lastSleepState = state;
                nextSleepReport = Time.unscaledTime + 15f;
                log.LogInfo("Sleep sync at " + Time.unscaledTime.ToString("F1") + "s: " + Describe());
            }
            // A scripted sleep ends on the native timer/energy callback, not the morning vote.
            if (storySleeper != null)
            {
                if (net.IsHost) PublishStatus(net);
                return;
            }
            if (!net.IsHost)
            {
                bool full = asleep && LocalFull();
                if (net.IsConnectedClient && CoopSession.Welcomed && (asleep != reportedAsleep || full != reportedFull))
                    SendSleep(asleep, full, false);
                return;
            }
            UpdateHostRest(net, asleep);
            PublishStatus(net);
        }

        private static void RestoreScoutWakeMotion()
        {
            var game = MainGame.Instance;
            if (game?.gameState != MainGame.GameState.InGame || MainGame.IsGamePaused || GameUi.InCinematic ||
                CoopSceneShare.ViewingStory || MainGame.PlayerData.energySystem?.IsInTransitionBetweenSleep == true)
                return;

            var player = MainGame.PlayerController;
            var body = player?.PhysicalBody;
            if (body == null || body.Rb == null || !body.Rb.isKinematic || !player.IsControlsEnabled ||
                player.PlayerInteractionComponent.IsPaused || player.PlayerWorkComponent.WorkInProgress)
                return;

            var quests = game.GameSave.questSystemData;
            if (!quests.IsQuestInStatus("2_intro_scout_wake_up", QuestStatus.Completed) ||
                !quests.IsQuestInStatus("2_intro_scout_toilet", QuestStatus.InProgress))
                return;
            var outhouse = game.GameSave.worldData.GetWgoDataByCustomTag("intro_scout_toilet");
            if (outhouse == null || player.CurrentGameScene?.Id != outhouse.WorldId ||
                (outhouse.Position - body.transform.position).sqrMagnitude > 144f)
                return;

            // The scripted wake can return all controls while leaving the local body
            // kinematic. Work still needs the same physics update that normal movement uses.
            player.PlayerWorkComponent.StopInteraction();
            body.ResetSimulationState();
            log.LogInfo("Sleep sync: restored scout wake movement and work in the yard.");
        }

        private static void UpdateHostRest(NetworkManager net, bool asleep)
        {
            if (asleep && !hostReportedAsleep) CoopPartyRules.AnnounceSleep(net.LocalClientId);
            if (!asleep) { hostRuleSuspended = false; forceRequested = false; }
            hostReportedAsleep = asleep;
            foreach (ulong id in clientsAsleep.Keys.ToArray())
                if (!net.ConnectedClientsIds.Contains(id)) { clientsAsleep.Remove(id); clientsFull.Remove(id); }
            if (asleep && HostSleepPassesNight && !hostRuleSuspended && !forceRequested)
            { forceRequested = true; BroadcastNight(RestPhase.PutToBed); }
            ulong[] players = CoopSession.PlayingIds;
            bool everyone = players.Length != 0 &&
                players.All(id => id == net.LocalClientId ? asleep : clientsAsleep.TryGetValue(id, out bool bed) && bed);
            if (!everyone) { if (fastNight) PauseRest(false); return; }
            if (!fastNight)
            {
                fastNight = true; SetSpeed(50f); BroadcastNight(RestPhase.Resting);
                CoopStatus.Announce(L.T("Everyone is asleep. Resting until energy is full."), false, 6f);
                log.LogInfo("Sleep sync: shared rest started.");
            }
            bool allFull = players.All(id => id == net.LocalClientId ? LocalFull() : clientsFull.TryGetValue(id, out bool full) && full);
            if (allFull)
            {
                fastNight = false; SetSpeed(1f); BroadcastNight(RestPhase.Completed);
                if (CoopDedicatedHost.Enabled)
                {
                    GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.AfterSleep);
                    CoopDedicatedHost.RequestRestSave();
                }
                else FinishSleep();
                clientsAsleep.Clear(); clientsFull.Clear(); hostReportedAsleep = forceRequested = false;
                log.LogInfo("Sleep sync: everyone has full energy; shared rest completed.");
            }
        }

        private static void PublishStatus(NetworkManager net)
        {
            ulong[] members = CoopSession.PlayingIds;
            ulong[] awake = members.Where(id => id == net.LocalClientId ? !LocalAsleep() :
                !clientsAsleep.TryGetValue(id, out bool asleep) || !asleep).ToArray();
            byte count = storySleeper == null ? (byte)(members.Length - awake.Length) : (byte)0;
            bool resting = count != 0 && fastNight;
            ulong[] pending = count == 0 ? Array.Empty<ulong>() : resting
                ? members.Where(id => id == net.LocalClientId ? !LocalFull() :
                    !clientsFull.TryGetValue(id, out bool full) || !full).ToArray()
                : awake;
            byte total = count == 0 ? (byte)0 : (byte)members.Length;
            if (statusAsleep == count && statusTotal == total && statusResting == resting &&
                statusPending.SequenceEqual(pending)) return;
            statusAsleep = count;
            statusTotal = total;
            statusResting = resting;
            statusPending = pending;
            foreach (ulong id in members)
                if (id != net.LocalClientId) SendStatus(net, id);
        }

        private static void SendStatus(NetworkManager net, ulong id)
        {
            using (var writer = new FastBufferWriter(4 + statusPending.Length * sizeof(ulong), Allocator.Temp))
            {
                writer.WriteValueSafe(statusAsleep);
                writer.WriteValueSafe(statusTotal);
                writer.WriteValueSafe(statusResting);
                writer.WriteValueSafe((byte)statusPending.Length);
                foreach (ulong waiting in statusPending) writer.WriteValueSafe(waiting);
                net.CustomMessagingManager.SendNamedMessage(StatusMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void ReceiveStatus(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte asleep);
                reader.ReadValueSafe(out byte total);
                reader.ReadValueSafe(out bool resting);
                reader.ReadValueSafe(out byte count);
                if (total > 8 || asleep > total || count > total ||
                    (resting ? asleep != total || asleep == 0 : count != total - asleep)) return;
                var pending = new ulong[count];
                for (int i = 0; i < pending.Length; i++) reader.ReadValueSafe(out pending[i]);
                statusAsleep = asleep;
                statusTotal = total;
                statusResting = resting;
                statusPending = pending;
            }
            catch (Exception ex) { log.LogWarning("Sleep status: " + Plugin.Unwrap(ex).Message); }
        }
        private static void PauseRest(bool cancelled)
        {
            fastNight = false;
            if (cancelled) hostRuleSuspended = true;
            SetSpeed(1f); BroadcastNight(RestPhase.Waiting);
        }
        private static void SendSleep(bool asleep, bool full, bool cancelled)
        {
            var net = NetworkManager.Singleton;
            if (!net.IsConnectedClient || !CoopSession.Welcomed) return;
            reportedAsleep = asleep; reportedFull = full;
            using (var writer = new FastBufferWriter(8, Allocator.Temp))
            {
                writer.WriteValueSafe(asleep); writer.WriteValueSafe(full); writer.WriteValueSafe(cancelled);
                net.CustomMessagingManager.SendNamedMessage(SleepMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }
        internal static void SendNightTo(ulong id)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsHost != true) return;
            if (fastNight) SendNight(id, RestPhase.Resting);
            else if (forceRequested && !hostRuleSuspended) SendNight(id, RestPhase.PutToBed);
            SendStatus(net, id);
        }
        private static void BroadcastNight(RestPhase phase)
        {
            foreach (ulong id in NetworkManager.Singleton.ConnectedClientsIds)
                if (id != NetworkManager.Singleton.LocalClientId) SendNight(id, phase);
        }
        private static void SendNight(ulong id, RestPhase phase)
        {
            var clock = MainGame.Instance.GameSave.environmentData;
            using (var writer = new FastBufferWriter(32, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)phase); writer.WriteValueSafe(clock.Day); writer.WriteValueSafe(clock.TimeOfDay);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(NightMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!InSession || !net.IsHost || !CoopSession.MemberIds.Contains(sender)) return;
            try
            {
                reader.ReadValueSafe(out bool asleep); reader.ReadValueSafe(out bool full); reader.ReadValueSafe(out bool cancelled);
                bool was = clientsAsleep.TryGetValue(sender, out bool previous) && previous;
                clientsAsleep[sender] = asleep; clientsFull[sender] = asleep && full;
                if (asleep && !was) CoopPartyRules.AnnounceSleep(sender);
                if (!asleep && (was || cancelled)) PauseRest(cancelled);
            }
            catch (Exception ex) { log.LogWarning("Sleep message: " + ex.Message); }
        }
        internal static void ReceiveNight(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!InSession || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte value); reader.ReadValueSafe(out int day); reader.ReadValueSafe(out float time);
                if (value > (byte)RestPhase.PutToBed || day < 0 || float.IsNaN(time) || time < 0f || time >= 1f) return;
                var phase = (RestPhase)value;
                fastNight = phase == RestPhase.Resting;
                var clock = MainGame.Instance.GameSave.environmentData;
                AccessTools.Field(clock.GetType(), "day").SetValue(clock, day); clock.SetTimeOfDay(time);
                EnvironmentEngine.Instance.SetTimeOfDay(time);
                if (phase == RestPhase.PutToBed && !LocalAsleep() && !MainGame.PlayerData.energySystem.IsInTransitionBetweenSleep)
                {
                    var player = MainGame.PlayerController;
                    if (player?.FishingComponent?.IsMiniGameActive == true ||
                        player?.IsControlEnabledByType(TakenControlType.ByFishing) == false)
                    {
                        // Treat an active cast or bait selection as declining this bed request.
                        // The party waits at normal speed until the angler opts in.
                        SendSleep(false, false, true);
                        log.LogInfo("Sleep sync: declined the host's bed request while fishing.");
                    }
                    else MainGame.PlayerData.energySystem.StartSleeping(sleepWithoutSavingGame: true, sleepWithMaxEnergy: true);
                }
                SetSpeed(fastNight ? 50f : 1f);
                if (phase == RestPhase.Completed) { FinishSleep(); reportedAsleep = reportedFull = false; }
            }
            catch (Exception ex) { log.LogWarning("Night message: " + Plugin.Unwrap(ex).Message); }
        }

        private static void FinishSleep()
        {
            var energy = MainGame.PlayerData?.energySystem;
            if (energy == null || !energy.IsSleeping) return;
            finishing = true;
            try
            {
                ClearFatigue(energy);
                var callback = TakeCallback(energy);
                energy.StopSleeping(); // Vanilla save on host; SaveBootstrap blocks guest saves.
                callback?.Invoke();
                if (NetworkManager.Singleton.IsHost) GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.AfterSleep);
            }
            finally { finishing = false; panel.Hide(); }
        }
        internal static void WakeForStory()
        {
            var energy = MainGame.PlayerData?.energySystem;
            if (energy == null || !energy.IsSleeping) return;
            if (NetworkManager.Singleton?.IsHost == true) PauseRest(true); else SendSleep(false, false, true);
            finishing = true;
            try
            {
                // A conversation interrupted the waiting bed, not a completed night.
                AccessTools.Field(typeof(EnergySystem), "sleepWithoutSavingGame").SetValue(energy, true);
                energy.StopSleeping();
                TakeCallback(energy)?.Invoke();
            }
            finally { finishing = false; panel.Hide(); }
        }
        private static void SetSpeed(float speed)
        {
            if (MainGame.UpdateManager == null || setSpeed == null) return;
            settingSpeed = true;
            try { setSpeed.Invoke(MainGame.UpdateManager, new object[] { speed }); }
            finally { settingSpeed = false; }
        }
        internal static void ResetSession()
        {
            if (fastNight) SetSpeed(1f);
            clientsAsleep.Clear(); clientsFull.Clear(); reportedAsleep = reportedFull = hostReportedAsleep = fastNight = forceRequested = hostRuleSuspended = false;
            statusAsleep = statusTotal = 0;
            statusResting = false;
            statusPending = Array.Empty<ulong>();
            storySleeper = null; lastSleepState = null; nextSleepReport = 0f; panel.Hide();
        }
    }
}

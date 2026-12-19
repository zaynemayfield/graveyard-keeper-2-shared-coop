using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    // The host runs the single enemy army. Guests send hits against visual copies.
    internal static class CoopPartyCombat
    {
        internal const string CombatMessage = "GK2Coop.PartyCombat.v10";
        private static bool endedWon;
        private static int endedStage;
        private const byte Prepare = 0, Ready = 1, Start = 2, End = 3, Units = 4, Hit = 5, Hurt = 6, Request = 7, Timeline = 8, KnockedOut = 9, EnemyImpact = 10, Vitals = 11, PlayRequest = 12;
        private const byte RallyState = 13, RallyInteraction = 14, Result = 15, UnitsRemoved = 16;
        private const byte Attendance = 17, InvitationClosed = 18;
        private const int MaxSquadSlots = 6;
        private const int MaxCapturePoints = 64;
        private const int MaxUnitRemovalsPerMessage = 16;
        private static readonly System.Reflection.MethodInfo SetCaptureProgress =
            AccessTools.Method(typeof(FightingCapturePoint), "SetProgress", new[] { typeof(float) });
        private static ManualLogSource log;
        private static string levelId;
        private static int generation;
        private static bool applying, active, waitingForPlay, readySent, hostArrived, hostNeedsEntry;
        private static bool receivedPreparation, startBeforePreparation;
        private static float nextSnapshot;
        private static float nextArrivalAttempt;
        private static List<SGuid> pendingGuestRoster;
        private static (ulong Peer, string Level, List<SGuid> Roster) pendingHostPlan;
        private static float nextVitals;
        private static int lastHp = -1, lastMaxHp = -1;
        private static uint snapshotSequence;
        private static uint lastTimelineSequence;
        private static readonly HashSet<ulong> ready = new HashSet<ulong>();
        private static readonly HashSet<ulong> joiningFight = new HashSet<ulong>();
        private static readonly HashSet<ulong> decliningFight = new HashSet<ulong>();
        private static readonly HashSet<ulong> fightParticipants = new HashSet<ulong>();
        private static ConditionalWeakTable<WgoData, object> scaledEnemies = new ConditionalWeakTable<WgoData, object>();
        private static (string Level, List<SGuid> Roster) invitation;
        private static ulong? planStarter;
        private static bool optionalFight;
        private static float startRequestedAt;
        private static int enemyHealthPercent = 100;
        internal static ulong[] WaitingPlayers() => waitingForPlay ? CoopSession.PlayingIds.Where(id =>
            id != NetworkManager.Singleton.LocalClientId && !ready.Contains(id) &&
            (!optionalFight || joiningFight.Contains(id) || !decliningFight.Contains(id) &&
                Time.unscaledTime - startRequestedAt < 10f)).ToArray() : Array.Empty<ulong>();
        private static readonly HashSet<ulong> knockedOut = new HashSet<ulong>();
        private static bool defeatShown;
        private static bool? resultWon;
        private static LazyWindow<FightEndWindowData> guestResultWindow;
        private static readonly Dictionary<(ulong player, string target), float> nextHit = new Dictionary<(ulong, string), float>();
        private static readonly Dictionary<string, Replica> replicas = new Dictionary<string, Replica>();
        private static readonly Dictionary<Wgo, string> replicaIds = new Dictionary<Wgo, string>();
        private static readonly Dictionary<PlayerPhysicalBody, ulong> remoteBodies = new Dictionary<PlayerPhysicalBody, ulong>();
        private static readonly Dictionary<string, Wgo> hostUnits = new Dictionary<string, Wgo>();
        private static readonly HashSet<string> publishedReplicaUnits = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Dictionary<string, uint> removedUnitSequences = new Dictionary<string, uint>(StringComparer.Ordinal);
        private static readonly ConditionalWeakTable<WgoData, object> battleOnlyEnemies = new ConditionalWeakTable<WgoData, object>();
        private static readonly object BattleOnlyEnemy = new object();
        private static readonly List<Impact> pendingImpacts = new List<Impact>();
        private sealed class Replica
        {
            internal Wgo Wgo;
            internal bool SharedBuilding;
            internal float Seen;
            internal uint Sequence;
        }
        private struct Impact
        {
            internal bool Player;
            internal ulong Owner;
            internal string Target;
            internal ItemType? Weapon;
            internal Vector3 At, Direction;
            internal float Expires;
        }
        private static FightingGameController Controller => LazySingleton<FightingGameController>.Instance;
        internal static bool Guest => levelId != null && CoopPartyRules.IsJoiner;
        internal static bool Participating => levelId != null;
        internal static bool HasInvitation => invitation.Level != null;
        internal static int ArenaGeneration => generation;
        internal static bool OwnsBattleDeath(WgoData data)
        {
            if (battleOnlyEnemies.TryGetValue(data, out _)) return true;
            if (!Participating) return false;
            // Native cleanup restores the real mercenaries and discards the deployed
            // copies of zombie fighters. Only the arena copies should reflect a casualty.
            return MainGame.Instance?.GameSave?.militaryBaseData?.fighters.Any(fighter => fighter.uniqueId == data.UniqueId) == true ||
                data is ZombieWgoData && !string.IsNullOrEmpty(data.GameResStr.Get("base_zombie_fighter_sguid"));
        }
        private static bool Session => Enabled && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && MainGame.PlayerController != null;
        internal static string Describe() => "party combat: level=" + levelId + ", active=" + active + ", ready=" + ready.Count + ", replicas=" + replicas.Count;

        internal static bool Enabled { get; set; } = true;
        internal static void Init(ManualLogSource source) { log = source; }

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), "StartPreFight"),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(PreFightPrefix)), postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(PreFightPostfix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), "Play", Type.EmptyTypes), prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(PlayPrefix)));
                // Mono can inline the iterator factory. The actual MoveNext is where a client
                // could still start the native wave simulation while receiving host replicas.
                var loop = AccessTools.EnumeratorMoveNext(AccessTools.Method(typeof(FightingGameController), "GameLoopCoroutine"));
                harmony.Patch(loop, prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HostSimulationPrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingLevelPresetProcessor), nameof(FightingLevelPresetProcessor.StartPreset)),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HostSimulationPrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), nameof(FightingGameController.ActivateCustomSpawner)),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HostSimulationPrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), nameof(FightingGameController.RegisterTargetNonPersistent)),
                    postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(TrackBattleOnlyEnemy)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), "Stop"), prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(StopPrefix)), postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(StopPostfix)));
                harmony.Patch(AccessTools.Method(typeof(AgentsGroupFlagController), nameof(AgentsGroupFlagController.SetEnabled)),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(FlagTogglePrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), "CancelPreFight"),
                    prefix: new HarmonyMethod(typeof(CoopBattleRallies), nameof(CoopBattleRallies.DetachReplicatedBanner)),
                    postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(StopPostfix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), "Update"), prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(UpdatePrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingLevel), "SpawnAllies"), prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(SpawnAlliesPrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingAgent), "CustomUpdate"), prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HostSimulationPrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), nameof(FightingGameController.FinishAsWon)),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HostSimulationPrefix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), nameof(FightingGameController.FinishAsLost)),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(LosePrefix)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(FightWinWindow), nameof(FightWinWindow.Open), new[] { typeof(FightEndWindowData) }),
                    postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(WinWindowOpened)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(FightLoseWindow), nameof(FightLoseWindow.Open), new[] { typeof(FightEndWindowData) }),
                    postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(LoseWindowOpened)));
                harmony.Patch(AccessTools.Method(typeof(AttackComponent), "HandleHit"),
                    prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HitPrefix)), postfix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(HitPostfix)));
                harmony.Patch(AccessTools.Method(typeof(FightingGameController), "OnPlayerDeathAnimationFinished"), prefix: new HarmonyMethod(typeof(CoopPartyCombat), nameof(DeathPrefix)));
                CoopBattleRallies.Install(harmony);
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("CoopPartyCombat disabled: " + Plugin.Unwrap(ex)); }
        }

        private static void TrackBattleOnlyEnemy(FightingGameController __instance, ICombatEntity entity)
        {
            if (!Participating || !(entity is Wgo wgo) || wgo.Data == null) return;
            var target = __instance.TargetsDatabase.GetTargetInfo(entity);
            if (target != null && !target.IsPersistent && target.Team == LazyConsts.Fighting.TeamType.WildZombie)
                battleOnlyEnemies.GetValue(wgo.Data, _ => BattleOnlyEnemy);
        }

        private static bool SupportsPartyDifficulty(string fight) => fight == "fight_AR4_1" ||
            fight == "fight_AR5_1" || fight == "fight_AR6_1" || fight == "fight_AR7_1" ||
            fight == "fight_AR8_1" || fight == "fight_AR9_1" || fight == "fight_AR10_1";

        private static bool IncludesPlayer(ulong peer) => !optionalFight || (active
            ? fightParticipants.Contains(peer) : joiningFight.Contains(peer));

        private static void ScaleEnemy(Wgo enemy)
        {
            if (enemyHealthPercent <= 100 || NetworkManager.Singleton?.IsHost != true || enemy?.Data == null ||
                scaledEnemies.TryGetValue(enemy.Data, out _) || enemy.CombatEntityHpComponent is not { Hp: > 0 } health ||
                health.MaxHpValue <= 0) return;
            scaledEnemies.Add(enemy.Data, BattleOnlyEnemy);
            int max = (int)(((long)health.MaxHpValue * enemyHealthPercent + 99) / 100);
            int current = (int)(((long)health.Hp * enemyHealthPercent + 99) / 100);
            health.SetCustomHpValue(max);
            health.SetCustomHpValue(Math.Min(current, max), false);
        }

        private static bool DeathPrefix()
        {
            if (!Session || !active) return true;
            var net = NetworkManager.Singleton;
            knockedOut.Add(net.LocalClientId);
            MainGame.PlayerController.PhysicalBody.IsActiveCombatant = false;
            Controller.UnregisterTarget(MainGame.PlayerController.PhysicalBody);
            CoopStatus.Announce(L.T("You are knocked out until the fight ends."), false, 10f);
            if (net.IsHost)
            {
                CoopBattleRallies.ReturnFlag(net.LocalClientId);
            }
            else
            {
                using (var writer = new FastBufferWriter(16, Allocator.Temp))
                {
                    writer.WriteValueSafe(KnockedOut); writer.WriteValueSafe(generation);
                    net.CustomMessagingManager.SendNamedMessage(CombatMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                }
            }
            return false;
        }

        private static bool PreFightPrefix(string levelId)
        {
            if (!Session || applying || !CoopPartyRules.IsJoiner) return true;
            if (CoopPartyRules.RestrictsGuestStory) return false;
            if (Participating) return Controller.CurrentFightState == FightState.InPreFight && CoopPartyCombat.levelId == levelId;
            SendLevel(Request, NetworkManager.ServerClientId, levelId);
            // Let the initiating player's script finish its ordinary pre-fight setup. Its
            // simulation is suppressed; the host's Prepare will assign the battle generation.
            CoopPartyCombat.levelId = levelId;
            return true;
        }
        private static void PreFightPostfix(FightingGameController __instance)
        {
            if (!Session || applying || !NetworkManager.Singleton.IsHost || __instance.CurrentFightState != FightState.InPreFight) return;
            levelId = __instance.CurrentLevelId;
            generation++;
            ready.Clear();
            active = false; hostArrived = false;
            optionalFight = CoopWorldSettings.Value(CoopWorldSettings.Option.PartyBattleDifficulty) != 0 &&
                SupportsPartyDifficulty(levelId);
            joiningFight.Clear(); decliningFight.Clear(); fightParticipants.Clear();
            if (optionalFight && !CoopDedicatedHost.Enabled) joiningFight.Add(NetworkManager.Singleton.LocalClientId);
            if (optionalFight && planStarter.HasValue) joiningFight.Add(planStarter.Value);
            foreach (ulong id in CoopSession.MemberIds) if (id != NetworkManager.Singleton.LocalClientId) SendLevel(Prepare, id, levelId);
        }
        private static bool PlayPrefix()
        {
            if (!Session || applying) return true;
            if (CoopPartyRules.IsJoiner)
            {
                if (!active && levelId != null && !CoopPartyRules.RestrictsGuestStory)
                {
                    if (receivedPreparation) SendLevel(PlayRequest, NetworkManager.ServerClientId, levelId);
                    else startBeforePreparation = true;
                }
                return false;
            }
            if (levelId == null) return true;
            WaitForPlay();
            return false;
        }
        private static void WaitForPlay()
        {
            if (waitingForPlay) return;
            startRequestedAt = Time.unscaledTime;
            waitingForPlay = true;
        }
        private static bool HostSimulationPrefix() => !Guest;

        private static bool SpawnAlliesPrefix(FightingLevel __instance)
        {
            if (Guest) return false;
            if (!Session || !NetworkManager.Singleton.IsHost) return true;

            var military = MainGame.Instance.GameSave.militaryBaseData;
            var roster = military.fighterContainersSelectedForFight;
            var definition = GameBalance.Me.GetDataOrNull<FightDef>(__instance.id);
            // A scripted start can reach deployment with no planner selection. For regular
            // battles with a defence requirement, a paid squad must occupy its reserved slot.
            if (military.IsMercenaryPayed && roster.Count == 0 &&
                definition is { defencePowerLock: > 0, squads: > 0 } && __instance.AlliesSpawns.Count > 0 &&
                !SGuid.IsNullOrEmpty(military.MercenaryContainerId) &&
                MainGame.WorldData.GetWgoData(military.MercenaryContainerId) != null)
                roster.Add(military.MercenaryContainerId);

            if (CoopDiagnostics.Detailed)
                log.LogInfo($"Party combat: deploying {roster.Count} squad(s) for {__instance.id}; mercenary contract paid={military.IsMercenaryPayed}.");
            return true;
        }

        // The native cleanup can still hold a banner controller after its replicated
        // view has been destroyed. Let the rest of arena cleanup run in that case.
        private static bool FlagTogglePrefix(AgentsGroupFlagController __instance) => !Session || __instance != null;

        private static bool LosePrefix()
        {
            if (Guest) return false;
            if (Session && active && NetworkManager.Singleton.IsHost) defeatShown = true;
            return true;
        }

        private static void WinWindowOpened(FightEndWindowData data) => PublishResult(true, data);
        private static void LoseWindowOpened(FightEndWindowData data) => PublishResult(false, data);

        private static void PublishResult(bool won, FightEndWindowData data)
        {
            if (!Session || !active || !NetworkManager.Singleton.IsHost || resultWon.HasValue ||
                data?.FightDefinition?.id != levelId) return;
            resultWon = won;
            foreach (ulong id in CoopSession.MemberIds)
                if (id != NetworkManager.Singleton.LocalClientId) SendLevel(Result, id, levelId);
        }

        private static void ReadResult(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out FixedString128Bytes id);
            reader.ReadValueSafe(out bool won);
            if (id.ToString() != levelId || resultWon.HasValue) return;
            var definition = GameBalance.Me.GetDataOrNull<FightDef>(levelId);
            if (definition == null) return;
            resultWon = won;
            guestResultWindow = ResultWindow(won);
            // This overload opens the presentation without the host's progression callback.
            guestResultWindow.Open(new FightEndWindowData(definition));
        }

        private static LazyWindow<FightEndWindowData> ResultWindow(bool won) =>
            won ? (LazyWindow<FightEndWindowData>)LazyUI.GetWindow<FightWinWindow>() : LazyUI.GetWindow<FightLoseWindow>();

        private static bool UpdatePrefix()
        {
            if (!Guest) return true;
            MainGame.PlayerData?.staminaSystem?.UpdateStaminaLogic(Time.deltaTime);
            return false;
        }
        private static void StopPostfix()
        {
            if (applying || !Session || !NetworkManager.Singleton.IsHost || levelId == null) return;
            if (levelId == "fight_C1_1" && active && !endedWon && !defeatShown)
                CoopQuestSync.CompleteLegacy(CoopLegacyQuests.PalaceRetreat);
            foreach (ulong id in CoopSession.MemberIds) if (id != NetworkManager.Singleton.LocalClientId) SendLevel(End, id, levelId);
            ResetSession();
        }
        private static void StopPrefix(bool stopAsWon)
        {
            // The guest's attached banner has no native squad controller to stop.
            CoopBattleRallies.DetachReplicatedBanner();
            if (applying || !Session || !NetworkManager.Singleton.IsHost) return;
            endedWon = stopAsWon;
            var data = MainGame.Instance.GameSave.worldData.gameSceneDataList.SelectMany(s => s.fightingLevels ?? new List<FightingLevelData>()).FirstOrDefault(f => f.id == levelId);
            endedStage = data?.CurStageId ?? 2;
        }

        private static void PlayPreparedBattle()
        {
            // A partner may press Start while this player is still placing a defense.
            // The usual build-mode Back action would reopen its builder menu.
            var building = BuildController.Instance;
            if (building?.IsBuildModeActive == true) building.DisableBuildMode();
            var player = MainGame.PlayerController;
            if (!player.IsControlEnabledByType(TakenControlType.ByBuilding))
                player.SetControlTakenType(TakenControlType.ByBuilding, true);
            var menu = LazyUI.GetWindow<UIBuildingWindow>();
            if (menu.IsShown) menu.Close();

            applying = true;
            try { Controller.Play(); }
            finally { applying = false; }
        }

        private static void PrepareGuestArrival()
        {
            if (!receivedPreparation || readySent || !CanStartArenaTravel()) return;

            // The planner can close while a replay of the camp dialogue is still cleaning up.
            // Let it finish before pausing the arena clock or claiming the next teleport fade.
            if (pendingGuestRoster != null)
            {
                MainGame.Instance.GameSave.militaryBaseData.fighterContainersSelectedForFight = pendingGuestRoster;
                pendingGuestRoster = null;
                applying = true;
                try { Controller.StartPreFight(levelId); }
                finally { applying = false; }
            }

            if (!CheckArenaArrival(travelIfMissing: true)) return;
            readySent = true;
            SendLevel(Ready, NetworkManager.ServerClientId, levelId);
        }

        private static bool CanStartArenaTravel() => !CoopSceneShare.ReplayTransitionPending &&
            MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByTeleport);

        private static bool CheckArenaArrival(bool travelIfMissing)
        {
            if (!CanStartArenaTravel() || Controller.CurrentFightState != FightState.InPreFight) return false;
            var arena = Controller.CurrentLevel;
            if (arena?.id != levelId) return false;
            var entrance = arena.GetLevelGdPointData();
            if (entrance == null) return false;
            if (MainGame.PlayerData.currentGameSceneId == entrance.GameSceneDataId &&
                Vector3.Distance(MainGame.PlayerController.transform.position, entrance.Position) <= 5f)
            {
                if (CoopDiagnostics.Detailed) log.LogInfo("Party combat: reached " + entrance.Id + " and ready for " + levelId + ".");
                return true;
            }
            if (travelIfMissing && Time.unscaledTime >= nextArrivalAttempt)
            {
                nextArrivalAttempt = Time.unscaledTime + 1f;
                Controller.TeleportToLevel(arena, entrance, false);
            }
            return false;
        }

        private static void ApplyRequestedPlan()
        {
            if (pendingHostPlan.Level == null || !CanStartArenaTravel()) return;
            var plan = pendingHostPlan;
            pendingHostPlan = default;
            if (levelId != null || !CoopPartyRules.CanLeadStory(plan.Peer) || !CoopSession.MemberIds.Contains(plan.Peer) ||
                !CanUseRoster(plan.Level, plan.Roster)) return;
            MainGame.Instance.GameSave.militaryBaseData.fighterContainersSelectedForFight = plan.Roster;
            planStarter = plan.Peer;
            try { Controller.StartPreFight(plan.Level); }
            finally { planStarter = null; }
            hostNeedsEntry = levelId == plan.Level;
        }

        internal static void Tick()
        {
            if (!Session) { if (levelId != null || pendingHostPlan.Level != null) ResetSession(); return; }
            var net = NetworkManager.Singleton;
            if (net.IsHost) ApplyRequestedPlan();
            if (levelId == null) return;
            if (net.IsHost && CoopDedicatedHost.Enabled && resultWon.HasValue &&
                ResultWindow(resultWon.Value) is { IsShown: true } unattendedResult)
            {
                // Native battle cleanup and rewards run from the result window's close callback.
                unattendedResult.Close();
                return;
            }
            if (active) PublishVitals(net);
            if (!net.IsHost)
            {
                PrepareGuestArrival();
                foreach (string id in replicas.Where(p => p.Value.Wgo == null || Time.unscaledTime - p.Value.Seen > 3f).Select(p => p.Key).ToArray()) RemoveReplica(id);
                pendingImpacts.RemoveAll(impact => Time.unscaledTime >= impact.Expires || TryPlayImpact(impact));
                return;
            }
            // Remember the arrival before base preparation can take players away from the entrance.
            if (!active && !hostArrived) hostArrived = CheckArenaArrival(hostNeedsEntry || waitingForPlay);
            if (waitingForPlay && hostArrived && CanStartArenaTravel() && CanStartWithParty(net))
            {
                if (optionalFight)
                {
                    foreach (ulong id in CoopSession.PlayingIds)
                        if (joiningFight.Contains(id) && (id == net.LocalClientId || ready.Contains(id)))
                            fightParticipants.Add(id);
                    enemyHealthPercent = 100 + 25 * Math.Max(0, fightParticipants.Count - 1);
                }
                waitingForPlay = false; active = true;
                PlayPreparedBattle();
                if (levelId == "fight_C1_1") CoopQuestSync.CompleteLegacy(CoopLegacyQuests.PalaceEntry);
                foreach (ulong id in CoopSession.MemberIds)
                    if (id != net.LocalClientId) SendLevel(IncludesPlayer(id) ? Start : InvitationClosed, id, levelId);
            }
            if ((!active && Controller.CurrentFightState != FightState.InPreFight) || Time.unscaledTime < nextSnapshot) return;
            nextSnapshot = Time.unscaledTime + 0.1f;
            CoopBattleRallies.Broadcast(net, RallyState, generation);
            if (!active)
            {
                BroadcastUnits();
                return;
            }
            var players = CoopSession.PlayingIds.Where(IncludesPlayer).ToArray();
            if (CoopDedicatedHost.Enabled && MainGame.PlayerController?.PhysicalBody is PlayerPhysicalBody serverBody)
            {
                serverBody.IsActiveCombatant = false;
                Controller.UnregisterTarget(serverBody);
            }
            if (!defeatShown && players.Length > 0 && players.All(id => knockedOut.Contains(id)))
            { defeatShown = true; Controller.FinishAsLost(); }
            RegisterPlayers();
            BroadcastTimeline();
            BroadcastUnits();
            foreach (var expired in nextHit.Where(hit => Time.unscaledTime >= hit.Value).Select(hit => hit.Key).ToArray())
                nextHit.Remove(expired);
        }

        private static bool CanStartWithParty(NetworkManager net)
        {
            var players = CoopSession.PlayingIds;
            if (!optionalFight) return players.All(id => id == net.LocalClientId || ready.Contains(id));
            float waited = Time.unscaledTime - startRequestedAt;
            if (waited < 10f && players.Any(id => !joiningFight.Contains(id) && !decliningFight.Contains(id))) return false;
            if (waited < 30f && players.Any(id => id != net.LocalClientId && joiningFight.Contains(id) && !ready.Contains(id)))
                return false;
            return players.Any(id => joiningFight.Contains(id) && (id == net.LocalClientId || ready.Contains(id)));
        }

        private static void RegisterPlayers()
        {
            remoteBodies.Clear();
            foreach (PlayerPhysicalBody body in CoopBodies.All().OfType<PlayerPhysicalBody>())
            {
                if (body == null || body == MainGame.PlayerController.PhysicalBody) continue;
                object data = CoopDiagnostics.GetMember(body, "playerData");
                if (!CoopHud.TryResolveClientId(data, out ulong id) || !CoopSession.MemberIds.Contains(id) || !IncludesPlayer(id)) continue;
                remoteBodies[body] = id;
                if (knockedOut.Contains(id)) { body.IsActiveCombatant = false; Controller.UnregisterTarget(body); continue; }
                body.IsActiveCombatant = true;
                Controller.RegisterTarget(body);
            }
        }

        private static void BroadcastUnits()
        {
            hostUnits.Clear();
            foreach (TargetInfo target in Controller.TargetsDatabase.AllTargets)
                if (target.entity is Wgo wgo && wgo != null && wgo.CombatEntityHpComponent != null)
                {
                    // The native spawner sets base health after registering a target.
                    // Scale the initialized enemy on its first active snapshot.
                    if (active && !target.IsPersistent && target.Team == LazyConsts.Fighting.TeamType.WildZombie)
                        ScaleEnemy(wgo);
                    hostUnits[wgo.Data.UniqueId.ToString()] = wgo;
                }
            if (Controller.CurrentFightState == FightState.InPreFight)
            {
                // The native planner has already moved these allies into the arena, but the
                // native target database does not list them until the battle starts.
                foreach (var fighter in Controller.CurrentLevel.AlliesSpawns.SelectMany(spawn => spawn.Fighters))
                {
                    var view = GameScene.GetWgoViewGlobal(fighter.UniqueId);
                    if (view != null && view.CombatEntityHpComponent != null) hostUnits[fighter.UniqueId.Id] = view;
                }
            }
            var units = hostUnits.Take(512).ToArray();
            var defenses = MainGame.Instance.GameSave.militaryBaseData.fightBuildings;
            snapshotSequence++;
            BroadcastRemovedUnits();
            // Six entries fit the unreliable MTU, so a dropped pose never stalls reliable actions.
            for (int offset = 0; offset < units.Length; offset += 6)
            using (var writer = new FastBufferWriter(1400, Allocator.Temp))
            {
                writer.WriteValueSafe(Units); writer.WriteValueSafe(generation); writer.WriteValueSafe(snapshotSequence);
                int count = Math.Min(6, units.Length - offset); writer.WriteValueSafe(count);
                for (int n = 0; n < count; n++)
                {
                    var unit = units[offset + n]; var wgo = unit.Value;
                    bool sharedBuilding = defenses.Any(defense => defense.uniqueId == wgo.Data.UniqueId);
                    if (!sharedBuilding && wgo.CombatEntityHpComponent.Hp > 0) publishedReplicaUnits.Add(unit.Key);
                    writer.WriteValueSafe(new FixedString64Bytes(unit.Key));
                    writer.WriteValueSafe(new FixedString64Bytes(wgo.Id));
                    writer.WriteValueSafe(sharedBuilding);
                    writer.WriteValueSafe(wgo.transform.position);
                    writer.WriteValueSafe(wgo.Data.direction.Value);
                    writer.WriteValueSafe(wgo.CombatEntityHpComponent.MaxHpValue);
                    writer.WriteValueSafe(wgo.CombatEntityHpComponent.Hp);
                }
                foreach (ulong id in CoopSession.MemberIds) if (id != NetworkManager.Singleton.LocalClientId)
                    NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(CombatMessage, id, writer, NetworkDelivery.Unreliable);
            }
        }

        private static void BroadcastRemovedUnits()
        {
            // Native combat can unregister a dead unit before the next pose snapshot is built.
            var removed = publishedReplicaUnits.Where(id => !hostUnits.TryGetValue(id, out Wgo unit) ||
                unit.CombatEntityHpComponent.Hp <= 0).ToArray();
            if (removed.Length == 0) return;

            var net = NetworkManager.Singleton;
            for (int offset = 0; offset < removed.Length; offset += MaxUnitRemovalsPerMessage)
            {
                using var writer = new FastBufferWriter(1200, Allocator.Temp);
                writer.WriteValueSafe(UnitsRemoved);
                writer.WriteValueSafe(generation);
                writer.WriteValueSafe(snapshotSequence);
                int count = Math.Min(MaxUnitRemovalsPerMessage, removed.Length - offset);
                writer.WriteValueSafe((byte)count);
                for (int i = 0; i < count; i++) writer.WriteValueSafe(new FixedString64Bytes(removed[offset + i]));
                foreach (ulong id in CoopSession.MemberIds)
                    if (id != net.LocalClientId)
                        net.CustomMessagingManager.SendNamedMessage(CombatMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
            publishedReplicaUnits.ExceptWith(removed);
        }

        private static void BroadcastTimeline()
        {
            var processor = (FightingLevelPresetProcessor)AccessTools.Field(typeof(FightingGameController), "presetProcessor").GetValue(Controller);
            using (var writer = new FastBufferWriter(768, Allocator.Temp))
            {
                writer.WriteValueSafe(Timeline); writer.WriteValueSafe(generation);
                writer.WriteValueSafe(snapshotSequence + 1);
                writer.WriteValueSafe(processor.CurrentProgress); writer.WriteValueSafe(processor.TotalDuration);
                var points = CapturePoints();
                writer.WriteValueSafe((byte)points.Length);
                foreach (var point in points)
                {
                    writer.WriteValueSafe((int)point.OwnedByTeam);
                    writer.WriteValueSafe(point.LockedForCapture);
                    writer.WriteValueSafe(point.CurrentProgress);
                }
                foreach (ulong id in CoopSession.MemberIds) if (id != NetworkManager.Singleton.LocalClientId)
                    NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(CombatMessage, id, writer, NetworkDelivery.Unreliable);
            }
        }

        private static FightingCapturePoint[] CapturePoints()
        {
            var level = Controller.CurrentLevel;
            // Both copies have the same authored order. The game's runtime indices are only
            // initialized on the host, which runs the capture simulation.
            return level == null ? Array.Empty<FightingCapturePoint>() : level.FightingLines
                .SelectMany(line => line.sectors.Select(sector => sector.point)).Prepend(level.BaseCapturePoint)
                .Where(point => point != null).Distinct().Take(MaxCapturePoints).ToArray();
        }

        private static void ApplyCapturePoints(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte count);
            var points = CapturePoints();
            if (count != points.Length) return;
            foreach (var point in points)
            {
                reader.ReadValueSafe(out int team);
                reader.ReadValueSafe(out bool locked);
                reader.ReadValueSafe(out float progress);
                if (float.IsNaN(progress) || progress < 0 || progress > 1 || !Enum.IsDefined(typeof(LazyConsts.Fighting.TeamType), team)) continue;
                var owner = (LazyConsts.Fighting.TeamType)team;
                // Draw the authority's state without firing quest or capture actions again.
                if (point.OwnedByTeam != owner) point.SetOwnedByTeam(owner);
                if (point.LockedForCapture != locked) point.LockedForCapture = locked;
                if (!Mathf.Approximately(point.CurrentProgress, progress))
                    SetCaptureProgress?.Invoke(point, new object[] { progress });
            }
        }

        private static bool HitPrefix(ICombatEntity target, AttackContext attackContext)
        {
            if (!active && Guest && target is Wgo preview && replicaIds.ContainsKey(preview)) return false;
            if (!Session || !active || target == null) return true;
            var net = NetworkManager.Singleton;
            if (!net.IsHost)
            {
                if (ReferenceEquals(attackContext.attacker, MainGame.PlayerController.PhysicalBody) && attackContext.Damage > 0 &&
                    target is Wgo wgo && replicaIds.TryGetValue(wgo, out string id))
                using (var writer = new FastBufferWriter(192, Allocator.Temp))
                {
                    writer.WriteValueSafe(Hit); writer.WriteValueSafe(generation);
                    writer.WriteValueSafe(new FixedString64Bytes(id));
                    writer.WriteValueSafe(new FixedString64Bytes(attackContext.weaponDef?.id ?? ""));
                    net.CustomMessagingManager.SendNamedMessage(CombatMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                }
                return false;
            }
            // Native replicated attack animations can also reach HandleHit on the host.
            // Remote damage is committed only by the validated Hit request below.
            if (attackContext.attacker is PlayerPhysicalBody remoteAttacker && remoteAttacker != MainGame.PlayerController.PhysicalBody) return false;
            if (target is PlayerPhysicalBody body && body != MainGame.PlayerController.PhysicalBody)
            {
                if (CoopHud.TryResolveClientId(CoopDiagnostics.GetMember(body, "playerData"), out ulong owner) &&
                    CoopSession.MemberIds.Contains(owner) && !knockedOut.Contains(owner) && attackContext.Damage > 0)
                {
                    var impact = CreateImpact(target, attackContext, owner);
                    PlayImpact(target, impact);
                    SendImpact(impact, Mathf.Clamp(attackContext.Damage - target.ArmorValue, 0, 10000));
                }
                return false;
            }
            return true;
        }

        private static void HitPostfix(ICombatEntity target, AttackContext attackContext, bool __runOriginal)
        {
            if (!__runOriginal || !Session || !active || !NetworkManager.Singleton.IsHost || target == null || attackContext.Damage <= 0) return;
            if (target is Wgo || ReferenceEquals(target, MainGame.PlayerController.PhysicalBody))
                SendImpact(CreateImpact(target, attackContext), 0);
        }

        private static Impact CreateImpact(ICombatEntity target, AttackContext context, ulong owner = NetworkManager.ServerClientId) => new Impact
        {
            Player = target is PlayerPhysicalBody,
            Owner = owner,
            Target = target.CombatEntityUID.ToString(),
            Weapon = context.weaponDef?.type,
            At = context.hitPosition == Vector3.zero ? target.CombatEntityPosition : context.hitPosition,
            Direction = context.direction
        };

        private static void SendImpact(Impact impact, int damage)
        {
            var net = NetworkManager.Singleton;
            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteValueSafe(impact.Player ? Hurt : EnemyImpact);
                writer.WriteValueSafe(generation);
                if (impact.Player)
                {
                    writer.WriteValueSafe(impact.Owner);
                    writer.WriteValueSafe(damage);
                }
                else writer.WriteValueSafe(new FixedString64Bytes(impact.Target));
                writer.WriteValueSafe(impact.Weapon.HasValue ? (int)impact.Weapon.Value : -1);
                writer.WriteValueSafe(impact.At);
                writer.WriteValueSafe(impact.Direction);
                foreach (ulong id in CoopSession.MemberIds)
                    if (id != net.LocalClientId)
                        net.CustomMessagingManager.SendNamedMessage(CombatMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private static bool TryPlayImpact(Impact impact)
        {
            ICombatEntity target = null;
            if (!impact.Player)
            {
                if (replicas.TryGetValue(impact.Target, out var replica) && replica.Wgo != null) target = replica.Wgo;
            }
            else if (impact.Owner == NetworkManager.Singleton.LocalClientId) target = MainGame.PlayerController.PhysicalBody;
            else target = RemoteBody(impact.Owner);
            if (target == null) return false;
            PlayImpact(target, impact);
            return true;
        }

        private static void PlayImpact(ICombatEntity target, Impact impact)
        {
            // The copied world's local keeper can receive a new identity at join time.
            // Bind the concrete body's effect before the native GUID lookup.
            if (target is PlayerPhysicalBody player &&
                CoopDiagnostics.GetMember(player, "damageEffectComponent") is DamageEffectComponent effect && effect != null)
                effect.Init(player);
            DamageEffectComponent.TryPlayEffect(target.CombatEntityUID, impact.At, impact.Direction);
            string sound;
            switch (impact.Weapon)
            {
                case ItemType.Sword: sound = "sword_hit"; break;
                case ItemType.Pike: sound = "spear_hit_zombie"; break;
                case ItemType.Bow: sound = "bow_hit_zombie"; break;
                case ItemType.Spit: sound = "spitter_hit"; break;
                case ItemType.None: sound = "zombie_hit_player"; break;
                default: return;
            }
            LazyAudio.PlayAtPos(sound, impact.At);
        }

        private static PlayerPhysicalBody RemoteBody(ulong owner) => CoopBodies.All().OfType<PlayerPhysicalBody>()
            .FirstOrDefault(body => body != null && body != MainGame.PlayerController.PhysicalBody &&
                CoopHud.TryResolveClientId(CoopDiagnostics.GetMember(body, "playerData"), out ulong id) && id == owner);

        private static void PublishVitals(NetworkManager net)
        {
            var health = MainGame.PlayerData?.hpComponent;
            if (health == null || !ValidVitals(health.Hp, health.MaxHpValue)) return;
            float now = Time.unscaledTime;
            if (health.Hp == lastHp && health.MaxHpValue == lastMaxHp && now < nextVitals) return;
            lastHp = health.Hp;
            lastMaxHp = health.MaxHpValue;
            nextVitals = now + 2f;
            SendVitals(net, net.LocalClientId, lastHp, lastMaxHp);
        }

        private static bool ValidVitals(int hp, int maxHp) => maxHp >= 1 && maxHp <= 1000000 && hp >= 0 && hp <= maxHp;

        private static void SendVitals(NetworkManager net, ulong owner, int hp, int maxHp)
        {
            using (var writer = new FastBufferWriter(32, Allocator.Temp))
            {
                writer.WriteValueSafe(Vitals);
                writer.WriteValueSafe(generation);
                if (net.IsHost) writer.WriteValueSafe(owner);
                writer.WriteValueSafe(hp);
                writer.WriteValueSafe(maxHp);
                if (!net.IsHost)
                    net.CustomMessagingManager.SendNamedMessage(CombatMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                else foreach (ulong id in CoopSession.MemberIds)
                    if (id != net.LocalClientId && id != owner)
                        net.CustomMessagingManager.SendNamedMessage(CombatMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private static void DrawVitals(ulong owner, int hp, int maxHp)
        {
            // Setting a mirror's health must not run its damage or death callbacks again.
            var health = RemoteBody(owner)?.CombatEntityHpComponent;
            if (health == null || health.Hp == hp && health.MaxHpValue == maxHp) return;
            health.SetCustomHpValue(maxHp);
            health.SetCustomHpValue(hp, false);
        }

        private static void SendLevel(byte kind, ulong recipient, string id)
        {
            using (var writer = new FastBufferWriter(192 + MaxSquadSlots * 64, Allocator.Temp))
            {
                writer.WriteValueSafe(kind); writer.WriteValueSafe(generation); writer.WriteValueSafe(new FixedString128Bytes(id));
                if (kind == End) { writer.WriteValueSafe(endedWon); writer.WriteValueSafe(endedStage); }
                if (kind == Result) writer.WriteValueSafe(resultWon.GetValueOrDefault());
                if (kind == Request || kind == Prepare)
                {
                    var roster = MainGame.Instance.GameSave.militaryBaseData.fighterContainersSelectedForFight;
                    writer.WriteValueSafe((byte)Math.Min(roster.Count, MaxSquadSlots));
                    foreach (var squad in roster.Take(MaxSquadSlots))
                        writer.WriteValueSafe(new FixedString64Bytes(squad.Id));
                    if (kind == Prepare) writer.WriteValueSafe(optionalFight && !joiningFight.Contains(recipient));
                }
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(CombatMessage, recipient, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private static List<SGuid> ReadRoster(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte count);
            if (count > MaxSquadSlots) return null;
            var roster = new List<SGuid>(count);
            for (int i = 0; i < count; i++)
            {
                reader.ReadValueSafe(out FixedString64Bytes text);
                if (!Guid.TryParse(text.ToString(), out var id) || id == Guid.Empty) return null;
                var squad = new SGuid(id);
                if (roster.Contains(squad)) return null;
                roster.Add(squad);
            }
            return roster;
        }

        private static bool CanUseRoster(string fight, List<SGuid> roster)
        {
            if (roster == null) return false;
            // Scripted battles can start without a planner or a selected squad.
            if (roster.Count == 0) return true;
            var plan = new UIPrefightWindowData(fight, null);
            var available = plan.SquadWidgetDatas.Where(squad => squad.WgoData != null)
                .Select(squad => squad.WgoData.UniqueId).ToArray();
            return roster.Count <= Math.Max(plan.FightDefinition.squads, plan.CurrentSquadCount) &&
                roster.All(squad => available.Contains(squad));
        }

        internal static void SendTo(ulong id)
        {
            if (levelId != null && (!optionalFight || !active)) SendLevel(Prepare, id, levelId);
        }

        internal static void RespondToInvitation(bool join)
        {
            if (!Session || !CoopPartyRules.IsJoiner || invitation.Level == null) return;
            string inviteLevel = invitation.Level;
            using (var writer = new FastBufferWriter(160, Allocator.Temp))
            {
                writer.WriteValueSafe(Attendance); writer.WriteValueSafe(generation);
                writer.WriteValueSafe(new FixedString128Bytes(inviteLevel)); writer.WriteValueSafe(join);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(CombatMessage, NetworkManager.ServerClientId,
                    writer, NetworkDelivery.ReliableSequenced);
            }
            if (join)
            {
                levelId = inviteLevel;
                pendingGuestRoster = invitation.Roster;
                receivedPreparation = true;
            }
            invitation = default;
        }

        internal static void RequestRallyInteraction(string stand)
        {
            if (!Guest || !receivedPreparation) return;
            using (var writer = new FastBufferWriter(96, Allocator.Temp))
            {
                writer.WriteValueSafe(RallyInteraction); writer.WriteValueSafe(generation);
                writer.WriteValueSafe(new FixedString64Bytes(stand));
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(CombatMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Session) return;
            var net = NetworkManager.Singleton;
            if (net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte kind); reader.ReadValueSafe(out int epoch);
                if (net.IsHost)
                {
                    if (kind == Request)
                    {
                        reader.ReadValueSafe(out FixedString128Bytes requested);
                        if (!CoopPartyRules.CanLeadStory(sender) || levelId != null || pendingHostPlan.Level != null ||
                            !MainGame.WorldData.TryGetGameSceneDataForContent(requested.ToString(), out _, out _)) return;
                        string fight = requested.ToString();
                        var roster = ReadRoster(ref reader);
                        if (!CanUseRoster(fight, roster)) return;
                        pendingHostPlan = (sender, fight, roster);
                    }
                    else if (epoch == generation && kind == Attendance && optionalFight && !active)
                    {
                        reader.ReadValueSafe(out FixedString128Bytes requested);
                        reader.ReadValueSafe(out bool join);
                        if (requested.ToString() != levelId || ready.Contains(sender)) return;
                        if (join) { decliningFight.Remove(sender); joiningFight.Add(sender); }
                        else { joiningFight.Remove(sender); decliningFight.Add(sender); }
                    }
                    else if (epoch != generation || !IncludesPlayer(sender)) return;
                    else if (kind == PlayRequest && !active &&
                        Controller.CurrentFightState == FightState.InPreFight && CoopPartyRules.CanLeadStory(sender))
                    {
                        reader.ReadValueSafe(out FixedString128Bytes requested);
                        if (requested.ToString() == levelId) WaitForPlay();
                    }
                    else if (epoch == generation && kind == KnockedOut && active)
                    {
                        knockedOut.Add(sender);
                        CoopBattleRallies.ReturnFlag(sender);
                    }
                    else if (epoch == generation && kind == RallyInteraction && !knockedOut.Contains(sender) &&
                        (active || Controller.CurrentFightState == FightState.InPreFight) && ready.Contains(sender))
                    {
                        reader.ReadValueSafe(out FixedString64Bytes id);
                        CoopBattleRallies.Interact(sender, id.ToString());
                    }
                    else if (epoch == generation && kind == Ready)
                    {
                        reader.ReadValueSafe(out FixedString128Bytes id);
                        if (id.ToString() == levelId)
                        {
                            ready.Add(sender);
                            if (active) SendLevel(Start, sender, levelId);
                            if (resultWon.HasValue) SendLevel(Result, sender, levelId);
                        }
                    }
                    else if (epoch == generation && kind == Vitals && active)
                    {
                        reader.ReadValueSafe(out int hp);
                        reader.ReadValueSafe(out int maxHp);
                        if (!ValidVitals(hp, maxHp)) return;
                        DrawVitals(sender, hp, maxHp);
                        SendVitals(net, sender, hp, maxHp);
                    }
                    else if (epoch == generation && kind == Hit && active && !knockedOut.Contains(sender))
                    {
                        reader.ReadValueSafe(out FixedString64Bytes id); reader.ReadValueSafe(out FixedString64Bytes weapon);
                        var strike = (sender, id.ToString());
                        if (nextHit.TryGetValue(strike, out float next) && Time.unscaledTime < next) return;
                        var body = remoteBodies.FirstOrDefault(p => p.Value == sender).Key;
                        var def = GameBalance.Me.GetData<ItemDef>(weapon.ToString());
                        if (body == null || def == null || (def.type != ItemType.Sword && def.type != ItemType.Bow && def.type != ItemType.Pike) ||
                            !hostUnits.TryGetValue(strike.Item2, out Wgo target) || target == null || !target.IsActiveCombatant ||
                            target.TeamType == body.TeamType || target.CombatEntityHpComponent.Hp <= 0) return;
                        float range = def.type == ItemType.Bow ? 35f : 4f;
                        if (Vector3.Distance(body.transform.position, target.transform.position) > range) return;
                        nextHit[strike] = Time.unscaledTime + 0.05f;
                        Vector3 from = body.CombatEntityPosition, at = target.CombatEntityPosition;
                        var context = new AttackContext(body, body.TeamType, null, def, from, at - from, at,
                            attackersAttackComponent: MainGame.PlayerController.AttackComponent);
                        int attackDamage = context.Damage;
                        int damage = Mathf.Clamp(attackDamage - target.ArmorValue, 0, 10000);
                        target.CombatEntityHpComponent.ApplyDamage(damage);
                        if (damage > 0) target.OnOtherCombatTargetHitMe(context);
                        if (attackDamage > 0)
                        {
                            var impact = CreateImpact(target, context);
                            PlayImpact(target, impact);
                            SendImpact(impact, 0);
                        }
                    }
                    return;
                }
                if (kind == Prepare)
                {
                    reader.ReadValueSafe(out FixedString128Bytes id);
                    if (epoch < generation || epoch == generation && receivedPreparation) return;
                    var roster = ReadRoster(ref reader);
                    if (roster == null) return;
                    reader.ReadValueSafe(out bool askToJoin);
                    bool playWhenReady = levelId == id.ToString() && startBeforePreparation;
                    ResetSession(); generation = epoch;
                    if (askToJoin)
                    {
                        invitation = (id.ToString(), roster);
                        CoopStatus.Announce(L.T("An arena battle is preparing. Join from the Co-op menu."));
                        return;
                    }
                    levelId = id.ToString();
                    receivedPreparation = true;
                    pendingGuestRoster = roster;
                    // Some story flows call pre-fight and play in the same frame. Send those
                    // requests once this guest knows the generation assigned by the host.
                    if (playWhenReady) SendLevel(PlayRequest, NetworkManager.ServerClientId, levelId);
                }
                else if (epoch == generation && (kind == InvitationClosed || kind == End && levelId == null))
                {
                    invitation = default;
                    if (levelId != null && !active)
                    {
                        if (Controller.CurrentLevel?.id == levelId && Controller.CurrentFightState == FightState.InPreFight)
                        {
                            applying = true;
                            try { Controller.CancelPreFight(); }
                            finally { applying = false; }
                        }
                        ResetSession();
                    }
                }
                else if (epoch != generation || levelId == null) return;
                else if (kind == RallyState && (active || readySent && Controller.CurrentFightState == FightState.InPreFight))
                    CoopBattleRallies.Receive(ref reader);
                else if (kind == Start)
                {
                    if (active || !readySent) return;
                    active = true;
                    PlayPreparedBattle();
                }
                else if (kind == Result && active) ReadResult(ref reader);
                else if (kind == End)
                {
                    reader.ReadValueSafe(out FixedString128Bytes finishedLevel);
                    reader.ReadValueSafe(out bool won); reader.ReadValueSafe(out int stage);
                    if (finishedLevel.ToString() != levelId || stage < 0 || stage > 100) return;
                    string finished = levelId;
                    applying = true;
                    try
                    {
                        // These targets belong to the host's snapshots. Remove our copies before
                        // native Stop walks all targets and tries to remove them as local units.
                        ClearReplicas();
                        if (Controller.CurrentLevel?.id == finished && Controller.CurrentFightState != FightState.Disabled)
                            Controller.Stop(hasCustomAfterFightPos: false, stopAsWon: won);
                    }
                    finally
                    {
                        applying = false;
                        // An unattended server confirms its native result immediately.
                        // Let each guest read and close their own result presentation.
                        ResetBattle(CoopSession.IsServerAvatar(NetworkManager.ServerClientId));
                    }
                    // FightLevel messages intentionally defer an arena that is still active here.
                    // Commit the host's final stage after leaving, including the victory return point.
                    foreach (var scene in MainGame.Instance.GameSave.worldData.gameSceneDataList)
                    {
                        var data = scene.fightingLevels?.FirstOrDefault(f => f.id == finished);
                        if (data != null) data.CurStageId = stage;
                    }
                }
                else if (kind == Timeline && active)
                {
                    reader.ReadValueSafe(out uint sequence);
                    if (sequence <= lastTimelineSequence) return;
                    lastTimelineSequence = sequence;
                    reader.ReadValueSafe(out float progress); reader.ReadValueSafe(out float duration);
                    ApplyCapturePoints(ref reader);
                    if (float.IsNaN(progress) || float.IsInfinity(progress) || float.IsNaN(duration) || float.IsInfinity(duration) || progress < 0 || duration <= 0 || progress > duration + 1f) return;
                    var processor = (FightingLevelPresetProcessor)AccessTools.Field(typeof(FightingGameController), "presetProcessor").GetValue(Controller);
                    AccessTools.Property(typeof(FightingLevelPresetProcessor), "CurrentProgress").SetValue(processor, progress);
                    AccessTools.Property(typeof(FightingLevelPresetProcessor), "TotalDuration").SetValue(processor, duration);
                    (AccessTools.Field(typeof(FightingLevelPresetProcessor), "OnProgressChanged").GetValue(processor) as Action<float>)?.Invoke(Mathf.Clamp01(progress / duration));
                }
                else if (kind == Vitals && active)
                {
                    reader.ReadValueSafe(out ulong owner);
                    reader.ReadValueSafe(out int hp);
                    reader.ReadValueSafe(out int maxHp);
                    if (owner != net.LocalClientId && ValidVitals(hp, maxHp)) DrawVitals(owner, hp, maxHp);
                }
                else if ((kind == Hurt || kind == EnemyImpact) && active)
                {
                    var impact = new Impact { Player = kind == Hurt, Expires = Time.unscaledTime + 0.75f };
                    int damage = 0;
                    if (impact.Player)
                    {
                        reader.ReadValueSafe(out impact.Owner);
                        reader.ReadValueSafe(out damage);
                        if (damage < 0 || damage > 10000) return;
                    }
                    else
                    {
                        reader.ReadValueSafe(out FixedString64Bytes id);
                        impact.Target = id.ToString();
                    }
                    reader.ReadValueSafe(out int weaponType);
                    reader.ReadValueSafe(out impact.At);
                    reader.ReadValueSafe(out impact.Direction);
                    if (!Finite(impact.At) || !Finite(impact.Direction) || impact.Direction.sqrMagnitude > 1.1f) return;
                    if (weaponType >= 0) impact.Weapon = (ItemType)weaponType;
                    if (impact.Player && damage > 0 && impact.Owner == net.LocalClientId)
                        MainGame.PlayerData.hpComponent.ApplyDamage(damage);
                    if (!TryPlayImpact(impact) && pendingImpacts.Count < 128) pendingImpacts.Add(impact);
                }
                else if (kind == UnitsRemoved)
                {
                    reader.ReadValueSafe(out uint sequence);
                    reader.ReadValueSafe(out byte count);
                    if (count == 0 || count > MaxUnitRemovalsPerMessage) return;
                    for (int n = 0; n < count; n++)
                    {
                        reader.ReadValueSafe(out FixedString64Bytes id);
                        string key = id.ToString();
                        if (Guid.TryParse(key, out _)) RemoveUnitAtSequence(key, sequence);
                    }
                }
                else if (kind == Units && (active || readySent && Controller.CurrentFightState == FightState.InPreFight))
                {
                    reader.ReadValueSafe(out uint sequence);
                    reader.ReadValueSafe(out int count);
                    if (count < 0 || count > 6) return;
                    for (int n = 0; n < count; n++)
                    {
                        reader.ReadValueSafe(out FixedString64Bytes id); reader.ReadValueSafe(out FixedString64Bytes definition);
                        reader.ReadValueSafe(out bool sharedBuilding);
                        reader.ReadValueSafe(out Vector3 at); reader.ReadValueSafe(out Vector2 direction);
                        reader.ReadValueSafe(out int maxHp); reader.ReadValueSafe(out int hp);
                        if (!Finite(at) || maxHp < 1 || maxHp > 1000000 || hp < 0 || hp > maxHp) continue;
                        string key = id.ToString();
                        if (hp == 0 && !sharedBuilding) { RemoveUnitAtSequence(key, sequence); continue; }
                        if (removedUnitSequences.TryGetValue(key, out uint removedAt) && sequence <= removedAt) continue;
                        if (!replicas.TryGetValue(key, out Replica replica))
                        {
                            if (replicas.Count >= 512) continue;
                            string type = definition.ToString();
                            Wgo wgo;
                            if (sharedBuilding)
                            {
                                // Build sync owns the physical fortification and its barracks stock.
                                // If its placement packet is still in transit, try the next snapshot.
                                if (!Guid.TryParse(key, out _)) continue;
                                wgo = GameScene.GetWgoViewGlobal(SGuid.Parse(key));
                                if (wgo == null || wgo.Id != type || wgo.Data.isTempObject) continue;
                            }
                            else
                            {
                                if (GameBalance.Me.GetData<WGODef>(type) == null) continue;
                                var data = new WgoData(type, at, MainGame.PlayerData.currentGameSceneId, "", isTempObject: true);
                                wgo = MainGame.PlayerController.CurrentGameScene.AddWgoData(data);
                                wgo.IsActiveCombatant = true;
                                Controller.RegisterTargetNonPersistent(wgo);
                            }
                            replica = new Replica { Wgo = wgo, SharedBuilding = sharedBuilding };
                            replicas[key] = replica;
                            replicaIds[wgo] = key;
                        }
                        if (sequence <= replica.Sequence || replica.Wgo == null) continue;
                        replica.Sequence = sequence;
                        replica.Seen = Time.unscaledTime;
                        if (!replica.SharedBuilding)
                        {
                            replica.Wgo.Data.Position = at;
                            replica.Wgo.Data.direction.Value = direction;
                        }
                        var health = replica.Wgo.CombatEntityHpComponent;
                        if (health == null) continue;
                        bool changed = health.Hp != hp || health.MaxHpValue != maxHp;
                        health.SetCustomHpValue(maxHp);
                        health.SetCustomHpValue(hp, false);
                        if (changed) (AccessTools.Field(typeof(HPComponent), "OnHpChanged").GetValue(health) as Action<HPComponent>)?.Invoke(health);
                    }
                }
            }
            catch (Exception ex) { log.LogWarning("Party combat: " + Plugin.Unwrap(ex)); }
        }

        private static bool Finite(Vector3 at) => !float.IsNaN(at.x) && !float.IsInfinity(at.x) && !float.IsNaN(at.y) && !float.IsInfinity(at.y) && !float.IsNaN(at.z) && !float.IsInfinity(at.z);
        private static void RemoveUnitAtSequence(string id, uint sequence)
        {
            // A delayed pose must not recreate the unit after the host removed it.
            if (removedUnitSequences.TryGetValue(id, out uint previous) && sequence <= previous) return;
            removedUnitSequences[id] = sequence;
            if (replicas.TryGetValue(id, out Replica replica) && !replica.SharedBuilding && replica.Sequence <= sequence)
                RemoveReplica(id);
        }

        private static void RemoveReplica(string id)
        {
            if (!replicas.TryGetValue(id, out Replica replica)) return;
            replicas.Remove(id);
            var wgo = replica.Wgo;
            if (!ReferenceEquals(wgo, null)) replicaIds.Remove(wgo);
            if (wgo != null && !replica.SharedBuilding) { Controller.UnregisterTarget(wgo); wgo.RemoveWithData(); }
        }
        private static void ClearReplicas()
        {
            foreach (string id in replicas.Keys.ToArray()) RemoveReplica(id);
        }
        internal static void ResetSession() => ResetBattle(keepResultWindow: false);

        private static void ResetBattle(bool keepResultWindow)
        {
            if (!keepResultWindow)
            {
                if (guestResultWindow != null && guestResultWindow.IsShown) guestResultWindow.Close();
                guestResultWindow = null;
            }
            resultWon = null;
            ClearReplicas();
            CoopBattleRallies.Reset();
            foreach (var body in remoteBodies.Keys) if (body != null) body.IsActiveCombatant = false;
            remoteBodies.Clear(); hostUnits.Clear(); ready.Clear(); nextHit.Clear(); knockedOut.Clear(); defeatShown = false;
            publishedReplicaUnits.Clear(); removedUnitSequences.Clear();
            pendingImpacts.Clear();
            lastTimelineSequence = 0;
            lastHp = lastMaxHp = -1;
            nextVitals = 0f;
            levelId = null; active = waitingForPlay = readySent = hostArrived = false;
            receivedPreparation = startBeforePreparation = false;
            pendingGuestRoster = null;
            pendingHostPlan = default;
            invitation = default;
            optionalFight = false;
            joiningFight.Clear(); decliningFight.Clear(); fightParticipants.Clear();
            scaledEnemies = new ConditionalWeakTable<WgoData, object>();
            enemyHealthPercent = 100;
            startRequestedAt = 0f;
            hostNeedsEntry = false;
            nextArrivalAttempt = 0f;
            endedWon = false; endedStage = 2;
        }
    }
}

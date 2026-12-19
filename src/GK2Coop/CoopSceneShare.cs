using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Logging;
using FlowCanvas;
using GK2.FlowCanvasNodes;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Watching a story scene together.
    ///
    /// A scene plays only on the machine of the player who triggers it. When one starts there —
    /// a script's event fired, then the cinematic bars or the player's control taken — the others
    /// are asked whether to watch. Whoever accepts is teleported to the triggering player and the
    /// same scene plays on their machine: its camera, dialogue, animations and the story NPCs it
    /// moves or spawns (which the mod does not sync, so this brings their world to the same state),
    /// while every step the mod already syncs from the triggering player — quests, rewards, world
    /// values, weather, time, buildings, fights, zombies, further scripts — is skipped, so nothing
    /// happens twice. Afterwards everyone gathers at the source player's final scene location.
    /// </summary>
    internal static class CoopSceneShare
    {
        // Not "Scene": that name belongs to CoopSceneSync (which area each player is in).
        internal const string ShareMessage = "GK2Coop.SceneShare.v9";
        private const float ConversationActorRange = 12f;
        private const string CureReplayObjectName = "GK2Coop Doctor cure replay";
        private const string MayorScript = "npc_head_of_the_village";
        private const string MayorMask = "npc_head_of_the_village_mask";
        private const string MayorContinuation = "37_village_forest_pass_5";
        private const string MayorIntro = "7_intro_village_januarius_1";
        private const string MayorIntroMask = "7_intro_village_jully_1";
        private const string MayorIntroReturn = "7_intro_village_januarius_again_1";
        private const float MayorFollowUpGraceSeconds = 30f;
        private const string ForestMineActorScript = "npc_larry";
        private const string ForestMineCandleAnswer = "57_forest_mine_larry_robert_1";
        private const string WorkshopForemanScript = "npc_workshop_foreman";
        private const string WorkshopArmourRequest = "3_intro_defence_armour_1";
        private const string WorkshopArmourComplete = "3_intro_defence_armour_craft_complete";
        private const string IntroDefenceScript = "Event_03_Intro-Defence";
        private static GameObject mayorReplay;
        private static bool mayorReplayFinished;
        private static bool forestMineReplayFinished;
        private static string embeddedReplayScript, embeddedReplayEvent;
        private static WgoData cureReplayPan;

        /// <summary>
        /// Steps a replay skips: their effect already reaches every player from the one who
        /// triggered the scene, or they would start more of the story on the viewer's machine.
        /// Everything else in a scene plays, including NPCs moved, spawned or removed.
        /// </summary>
        private static readonly HashSet<string> Skipped = new HashSet<string>(StringComparer.Ordinal)
        {
            // Quests, rewards and world values (quest, drop, world-value and profile sync)
            "Flow_LazyExpression", "Flow_QuestCustomTrigger", "Flow_AddGameRes", "Flow_SetGameResStr", "Flow_SmartRes",
            "Flow_AddItem", "Flow_DropItem", "Flow_RemoveItemsFromWgoData", "Flow_RemoveDrop", "Flow_SetDropPosition",
            "Flow_DropZombie", "Flow_DropPrayFaith", "Flow_PlayerDropOverhead", "Flow_UnlockePhrase", "Flow_AddPhraseToBlackList",
            // More of the story: other scripts and global triggers
            "Flow_FireEventTrigger", "Flow_FireEventOnGlobalScript", "Flow_RunGlobalScript",
            // Weather and time (host-driven), buildings, bodies, zombies, conveyors, fights, sleep, sermons
            "Flow_SetWeatherState", "Flow_TimeController", "Flow_SetTimeOfDayPreset", "Flow_CreateTownBuilding",
            "Flow_GenerateBody", "Flow_Body", "Flow_ShowNewBodyNotification", "Flow_TryToAddCorpseToPallet",
            "Flow_CreateZombieWgoData", "Flow_AttachZombieToConveyorWorkbench", "Flow_UnAttachZombieFromConveyorWorkbench",
            "Flow_StartCraftAtConveyorWorkbench", "Flow_TryAddToConveyorSystem", "Flow_SetConveyorSystemPauseState",
            "Flow_DisableWorkshopConveyors", "Flow_ToggleNearestWgoWorkEvent", "Flow_AddWgoToSimGroup",
            "Flow_SetFightingState", "Flow_EnablePreFight", "Flow_SetWasInPreFightState", "Flow_SetCapturePointTeam",
            "Flow_CreateAgentAIInstance", "Flow_DestroyAgentAIInstance", "Flow_SetAgentAI",
            "Flow_GoToSleep", "Flow_FinishSermon", "Flow_EndGame",
            // Windows that belong to the player who triggered it
            "Flow_ShowTutorialWindow", "Flow_OpenDemoWindow", "Flow_SetCreditsWindowBackButtonState", "Flow_TryInteract",
        };

        private const byte KindOffer = 0;
        private const byte KindEnd = 1;
        private const byte KindAnswer = 2;
        private const byte KindPulse = 3;
        private static float nextPulse;
        private static readonly Dictionary<ulong, float> ownerPulses = new Dictionary<ulong, float>();
        private static uint? failedOwnedSequence;

        private const float PromptSeconds = 5f;
        private const float StartWindow = 3f;
        private const string GuardsBonfireScript = "Guards_Bonfire";
        private const string ScoutBridgeScript = "GDZone_Intro_Scout_Road_To_Bridge";
        private const string ScoutBridgeEvent = "2_intro_scout_road_to_bridge";
        private const string ScoutDialogueScript = "Event_02_Intro-Scout";
        private const string ScoutDialogueFlag = "2_intro_scout_cross_the_corner_in_progress";
        private static float scoutBridgeDeferredUntil;
        private static Action scoutBridgeOnFinished;

        private static ManualLogSource log;
        private static readonly HashSet<LazyBearTechnology.LazyWidgetBase> replayWindows =
            new HashSet<LazyBearTechnology.LazyWidgetBase>();
        private static WgoData pendingWgo;
        private static string pendingScript;
        private static string pendingEvent;
        private static float pendingAt = -10f;
        private static bool announcedPending;
        private static readonly HashSet<GameObject> replays = new HashSet<GameObject>();
        private static int skippedSteps;
        private static int replaysStarted;
        private static int announced;
        private static int replaysFinished;
        private static int returned;

        // The last steps of the scene being shared, on either side (tests, and the log when one stalls)
        private static string trailScript;
        private static float trailUntil;
        private static readonly Queue<string> trail = new Queue<string>();

        // The offer on screen
        private static readonly Queue<Offer> sceneQueue = new Queue<Offer>();
        private static readonly Dictionary<string, float> receivedSceneEvents = new Dictionary<string, float>();
        private static readonly Dictionary<string, float> recentLeaderScenes = new Dictionary<string, float>();
        private sealed class DeferredQuestEvent
        {
            internal string Script, Event;
            internal float At;
            internal Action OnFinished;
        }
        private static readonly List<DeferredQuestEvent> deferredQuestEvents = new List<DeferredQuestEvent>();
        private static readonly Queue<DeferredQuestEvent> deferredSpatialScenes = new Queue<DeferredQuestEvent>();
        private static int spatialDispatchDepth;
        private static uint spatialSequenceAtEntry;
        private static float lastSourceEndedAt = float.NegativeInfinity;
        private static WgoDataScript localNpcDialogue;
        private sealed class StoryFlowEvent
        {
            internal string Name;
            internal float At;
            internal bool Offered;
        }
        private static ConditionalWeakTable<CustomFlowScript, StoryFlowEvent> storyFlowEvents = new ConditionalWeakTable<CustomFlowScript, StoryFlowEvent>();
        private static FieldInfo controlEnable;
        private static List<UIMultiAnswer> openAnswerMenus;
        private static AccessTools.FieldRef<UIMultiAnswer, List<UIMultiAnswerOption>> answerOptions;
        private static AccessTools.FieldRef<UIMultiAnswerOption, AnswerVisualData> answerVisual;
        private static AccessTools.FieldRef<UIMultiAnswerOption, bool> answerAvailable, forcedAnswer;
        private static AccessTools.FieldRef<UIMultiAnswerOption, TextStyleComponent> answerText;
        private static AccessTools.FieldRef<UIMultiAnswerOption, TextStyle> normalAnswerStyle;
        private static float nextAnswerRefresh;
        private static int missingStoryObjects;
        private static Offer offer;
        private static float offerUntil;
        private static bool offerApproved;
        private static bool watchImmediately;

        // Retained through replay cleanup, until this viewer joins the source's final spot.
        private static Offer viewerScene;
        private static bool returnPending;

        // A viewer on the way to the scene
        private static Offer arriving;
        private static float arrivingSince;

        // The scene being watched: whose, since when, and when to stop it (the scene has ended
        // for the player who triggered it)
        private static Offer watching;
        private static float replayStartedAt;
        private static bool replayDialogueReleased;
        private static float stopAt = -1f;
        private static bool stopClicked;
        private static bool regroupingAfterReplay;
        private static int replaysStopped;
        private static bool previewWatching;

        // Steps of a stopped replay still arriving from tweens and timers: dropped
        private static readonly HashSet<object> stoppedGraphs = new HashSet<object>();
        private static float stoppedUntil;

        // The scene this player triggered and offered, to tell the others when it ends
        private static string sharedScript;
        private static string sharedEvent;
        private static uint sharedSequence, nextSceneSequence, openingFadeSequence;
        private static bool openingFadeReleased;
        private static Offer ownedOffer;
        private static Offer missedHostScene;
        private static Offer followEnding;
        private static float sharedSince;
        private static GameObject sharedObject;
        private static MethodInfo storyPartTarget;
        private static ConditionalWeakTable<GlobalFlowScript, object> storiesStartedBeforeJoin = new ConditionalWeakTable<GlobalFlowScript, object>();
        private static bool sharedObjectFound;
        private static float sharedFreeSince = -1f;
        private static GameObject lastFlowLockOwner;
        private static float orphanedLockSince = -1f;

        // Answers: the triggering player's choices, heard before or after the replay reaches them
        private static readonly Dictionary<string, Queue<string>> answersHeard = new Dictionary<string, Queue<string>>();
        private static readonly Dictionary<string, HeldAnswer> answersHeld = new Dictionary<string, HeldAnswer>();
        private static readonly HashSet<string> replayChoices = new HashSet<string>();
        private static readonly Dictionary<string, bool> replayBlackList = new Dictionary<string, bool>();
        private static int answersSent;
        private static int answersFollowed;

        private sealed class HeldAnswer
        {
            internal Flow_MultiAnswer Node;
            internal Flow Flow;
            internal float Since;
        }

        // Host: who is showing which scene, to end it for the others if they leave
        private static readonly Dictionary<ulong, Offer> sharers = new Dictionary<ulong, Offer>();

        private sealed class Offer
        {
            internal uint Sequence;
            internal int ArenaGeneration = CoopPartyCombat.ArenaGeneration;
            internal bool SourceEnded;
            internal bool Completed;
            internal bool SingleLeader;
            internal bool OwnPace;
            internal bool StayInPlace;
            internal bool Superseded;
            internal bool SupersededByArena => Script != "Preview" && ArenaGeneration != CoopPartyCombat.ArenaGeneration;
            internal float Duration;
            internal string Target = string.Empty;
            internal string TargetDefinition, TargetTag;
            internal Vector3? ConversationActorStart;
            internal ulong From;
            internal string Name;
            internal string Script;
            internal string Event;
            internal string SceneId;
            internal string EnvironmentPreset;
            internal Vector3 Position;
            internal Landing End;

            // A sermon: which one and whether it went well ("id|1"), for the viewer's copy to show the same
            internal string Sermon = string.Empty;

            // The triggering player's answers so far, for a viewer who starts watching later
            internal readonly List<KeyValuePair<string, string>> Answers = new List<KeyValuePair<string, string>>();
        }

        private struct Landing
        {
            internal string Scene, Preset;
            internal Vector3 Position;
            internal bool Valid => !string.IsNullOrEmpty(Scene);
        }

        private static Landing lastGrounded, storyAnchor, lastCompletedLanding;
        private const string RetreatScript = "Event_03_Intro-Defence_After_Fight";
        private const string FightbackScript = "Event_15_Guards_Fightback";
        private const string GateQuest = "3_intro_base_town_gate";
        private const string GateBattle = "3_intro_defence_barricade_destroyed";
        private const string GateFollowUp = "4_intro_base_after_retreat_1";
        private const string CrossroadsQuest = "4_intro_base_crossroad_after";
        private static readonly FieldInfo activeSpeech = AccessTools.Field(typeof(UISpeechBubble), "activeBubbles");
        private static readonly FieldInfo speechAnimator = AccessTools.Field(typeof(UISpeechBubble), "textAnimator");
        private static readonly FieldInfo speechShowTime = AccessTools.Field(typeof(UISpeechBubble), "bubbleShowTime");
        private static readonly FieldInfo speechSkippable = AccessTools.Field(typeof(UISpeechBubble), "canSkipBubble");
        private static readonly FieldInfo speechDisappearing = AccessTools.Field(typeof(UISpeechBubble), "disappearing");
        private static float nextGroundCheck;

        private static Landing CurrentLanding() => MainGame.PlayerData == null || MainGame.PlayerController == null
            ? default(Landing) : new Landing { Scene = MainGame.PlayerData.currentGameSceneId,
                Preset = EnvironmentEngine.Instance?.TimesOfDay?.name ?? "indoor", Position = MainGame.PlayerController.transform.position };

        private static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        internal static bool Enabled { get; set; } = true;
        internal static bool AskBeforeTeleport
        {
            get => CoopScenePreferences.AskBeforeTeleport;
            set => CoopScenePreferences.AskBeforeTeleport = value;
        }
        internal static bool ViewingStory => watching != null;
        internal static bool ReplayTransitionPending => viewerScene != null || regroupingAfterReplay;
        internal static ulong? ReplayOwner => Replaying ? watching?.From : null;
        internal static bool MayorReplayMovesActor(WgoData npc) => mayorReplay != null && !mayorReplayFinished &&
            (npc.id == MayorMask || npc.id == MayorScript);
        internal static bool StoryOwnsScreen => sharedScript != null || watching != null || arriving != null || localNpcDialogue != null;
        internal static bool ServerStoryActive => ownedOffer != null ||
            sharers.Keys.Any(id => NetworkManager.Singleton.ConnectedClientsIds.Contains(id));
        internal static bool CanStartQuestRecovery => NetworkManager.Singleton is { IsHost: true, IsListening: true } &&
            !ServerStoryActive && !StoryOwnsScreen && !Replaying && !CoopSleepSync.Resting && !CoopSleepSync.InPartyBed && !CoopPartyCombat.Participating &&
            MainGame.Instance?.gameState == MainGame.GameState.InGame &&
            MainGame.PlayerController is PlayerController keeper && keeper.IsControlEnabledByType(TakenControlType.ByTeleport) &&
            (CoopDedicatedHost.Enabled || keeper.IsControlEnabledByType(TakenControlType.ByFlow));
        internal static void ClearRecoveryLanding() => lastCompletedLanding = default;
        internal static bool CanRegroupParty => NetworkManager.Singleton is { IsHost: true, IsListening: true } &&
            !CoopQuestRecovery.Pending && !ServerStoryActive && !StoryOwnsScreen &&
            !CoopSleepSync.Resting && !CoopPartyCombat.Participating && IsSceneLanding(lastCompletedLanding);

        internal static bool RegroupParty() => CanRegroupParty && CoopPartyTools.RegroupAt(
            lastCompletedLanding.Scene, lastCompletedLanding.Preset, lastCompletedLanding.Position);

        private static bool IsSceneLanding(Landing landing) => landing.Valid && Finite(landing.Position.sqrMagnitude) &&
            landing.Position.sqrMagnitude <= 1e12f &&
            MainGame.Instance?.GameSave?.worldData?.GetGameSceneDataById(landing.Scene) != null;

        private static bool MatchesGuestLanding(ulong guest, Landing end) =>
            CoopSceneSync.TryGetLocation(guest, out string scene, out Vector3 position) && scene == end.Scene &&
            (end.Position - position).sqrMagnitude <= 64f;

        internal enum OperatorSceneAdvance { Unavailable, Advanced, ChoiceRequired }

        private static IEnumerable<UISpeechBubble> VisibleSceneLines()
        {
            if (activeSpeech?.GetValue(null) is System.Collections.IDictionary bubbles)
                foreach (var bubble in bubbles.Values.OfType<UIDialogBubble>())
                    if (bubble != null && bubble.isActiveAndEnabled && speechDisappearing?.GetValue(bubble) is false)
                        yield return bubble;
        }

        private static bool HasOpenSceneDialogue() =>
            openAnswerMenus?.Any(menu => menu != null && menu.isActiveAndEnabled) == true || VisibleSceneLines().Any();

        private static void HoldReplayLine(UISpeechBubble __instance, bool ___canSkipBubble, ref float ___bubbleShowTime)
        {
            // The native click and controller handlers still dismiss the line. Keep only its
            // automatic timer open, so its voice, typewriter, and animation continue normally.
            if (watching?.OwnPace == true && __instance is UIDialogBubble && ___canSkipBubble && ___bubbleShowTime > 0f)
                ___bubbleShowTime = Mathf.Max(1f, ___bubbleShowTime);
        }

        private static bool AllowReplayTravel(Flow_TeleportPlayer __instance)
        {
            if (watching?.StayInPlace != true || !InReplay(__instance)) return true;
            // A scene that needs another location cannot replay its remaining steps here.
            stopClicked = true;
            return false;
        }

        private static QuestStatus? CurrentQuestStatus(string id) =>
            MainGame.Instance?.GameSave?.questSystemData?.questCollection?.quests
                ?.FirstOrDefault(quest => quest != null && quest.id == id)?.status;

        internal static OperatorSceneAdvance ContinueServerScene()
        {
            if (!CoopDedicatedHost.Enabled || ownedOffer == null || Replaying || CoopSleepSync.Resting ||
                CoopPartyCombat.Participating || MainGame.Instance?.gameState != MainGame.GameState.InGame)
                return OperatorSceneAdvance.Unavailable;

            var choices = openAnswerMenus?.Where(menu => menu != null && menu.isActiveAndEnabled)
                .SelectMany(menu => answerOptions(menu) ?? Enumerable.Empty<UIMultiAnswerOption>())
                .Where(option => option != null && option.isActiveAndEnabled).Take(2).ToArray();
            if (choices?.Length > 0)
            {
                var choice = choices[0];
                var visual = answerVisual(choice);
                // Native dialogue handles the callback and sync. Leave choices and payments to the player.
                if (choices.Length != 1 || visual?.answerData?.costRes != null || forcedAnswer(choice) ||
                    !RefreshAnswer(choice, visual)) return OperatorSceneAdvance.ChoiceRequired;
                if (!choice.AcceptsChoice) return OperatorSceneAdvance.Unavailable;
                choice.OnItemPress();
                return OperatorSceneAdvance.Advanced;
            }

            var line = VisibleSceneLines().FirstOrDefault(bubble => speechSkippable?.GetValue(bubble) is true);
            if (line == null || speechShowTime == null) return OperatorSceneAdvance.Unavailable;
            object animator = speechAnimator?.GetValue(line);
            if (animator != null) AccessTools.Method(animator.GetType(), "Complete", Type.EmptyTypes)?.Invoke(animator, null);
            speechShowTime.SetValue(line, -1f);
            return OperatorSceneAdvance.Advanced;
        }

        internal static bool RecoverTownGate(NetworkManager net)
        {
            var player = MainGame.PlayerController;
            if (!CoopDedicatedHost.Enabled || CoopQuestRecovery.Pending || net?.IsHost != true || MainGame.Instance?.gameState != MainGame.GameState.InGame ||
                player == null || !player.IsControlEnabledByType(TakenControlType.ByTeleport) ||
                CoopSleepSync.Resting || CoopPartyCombat.Participating || Replaying || sharers.Count != 0 ||
                localNpcDialogue != null || sharedScript != null && sharedScript != RetreatScript ||
                CurrentQuestStatus(GateQuest) != QuestStatus.InProgress ||
                CurrentQuestStatus(GateBattle) != QuestStatus.Completed)
                return false;

            Landing origin = CurrentLanding();
            if (sharedScript == RetreatScript) EndOwnedFlow(net, origin);
            var retreat = FindRunning(RetreatScript)?.GetComponent<GlobalFlowScript>();
            if (retreat != null)
            {
                var graph = retreat.GetComponent<FlowScriptController>()?.graph;
                if (graph != null) stoppedGraphs.Add(graph);
                stoppedUntil = Time.unscaledTime + 60f;
                retreat.Terminate(false);
            }
            lastCompletedLanding = default;
            LazyUI.Get<UICinematic>()?.DisableCinematic(instant: true);
            UISpeechBubble.ForceHideAll();
            ClearStoryFade(LazyUI.Get<UIFade>());
            player.MovementComponent?.ForceStop();
            player.PlayerWorkComponent?.StopInteraction();
            player.SetControlTakenType(TakenControlType.ByFlow, true);
            // The final retreat line runs the authored gate completion and crossroads follow-up.
            GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.SpeechSaid, "3_intro_defence_retreat_27");
            return CurrentQuestStatus(GateQuest) == QuestStatus.Completed;
        }
        internal static bool CanReleaseView => watching != null;
        internal static void ReleaseView() { if (watching != null) stopClicked = true; }
        internal static string SceneControllers()
        {
            var owners = running.Where(scene => !scene.SourceEnded && CoopSession.MemberIds.Contains(scene.From)).Select(scene => scene.From).ToList();
            if (watching != null) owners.Add(watching.From);
            if (arriving != null) owners.Add(arriving.From);
            if (sharedScript != null || localNpcDialogue != null) owners.Add(NetworkManager.Singleton.LocalClientId);
            return string.Join(", ", owners.Distinct().Select(CoopRecovery.Name));
        }

        internal static bool Replaying => replays.Count > 0;

        internal static string Describe()
        {
            return "scene share: announced=" + announced + ", replays=" + replaysStarted + ", finished=" + replaysFinished + ", stopped=" + replaysStopped + ", returned=" + returned + ", late joins=" + lateJoins + ", running elsewhere=" + running.Count + ", skipped steps=" + skippedSteps + ", answers sent=" + answersSent + ", answers followed=" + answersFollowed +
                   (offer != null ? ", offer from " + offer.Name + " (" + offer.Script + ")" : string.Empty) + (Replaying ? ", replaying" : string.Empty) +
                   (sharedScript != null ? ", owning=" + sharedScript + " elapsed=" + (Time.unscaledTime - sharedSince).ToString("F1") + "s" : string.Empty) +
                   (watching != null ? ", watching=" + watching.Name + ":" + watching.Script + ":" + watching.Event + ", arriving=" + (arriving != null) : string.Empty) +
                   (localNpcDialogue != null ? ", local NPC dialogue=" + localNpcDialogue.ScriptName : string.Empty) +
                   ", already absent story objects=" + missingStoryObjects +
                    (trail.Count > 0 ? ", last steps " + string.Join(" > ", trail.ToArray()) : string.Empty);
        }

        internal static string DescribeIncident() => "NPC dialogue: " + (localNpcDialogue != null ? localNpcDialogue.ScriptName : "none") +
            "; owning: " + (sharedScript ?? "none") +
            "; watching: " + (watching == null ? "none" : watching.Name + ":" + watching.Script + ":" + watching.Event);

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static void ResetSession()
        {
            foreach (GameObject go in new List<GameObject>(replays))
            {
                if (go == null) continue;
                go.GetComponent<CustomFlowScript>()?.Terminate(false);
                UnityEngine.Object.Destroy(go);
            }
            replays.Clear(); sceneQueue.Clear(); running.Clear(); sharers.Clear();
            GiveSermonBack();
            CoopBuildSync.ClearStoryActorRemovals();
            ClearCureReplayPan();
            CloseReplayWindows();
            ownerPulses.Clear(); nextPulse = 0f;
            receivedSceneEvents.Clear(); recentLeaderScenes.Clear(); deferredQuestEvents.Clear();
            deferredSpatialScenes.Clear(); spatialDispatchDepth = 0;
            lastSourceEndedAt = float.NegativeInfinity;
            lastCompletedLanding = default;
            ClearReplayAnswers(); stoppedGraphs.Clear(); laterCalls.Clear();
            SetOffer(null);
            arriving = watching = viewerScene = missedHostScene = followEnding = ownedOffer = null;
            sharedSequence = nextSceneSequence = openingFadeSequence = 0;
            openingFadeReleased = false;
            localNpcDialogue = null;
            storyFlowEvents = new ConditionalWeakTable<CustomFlowScript, StoryFlowEvent>();
            storiesStartedBeforeJoin = new ConditionalWeakTable<GlobalFlowScript, object>();
            scoutBridgeDeferredUntil = 0f;
            scoutBridgeOnFinished = null;
            missingStoryObjects = 0;
            sharedScript = sharedEvent = pendingScript = null; sharedObject = null; pendingWgo = null;
            lastFlowLockOwner = null;
            orphanedLockSince = -1f;
            failedOwnedSequence = null;
            lastGrounded = storyAnchor = default;
            nextGroundCheck = 0;
            nextAnswerRefresh = 0;
            returnPending = false; stopAt = -1f; previewWatching = false; regroupingAfterReplay = false;
            CoopScenePrompt.Withdraw(); CoopScenePrompt.HidePanel();
        }

        internal static void Install(Harmony harmony)
        {
            try
            {
                controlEnable = AccessTools.Field(typeof(GK2.FlowCanvasNodes.Flow_SetControlActive), "isEnable");
                // Local story restrictions also apply when the party has disabled scene sharing.
                harmony.Patch(AccessTools.Method(typeof(FlowOutput), nameof(FlowOutput.Call)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(FlowCallPrefix)));
                harmony.Patch(AccessTools.Method(typeof(UIMultiAnswerOption), nameof(UIMultiAnswerOption.OnItemPress)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(CheckLiveAnswer)));
                InstallAnswerRefresh();
                if (!Enabled) return;
                harmony.Patch(AccessTools.Method(typeof(UISpeechBubble), "CheckBubbleTime"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(HoldReplayLine)));
                harmony.Patch(AccessTools.Method(typeof(Flow_TeleportPlayer), "Teleport"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(AllowReplayTravel)));
                harmony.Patch(AccessTools.Method(typeof(GlobalScriptsManager), nameof(GlobalScriptsManager.FireEvent)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(FireEventPrefix)));
                harmony.Patch(AccessTools.Method(typeof(GlobalEventsSystem), nameof(GlobalEventsSystem.FireTrigger)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(AllowSpatialStoryTrigger)),
                    finalizer: new HarmonyMethod(typeof(CoopSceneShare), nameof(EndSpatialDispatch)));
                harmony.Patch(AccessTools.Method(typeof(GlobalScriptsManager), nameof(GlobalScriptsManager.RunFlowScript), new[] { typeof(string), typeof(Action), typeof(FlowScriptLoadMode) }),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(RunScriptPrefix)),
                    postfix: new HarmonyMethod(typeof(CoopSceneShare), nameof(TrackStoryStartedBeforeJoin)));
                harmony.Patch(AccessTools.Method(typeof(WgoDataScriptsManager), nameof(WgoDataScriptsManager.FireEvent)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(WgoEventPrefix)));
                harmony.Patch(AccessTools.Method(typeof(CustomFlowScript), nameof(CustomFlowScript.FireEvent)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(TrackStoryFlowEvent)));
                harmony.Patch(AccessTools.Method(typeof(UICinematic), nameof(UICinematic.EnableCinematic)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(SceneShowing)));
                harmony.Patch(AccessTools.Method(typeof(Flow_Cinematic), "ChangeCinematic"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(AnnounceCinematicHandoff)));
                harmony.Patch(AccessTools.Method(typeof(Flow_Fade), "DoFade"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(AnnounceOpeningFade)));
                harmony.Patch(AccessTools.Method(typeof(PlayerController), nameof(PlayerController.SetControlTakenType)),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(ControlTaken)));
                harmony.Patch(AccessTools.Method(typeof(MainGame), "OnWindowOpened"),
                    postfix: new HarmonyMethod(typeof(CoopSceneShare), nameof(ReplayWindowOpened)));
                harmony.Patch(AccessTools.Method(typeof(UINotesWindow), "Open", new[] { typeof(UINotesWindowData) }),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(OpenNotesPrefix)));
                harmony.Patch(AccessTools.Method(typeof(GK2.FlowCanvasNodes.Flow_SetControlActive), "SetControl"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(TrackNpcControl)));
                harmony.Patch(AccessTools.Method(typeof(WorldData), nameof(WorldData.RemoveWgoDataFromGameScene), new[] { typeof(WgoData), typeof(bool) }),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(RemoveStoryObject)));
                harmony.Patch(AccessTools.Method(typeof(Flow_DestroyWgoData), "DestroyWgoData"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(TrackRemovedActors)),
                    postfix: new HarmonyMethod(typeof(CoopSceneShare), nameof(ShareRemovedActors)));
                harmony.Patch(AccessTools.Method(typeof(GK2.FlowCanvasNodes.Flow_SpawnWgo), "SpawnWgoData"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(StoryObjectSpawn)),
                    postfix: new HarmonyMethod(typeof(CoopSceneShare), nameof(StoryObjectSpawned)));
                storyPartTarget = AccessTools.Method(typeof(GKCustomFlowNodeWithWgoData), "GetWgoData");
                var changeStoryPart = AccessTools.Method(typeof(Flow_ApplyWgoDataPartState), "ChangeWgoViewState");
                if (storyPartTarget != null && changeStoryPart != null)
                    harmony.Patch(changeStoryPart, postfix: new HarmonyMethod(typeof(CoopSceneShare), nameof(StoryPartChanged)));
                var changeStoryHint = AccessTools.Method(typeof(Flow_AddInteractionEvent), "AddEvent");
                if (storyPartTarget != null && changeStoryHint != null)
                    harmony.Patch(changeStoryHint,
                        prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(CaptureStoryHint)),
                        postfix: new HarmonyMethod(typeof(CoopSceneShare), nameof(ShareStoryHint)));
                harmony.Patch(AccessTools.Method(typeof(Flow_CheckPhraseInBlackList), "Check"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(CheckReplayPhrase)));
                var checkPhrases = AccessTools.Method(typeof(Flow_CheckMultiplePhrasesInBlackList), "Check");
                if (checkPhrases != null)
                    harmony.Patch(checkPhrases, prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(CheckReplayPhrases)));
                var releaseOnError = new HarmonyMethod(typeof(CoopSceneShare), nameof(ReleaseBrokenStoryFlow));
                harmony.Patch(AccessTools.Method(typeof(Flow_MultiTalk), "DoTalkIteration"), finalizer: releaseOnError);
                harmony.Patch(AccessTools.Method(typeof(Flow_GoTo), "GoTo"),
                    prefix: new HarmonyMethod(typeof(CoopSceneShare), nameof(SkipMissingFightbackGuard)) { priority = Priority.First },
                    finalizer: releaseOnError);
                log.LogInfo("Scene share: players can watch each other's story scenes.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Scene share disabled: " + ex.Message);
            }
        }

        private static void InstallAnswerRefresh()
        {
            try
            {
                answerOptions = AccessTools.FieldRefAccess<UIMultiAnswer, List<UIMultiAnswerOption>>("answerOptions");
                answerVisual = AccessTools.FieldRefAccess<UIMultiAnswerOption, AnswerVisualData>("visualData");
                answerAvailable = AccessTools.FieldRefAccess<UIMultiAnswerOption, bool>("available");
                forcedAnswer = AccessTools.FieldRefAccess<UIMultiAnswerOption, bool>("forceSelectionNoHandle");
                answerText = AccessTools.FieldRefAccess<UIMultiAnswerOption, TextStyleComponent>("textStyleComponent");
                normalAnswerStyle = AccessTools.FieldRefAccess<UIMultiAnswerOption, TextStyle>("hightlightedTextStyle");
                openAnswerMenus = AccessTools.Field(typeof(UIMultiAnswer), "multiAnswers").GetValue(null) as List<UIMultiAnswer>;
            }
            catch (Exception ex) { log.LogWarning("Live dialogue requirements unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool CheckLiveAnswer(UIMultiAnswerOption __instance, bool ___forceSelectionNoHandle,
            AnswerVisualData ___visualData, ref bool ___available, bool ___interactableByAnimation, UIMultiAnswer ___multiAnswer)
        {
            if (___forceSelectionNoHandle || NetworkManager.Singleton?.IsListening != true) return true;
            if (Replaying) return !CoopQuestCosts.IsQuoted(___visualData?.answerData);
            // A visible answer can gain or lose its prerequisites while the menu is open.
            // Recheck before the native button takes payment or gives a reward.
            if (openAnswerMenus == null)
            {
                if (!RetiredAnswer(__instance.AnswerId))
                    return CoopQuestCosts.CanPress(__instance, ___visualData, ___multiAnswer, ___interactableByAnimation);
                ___available = false;
                return false;
            }
            return RefreshAnswer(__instance, ___visualData) &&
                CoopQuestCosts.CanPress(__instance, ___visualData, ___multiAnswer, ___interactableByAnimation);
        }

        private static bool RetiredAnswer(string phrase) => !string.IsNullOrEmpty(phrase) &&
            MainGame.Instance?.GameSave?.knowledgeSystem?.blackListPhrases.Contains(phrase) == true;

        private static bool HasAnswerResources(PlayerData player, SmartRes requirements) => requirements == null ||
            (requirements.items?.All(item => player.Inventory.Data.HasItemQuantityInInventory(item.itemId, item.count)) != false &&
             requirements.gameRes?.List?.All(res => player.IsEnoughRes(res)) != false);

        private static bool CanUseAnswer(AnswerData data, PlayerData player)
        {
            if (data == null || player == null) return true;
            bool date = !string.IsNullOrEmpty(data.dayNumber);
            bool order = !string.IsNullOrEmpty(data.order);
            if (data.lockRes == null && data.costRes == null && !date && !order) return !data.notAvailable;
            var save = MainGame.Instance.GameSave;
            return HasAnswerResources(player, data.lockRes) && HasAnswerResources(player, data.costRes) &&
                (!date || save.environmentData.CurrentDayNumber == ConstDef.Get(data.dayNumber).IntValue) &&
                (!order || save.vendorSystem.IsOrderFinished(data.order));
        }

        private static bool RefreshAnswer(UIMultiAnswerOption option, AnswerVisualData visual)
        {
            if (visual == null) return option.Available;
            bool eligible = !RetiredAnswer(visual.id) && CoopQuestCosts.IsOpen(visual.answerData) &&
                CoopMercenarySync.MeetsSharedAnswerRequirements(visual.id) &&
                CanUseAnswer(visual.answerData, MainGame.PlayerData);
            if (eligible == option.Available) return eligible;
            answerAvailable(option) = eligible;
            if (eligible) answerText(option).SetTextStyle(normalAnswerStyle(option));
            option.ShowIcons();
            option.UpdateAnswerPosition();
            return option.Available;
        }

        private static void RefreshOpenAnswers()
        {
            if (openAnswerMenus == null || openAnswerMenus.Count == 0 || MainGame.PlayerData == null || Replaying ||
                Time.unscaledTime < nextAnswerRefresh) return;
            nextAnswerRefresh = Time.unscaledTime + 0.5f;
            for (int i = 0; i < openAnswerMenus.Count; i++)
            {
                var menu = openAnswerMenus[i];
                if (menu == null || !menu.isActiveAndEnabled) continue;
                var options = answerOptions(menu);
                if (options == null) continue;
                foreach (var option in options)
                    if (option != null && !forcedAnswer(option)) RefreshAnswer(option, answerVisual(option));
            }
        }

        internal static bool HasRemoteStory(ulong owner) => sharers.ContainsKey(owner);

        internal static WgoData FindConsumedStoryActor(ulong? owner, string actor, string cue)
        {
            Offer active;
            if (owner.HasValue)
            {
                if (!sharers.TryGetValue(owner.Value, out active) || active.Target != actor || active.Event != cue) return null;
            }
            else
            {
                active = running.LastOrDefault(scene => scene.Target == actor && scene.Event == cue);
                if (active == null) return null;
            }
            // Quest expressions can spawn the same tagged actor on each machine.
            // Use the same unambiguous match that binds the dialogue replay.
            return FindConversationTarget(active);
        }

        private static bool SkipMissingFightbackGuard(Flow_GoTo __instance, Flow flow,
            ValueInput<string> ___fireEventOnFinish, FlowOutput ___out)
        {
            if (__instance.movePlayer || __instance.graph?.agent?.GetComponent<GlobalFlowScript>()?.ScriptName != FightbackScript)
                return true;

            string guardTag;
            switch (___fireEventOnFinish.value)
            {
                case "tp_to_barracks_left": guardTag = "npc_city_guard_02"; break;
                case "tp_to_barracks_right": guardTag = "npc_city_guard_03"; break;
                default: return true;
            }

            var world = MainGame.WorldData;
            if (world == null || world.GetWgoDataByCustomTag(guardTag) != null) return true;

            // The side guards have no OnFinish connections. Continue the authored scene through Out.
            log.LogInfo("Scene share: continuing the first guard battle ending without " + guardTag + ".");
            ___out.Call(flow);
            return false;
        }

        private static Exception ReleaseBrokenStoryFlow(FlowNode __instance, Exception __exception)
        {
            if (__exception == null) return null;
            if (watching != null && InReplay(__instance))
            {
                if (!stopClicked)
                    log.LogWarning("Scene share: releasing viewer after a story error in " + watching.Script + ": " + Plugin.Unwrap(__exception).Message);
                stopClicked = true;
                return null;
            }
            if (sharedScript == null || sharedObject == null || __instance.graph?.agent?.gameObject != sharedObject ||
                MainGame.PlayerController?.IsControlEnabledByType(TakenControlType.ByFlow) != false) return __exception;
            if (failedOwnedSequence != sharedSequence)
                log.LogWarning("Scene share: " + sharedScript + " failed during " + __instance.GetType().Name + ": " + Plugin.Unwrap(__exception).Message);
            // Stop the exact failed scene on the next update after the native callback unwinds.
            failedOwnedSequence = sharedSequence;
            return null;
        }

        private static bool CheckReplayPhrase(Flow_CheckPhraseInBlackList __instance, Flow flow, ValueInput<string> ___phrase,
            FlowOutput ___true, FlowOutput ___false, ref bool ___innerCondition)
        {
            if (__instance.checkInUnlockedList || watching == null || !InReplay(__instance)) return true;
            if (!TryReplayBlacklist(___phrase.value, out bool blocked)) return true;
            ___innerCondition = blocked;
            (blocked ? ___true : ___false).Call(flow);
            return false;
        }

        private static bool CheckReplayPhrases(Flow_CheckMultiplePhrasesInBlackList __instance, Flow flow,
            List<ValueInput<string>> ___phrasesList, FlowOutput ___true, FlowOutput ___false)
        {
            if (watching == null || !InReplay(__instance)) return true;
            var savedBlacklist = MainGame.Instance?.GameSave?.knowledgeSystem?.blackListPhrases;
            if (savedBlacklist == null || ___phrasesList == null) return true;

            // Multi-option scenes use the same temporary answer state as the single
            // phrase branch. Each phrase must be blocked before the native true branch runs.
            bool allBlocked = ___phrasesList.All(port =>
            {
                string phrase = port.value;
                return TryReplayBlacklist(phrase, out bool blocked) ? blocked : savedBlacklist.Contains(phrase);
            });
            (allBlocked ? ___true : ___false).Call(flow);
            return false;
        }

        private static bool TryReplayBlacklist(string phrase, out bool blocked)
        {
            blocked = false;
            if (string.IsNullOrEmpty(phrase)) return false;
            if (replayBlackList.TryGetValue(phrase, out blocked)) return true;
            // A mirrored quest can blacklist the owner's next topic while the viewer is
            // still hearing the preceding one. Keep the topic visible until its answer plays.
            return !replayChoices.Contains(phrase) && watching.Answers.Any(choice => choice.Value == phrase);
        }

        private static void StoryPartChanged(FlowNode __instance, ValueInput<string> ___wgoPartId)
        {
            if (!CoopBuildSync.Enabled || NetworkManager.Singleton?.IsListening != true ||
                sharedObject == null || __instance.graph?.agent?.gameObject != sharedObject) return;
            try
            {
                CoopBuildSync.PublishStoryPart(storyPartTarget.Invoke(__instance, null) as WgoData, ___wgoPartId.value);
            }
            catch (Exception ex) { log.LogWarning("Could not share a story object state: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool CaptureStoryHint(Flow_AddInteractionEvent __instance, Flow flow, ValueInput<string> ___eventId,
            FlowOutput ___out, out WgoData __state)
        {
            __state = null;
            if (!CoopBuildSync.Enabled || NetworkManager.Singleton?.IsListening != true) return true;
            if (__instance.isFake && InReplay(__instance))
            {
                // The shared marker already accounts for this change, wherever the viewer is.
                ___out.Call(flow);
                return false;
            }
            if (sharedObject == null || __instance.graph?.agent?.gameObject != sharedObject ||
                (!__instance.remove && !__instance.isFake)) return true;
            try
            {
                var data = storyPartTarget.Invoke(__instance, null) as WgoData;
                if (!__instance.remove || CoopBuildSync.HasStoryHint(data, ___eventId.value)) __state = data;
            }
            catch (Exception ex) { log.LogWarning("Could not read a story marker: " + Plugin.Unwrap(ex).Message); }
            return true;
        }

        private static void ShareStoryHint(ValueInput<string> ___eventId, WgoData __state)
        {
            if (__state == null) return;
            try { CoopBuildSync.PublishStoryHint(__state, ___eventId.value); }
            catch (Exception ex) { log.LogWarning("Could not share a story marker: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool StoryObjectSpawn(FlowNode __instance, Flow flow, ValueInput<string> ___id,
            ValueInput<string> ___customTag, ValueInput<string> ___worldId, ValueInput<Vector3> ___position,
            FlowOutput ___out, ref WgoData ___spawnedData, out bool __state)
        {
            __state = false;
            var net = NetworkManager.Singleton;
            if (!CoopBuildSync.Enabled || net?.IsListening != true) return true;
            var agent = __instance.graph?.agent;
            bool owner = sharedObject != null && agent?.gameObject == sharedObject;
            bool replay = InReplay(__instance);
            var script = replay ? null : agent?.GetComponent<GlobalFlowScript>();
            bool nativeStory = script != null && CanQueueStoryEvent(script.ScriptName);
            bool startedBeforeJoin = net.IsHost && script != null && storiesStartedBeforeJoin.TryGetValue(script, out _);
            if (!owner && !replay && !nativeStory && !startedBeforeJoin) return true;

            string definition = ___id.value;
            bool preparesActor = nativeStory && definition?.StartsWith("npc_", StringComparison.Ordinal) == true;
            // Some quest events prepare the actors without taking control. They
            // must reach viewers before the next event plays their cutscene.
            bool hostStory = startedBeforeJoin || (net.IsHost && preparesActor);
            string tag = ___customTag.value;
            string scene = ___worldId.value;
            if (string.IsNullOrEmpty(scene)) scene = MainGame.PlayerData.currentGameSceneId;
            if (string.IsNullOrEmpty(tag))
            {
                // Authored debris must have the same world identity on the leader,
                // spectator and server even though the native graph leaves its tag empty.
                // A sleep or quest transition can resume in a new instance of the graph.
                bool publish = owner || hostStory || (nativeStory && !Replaying && CoopPartyRules.CanLeadStory(net.LocalClientId));
                if (!publish && !replay) return true;
                if (!CoopStableIds.Enabled || string.IsNullOrEmpty(definition) ||
                    !CoopStableIds.IsStoryHarvestDefinition(GameBalance.Me.GetData<WGODef>(definition)))
                    return true;
                ___spawnedData = CoopStableIds.AddStoryHarvest(definition, scene, ___position.value);
                if (publish) CoopBuildSync.PublishStoryObject(___spawnedData);
                ___out.Call(flow);
                return false;
            }
            if (!owner && !replay && !hostStory && !preparesActor) return true;
            var existing = CoopBuildSync.FindStoryObject(definition, tag, scene, ___position.value,
                matchMovingNpc: replay || (!net.IsHost && preparesActor));
            if (existing == null)
            {
                __state = owner || hostStory;
                return true;
            }
            ___spawnedData = existing;
            ___out.Call(flow);
            return false;
        }

        private static void StoryObjectSpawned(FlowNode __instance, WgoData ___spawnedData, bool __state)
        {
            if (__state && ___spawnedData != null) CoopBuildSync.PublishStoryObject(___spawnedData);
            if (___spawnedData?.id == "pan_potato" && __instance.graph?.agent?.gameObject.name == CureReplayObjectName)
                cureReplayPan = ___spawnedData;
        }

        private static void ClearCureReplayPan()
        {
            var pan = cureReplayPan;
            cureReplayPan = null;
            var world = MainGame.Instance?.GameSave?.worldData;
            if (pan != null && world?.GetWgoData(pan.UniqueId) == pan)
                world.RemoveWgoDataFromGameScene(pan);
        }

        // ---------------------------------------------------------------- the player who triggers it

        private static bool FireEventPrefix(string scriptName, string eventName, Action onFinished)
        {
            if (CoopQuestSync.ApplyingRemote)
            {
                // The chest opener gets this note. Other players still receive the quest
                // transition, but the note must not open later and pause their controls.
                if (scriptName == "Event_137_Base_Resurrection" && eventName == "137_base_resurection_room_note") return false;
                // Quest expressions still update this player's world and rewards. A cinematic
                // they start must follow its owner's shared replay instead of starting a second
                // independent scene and offering it back to that owner.
                deferredQuestEvents.Add(new DeferredQuestEvent { Script = scriptName, Event = eventName, At = Time.unscaledTime + 0.5f, OnFinished = onFinished });
                return false;
            }
            if (IsWorkshopArmourCompletion(scriptName, eventName) && NetworkManager.Singleton?.IsHost == true &&
                watching?.Script == WorkshopForemanScript && watching.Event == WorkshopArmourRequest)
            {
                // The conveyor only completes on the host. This replay is waiting for the same
                // completion and would suppress the host's offer for the follow-up scene.
                viewerScene = null;
                StopWatching();
                returnPending = false;
                ReturnViewer();
            }
            if (spatialDispatchDepth > 0 && spatialSequenceAtEntry != nextSceneSequence && OwnSceneHasControl &&
                scriptName != sharedScript && CanQueueStoryEvent(scriptName))
            {
                // A single zone entry can start two quests. Let the first scene finish before
                // a sibling script takes control and replaces its offer.
                deferredSpatialScenes.Enqueue(new DeferredQuestEvent { Script = scriptName, Event = eventName, OnFinished = onFinished });
                log.LogInfo("Scene share: queued " + scriptName + ":" + eventName + " behind " + sharedScript + ".");
                return false;
            }
            if (scriptName == ScoutBridgeScript && eventName == ScoutBridgeEvent &&
                NetworkManager.Singleton?.IsListening == true && MainGame.PlayerData?.GetResInt(ScoutDialogueFlag) > 0)
            {
                // Its true branch takes control and immediately terminates. Let the
                // preceding dialogue finish rather than give the helper the screen.
                if (scoutBridgeDeferredUntil == 0f)
                {
                    scoutBridgeDeferredUntil = Time.unscaledTime + 30f;
                    scoutBridgeOnFinished = onFinished;
                    log.LogInfo("Scene share: deferred the bridge trigger until the scout dialogue finishes.");
                }
                return false;
            }
            // The bonfire is world scenery. A quest can fire it just before an NPC
            // takes control, but the ensuing dialogue belongs to the NPC's graph.
            if (Replaying || scriptName == GuardsBonfireScript)
            {
                return true;
            }
            pendingWgo = null;
            pendingScript = scriptName;
            pendingEvent = eventName;
            pendingAt = Time.unscaledTime;
            announcedPending = false;
            return true;
        }

        private static void RunScriptPrefix(string scriptName)
        {
            if (Replaying || scriptName == GuardsBonfireScript) return;
            // FireEvent already identified the explicit event before it calls RunFlowScript.
            if (pendingScript == scriptName && Time.unscaledTime - pendingAt < 0.1f) return;
            pendingWgo = null; pendingScript = scriptName; pendingEvent = string.Empty;
            pendingAt = Time.unscaledTime; announcedPending = false;
        }

        private static void TrackStoryStartedBeforeJoin(GlobalFlowScript __result)
        {
            // Loading a save can start the scene before hosting starts. The same
            // script can spawn an actor after a guest copies the earlier world.
            var net = NetworkManager.Singleton;
            if (__result != null && !Replaying &&
                __result.ScriptName?.StartsWith("Event_", StringComparison.Ordinal) == true &&
                (net?.IsListening != true || (net.IsHost && !net.ConnectedClientsIds.Any(CoopSession.IsKnownGuest))))
                storiesStartedBeforeJoin.Add(__result, new object());
        }

        private static void WgoEventPrefix(WgoData wgoData, string eventName)
        {
            if (Replaying || wgoData == null || eventName != "interaction") return;
            pendingWgo = wgoData;
            pendingScript = wgoData.Definition.attachedScript;
            pendingEvent = eventName;
            pendingAt = Time.unscaledTime;
            announcedPending = false;
        }

        private static void TrackStoryFlowEvent(CustomFlowScript __instance, string eventName)
        {
            if (Replaying || NetworkManager.Singleton?.IsListening != true || string.IsNullOrEmpty(eventName)) return;
            bool story = __instance is GlobalFlowScript global && CanQueueStoryEvent(global.ScriptName);
            bool npc = __instance is WgoDataScript script && script.wgoData?.id?.StartsWith("npc_", StringComparison.Ordinal) == true;
            if (!story && !npc) return;
            var entry = storyFlowEvents.GetOrCreateValue(__instance);
            entry.Name = eventName;
            entry.At = Time.unscaledTime;
            entry.Offered = false;
        }

        private static GameObject FindWgoScript(WgoData data)
        {
            var scripts = AccessTools.Field(typeof(WgoDataScriptsManager), "runningScripts").GetValue(WgoDataScriptsManager.Instance) as System.Collections.IDictionary;
            return scripts != null && scripts.Contains(data.UniqueId) ? (scripts[data.UniqueId] as Component)?.gameObject : null;
        }

        private static bool OwnSceneHasControl => sharedScript != null && MainGame.PlayerController != null &&
            !MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByFlow);

        internal static void ShareConversation() { if (!Replaying && !OwnSceneHasControl) TryAnnounce(); }

        private static void SceneShowing()
        {
            // Background world scripts can fire while a story loads its cinematic. They
            // must not replace that story's offer when its cinematic enables the bars.
            if (!OwnSceneHasControl) TryAnnounce();
        }

        private static void AnnounceOpeningFade(Flow_Fade __instance, ValueInput<bool> ___instant)
        {
            if (Replaying || CoopStationUpgrades.WorldOnly(__instance) ||
                ___instant?.value == true || __instance.fadeType != Flow_Fade.FadeType.In ||
                !__instance.inConnections.Any(connection => connection.sourceNode is FlowCanvas.Nodes.CustomEvent))
                return;
            var story = __instance.graph?.agent?.GetComponent<GlobalFlowScript>();
            if (story == null || pendingScript != story.ScriptName ||
                !storyFlowEvents.TryGetValue(story, out var entry) || entry.Offered || entry.Name != pendingEvent)
                return;

            // An event that starts by blacking out the screen can enter a different scene
            // and play dialogue before it explicitly enables the cinematic bars.
            TryAnnounce();
            if (sharedObject != story.gameObject) return;
            entry.Offered = true;
            openingFadeSequence = sharedSequence;
            openingFadeReleased = false;
        }

        private static void AnnounceCinematicHandoff(Flow_Cinematic __instance, ValueInput<bool> ___enable)
        {
            if (___enable?.value != true || Replaying || !OwnSceneHasControl ||
                sharedObject == null || sharedObject.GetComponent<WgoDataScript>() == null) return;
            var followUp = __instance.graph?.agent?.GetComponent<GlobalFlowScript>();
            if (followUp == null || !storyFlowEvents.TryGetValue(followUp, out var entry) || entry.Offered) return;

            // Some quest cutscenes inherit the dialogue's input lock, then open their
            // own cinematic after a fade without making another TryAnnounce control call.
            var previous = sharedObject;
            pendingWgo = null;
            pendingScript = followUp.ScriptName;
            pendingEvent = entry.Name;
            pendingAt = Time.unscaledTime;
            announcedPending = false;
            TryAnnounce();
            if (sharedObject != followUp.gameObject) return;
            entry.Offered = true;
            if (localNpcDialogue != null && localNpcDialogue.gameObject == previous) localNpcDialogue = null;
        }

        private static bool ControlTaken(PlayerController __instance, TakenControlType t, bool isEnabled)
        {
            if (__instance != MainGame.PlayerController) return true;
            if (t == TakenControlType.ByTeleport && isEnabled) regroupingAfterReplay = false;
            if (t != TakenControlType.ByFlow) return true;
            if (!isEnabled)
            {
                // Announcing can synchronously stop this duplicate and release its controls.
                return !TryAnnounce();
            }

            // A follow-up graph can return the input lock taken by an NPC dialogue.
            // The native release is authoritative even when the two graphs have different agents.
            if (localNpcDialogue != null)
                CoopIncidentTimeline.Record("NPC dialogue returned control: " + localNpcDialogue.ScriptName);
            localNpcDialogue = null;
            return true;
        }

        private static bool AllowSpatialStoryTrigger(GlobalEventsSystem.Event.Type type, out bool __state)
        {
            __state = false;
            if (CoopQuestRecovery.Pending && (type == GlobalEventsSystem.Event.Type.PlayerTeleport ||
                type == GlobalEventsSystem.Event.Type.PlayerTeleportAfterFadeOut || type == GlobalEventsSystem.Event.Type.WalkIntoWorldZone ||
                type == GlobalEventsSystem.Event.Type.PlayerEnterGDZone || type == GlobalEventsSystem.Event.Type.PlayerExitGDZone))
                return false;
            // A viewer crosses zones as part of a replay or a scene teleport.
            // The scene owner drives quest triggers for those crossings.
            if (type != GlobalEventsSystem.Event.Type.PlayerEnterGDZone &&
                type != GlobalEventsSystem.Event.Type.PlayerExitGDZone || NetworkManager.Singleton?.IsListening != true) return true;
            if (watching != null || arriving != null || regroupingAfterReplay) return false;
            if (spatialDispatchDepth++ == 0) spatialSequenceAtEntry = nextSceneSequence;
            __state = true;
            return true;
        }

        private static void EndSpatialDispatch(bool __state)
        {
            if (__state && spatialDispatchDepth > 0) spatialDispatchDepth--;
        }

        private static bool CanQueueStoryEvent(string script) =>
            script?.StartsWith("Event_", StringComparison.Ordinal) == true && script != GuardsBonfireScript;

        private static bool IsWorkshopArmourCompletion(string script, string storyEvent) =>
            script == IntroDefenceScript && storyEvent == WorkshopArmourComplete;

        private static void TrackNpcControl(GK2.FlowCanvasNodes.Flow_SetControlActive __instance)
        {
            if (CoopStationUpgrades.WorldOnly(__instance)) return;
            bool enabled = (controlEnable.GetValue(__instance) as ValueInput<bool>)?.value ?? true;
            var agent = __instance.graph?.agent;
            if (InReplay(__instance))
            {
                if (agent?.GetComponent<WgoDataScript>() != null) replayDialogueReleased = enabled;
                return;
            }
            if (enabled && sharedSequence == openingFadeSequence && sharedObject != null &&
                agent?.gameObject == sharedObject)
                openingFadeReleased = true;
            if (!enabled) lastFlowLockOwner = agent?.gameObject;
            var script = agent?.GetComponent<WgoDataScript>();
            if (script == null) return;
            if (!enabled && storyFlowEvents.TryGetValue(script, out var entry) && !entry.Offered &&
                Time.unscaledTime - entry.At <= StartWindow)
            {
                entry.Offered = true;
                // Use the graph actually taking control. A background quest script
                // can fire while the interaction is starting and replace the candidate.
                pendingWgo = script.wgoData;
                pendingScript = script.ScriptName;
                pendingEvent = entry.Name;
                pendingAt = Time.unscaledTime;
                announcedPending = false;
            }
            if (enabled) return;
            if (localNpcDialogue != script)
                CoopIncidentTimeline.Record("NPC dialogue took control: " + script.ScriptName);
            localNpcDialogue = script;
        }

        private static bool RemoveStoryObject(WgoData wgoData)
        {
            if (wgoData != null || NetworkManager.Singleton?.IsListening != true) return true;
            // Shared quest/world changes may already have removed a story prop. The game's
            // GUID overload tolerates absence; its object overload dereferences null and
            // strands the flow before its fade-out/control-release steps.
            missingStoryObjects++;
            if (missingStoryObjects <= 5 || CoopDiagnostics.Detailed)
                log.LogInfo("Scene share: story object already absent; continuing cleanup (" + missingStoryObjects + ").");
            return false;
        }

        private static void TrackRemovedActors(Flow_DestroyWgoData __instance, ValueInput<List<WgoData>> ___wgoDataList,
            out WgoData[] __state)
        {
            __state = null;
            if (!CoopBuildSync.Enabled || NetworkManager.Singleton?.IsHost != true) return;
            try
            {
                if (__instance.destroyList)
                {
                    __state = ___wgoDataList?.value?.Where(CoopBuildSync.IsStoryActor).ToArray();
                    return;
                }
                var actor = storyPartTarget.Invoke(__instance, null) as WgoData;
                if (CoopBuildSync.IsStoryActor(actor)) __state = new[] { actor };
            }
            catch (Exception ex) { log.LogWarning("Could not track a story actor removal: " + Plugin.Unwrap(ex).Message); }
        }

        private static void ShareRemovedActors(WgoData[] __state)
        {
            if (__state == null) return;
            foreach (WgoData actor in __state)
            {
                try { CoopBuildSync.PublishStoryActorRemoval(actor); }
                catch (Exception ex) { log.LogWarning("Could not share a story actor removal: " + Plugin.Unwrap(ex).Message); }
            }
        }

        private static void HandoffNpcDialogue(Offer next)
        {
            if (localNpcDialogue == null || !string.IsNullOrEmpty(next.Target) || Replaying || watching != null || arriving != null ||
                MainGame.PlayerController == null || MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByFlow)) return;
            var old = localNpcDialogue;
            localNpcDialogue = null;
            var controller = old.GetComponent<FlowScriptController>();
            if (controller?.graph != null) stoppedGraphs.Add(controller.graph);
            stoppedUntil = Time.unscaledTime + 60f;
            // The workshop's local NPC dialogue waits for a local craft completion. Another
            // player's completion instead sends the shared next scene, which needs control.
            // Stop that obsolete graph before clearing its lines, so callbacks cannot restart it.
            if (sharedObject == old.gameObject && sharedScript != null)
            {
                var net = NetworkManager.Singleton;
                if (net?.IsListening == true) SendEnd(net, net.LocalClientId, sharedSequence, Time.unscaledTime - sharedSince, null, CurrentLanding());
                sharedScript = null; sharedObject = null; ownedOffer = null;
            }
            string previous = old.ScriptName;
            StopLocalStoryScript(old);
            LazyBearTechnology.UISpeechBubble.ForceHideAll();
            LazyBearTechnology.LazyUI.Get<UICinematic>()?.DisableCinematic();
            MainGame.PlayerController.MovementComponent?.ForceStop();
            MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, true);
            log.LogInfo("Scene share: released local NPC dialogue " + previous + " for shared story " + next.Script + ":" + next.Event + ".");
        }

        /// <summary>A scene just took over this player's screen: offer it to the others.</summary>
        private static bool TryAnnounce()
        {
            if (!Enabled || Replaying || CoopPartyRules.RestrictsGuestStory || announcedPending ||
                pendingScript == null || IsPersonalTravel(pendingScript) || Time.unscaledTime - pendingAt > StartWindow ||
                (CoopCraftEndSync.Enabled && pendingScript == CoopCraftEndSync.QuarryDemolitionScript))
            {
                return false;
            }
            NetworkManager netcode = NetworkManager.Singleton;
            if (netcode == null || !netcode.IsListening || netcode.ConnectedClientsIds.Count < 2 && netcode.IsHost)
            {
                return false;
            }
            announcedPending = true;
            PlayerData player = MainGame.PlayerData;
            Vector3 position = MainGame.PlayerController != null ? ((Component)MainGame.PlayerController).transform.position : Vector3.zero;
            var start = new Offer
            {
                Target = pendingWgo?.UniqueId.ToString() ?? string.Empty,
                TargetDefinition = pendingWgo?.id,
                TargetTag = pendingWgo?.CustomTag,
                From = netcode.LocalClientId,
                Sequence = nextSceneSequence + 1,
                Name = CoopSession.LocalName,
                Script = pendingScript,
                Event = pendingEvent,
                SceneId = player == null ? string.Empty : player.currentGameSceneId,
                EnvironmentPreset = EnvironmentEngine.Instance?.TimesOfDay?.name ?? "indoor",
                Position = position,
                Sermon = SermonOf(player),
            };
            if (CoopBuildSync.IsStoryActor(pendingWgo) && pendingWgo.WorldId == start.SceneId &&
                (pendingWgo.Position - position).sqrMagnitude <= ConversationActorRange * ConversationActorRange)
                start.ConversationActorStart = pendingWgo.Position;
            if (CoopPartyRules.LeaderOnly && CoopSession.IsServerAvatar(NetworkManager.ServerClientId))
            {
                if (netcode.IsHost && (LeaderAlreadyOffered(start) || sharers.Values.Any(active => IsDuplicateStory(active, start))))
                    return false; // Let native world effects run without offering a second presentation.
                if (!netcode.IsHost)
                {
                    RememberLeaderOffer(start);
                    DiscardServerDuplicate(start);
                }
            }
            nextSceneSequence = start.Sequence;
            if (sharedScript != null)
                SendEnd(netcode, netcode.LocalClientId, sharedSequence, Time.unscaledTime - sharedSince, null, CurrentLanding());
            if (netcode.IsHost)
            {
                if (IsDuplicateStory(start, offer)) SetOffer(null);
                running.RemoveAll(other => IsDuplicateStory(start, other));
                foreach (var other in sceneQueue.Where(other => IsDuplicateStory(start, other))) other.Superseded = true;
            }
            ownedOffer = start;
            // The leader has reached a newer story interaction. An older scene run by
            // the headless avatar must not send them back afterward.
            if (followEnding != null && CoopSession.IsServerAvatar(followEnding.From))
                followEnding = null;
            Send(netcode, start, null);
            // The owner also receives mirrored quest transitions. They must not
            // relaunch the cinematic that this PC already started.
            receivedSceneEvents[start.Script + "\n" + start.Event] = Time.unscaledTime + 30f;
            Follow(start.Script);
            announced++;
            sharedScript = start.Script;
            sharedEvent = start.Event;
            sharedSequence = start.Sequence;
            sharedSince = Time.unscaledTime;
            storyAnchor = lastGrounded;
            sharedObject = pendingWgo != null ? FindWgoScript(pendingWgo) : FindRunning(start.Script);
            sharedObjectFound = sharedObject != null;
            sharedFreeSince = -1f;
            orphanedLockSince = -1f;
            log.LogInfo("Scene share: offered " + start.Script + ":" + start.Event + " to the other players.");
            return !netcode.IsHost && offer != null && YieldDuplicateStory(netcode, offer);
        }

        // Waystones take control for the map and fade, just like a scene does.
        private static bool IsPersonalTravel(string script) => script == "teleport_milestone";

        private static void Send(NetworkManager netcode, Offer start, ulong? except, ulong? only = null)
        {
            using (var writer = new FastBufferWriter(768, Allocator.Temp))
            {
                writer.WriteValueSafe(KindOffer);
                writer.WriteValueSafe(start.From);
                writer.WriteValueSafe(start.Sequence);
                writer.WriteValueSafe(new FixedString64Bytes(start.Target));
                writer.WriteValueSafe(new FixedString128Bytes(start.TargetDefinition ?? string.Empty));
                writer.WriteValueSafe(new FixedString128Bytes(start.TargetTag ?? string.Empty));
                writer.WriteValueSafe(new FixedString64Bytes(start.Name ?? string.Empty));
                writer.WriteValueSafe(new FixedString128Bytes(start.Script ?? string.Empty));
                writer.WriteValueSafe(new FixedString128Bytes(start.Event ?? string.Empty));
                writer.WriteValueSafe(new FixedString64Bytes(start.SceneId ?? string.Empty));
                writer.WriteValueSafe(new FixedString64Bytes(start.EnvironmentPreset ?? string.Empty));
                writer.WriteValueSafe(start.Position);
                writer.WriteValueSafe(new FixedString64Bytes(start.Sermon ?? string.Empty));
                writer.WriteValueSafe(start.ConversationActorStart.HasValue);
                if (start.ConversationActorStart.HasValue) writer.WriteValueSafe(start.ConversationActorStart.Value);
                Deliver(netcode, writer, start.From, except, only);
            }
        }

        /// <summary>The scene this player offered has ended here; <paramref name="duration"/> is how long it ran.</summary>
        private static void SendEnd(NetworkManager netcode, ulong from, uint sequence, float duration, ulong? except, Landing end = default(Landing),
            bool completed = false)
        {
            using (var writer = new FastBufferWriter(512, Allocator.Temp))
            {
                writer.WriteValueSafe(KindEnd);
                writer.WriteValueSafe(from);
                writer.WriteValueSafe(sequence);
                writer.WriteValueSafe(duration);
                writer.WriteValueSafe(new FixedString64Bytes(end.Scene ?? string.Empty));
                writer.WriteValueSafe(new FixedString64Bytes(end.Preset ?? string.Empty));
                writer.WriteValueSafe(end.Position);
                writer.WriteValueSafe(completed);
                Deliver(netcode, writer, from, except);
            }
        }

        /// <summary>The triggering player chose an answer in the offered scene.</summary>
        private static void SendAnswer(NetworkManager netcode, ulong from, uint sequence, string node, string answer, ulong? except, ulong? only = null)
        {
            using (var writer = new FastBufferWriter(512, Allocator.Temp))
            {
                writer.WriteValueSafe(KindAnswer);
                writer.WriteValueSafe(from);
                writer.WriteValueSafe(sequence);
                writer.WriteValueSafe(new FixedString64Bytes(node ?? string.Empty));
                writer.WriteValueSafe(new FixedString128Bytes(answer ?? string.Empty));
                Deliver(netcode, writer, from, except, only);
            }
        }

        private static void Deliver(NetworkManager netcode, FastBufferWriter writer, ulong from, ulong? except, ulong? only = null)
        {
            if (netcode.IsHost)
            {
                foreach (ulong clientId in netcode.ConnectedClientsIds)
                {
                    if (clientId != netcode.LocalClientId && clientId != except && clientId != from &&
                        (!only.HasValue || clientId == only.Value))
                    {
                        netcode.CustomMessagingManager.SendNamedMessage(ShareMessage, clientId, writer, NetworkDelivery.ReliableSequenced);
                    }
                }
            }
            else
            {
                netcode.CustomMessagingManager.SendNamedMessage(ShareMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || (!netcode.IsHost && sender != NetworkManager.ServerClientId) ||
                (netcode.IsHost && !CoopSession.MemberIds.Contains(sender)))
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out byte kind);
                if (kind == KindPulse)
                {
                    reader.ReadValueSafe(out ulong owner); reader.ReadValueSafe(out uint active);
                    reader.ReadValueSafe(out FixedString64Bytes scene); reader.ReadValueSafe(out FixedString64Bytes preset); reader.ReadValueSafe(out Vector3 pulsePosition);
                    if (!Finite(pulsePosition.x) || !Finite(pulsePosition.y) || !Finite(pulsePosition.z) || pulsePosition.sqrMagnitude > 1e12f) return;
                    if (netcode.IsHost) owner = sender;
                    ownerPulses[owner] = Time.unscaledTime;
                    var landing = new Landing { Scene = scene.ToString(), Preset = preset.ToString(), Position = pulsePosition };
                    if (watching != null && watching.From == owner && !watching.SourceEnded)
                    {
                        watching.End = landing;
                        if (watching.Sequence != active) Ended(owner, watching.Sequence, 0f, landing);
                    }
                    if (owner == NetworkManager.ServerClientId)
                    {
                        foreach (Offer pending in running.Where(r => r.From == owner && r.Sequence != active).ToArray())
                            Ended(owner, pending.Sequence, 0f, landing);
                    }
                    if (netcode.IsHost) Pulse(netcode, owner, active, landing, sender);
                    return;
                }
                if (kind > KindAnswer || (netcode.IsHost && kind == KindOffer && !CoopPartyRules.CanLeadStory(sender))) return;
                if (kind == KindEnd)
                {
                    reader.ReadValueSafe(out ulong endFrom);
                    reader.ReadValueSafe(out uint endSequence);
                    reader.ReadValueSafe(out float duration);
                    reader.ReadValueSafe(out FixedString64Bytes endScene);
                    reader.ReadValueSafe(out FixedString64Bytes endPreset);
                    reader.ReadValueSafe(out Vector3 endPosition);
                    reader.ReadValueSafe(out bool completed);
                    if (!Finite(duration) || duration < 0f || !Finite(endPosition.x) || !Finite(endPosition.y) || !Finite(endPosition.z) || endPosition.sqrMagnitude > 1e12f) return;
                    duration = Mathf.Min(duration, 7200f);
                    var end = new Landing { Scene = endScene.ToString(), Preset = endPreset.ToString(), Position = endPosition };
                    if (netcode.IsHost)
                    {
                        endFrom = sender;
                        if (!sharers.TryGetValue(sender, out Offer current) || current.Sequence != endSequence) return;
                        sharers.Remove(sender);
                        RememberFinishedLeaderScene(current);
                        completed = completed && !current.Superseded && !current.SupersededByArena &&
                            IsSceneLanding(end) && MatchesGuestLanding(sender, end);
                        if (completed) lastCompletedLanding = end;
                        SendEnd(netcode, endFrom, endSequence, duration, sender, end, completed);
                    }
                    Ended(endFrom, endSequence, duration, end, completed);
                    return;
                }
                if (kind == KindAnswer)
                {
                    reader.ReadValueSafe(out ulong answerFrom);
                    reader.ReadValueSafe(out uint answerSequence);
                    reader.ReadValueSafe(out FixedString64Bytes node);
                    reader.ReadValueSafe(out FixedString128Bytes answer);
                    if (netcode.IsHost)
                    {
                        answerFrom = sender;
                        if (!sharers.TryGetValue(sender, out Offer active) || active.Sequence != answerSequence) return;
                        if (CoopDedicatedHost.Enabled)
                            active.Answers.Add(new KeyValuePair<string, string>(node.ToString(), answer.ToString()));
                        SendAnswer(netcode, answerFrom, answerSequence, node.ToString(), answer.ToString(), sender);
                    }
                    Answered(answerFrom, answerSequence, node.ToString(), answer.ToString());
                    return;
                }
                reader.ReadValueSafe(out ulong from);
                reader.ReadValueSafe(out uint sequence);
                if (sequence == 0) return;
                reader.ReadValueSafe(out FixedString64Bytes target);
                reader.ReadValueSafe(out FixedString128Bytes targetDefinition);
                reader.ReadValueSafe(out FixedString128Bytes targetTag);
                reader.ReadValueSafe(out FixedString64Bytes name);
                reader.ReadValueSafe(out FixedString128Bytes script);
                if (IsPersonalTravel(script.ToString())) return;
                reader.ReadValueSafe(out FixedString128Bytes eventName);
                reader.ReadValueSafe(out FixedString64Bytes sceneId);
                reader.ReadValueSafe(out FixedString64Bytes environmentPreset);
                reader.ReadValueSafe(out Vector3 position);
                reader.ReadValueSafe(out FixedString64Bytes sermon);
                reader.ReadValueSafe(out bool hasActorStart);
                Vector3? actorStart = null;
                if (hasActorStart)
                {
                    reader.ReadValueSafe(out Vector3 reportedActor);
                    if (targetDefinition.ToString().StartsWith("npc_", StringComparison.Ordinal) &&
                        (reportedActor - position).sqrMagnitude <= ConversationActorRange * ConversationActorRange)
                        actorStart = reportedActor;
                }
                var start = new Offer
                {
                    // The host vouches for who a joiner is.
                    Target = target.ToString(),
                    TargetDefinition = targetDefinition.ToString(),
                    TargetTag = targetTag.ToString(),
                    From = netcode.IsHost ? sender : from,
                    Sequence = sequence,
                    Name = netcode.IsHost ? CoopSession.NameFor(sender) : name.ToString(),
                    Script = script.ToString(),
                    Event = eventName.ToString(),
                    SceneId = sceneId.ToString(),
                    Position = position,
                    ConversationActorStart = actorStart,
                    Sermon = sermon.ToString(),
                    EnvironmentPreset = environmentPreset.ToString(),
                };
                if (netcode.IsHost)
                {
                    bool sameAsServer = IsDuplicateStory(start, ownedOffer);
                    if (CoopDedicatedHost.Enabled && CoopPartyRules.LeaderOnly)
                    {
                        RememberLeaderOffer(start);
                        if (sameAsServer) ownedOffer.Superseded = true;
                    }
                    else if (sameAsServer) return;
                    sharers[sender] = start;
                    Send(netcode, start, sender);
                }
                // The server never watches a guest scene, but its mirrored quest callbacks
                // still need to know the guest already owns this event.
                if (netcode.IsHost && CoopDedicatedHost.Enabled)
                    RememberReceivedScene(start);
                else
                    Consider(start);
            }
            catch (Exception ex)
            {
                log.LogWarning("Scene share: could not read an offer from " + sender + ": " + ex.Message);
            }
        }

        // ---------------------------------------------------------------- the others

        // Scenes running for other players (offered, not yet ended): they can still be watched later.
        private static readonly List<Offer> running = new List<Offer>();

        internal static void SendCurrentTo(ulong client)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true || !Enabled) return;
            IEnumerable<Offer> guestScenes = CoopDedicatedHost.Enabled ? sharers.Values : running;
            foreach (Offer active in guestScenes.Append(ownedOffer))
            {
                if (active == null || active.SourceEnded || active.From == client || !IsConnected(net, active.From)) continue;
                Send(net, active, null, client);
                foreach (var choice in active.Answers)
                    SendAnswer(net, active.From, active.Sequence, choice.Key, choice.Value, null, client);
            }
        }

        /// <summary>A scene another player is in right now, that this player is not watching.</summary>
        internal static bool CanWatchLate(out string name)
        {
            running.RemoveAll(r => r.Script == "Preview");
            Offer late = watching != null || arriving != null || offer != null ? null : LateScene();
            name = late == null ? null : late.Name;
            return late != null && (MainGame.PlayerController == null || MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByFlow));
        }

        /// <summary>Watch the scene another player is in, from its start (Pause > Co-op).</summary>
        internal static void WatchLate()
        {
            if (!CanWatchLate(out _))
            {
                return;
            }
            Offer late = LateScene();
            log.LogInfo("Scene share: joining " + late.Name + "'s scene " + late.Script + " after it started.");
            lateJoins++;
            SetOffer(late);
            offerApproved = watchImmediately = true;
        }

        private static Offer LateScene() => running.LastOrDefault(scene =>
            !CoopScenePreferences.NeverTeleport || CanWatchInPlace(scene));

        private static bool CanWatchInPlace(Offer scene) => !CoopSession.IsServerAvatar(scene.From) && HasArrived(scene);

        private static int lateJoins;

        private static bool IsDuplicateStory(Offer first, Offer second) => first != null && second != null &&
            string.IsNullOrEmpty(first.Target) && string.IsNullOrEmpty(second.Target) &&
            !string.IsNullOrEmpty(first.Event) && first.Script == second.Script && first.Event == second.Event;

        private static bool YieldDuplicateStory(NetworkManager netcode, Offer incoming)
        {
            // Entering the same quest area on two copies can start two local graphs before
            // either offer arrives. Both would otherwise wait for their own controls to return.
            if (netcode == null || netcode.IsHost || incoming.From != NetworkManager.ServerClientId ||
                incoming.SingleLeader && CoopSession.IsServerAvatar(incoming.From) ||
                !IsDuplicateStory(incoming, ownedOffer)) return false;
            string duplicate = sharedScript;
            EndOwnedFlow(netcode, CurrentLanding());
            var player = MainGame.PlayerController;
            player?.MovementComponent?.ForceStop();
            player?.SetControlTakenType(TakenControlType.ByFlow, true);
            LazyBearTechnology.UISpeechBubble.ForceHideAll();
            LazyBearTechnology.LazyUI.Get<UICinematic>()?.DisableCinematic(instant: true);
            // The native teleport uses this tween to finish loading and release ByTeleport.
            // Yield the duplicate flow while its independent teleport finishes.
            if (player?.IsControlEnabledByType(TakenControlType.ByTeleport) != false)
                ClearStoryFade(LazyBearTechnology.LazyUI.Get<UIFade>());
            log.LogInfo("Scene share: yielded duplicate " + duplicate + " to the host's scene.");
            return true;
        }

        private static void Consider(Offer start)
        {
            if (running.Any(r => r.From == start.From && r.Sequence == start.Sequence)) return;
            start.SingleLeader = CoopPartyRules.LeaderOnly;
            RememberReceivedScene(start);
            if (start.SingleLeader && CoopSession.IsServerAvatar(NetworkManager.ServerClientId))
            {
                if (CoopSession.IsServerAvatar(start.From))
                {
                    if (LeaderAlreadyOffered(start) || IsDuplicateStory(start, ownedOffer) ||
                        watching != null && !CoopSession.IsServerAvatar(watching.From) && IsDuplicateStory(start, watching)) return;
                }
                else
                {
                    RememberLeaderOffer(start);
                    DiscardServerDuplicate(start);
                    if (watching != null && CoopSession.IsServerAvatar(watching.From) && IsDuplicateStory(watching, start))
                    {
                        // Keep the playhead on the same scene and take its ending and choices from the leader.
                        if (arriving != null) arriving = start;
                        ReplaceWatchedOffer(start);
                        stopAt = -1f;
                        running.Add(start);
                        return;
                    }
                }
            }
            YieldDuplicateStory(NetworkManager.Singleton, start);
            // A dialogue can hand off directly to a cinematic or another actor. The previous
            // actor's replay may never reach its own control-release node after that switch.
            if (watching?.SourceEnded == true && !watching.OwnPace && watching.From == start.From && watching.Sequence + 1 == start.Sequence &&
                !string.IsNullOrEmpty(watching.Target) && !ReplayContinuationPending(watching) &&
                (watching.Target != start.Target || watching.Script != start.Script) &&
                Time.unscaledTime - lastSourceEndedAt < 1f)
            {
                stopAt = Time.unscaledTime;
                log.LogInfo("Scene share: finished watching " + watching.Script + " for follow-up " + start.Script + ".");
            }
            running.RemoveAll(r => r.From == start.From);
            running.Add(start);
            if (AdoptEmbeddedReplay(start)) return;
            // Busy with a scene of one's own, or already watching: the offer passes by.
            if (Replaying || offer != null || arriving != null)
            {
                sceneQueue.Enqueue(start);
                return;
            }
            SetOffer(start);
            log.LogInfo("Scene share: " + start.Name + " offers " + start.Script + ":" + start.Event + ".");
        }

        private static void SetOffer(Offer next)
        {
            offer = next;
            offerUntil = float.PositiveInfinity;
            offerApproved = watchImmediately = false;
        }

        private static void ReplaceWatchedOffer(Offer next)
        {
            next.OwnPace = watching.OwnPace;
            next.StayInPlace = watching.StayInPlace;
            watching = viewerScene = next;
        }

        private static void RememberReceivedScene(Offer start) =>
            receivedSceneEvents[start.Script + "\n" + start.Event] = Time.unscaledTime + 30f;

        private static bool LeaderAlreadyOffered(Offer start) =>
            string.IsNullOrEmpty(start.Target) && !string.IsNullOrEmpty(start.Event) &&
            recentLeaderScenes.TryGetValue(start.Script + "\n" + start.Event, out float until) && until >= Time.unscaledTime;

        private static void RememberLeaderOffer(Offer start)
        {
            if (string.IsNullOrEmpty(start.Target) && !string.IsNullOrEmpty(start.Event))
                recentLeaderScenes[start.Script + "\n" + start.Event] = Time.unscaledTime + 8f;
        }

        private static void RememberFinishedLeaderScene(Offer scene)
        {
            if (scene == null || !CoopPartyRules.LeaderOnly || !CoopSession.IsServerAvatar(NetworkManager.ServerClientId) ||
                CoopSession.IsServerAvatar(scene.From) || !string.IsNullOrEmpty(scene.Target) || string.IsNullOrEmpty(scene.Event)) return;
            // Long scenes can outlive the offer cache. Late quest echoes from the server
            // still belong to the scene that just finished on the leader's machine.
            string key = scene.Script + "\n" + scene.Event;
            recentLeaderScenes[key] = Time.unscaledTime + 30f;
            RememberReceivedScene(scene);
        }

        private static void DiscardServerDuplicate(Offer leader)
        {
            if (offer != null && CoopSession.IsServerAvatar(offer.From) && IsDuplicateStory(offer, leader))
                SetOffer(null);
            foreach (Offer queued in sceneQueue.Where(other => CoopSession.IsServerAvatar(other.From) && IsDuplicateStory(other, leader)))
                queued.Superseded = true;
            running.RemoveAll(other => CoopSession.IsServerAvatar(other.From) && IsDuplicateStory(other, leader));
        }

        /// <summary>
        /// Allow an active story replay to finish its own dialogue before regrouping.
        /// </summary>
        private static void Ended(ulong from, uint sequence, float duration, Landing end, bool completed = false)
        {
            lastSourceEndedAt = Time.unscaledTime;
            foreach (Offer pending in running.Concat(sceneQueue).Append(offer).Append(followEnding)
                .Where(r => r != null && r.From == from && r.Sequence == sequence))
            {
                RememberFinishedLeaderScene(pending);
                pending.SourceEnded = true;
                pending.Completed = completed;
                pending.Duration = duration;
                pending.End = end;
            }
            running.RemoveAll(r => r.From == from && r.Sequence == sequence);
            if (watching == null || watching.From != from || watching.Sequence != sequence)
            {
                return;
            }
            RememberFinishedLeaderScene(watching);
            watching.SourceEnded = true;
            watching.Completed = completed;
            watching.Duration = duration;
            watching.End = end;
            log.LogInfo("Scene share: " + watching.Name + "'s scene ended there after " + duration.ToString("F1") + " s.");
            if (arriving != null || watching.OwnPace) return;
            bool finishingContinuation = ReplayContinuationPending(watching);
            if ((from == NetworkManager.ServerClientId || watching.SingleLeader) &&
                !finishingContinuation && !string.IsNullOrEmpty(watching.Target))
            {
                stopAt = Time.unscaledTime;
                return;
            }
            float graceSeconds = finishingContinuation ? MayorFollowUpGraceSeconds : 15f;
            stopAt = Mathf.Max(Time.unscaledTime + graceSeconds, replayStartedAt + duration + graceSeconds);
        }

        private static bool ReplayContinuationPending(Offer scene) =>
            (scene.Script == MayorScript && !mayorReplayFinished &&
                (scene.Event == MayorIntro || mayorReplay != null || scene.Answers.Any(choice => choice.Value == MayorContinuation))) ||
            (scene.Script == ForestMineActorScript && !forestMineReplayFinished &&
                scene.Answers.Any(choice => choice.Value == ForestMineCandleAnswer));

        /// <summary>The triggering player's choice: the replay here follows it, now or when it gets there.</summary>
        private static void Answered(ulong from, uint sequence, string node, string answer)
        {
            foreach (Offer scene in running.Concat(sceneQueue).Append(offer).Append(watching).Distinct())
            {
                if (scene != null && scene.From == from && scene.Sequence == sequence)
                {
                    scene.Answers.Add(new KeyValuePair<string, string>(node, answer));
                }
            }
            if (watching == null || watching.From != from || watching.Sequence != sequence)
            {
                return;
            }
            if (answersHeld.TryGetValue(node, out HeldAnswer held))
            {
                answersHeld.Remove(node);
                Choose(held, answer);
            }
            else
            {
                QueueAnswer(node, answer);
            }
        }

        private static void QueueAnswer(string node, string answer)
        {
            if (!answersHeard.TryGetValue(node, out Queue<string> waiting))
                answersHeard.Add(node, waiting = new Queue<string>());
            waiting.Enqueue(answer);
        }

        private static void ClearReplayAnswers()
        {
            CoopStoryNpcSync.ClearReplayActors();
            replayDialogueReleased = false;
            answersHeard.Clear();
            answersHeld.Clear();
            replayChoices.Clear();
            replayBlackList.Clear();
            mayorReplay = null;
            mayorReplayFinished = false;
            forestMineReplayFinished = false;
            embeddedReplayScript = embeddedReplayEvent = null;
        }

        /// <summary>The replay reached a choice: wait for the triggering player's answer instead of asking here.</summary>
        private static void HoldAnswer(Flow_MultiAnswer node, Flow f)
        {
            var held = new HeldAnswer { Node = node, Flow = f, Since = Time.unscaledTime };
            // The node's own "Out" goes on at once, as it does when the answers are shown.
            foreach (FlowOutput output in node.GetOutputFlowPorts())
            {
                if (output.name == "Out")
                {
                    output.Call(f);
                    break;
                }
            }
            string key = NodeKey(node);
            if (answersHeard.TryGetValue(key, out Queue<string> waiting))
            {
                string answer = waiting.Dequeue();
                if (waiting.Count == 0) answersHeard.Remove(key);
                Choose(held, answer);
            }
            else
            {
                answersHeld[key] = held;
                log.LogInfo("Scene share: waiting for " + watching?.Name + "'s answer.");
            }
        }

        private static void Choose(HeldAnswer held, string answer)
        {
            foreach (Flow_MultiAnswer.AnswerOption option in held.Node.AnswerOptions)
            {
                if (option.id == answer && option.output != null)
                {
                    answersFollowed++;
                    replayChoices.Add(answer);
                    log.LogInfo("Scene share: following the answer \"" + answer + "\".");
                    option.output.Call(held.Flow);
                    return;
                }
            }
            log.LogWarning("Scene share: the answer \"" + answer + "\" is not in this scene here.");
        }

        /// <summary>From the plugin's Update: the offer's window, its answer, and the way back.</summary>
        internal static void Update()
        {
            CoopBuildSync.FlushStoryActorRemovals();
            NetworkManager netcode = NetworkManager.Singleton;
            if (netcode?.IsListening == true) RefreshOpenAnswers();
            if (failedOwnedSequence.HasValue)
            {
                if (netcode?.IsListening != true || sharedScript == null || failedOwnedSequence != sharedSequence)
                    failedOwnedSequence = null;
                else if (CheckStoryLanding(netcode, true, CurrentLanding()))
                    failedOwnedSequence = null;
            }
            if (netcode?.IsListening == true) CheckStoryLanding(netcode, false);
            if (netcode?.IsListening == true && MainGame.PlayerController != null && Time.unscaledTime >= nextPulse)
            {
                nextPulse = Time.unscaledTime + 3f;
                Pulse(netcode, netcode.LocalClientId, sharedScript == null ? 0u : sharedSequence, CurrentLanding(), null);
            }
            foreach (string key in receivedSceneEvents.Where(p => p.Value < Time.unscaledTime).Select(p => p.Key).ToArray()) receivedSceneEvents.Remove(key);
            foreach (string key in recentLeaderScenes.Where(p => p.Value < Time.unscaledTime).Select(p => p.Key).ToArray()) recentLeaderScenes.Remove(key);
            for (int i = deferredQuestEvents.Count - 1; i >= 0; i--)
            {
                var queued = deferredQuestEvents[i];
                if (Time.unscaledTime < queued.At) continue;
                // Non-cinematic quest scripts do not send an offer; keep those world effects.
                if (receivedSceneEvents.ContainsKey(queued.Script + "\n" + queued.Event) ||
                    (sharedScript == queued.Script && sharedEvent == queued.Event && OwnSceneHasControl))
                {
                    deferredQuestEvents.RemoveAt(i);
                    continue;
                }
                // The source can queue another quest scene behind its current one. Leave time
                // for that offer to arrive before falling back to a local mirrored event.
                if (CanQueueStoryEvent(queued.Script) && (running.Count > 0 || StoryOwnsScreen ||
                    CoopDedicatedHost.Enabled && ServerStoryActive ||
                    Time.unscaledTime - lastSourceEndedAt < 0.75f)) continue;
                deferredQuestEvents.RemoveAt(i);
                GlobalScriptsManager.FireEvent(queued.Script, queued.Event, queued.OnFinished);
            }
            ResumeScoutBridge(netcode);
            UpdateShared(netcode);
            if (deferredSpatialScenes.Count > 0 && netcode?.IsListening == true && !StoryOwnsScreen && !returnPending &&
                MainGame.Instance?.gameState == MainGame.GameState.InGame && MainGame.PlayerController?.IsControlsEnabled == true)
            {
                var queued = deferredSpatialScenes.Dequeue();
                GlobalScriptsManager.FireEvent(queued.Script, queued.Event, queued.OnFinished);
            }
            CallLaterPorts();
            CoopScenePrompt.Update();
            if (watching != null)
            {
                bool detached = watching.OwnPace && watching.SourceEnded;
                if (!detached && ownerPulses.TryGetValue(watching.From, out float heard) && Time.unscaledTime - heard > 20f)
                {
                    watching.SourceEnded = true;
                    stopClicked = true;
                    log.LogWarning("Scene share: owner heartbeat expired; released the viewer without advancing a quest.");
                    CoopStatus.Announce(L.T("The scene owner stopped responding. Viewing released."), false, 6f);
                }
                if (CoopScenePrompt.TakeStop()) stopClicked = true;
                // Watching ends when asked to, when the scene has ended for its player, or when
                // that player (or the session) is gone.
                bool gone = netcode == null || !netcode.IsListening || (!detached && netcode.IsHost && !IsConnected(netcode, watching.From));
                if (netcode == null || !netcode.IsListening)
                {
                    running.Clear();
                    sceneQueue.Clear();
                }
                // Attached NPC scripts stay loaded after giving control back. An ended source
                // and the replay's own release let us finish without the fallback timer.
                bool dialogueFinished = (watching.SourceEnded || watching.OwnPace) && arriving == null && replayDialogueReleased &&
                    !string.IsNullOrEmpty(watching.Target) && (watching.OwnPace || answersHeard.Count == 0) && answersHeld.Count == 0 &&
                    MainGame.PlayerController?.IsControlsEnabled == true && !GameUi.InCinematic &&
                    (watching.OwnPace || Time.unscaledTime - lastSourceEndedAt >= 0.75f) && !ReplayContinuationPending(watching);
                bool missingAnswer = detached && answersHeld.Values.Any(answer =>
                    Time.unscaledTime - Mathf.Max(answer.Since, lastSourceEndedAt) >= 20f);
                if (stopClicked || gone || dialogueFinished || missingAnswer || watching.SupersededByArena && watching.OwnPace ||
                    (!watching.OwnPace && Replaying && stopAt >= 0f && Time.unscaledTime >= stopAt))
                {
                    string reason = stopClicked ? "asked to" : gone ? "they left" : dialogueFinished ? "dialogue completed here" :
                        missingAnswer ? "the story choice was unavailable" : watching.SupersededByArena ? "the party entered a battle" : "it ended there";
                    log.LogInfo("Scene share: stopped watching " + watching.Name + "'s scene (" + reason + ").");
                    if ((stopClicked || gone || missingAnswer) && (watching.SingleLeader || watching.OwnPace)) viewerScene = null;
                    stopClicked = false;
                    StopWatching();
                    return;
                }
                CoopScenePrompt.Watching(watching.Name, watching.OwnPace);
            }
            else if (previewWatching)
            {
                CoopScenePrompt.Watching("Host");
            }
            else
            {
                CoopScenePrompt.HidePanel();
            }
            if (stoppedGraphs.Count > 0 && Time.unscaledTime > stoppedUntil)
            {
                stoppedGraphs.Clear();
            }
            if (arriving != null)
            {
                float waited = Time.unscaledTime - arrivingSince;
                bool teleporting = MainGame.PlayerController?.IsControlEnabledByType(TakenControlType.ByTeleport) == false;
                if (!teleporting && waited > 0.5f && HasArrived(arriving))
                {
                    Offer start = arriving;
                    arriving = null;
                    if (HostSceneEnded(start) && !start.OwnPace && !start.StayInPlace)
                    {
                        watching = null;
                        if (start.SingleLeader)
                        {
                            viewerScene = null;
                            followEnding = start;
                            return;
                        }
                        ReturnViewer();
                    }
                    else StartReplay(start);
                }
                else if (waited > 15f)
                {
                    AbandonArrival("the viewer did not reach the scene");
                }
                return;
            }
            if (returnPending && !Replaying && (watching == null || watching.SourceEnded || watching.OwnPace))
            {
                returnPending = false;
                watching = null;
                stopAt = -1f;
                ReturnViewer();
            }
            if (!AskBeforeTeleport && !CoopScenePreferences.OwnPace && HostSceneEnded(offer) && !offer.SingleLeader)
            {
                RememberMissedHostScene(offer);
                SetOffer(null);
            }
            if (!Replaying && watching == null)
            {
                while (offer == null && sceneQueue.Count > 0)
                {
                    Offer next = sceneQueue.Dequeue();
                    if (next.Superseded || next.SupersededByArena) continue;
                    if (!AskBeforeTeleport && !CoopScenePreferences.OwnPace && HostSceneEnded(next) && !next.SingleLeader) RememberMissedHostScene(next);
                    else SetOffer(next);
                }
            }
            if (offer == null)
            {
                FollowSceneEnding(netcode);
                if (!CoopScenePreferences.Regroup || missedHostScene?.SupersededByArena == true) missedHostScene = null;
                if (missedHostScene != null && netcode?.IsListening == true && !StoryOwnsScreen &&
                    !CoopPartyCombat.Participating && MainGame.PlayerData?.energySystem?.IsSleeping == false &&
                    MainGame.PlayerController?.IsControlsEnabled == true)
                {
                    viewerScene = missedHostScene;
                    missedHostScene = null;
                    ReturnViewer();
                }
                return;
            }
            if (offer.SupersededByArena)
            {
                if (CoopDiagnostics.Detailed) log.LogInfo("Scene share: arena travel superseded the offer for " + offer.Script + ".");
                SetOffer(null);
                CoopScenePrompt.Withdraw();
                return;
            }
            if (offer.Script != "Preview" && (netcode?.IsListening != true ||
                (netcode.IsHost && !IsConnected(netcode, offer.From))))
            {
                SetOffer(null);
                CoopScenePrompt.Withdraw();
                return;
            }
            bool headlessScene = offer.SingleLeader && CoopSession.IsServerAvatar(offer.From);
            bool ownPace = CoopScenePreferences.OwnPace && offer.Script != "Preview";
            bool inPlace = CoopScenePreferences.NeverTeleport && offer.Script != "Preview";
            bool nearby = (offer.SingleLeader || inPlace) && CanWatchInPlace(offer) && (!offer.SourceEnded || ownPace);
            if (inPlace && !nearby)
            {
                DeclineOffer(showAnswer: false);
                return;
            }
            bool workshopHandoff = offer.SingleLeader && IsWorkshopArmourCompletion(offer.Script, offer.Event) &&
                localNpcDialogue?.ScriptName == WorkshopForemanScript && sharedEvent == WorkshopArmourRequest;
            if (headlessScene && offer.SourceEnded && !ownPace)
            {
                if (workshopHandoff) HandoffNpcDialogue(offer);
                SetOffer(null);
                CoopScenePrompt.Withdraw();
                return;
            }
            if (!offerApproved && (AskBeforeTeleport && !nearby || offer.Script == "Preview"))
            {
                if (float.IsPositiveInfinity(offerUntil)) offerUntil = Time.unscaledTime + PromptSeconds;
                bool stayOnTimeout = headlessScene || CoopScenePreferences.StayOnTimeout && offer.Script != "Preview";
                bool followAfterScene = offer.SingleLeader && !ownPace && CoopScenePreferences.Regroup && !stayOnTimeout;
                CoopScenePrompt.Ask(offer.Name, offerUntil - Time.unscaledTime, followAfterScene, stayOnTimeout);
                if (CoopScenePrompt.TakeSkip())
                {
                    DeclineOffer(showAnswer: true);
                    return;
                }
                watchImmediately = CoopScenePrompt.TakeWatch();
                if (!watchImmediately && Time.unscaledTime < offerUntil) return;
                if (!watchImmediately && stayOnTimeout)
                {
                    DeclineOffer(showAnswer: true);
                    return;
                }
                offerApproved = true;
                CoopScenePrompt.Answered(true, !ownPace && CoopScenePreferences.Regroup && offer.SingleLeader &&
                    !headlessScene && (!watchImmediately || offer.SourceEnded));
            }
            if (offer.Script == "Preview")
            {
                SetOffer(null);
                return;
            }
            // A queued scene can be accepted while the party is already resting. Keep the
            // viewer's answer, but let sleep finish or be cancelled at the bed first.
            bool inBed = CoopSleepSync.InPartyBed;
            if (!inBed && (workshopHandoff || !offer.SourceEnded && (!headlessScene || watchImmediately)))
                HandoffNpcDialogue(offer);
            if (headlessScene && !watchImmediately)
            {
                SetOffer(null);
                return;
            }
            if (offer.SingleLeader && !ownPace && CoopScenePreferences.Regroup && (offer.SourceEnded || !nearby && !watchImmediately))
            {
                // The next scene in a chain can replace this landing before anyone travels.
                followEnding = offer;
                SetOffer(null);
                return;
            }
            if (inBed) return;
            // Publish the end of our own scene before a replay takes ByFlow again.
            // Simultaneous conversations can otherwise keep each other waiting for an end.
            if (sharedScript == null && MainGame.PlayerController != null &&
                MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByFlow) &&
                MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByTeleport) &&
                (netcode?.IsHost == true || CoopPlayerProfiles.InventoryReady))
            {
                Offer accepted = offer;
                SetOffer(null);
                if (accepted.SingleLeader) followEnding = null;
                if (accepted.SourceEnded && !ownPace && !inPlace)
                {
                    if (!CoopScenePreferences.Regroup || !accepted.End.Valid) return;
                    CoopSleepSync.WakeForStory();
                    viewerScene = accepted;
                    ReturnViewer();
                    return;
                }
                Watch(accepted);
            }
        }

        private static void DeclineOffer(bool showAnswer)
        {
            if (offer.From == NetworkManager.ServerClientId && IsWorkshopArmourCompletion(offer.Script, offer.Event) &&
                localNpcDialogue?.ScriptName == WorkshopForemanScript && sharedEvent == WorkshopArmourRequest)
                HandoffNpcDialogue(offer);
            log.LogInfo("Scene share: staying in place for " + offer.Script + ":" + offer.Event + ".");
            if (offer.SingleLeader) followEnding = null;
            SetOffer(null);
            if (showAnswer) CoopScenePrompt.Answered(false);
            else CoopScenePrompt.Withdraw();
        }

        private static void FollowSceneEnding(NetworkManager net)
        {
            if (followEnding == null) return;
            if (!CoopScenePreferences.Regroup || followEnding.Superseded || followEnding.SupersededByArena || net?.IsListening != true)
            {
                followEnding = null;
                return;
            }
            if (!followEnding.SourceEnded || running.Any(scene => !CoopSession.IsServerAvatar(scene.From)) ||
                Time.unscaledTime - lastSourceEndedAt < 1.25f ||
                StoryOwnsScreen || CoopPartyCombat.Participating || CoopSleepSync.InPartyBed ||
                MainGame.PlayerController?.IsControlsEnabled != true) return;
            Offer finished = followEnding;
            followEnding = null;
            if (CoopSession.IsServerAvatar(finished.From) || !finished.Completed || !IsSceneLanding(finished.End) ||
                NearLanding(finished.End.Scene, finished.End.Position)) return;
            if (PlayerController.Teleport(new PositionTeleport(
                MainGame.WorldData.GetGameSceneDataById(finished.End.Scene), finished.End.Position, finished.End.Preset, null)))
                log.LogInfo("Scene share: followed " + finished.Name + " to the end of " + finished.Script + ".");
        }

        // Use the same ground layers as the native player ground test.
        internal static bool HasGround(Vector3 position) => Physics.Raycast(position + Vector3.up * 0.7f,
            Vector3.down, 1.45f, 6144, QueryTriggerInteraction.Ignore);

        internal static bool CanLeaveOwnedScene(PlayerController player) => sharedScript != null && player != null &&
            !player.IsControlEnabledByType(TakenControlType.ByFlow) &&
            OwnSceneLanding(out var safe) && HasGround(safe.Position);

        internal static bool LeaveOwnedScene() => NetworkManager.Singleton is NetworkManager net && net.IsListening &&
            CanLeaveOwnedScene(MainGame.PlayerController) && CheckStoryLanding(net, true);

        private static bool OwnSceneLanding(out Landing safe)
        {
            string scene = MainGame.PlayerData?.currentGameSceneId;
            safe = storyAnchor.Scene == scene ? storyAnchor : lastGrounded;
            return safe.Valid && safe.Scene == scene;
        }

        private static bool CheckStoryLanding(NetworkManager netcode, bool manual, Landing preferred = default)
        {
            var player = MainGame.PlayerController;
            var body = player?.PhysicalBody?.Rb;
            if (MainGame.Instance?.gameState != MainGame.GameState.InGame || player == null || body == null ||
                !player.IsControlEnabledByType(TakenControlType.ByTeleport)) return false;
            if (!manual && Time.unscaledTime < nextGroundCheck) return false;
            nextGroundCheck = Time.unscaledTime + 0.25f;
            Landing current = CurrentLanding();
            Landing safe = manual && storyAnchor.Scene == current.Scene ? storyAnchor : lastGrounded;
            if (preferred.Valid && preferred.Scene == current.Scene && HasGround(preferred.Position)) safe = preferred;
            bool falling = safe.Valid && safe.Scene == current.Scene && current.Position.y < safe.Position.y - 8f &&
                body.linearVelocity.y < -4f;
            if (!falling && !manual)
            {
                if (current.Valid && Mathf.Abs(body.linearVelocity.y) < 2f && HasGround(current.Position)) lastGrounded = current;
                return false;
            }
            if (!safe.Valid || safe.Scene != current.Scene || !HasGround(safe.Position)) return false;

            if (watching != null || Replaying)
            {
                viewerScene = null;
                StopWatching();
                returnPending = false;
            }
            EndOwnedFlow(netcode, safe);
            player.MovementComponent?.ForceStop();
            player.PhysicalBody.StopMoving();
            if (!body.isKinematic) body.linearVelocity = Vector3.zero;
            player.SetPosition(safe.Position);
            player.SetControlTakenType(TakenControlType.ByFlow, true);
            LazyBearTechnology.UISpeechBubble.ForceHideAll();
            LazyBearTechnology.LazyUI.Get<UICinematic>()?.DisableCinematic(instant: true);
            ClearStoryFade(LazyBearTechnology.LazyUI.Get<UIFade>());
            log.LogWarning("Scene share: recovered the local player to ground in " + safe.Scene + ".");
            return true;
        }

        private static void EndOwnedFlow(NetworkManager netcode, Landing end)
        {
            if (sharedScript == null) return;
            if (sharedObject != null)
            {
                var graph = sharedObject.GetComponent<FlowScriptController>()?.graph;
                if (graph != null) stoppedGraphs.Add(graph);
                stoppedUntil = Time.unscaledTime + 60f;
                StopLocalStoryScript(sharedObject.GetComponent<CustomFlowScript>());
            }
            SendEnd(netcode, netcode.LocalClientId, sharedSequence, Time.unscaledTime - sharedSince, null, end);
            sharedScript = sharedEvent = null;
            sharedObject = null;
            ownedOffer = null;
        }

        private static void StopLocalStoryScript(CustomFlowScript script)
        {
            if (script is WgoDataScript npc && npc.wgoData != null && FindWgoScript(npc.wgoData) == npc.gameObject)
            {
                if (localNpcDialogue == npc) localNpcDialogue = null;
                var data = npc.wgoData;
                string name = npc.ScriptName;
                // Persistent NPC scripts are registered by world object id. Terminating the
                // behaviour alone leaves a dead entry for the NPC's next interaction.
                WgoDataScriptsManager.DestroyScript(data);
                if (MainGame.WorldData?.GetWgoData(data.UniqueId) == data)
                    WgoDataScriptsManager.CreateScript(data, name);
                return;
            }
            script?.Terminate(false);
        }

        /// <summary>From the plugin's OnGUI: the plain look, when the game's parts are not used.</summary>
        internal static void DrawPlain()
        {
            CoopScenePrompt.DrawPlain(offer != null, watching != null || previewWatching, offerUntil - Time.unscaledTime);
        }

        /// <summary>Teleport to the player who started it, then play the same scene here.</summary>
        private static void Pulse(NetworkManager netcode, ulong owner, uint active, Landing landing, ulong? except)
        {
            using (var writer = new FastBufferWriter(512, Allocator.Temp))
            {
                writer.WriteValueSafe(KindPulse); writer.WriteValueSafe(owner); writer.WriteValueSafe(active);
                writer.WriteValueSafe(new FixedString64Bytes(landing.Scene ?? "")); writer.WriteValueSafe(new FixedString64Bytes(landing.Preset ?? "")); writer.WriteValueSafe(landing.Position);
                if (!netcode.IsHost) netcode.CustomMessagingManager.SendNamedMessage(ShareMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
                else foreach (ulong id in CoopSession.MemberIds) if (id != netcode.LocalClientId && id != except && id != owner) netcode.CustomMessagingManager.SendNamedMessage(ShareMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private static void RememberMissedHostScene(Offer scene)
        {
            if (CoopScenePreferences.Regroup && scene.End.Valid && (missedHostScene == null || scene.Sequence > missedHostScene.Sequence))
                missedHostScene = scene;
        }

        private static void Watch(Offer start)
        {
            // A later host scene supersedes older deferred landings.
            if (start.From == NetworkManager.ServerClientId && missedHostScene?.Sequence < start.Sequence)
                missedHostScene = null;
            ownerPulses[start.From] = Time.unscaledTime;
            try
            {
                GameSceneData target = MainGame.WorldData?.GetGameSceneDataById(start.SceneId);
                if (target == null)
                {
                    AbandonArrival("the destination is unavailable");
                    return;
                }
                CoopSleepSync.WakeForStory();
                PlayerData player = MainGame.PlayerData;
                start.OwnPace = CoopScenePreferences.OwnPace;
                start.StayInPlace = CoopScenePreferences.NeverTeleport;
                bool needsTravel = start.SingleLeader ? !HasArrived(start) :
                    player.currentGameSceneId != start.SceneId || Vector3.Distance(MainGame.PlayerController.transform.position, start.Position) > 0.15f;
                if (start.StayInPlace && !CanWatchInPlace(start)) return;
                if (needsTravel && !start.StayInPlace &&
                    !PlayerController.Teleport(new PositionTeleport(target, start.Position, start.EnvironmentPreset, null)))
                {
                    AbandonArrival("the game could not start the teleport");
                    return;
                }
                viewerScene = start;
                log.LogInfo("Scene share: watching " + start.Name + "'s scene " + start.Script + ":" + start.Event + ".");
                // The scene starts once the teleport has finished (see Update).
                arriving = start;
                arrivingSince = Time.unscaledTime;
                watching = start;
                stopAt = -1f;
                stopClicked = false;
            }
            catch (Exception ex)
            {
                log.LogWarning("Scene share: could not join the scene: " + ex.Message);
            }
        }

        private static bool HasArrived(Offer start) => NearLanding(start.SceneId, start.Position);

        private static bool NearLanding(string scene, Vector3 position)
        {
            Landing current = CurrentLanding();
            // Native collision can separate the two players by more than a body width.
            Vector3 offset = current.Position - position;
            return current.Scene == scene && offset.x * offset.x + offset.z * offset.z <= 9f;
        }

        private static void AbandonArrival(string reason)
        {
            if (arriving != null && MainGame.PlayerController?.IsControlEnabledByType(TakenControlType.ByTeleport) == false)
                regroupingAfterReplay = true;
            arriving = watching = viewerScene = null;
            stopClicked = returnPending = false;
            stopAt = -1f;
            CoopScenePrompt.HidePanel();
            // The game still owns its teleport fade and input lock until loading completes.
            log.LogWarning("Scene share: cancelled replay arrival because " + reason + ".");
        }

        private static void StartReplay(Offer start)
        {
            returnPending = true;
            try
            {
                CoopPlayerActions.InterruptFishing(MainGame.PlayerController);
                ClearReplayAnswers();
                // Watching later: the answers already given are followed when the copy gets there.
                foreach (KeyValuePair<string, string> given in start.Answers)
                {
                    QueueAnswer(given.Key, given.Value);
                }
                LendSermon(start.Sermon);
                CustomFlowScript script;
                if (!string.IsNullOrEmpty(start.Target))
                {
                    var data = FindConversationTarget(start);
                    if (data == null) throw new InvalidOperationException("The conversation object is not loaded.");
                    AlignConversationActor(start, data);
                    var go = new GameObject("GK2Coop conversation replay");
                    replays.Add(go);
                    var local = go.AddComponent<WgoDataScript>();
                    if (!local.Run(data, go, start.Script)) { replays.Remove(go); UnityEngine.Object.Destroy(go); throw new InvalidOperationException("The conversation script could not load."); }
                    script = local;
                }
                else
                {
                    // Mark the graph as a replay before OnEnable runs, so it cannot award
                    // progression or announce another cutscene from inside its first step.
                    var go = new GameObject("GK2Coop global scene replay");
                    go.transform.SetParent(GlobalScriptsManager.Instance.transform);
                    replays.Add(go);
                    var global = go.AddComponent<GlobalFlowScript>();
                    if (!global.Run(go, start.Script, finished => OnReplayFinished(start)))
                    { replays.Remove(go); UnityEngine.Object.Destroy(go); throw new InvalidOperationException("The scene script could not load."); }
                    script = global;
                }
                replays.Add(script.gameObject);
                Follow(start.Script);
                replaysStarted++;
                replayStartedAt = Time.unscaledTime;
                if (start.SourceEnded && !start.OwnPace) stopAt = replayStartedAt + start.Duration + 15f;
                if (!string.IsNullOrEmpty(start.Event)) script.FireEvent(start.Event);
            }
            catch (Exception ex)
            {
                log.LogWarning("Scene share: could not play the scene: " + Plugin.Unwrap(ex).Message);
                StopWatching();
            }
        }

        private static void AlignConversationActor(Offer start, WgoData actor)
        {
            if (!(start.ConversationActorStart is Vector3 at) || !CoopBuildSync.IsStoryActor(actor) ||
                (actor.WorldId == start.SceneId && (actor.Position - at).sqrMagnitude < 36f) ||
                MainGame.WorldData?.GetGameSceneDataById(start.SceneId) == null) return;
            // The viewer can still have the NPC in a previous area. Start the replay from
            // the speaking player's copy of the NPC so the native walk has a valid origin.
            actor.MovementComponent?.ForceStop();
            actor.Position = at;
            if (actor.WorldId != start.SceneId) MainGame.WorldData.MoveWgoDataToAnotherGameScene(actor, start.SceneId);
            log.LogInfo("Scene share: aligned " + actor.id + " with the conversation before replay.");
        }

        private static WgoData FindConversationTarget(Offer start)
        {
            var world = MainGame.WorldData;
            if (world == null || !Guid.TryParse(start.Target, out _)) return null;
            var exact = world.GetWgoData(SGuid.Parse(start.Target));
            if (exact != null && exact.Definition?.attachedScript == start.Script &&
                (string.IsNullOrEmpty(start.TargetDefinition) || exact.id == start.TargetDefinition)) return exact;
            if (string.IsNullOrEmpty(start.TargetDefinition)) return null;

            // Native quest spawns assign a new GUID on each copy of the world.
            // Bind the replay to an unambiguous local actor using its story tag or definition.
            var matches = world.GetWgoDataList(start.TargetDefinition)?.Where(data =>
                data.WorldId == start.SceneId && data.Definition?.attachedScript == start.Script &&
                (string.IsNullOrEmpty(start.TargetTag) || data.CustomTag == start.TargetTag)).Take(2).ToArray();
            return matches?.Length == 1 ? matches[0] : null;
        }

        private static void OnReplayFinished(Offer start)
        {
            replays.RemoveWhere(go => go == null);
            // The finished script's object is destroyed right after this callback.
            replays.Clear();
            GiveSermonBack();
            replaysFinished++;
            if (watching != null && !watching.SourceEnded && !watching.OwnPace && MainGame.PlayerController != null)
                MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, false);
            log.LogInfo("Scene share: " + start.Name + "'s scene finished here.");
        }

        private static void ResumeScoutBridge(NetworkManager netcode)
        {
            if (scoutBridgeDeferredUntil == 0f || netcode?.IsListening != true || MainGame.PlayerData == null) return;
            bool dialogueFinished = MainGame.PlayerData.GetResInt(ScoutDialogueFlag) <= 0;
            if ((!dialogueFinished || Replaying) && Time.unscaledTime < scoutBridgeDeferredUntil) return;
            Action callback = scoutBridgeOnFinished;
            scoutBridgeDeferredUntil = 0f;
            scoutBridgeOnFinished = null;
            if (dialogueFinished && !Replaying)
            {
                GlobalScriptsManager.FireEvent(ScoutBridgeScript, ScoutBridgeEvent, callback);
                log.LogInfo("Scene share: resumed the deferred bridge trigger.");
            }
            else
            {
                // The flag can outlive a cancelled dialogue. The native quest already recorded
                // the crossing, so do not run the helper's locking branch after that timeout.
                log.LogInfo("Scene share: discarded an obsolete bridge presentation without changing the quest.");
            }
        }

        private static bool HostSceneEnded(Offer scene) => scene != null &&
            (scene.From == NetworkManager.ServerClientId || scene.SingleLeader) && scene.SourceEnded;

        /// <summary>The triggering player's side: tell the others once the offered scene is over.</summary>
        private static void UpdateShared(NetworkManager netcode)
        {
            if (netcode != null && netcode.IsHost && sharers.Count > 0)
            {
                // A player who left in the middle of their scene: it ends for those watching.
                foreach (KeyValuePair<ulong, Offer> sharer in new List<KeyValuePair<ulong, Offer>>(sharers))
                {
                    if (!IsConnected(netcode, sharer.Key))
                    {
                        sharers.Remove(sharer.Key);
                        if (netcode.IsListening)
                        {
                            SendEnd(netcode, sharer.Key, sharer.Value.Sequence, 0f, null);
                        }
                        Ended(sharer.Key, sharer.Value.Sequence, 0f, default);
                    }
                }
            }
            if (sharedScript == null)
            {
                return;
            }
            // Over when the script is gone, or when the player has had control and a clear screen
            // for a moment (some scenes keep their script waiting for later parts of the story).
            PlayerController controller = MainGame.PlayerController;
            if (sharedScript == ScoutBridgeScript && sharedObjectFound && sharedObject == null &&
                controller != null && !controller.IsControlEnabledByType(TakenControlType.ByFlow) &&
                !Replaying && localNpcDialogue == null && FindRunning(ScoutDialogueScript) == null)
            {
                // A direct script call can bypass the wait. Recover only after the helper
                // is gone and no scout dialogue can still be holding the lock.
                var bars = LazyBearTechnology.LazyUI.Get<UICinematic>();
                if (bars != null && bars.gameObject.activeSelf) bars.DisableCinematic(instant: true);
                controller.SetControlTakenType(TakenControlType.ByFlow, true);
                log.LogWarning("Scene share: restored control after the bridge helper ended.");
            }
            bool finishedFlowOwner = sharedObjectFound && sharedObject == null &&
                ReferenceEquals(sharedObject, lastFlowLockOwner);
            if (finishedFlowOwner && !Replaying && controller?.IsControlsEnabled == true && GameUi.InCinematic)
            {
                // A dialogue can hand off to a global scene that returns flow control but
                // never closes its predecessor's bars. The finished graph still owns this offer.
                localNpcDialogue = null;
                LazyBearTechnology.LazyUI.Get<UICinematic>()?.DisableCinematic(instant: true);
                log.LogInfo("Scene share: cleared inherited cinematic bars after the scene ended.");
            }
            bool orphaned = finishedFlowOwner && localNpcDialogue == null &&
                !Replaying && !CoopSleepSync.InPartyBed && !CoopPartyCombat.Participating &&
                controller?.IsControlEnabledByType(TakenControlType.ByFlow) == false &&
                controller.IsControlEnabledByType(TakenControlType.ByTeleport);
            orphanedLockSince = orphaned ? (orphanedLockSince < 0f ? Time.unscaledTime : orphanedLockSince) : -1f;
            if (orphanedLockSince >= 0f && Time.unscaledTime - orphanedLockSince > 0.75f && netcode?.IsListening == true)
            {
                orphanedLockSince = Time.unscaledTime;
                if (CheckStoryLanding(netcode, true, CurrentLanding()))
                {
                    log.LogWarning("Scene share: released an input lock left behind by a finished scene.");
                    return;
                }
            }
            bool free = controller != null && controller.IsControlEnabledByType(TakenControlType.ByFlow) && !GameUi.InCinematic;
            if (free && (CoopDedicatedHost.Enabled || CoopPartyRules.LeaderOnly))
            {
                // Some native dialogue runs while the headless keeper can still move.
                // A brief return of movement during the crossroads walk is not its ending.
                free = (sharedObjectFound && sharedObject == null || !HasOpenSceneDialogue()) &&
                    (!CoopDedicatedHost.Enabled || sharedEvent != GateFollowUp || CurrentQuestStatus(CrossroadsQuest) == QuestStatus.Completed);
            }
            // A global story that starts with a fade can spend several seconds talking or
            // moving actors with its controls and screen clear. Its own control-release node
            // or termination confirms that it has finished. The existing time limit still
            // ends the offer if that graph never returns.
            if (free && sharedSequence == openingFadeSequence)
                free = (openingFadeReleased || (sharedObjectFound && sharedObject == null)) &&
                    controller.IsControlEnabledByType(TakenControlType.ByTeleport) &&
                    LazyUI.Get<UIFade>()?.IsFadeShowing != true;
            sharedFreeSince = free ? (sharedFreeSince < 0f ? Time.unscaledTime : sharedFreeSince) : -1f;
            bool over = (free && sharedObjectFound && sharedObject == null) || (sharedFreeSince >= 0f && Time.unscaledTime - sharedFreeSince > 1.5f) ||
                        Time.unscaledTime - sharedSince > 900f;
            if (!over)
            {
                return;
            }
            float duration = Time.unscaledTime - sharedSince - (sharedFreeSince >= 0f ? Time.unscaledTime - sharedFreeSince : 0f);
            if (netcode != null && netcode.IsListening)
            {
                Landing end = CurrentLanding();
                bool completed = ownedOffer?.Superseded != true && free && controller.IsControlEnabledByType(TakenControlType.ByTeleport) &&
                    LazyUI.Get<UIFade>()?.IsFadeShowing != true && IsSceneLanding(end) && HasGround(end.Position);
                if (completed && netcode.IsHost) lastCompletedLanding = end;
                RememberFinishedLeaderScene(ownedOffer);
                SendEnd(netcode, netcode.LocalClientId, sharedSequence, duration, null, end, completed);
            }
            log.LogInfo("Scene share: " + sharedScript + " ended here after " + duration.ToString("F1") + " s.");
            sharedScript = null;
            sharedObject = null;
            ownedOffer = null;
        }

        private static bool IsConnected(NetworkManager netcode, ulong clientId)
        {
            foreach (ulong id in netcode.ConnectedClientsIds)
            {
                if (id == clientId)
                {
                    return true;
                }
            }
            return false;
        }

        private static GameObject FindRunning(string script)
        {
            GlobalScriptsManager manager = GlobalScriptsManager.Instance;
            if (manager == null)
            {
                return null;
            }
            string objectName = "[g_fs] " + script;
            for (int i = manager.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = manager.transform.GetChild(i);
                if (child.name == objectName && !replays.Contains(child.gameObject))
                {
                    return child.gameObject;
                }
            }
            return null;
        }

        /// <summary>
        /// Ends the replay here, wherever it is: the script stops, its lines, fade and camera are
        /// cleared, and the viewer goes back.
        /// </summary>
        private static void StopWatching()
        {
            if (arriving != null)
            {
                AbandonArrival("viewing stopped during travel");
                return;
            }
            CoopScenePrompt.HidePanel();
            stopAt = -1f;
            watching = null;
            foreach (GameObject go in new List<GameObject>(replays))
            {
                if (go == null)
                {
                    continue;
                }
                var controller = go.GetComponent<FlowScriptController>();
                if (controller != null && controller.graph != null)
                {
                    stoppedGraphs.Add(controller.graph);
                }
                try
                {
                    go.GetComponent<CustomFlowScript>()?.Terminate(true);
                }
                catch (Exception ex)
                {
                    log.LogWarning("Scene share: could not terminate the replay: " + Plugin.Unwrap(ex).Message);
                }
                finally
                {
                    UnityEngine.Object.Destroy(go);
                }
            }
            replays.Clear();
            GiveSermonBack();
            ClearReplayAnswers();
            stoppedUntil = Time.unscaledTime + 60f;
            replaysStopped++;
            try
            {
                AccessTools.Method(typeof(LazyBearTechnology.UISpeechBubble), "ForceHideAll")?.Invoke(null, null);
            }
            catch (Exception ex)
            {
                log.LogWarning("Scene share: could not clear the scene's lines: " + ex.Message);
            }
            try
            {
                UIFade fade = LazyBearTechnology.LazyUI.Get<UIFade>();
                if (MainGame.PlayerController?.IsControlEnabledByType(TakenControlType.ByTeleport) != false)
                {
                    ClearStoryFade(fade);
                }
                CameraSystem.Instance.GetCameraController(CameraType.Main).SetTarget(MainGame.PlayerController.View.transform, 0.01f, null);
            }
            catch (Exception ex)
            {
                log.LogWarning("Scene share: could not reset the screen: " + ex.Message);
            }
            // The way back follows in Update (returnPending).
        }

        private static void ClearStoryFade(UIBasicFade fade)
        {
            if (fade == null) return;
            // A failed flow can leave an interception lock or a tween callback behind.
            // Finishing a replay must not depend on that same broken fade completing.
            AccessTools.Method(typeof(UIBasicFade), "EnsureTweenStopped").Invoke(fade, null);
            AccessTools.Field(typeof(UIBasicFade), "locked").SetValue(fade, false);
            fade.FadeOutInstant(FadeFlag.All);
        }

        private static bool OpenNotesPrefix(object __instance) => __instance is not UINotesWindow ||
            NetworkManager.Singleton?.IsListening != true ||
            !(CoopDedicatedHost.Enabled && CoopPartyRules.LeaderOnly ||
                CoopQuestSync.ApplyingRemote && CoopPartyRules.RestrictsGuestStory);

        private static void ReplayWindowOpened(LazyBearTechnology.LazyWidgetBase window)
        {
            if (Replaying && window && LazyBearTechnology.LazyWindowsStackController.HasAnyModalWindowOpened &&
                CoopDiagnostics.GetMember(window, "IsModalWindow") is bool modal && modal)
                replayWindows.Add(window);
        }

        private static void CloseReplayWindows()
        {
            if (replayWindows.Count == 0) return;
            var windows = new List<LazyBearTechnology.LazyWidgetBase>(replayWindows);
            replayWindows.Clear();
            foreach (var window in windows)
            {
                if (!window || !LazyBearTechnology.LazyWindowsStackController.IsWindowOpened(window)) continue;
                try
                {
                    // Dismiss only windows opened by this replay. Native close events release
                    // ByUI, but story callbacks from the dismissed window must not run again.
                    AccessTools.Method(window.GetType(), "CloseWithoutCallback")?.Invoke(window, null);
                    if (CoopDiagnostics.Detailed) log.LogInfo("Scene share closed replay window " + window.GetType().Name + ".");
                }
                catch (Exception ex) { log.LogWarning("Scene share could not close its window: " + Plugin.Unwrap(ex).Message); }
            }
        }

        /// <summary>Gather at the source's final spot, with control and the HUD restored.</summary>
        private static void ReturnViewer()
        {
            ClearCureReplayPan();
            CloseReplayWindows();
            if (MainGame.PlayerController == null)
            {
                // Left the world (the session ended): nothing to go back to.
                return;
            }
            try
            {
                // A walk the scene started would carry on after the teleport.
                MainGame.PlayerController.MovementComponent?.ForceStop();
                if (MainGame.PlayerData?.energySystem?.IsSleeping != true && MainGame.PlayerData?.energySystem?.IsInTransitionBetweenSleep != true)
                {
                    // Replays skip GoToSleep, so its native StopSleeping never clears the
                    // separate SleepFade left by the history scene's earlier fade nodes.
                    ClearStoryFade(LazyBearTechnology.LazyUI.Get<UISleepFade>());
                }
                // A native teleport can start while this replay is ending. Its fade runs the
                // actual move and returns ByTeleport, so leave the fade and destination to it.
                bool canRegroup = MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByTeleport);
                if (canRegroup) ClearStoryFade(LazyBearTechnology.LazyUI.Get<UIFade>());
                MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, true);
                UICinematic bars = LazyBearTechnology.LazyUI.Get<UICinematic>();
                if (bars != null && bars.gameObject.activeSelf)
                {
                    bars.DisableCinematic();
                }
                // An old camp conversation can finish after the viewer has reached the
                // arena. Keep the newer arrival even after its native teleport releases input.
                bool supersededByArena = viewerScene?.SupersededByArena == true;
                bool gather = canRegroup && !supersededByArena && viewerScene?.StayInPlace != true && CoopScenePreferences.Regroup &&
                    (viewerScene?.OwnPace != true || viewerScene.SourceEnded);
                if (gather && viewerScene?.SingleLeader == true && viewerScene.Completed)
                    followEnding = viewerScene;
                Landing end = gather && viewerScene?.SingleLeader != true
                    ? viewerScene?.End ?? default : default;
                GameSceneData destination = end.Valid ? MainGame.Instance.GameSave.worldData.GetGameSceneDataById(end.Scene) : null;
                if (destination != null && (MainGame.PlayerData.currentGameSceneId != end.Scene ||
                    Vector3.Distance(MainGame.PlayerController.transform.position, end.Position) > 0.15f))
                {
                    regroupingAfterReplay = true;
                    if (!PlayerController.Teleport(new PositionTeleport(destination, end.Position, end.Preset, null)))
                        regroupingAfterReplay = false;
                }
                else if (destination != null && !string.IsNullOrEmpty(end.Preset)) EnvironmentEngine.Instance.SetTimeOfDayPreset(end.Preset);
                if (end.Valid && destination == null) log.LogWarning("Scene share: final gathering scene is unavailable: " + end.Scene);
                returned++;
                log.LogInfo("Scene share: viewing ended; " + (end.Valid ? "gathering at " + end.Scene + " " + end.Position.ToString("F2") :
                    supersededByArena ? "keeping the newer arena arrival" : canRegroup ? "staying at the scene" : "continuing active travel") + ".");
            }
            catch (Exception ex)
            {
                regroupingAfterReplay = false;
                log.LogWarning("Scene share: could not return the viewer: " + ex.Message);
            }
            finally { viewerScene = null; }
        }

        // ---------------------------------------------------------------- skipping steps in a replay

        /// <summary>
        /// Every step of every flow graph passes through here. In a replay, a step whose type is
        /// skipped is not run; its "out" is followed instead, so the scene carries on.
        /// </summary>
        private static bool FlowCallPrefix(FlowOutput __instance, Flow f)
        {
            bool restrictStory = CoopPartyRules.RestrictsGuestStory && CoopSession.Welcomed;
            if (!restrictStory && replays.Count == 0 && trailScript == null && stoppedGraphs.Count == 0 && sharedScript == null)
            {
                return true;
            }
            // "pointer" is an event; its delegate lives in the field behind it.
            var pointer = PointerField.GetValue(__instance) as FlowHandler;
            if (pointer == null)
            {
                return true;
            }
            Delegate[] targets = pointer.GetInvocationList();
            var nodes = new FlowNode[targets.Length];
            for (int i = 0; i < targets.Length; i++)
            {
                nodes[i] = NodeOf(targets[i]);
            }
            if (stoppedGraphs.Count > 0)
            {
                foreach (FlowNode node in nodes)
                {
                    if (node != null && stoppedGraphs.Contains(node.graph))
                    {
                        // A step of a replay that was stopped (a tween or timer finishing late).
                        return false;
                    }
                }
            }
            if (trailScript != null)
            {
                Trail(nodes);
            }
            if (sharedScript != null && __instance.parent is Flow_MultiAnswer asked)
            {
                TrySendAnswer(asked, __instance);
            }
            bool special = false;
            bool headlessRetreat = CoopDedicatedHost.Enabled && CoopPartyRules.LeaderOnly && sharedScript == RetreatScript;
            foreach (FlowNode node in nodes)
            {
                if (headlessRetreat && node is Flow_MultiAnswer)
                {
                    special = true;
                    break;
                }
                if (restrictStory && BlocksGuestStoryNode(node))
                {
                    special = true;
                    break;
                }
                if (replays.Count > 0 && node != null &&
                    (node is Flow_MultiAnswer || SkipsForViewer(node)) && InReplay(node))
                {
                    special = true;
                    break;
                }
            }
            if (!special)
            {
                return true;
            }
            if (!__instance.parent.graph.isRunning)
            {
                return false;
            }
            for (int i = 0; i < targets.Length; i++)
            {
                FlowNode node = nodes[i];
                if (headlessRetreat && node is Flow_MultiAnswer question && AdvanceHeadlessRetreatAnswer(question, f))
                    continue;
                if (restrictStory && BlocksGuestStoryNode(node))
                {
                    if (CoopDiagnostics.Detailed)
                        log.LogInfo("Leader-only story: blocked " + node.GetType().Name + " in " + node.graph.agent.gameObject.name + ".");
                    continue;
                }
                if (node != null && InReplay(node))
                {
                    if (node is Flow_MultiAnswer choice)
                    {
                        HoldAnswer(choice, f);
                        continue;
                    }
                    if (SkipsForViewer(node))
                    {
                        ReplayContinuation(node);
                        if (node is Flow_AddPhraseToBlackList blacklist &&
                            (CoopDiagnostics.GetMember(blacklist, "phrase") as ValueInput<string>)?.value is string phrase &&
                            !string.IsNullOrEmpty(phrase))
                            replayBlackList[phrase] = blacklist.operationType == Flow_AddPhraseToBlackList.OperationType.Add;
                        skippedSteps++;
                        ContinueAfter(node, f);
                        continue;
                    }
                }
                ((FlowHandler)targets[i])(f);
            }
            return false;
        }

        private static bool AdvanceHeadlessRetreatAnswer(Flow_MultiAnswer question, Flow flow)
        {
            if (question.graph?.agent?.gameObject != sharedObject || CurrentQuestStatus(GateQuest) != QuestStatus.InProgress ||
                CurrentQuestStatus(GateBattle) != QuestStatus.Completed) return false;
            var options = question.AnswerOptions;
            var answer = options.Count == 1 ? options.Find(option => option.id == "3_intro_defence_retreat_22") : null;
            if (answer == null && options.Count == 2 && options.Exists(option => option.id == "3_intro_defence_retreat_26_b"))
            {
                bool hasSignet = CoopSession.PlayingIds.Any(id =>
                    CoopDropSync.ResolvePlayerDataFor(id) is PlayerData player &&
                    player.Inventory?.Data?.GetTotalCountInInventory(CoopTutorialGear.PrisonSignet) > 0);
                if (hasSignet) answer = options.Find(option => option.id == "3_intro_defence_retreat_26_a");
            }
            if (answer == null) return false;
            // These two acknowledgements have no payment. The signet unlocks the second
            // answer, and the normal output keeps the authored dialogue and quest trigger.
            GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.MultiAnswerSay, answer.id);
            if (CoopDiagnostics.Detailed) log.LogInfo("Scene share: the headless retreat continued with " + answer.id + ".");
            answer.output.Call(flow);
            return true;
        }

        private static void ReplayContinuation(FlowNode node)
        {
            if (watching == null) return;
            if (IsMayorIntroVendor(node))
            {
                FinishMayorReplay();
                return;
            }
            if (node is Flow_FireEventOnWgoData)
            {
                string eventName = (CoopDiagnostics.GetMember(node, "eventName") as ValueInput<string>)?.value;
                if (IsMayorMaskEvent(eventName)) ReplayMayorContinuation(node, eventName);
                else if (eventName == MayorIntroReturn && mayorReplay != null && node.graph?.agent?.gameObject == mayorReplay)
                {
                    // Return to the original replay graph for the rest of the introduction.
                    var mayor = replays.Where(go => go != null)
                        .Select(go => go.GetComponent<WgoDataScript>())
                        .FirstOrDefault(script => script?.wgoData?.id == MayorScript);
                    mayor?.FireEvent(MayorIntroReturn);
                }
                else if (eventName == "interaction" && mayorReplay != null && node.graph?.agent?.gameObject == mayorReplay)
                {
                    // The last line and actor exit are finished. The owner opens
                    // the normal menu here while the viewer stays in the replay.
                    FinishMayorReplay();
                }
                return;
            }
            if (!(node is Flow_FireEventOnGlobalScript)) return;
            string script = (CoopDiagnostics.GetMember(node, "scriptName") as ValueInput<string>)?.value;
            string continuation = (CoopDiagnostics.GetMember(node, "eventName") as ValueInput<string>)?.value;
            // The owner makes one offer for these verified continuations. Run their
            // presentation inside the same replay so quest and reward steps stay guarded.
            if (script == "Event_92_Doctor_Cure" && continuation == "92_doctor_cure_club_1")
                RunGlobalReplayContinuation(script, continuation, CureReplayObjectName);
            else if (watching.Script == ForestMineActorScript &&
                script == "Event_57_Forest_Mine" && continuation == "57_forest_mine_larry_robert_3")
                RunGlobalReplayContinuation(script, continuation, "GK2Coop forest mine replay", FinishForestMineReplay);
        }

        private static void RunGlobalReplayContinuation(string script, string continuation, string name, Action finished = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(GlobalScriptsManager.Instance.transform);
            replays.Add(go);
            try
            {
                var scene = go.AddComponent<GlobalFlowScript>();
                if (!scene.Run(go, script, _ =>
                {
                    if (!replays.Remove(go)) return;
                    finished?.Invoke();
                    if (watching?.Script == script && watching.Event == continuation) OnReplayFinished(watching);
                }))
                    throw new InvalidOperationException("The continuation script could not load.");
                embeddedReplayScript = script;
                embeddedReplayEvent = continuation;
                replayStartedAt = Time.unscaledTime;
                foreach (Offer next in sceneQueue.Append(offer))
                {
                    if (next == null || !AdoptEmbeddedReplay(next)) continue;
                    if (next == offer) SetOffer(null);
                    else next.Superseded = true;
                    break;
                }
                scene.FireEvent(continuation);
                log.LogInfo("Scene share: continued the replay with " + script + ":" + continuation + ".");
            }
            catch (Exception ex)
            {
                replays.Remove(go);
                UnityEngine.Object.Destroy(go);
                log.LogWarning("Scene share: could not play continuation " + script + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool AdoptEmbeddedReplay(Offer next)
        {
            if (watching == null || next.From != watching.From || next.Sequence != watching.Sequence + 1 ||
                next.Script != embeddedReplayScript || next.Event != embeddedReplayEvent ||
                !string.IsNullOrEmpty(next.Target)) return false;
            // The preceding dialogue already started this continuation here. Follow the
            // owner's new sequence for its ending and destination without playing it twice.
            ReplaceWatchedOffer(next);
            stopAt = next.SourceEnded && !next.OwnPace ? Mathf.Max(Time.unscaledTime, replayStartedAt + next.Duration) + 15f : -1f;
            embeddedReplayScript = embeddedReplayEvent = null;
            log.LogInfo("Scene share: matched the owner's follow-up to the running replay " + next.Script + ".");
            return true;
        }

        private static void FinishForestMineReplay()
        {
            forestMineReplayFinished = true;
            if (watching?.SourceEnded == true) stopAt = Time.unscaledTime;
        }

        private static void FinishMayorReplay()
        {
            mayorReplayFinished = true;
            if (watching?.SourceEnded == true) stopAt = Time.unscaledTime;
        }

        private static void ReplayMayorContinuation(FlowNode node, string eventName)
        {
            GameObject replay = null;
            try
            {
                var mask = storyPartTarget.Invoke(node, null) as WgoData;
                if (mask?.id != MayorMask) throw new InvalidOperationException("The mayor's second actor is missing.");
                // The native event starts another WGO graph. Run it under the
                // existing replay so its choices are held for the scene owner.
                replay = new GameObject("GK2Coop mayor conversation replay");
                replays.Add(replay);
                var script = replay.AddComponent<WgoDataScript>();
                if (!script.Run(mask, replay, mask.Definition.attachedScript))
                    throw new InvalidOperationException("The mayor's follow-up could not load.");
                mayorReplay = replay;
                script.FireEvent(eventName);
            }
            catch (Exception ex)
            {
                if (replay != null)
                {
                    if (mayorReplay == replay) mayorReplay = null;
                    replays.Remove(replay);
                    UnityEngine.Object.Destroy(replay);
                }
                log.LogWarning("Scene share: could not play the mayor's follow-up: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool BlocksGuestStoryNode(FlowNode node)
        {
            if (node == null || !(node is Flow_TeleportPlayer || StartsStoryPresentation(node))) return false;
            var agent = node.graph?.agent;
            if (agent == null || InReplay(node) || agent.gameObject == sharedObject) return false;
            var script = agent.GetComponent<CustomFlowScript>();
            if (script == null || CoopPartyRules.IsEverydayScript(script.ScriptName)) return false;
            // Doors use attached scripts. Quest and zone graphs can send the keeper away
            // before they reach a fade or a dialogue node.
            return node is not Flow_TeleportPlayer || script is GlobalFlowScript &&
                (CanQueueStoryEvent(script.ScriptName) || script.ScriptName?.StartsWith("GDZone_", StringComparison.Ordinal) == true);
        }

        private static bool StartsStoryPresentation(FlowNode node)
        {
            // Background scripts also use these graphs. Stop the branch when it tries to
            // claim the screen or start dialogue, without disabling the whole world script.
            if (node is GK2.FlowCanvasNodes.Flow_Fade fade)
                return fade.fadeType != GK2.FlowCanvasNodes.Flow_Fade.FadeType.Out;
            if (node is GK2.FlowCanvasNodes.Flow_SleepFade sleepFade)
                return sleepFade.fadeType == GK2.FlowCanvasNodes.Flow_SleepFade.FadeType.In;
            switch (node.GetType().Name)
            {
                case "Flow_SetControlActive":
                    return (controlEnable?.GetValue(node) as ValueInput<bool>)?.value == false;
                case "Flow_Cinematic":
                    return (CoopDiagnostics.GetMember(node, "enable") as ValueInput<bool>)?.value == true;
                case "Flow_DisplayCinematicsScene":
                case "Flow_CameraAnim":
                case "Flow_MultiTalk":
                case "Flow_Talk":
                case "Flow_TalkWisp":
                case "Flow_MultiAnswer":
                    return true;
                default:
                    return false;
            }
        }

        private static bool IsMayorMaskEvent(string eventName) =>
            eventName == MayorContinuation || eventName == MayorIntroMask;

        // The native introduction ends by opening the shop for the speaker.
        private static bool IsMayorIntroVendor(FlowNode node) =>
            watching?.Event == MayorIntro && node.GetType().Name == "Flow_ShowVendorWindow";

        private static bool SkipsForViewer(FlowNode node) =>
            Skipped.Contains(node.GetType().Name) || IsSharedWgoEvent(node) || IsMayorIntroVendor(node) ||
            (CoopMercenarySync.Enabled && node.GetType().Name == "Flow_PayMercenary");

        private static bool IsSharedWgoEvent(FlowNode node)
        {
            if (node.GetType().Name != "Flow_FireEventOnWgoData") return false;
            var port = CoopDiagnostics.GetMember(node, "eventName");
            string eventName = Convert.ToString(CoopDiagnostics.GetMember(port, "value"));
            // An interaction starts the NPC's real dialogue graph outside the replay. The
            // scene owner offers that conversation separately. A local copy leaves its own
            // answer panel open even after the replay ends.
            // The donkey's drop runs once. Its departure also runs on the host when
            // the host is replaying a scene started by a guest.
            return eventName == "interaction" || eventName == "drop_body" || eventName == "add_body" ||
                IsMayorMaskEvent(eventName) || (eventName == MayorIntroReturn && watching?.Event == MayorIntro) ||
                (eventName == CoopDonkeyDeparture.LeaveEvent && CoopDonkeyDeparture.OwnsDeparture &&
                    NetworkManager.Singleton?.IsHost != true);
        }

        /// <summary>The triggering player picked an answer in the scene they offered: tell the viewers.</summary>
        private static void TrySendAnswer(Flow_MultiAnswer asked, FlowOutput chosen)
        {
            Component agent = asked.graph == null ? null : asked.graph.agent;
            var actor = agent?.GetComponent<WgoDataScript>();
            bool mayorFollowUp = sharedScript == MayorScript && actor?.wgoData?.id == MayorMask &&
                storyFlowEvents.TryGetValue(actor, out var entry) && IsMayorMaskEvent(entry.Name);
            if (agent == null || sharedObject == null || (agent.gameObject != sharedObject && !mayorFollowUp))
            {
                log.LogInfo("Scene share: an answer outside the offered scene (" + (agent == null ? "no agent" : agent.gameObject.name) + ", offered " + (sharedObject == null ? "none" : sharedObject.name) + ").");
                return;
            }
            foreach (Flow_MultiAnswer.AnswerOption option in asked.AnswerOptions)
            {
                if (option.output == chosen)
                {
                    NetworkManager netcode = NetworkManager.Singleton;
                    if (netcode != null && netcode.IsListening)
                    {
                        string node = NodeKey(asked);
                        ownedOffer?.Answers.Add(new KeyValuePair<string, string>(node, option.id));
                        SendAnswer(netcode, netcode.LocalClientId, sharedSequence, node, option.id, null);
                        answersSent++;
                        log.LogInfo("Scene share: answered \"" + option.id + "\"; the viewers follow.");
                    }
                    return;
                }
            }
        }

        // Closure classes and the field in them that leads to the node
        private static readonly Dictionary<Type, FieldInfo> closureNode = new Dictionary<Type, FieldInfo>();

        internal static string SleepScript(Action onFinished)
        {
            if (onFinished == null) return null;
            // Use the callback's actual flow graph. A background world event may have
            // changed pendingScript since this story started.
            var agent = NodeOf(onFinished)?.graph?.agent;
            return agent == null ? null : agent.GetComponent<GlobalFlowScript>()?.ScriptName;
        }

        /// <summary>
        /// The node a step's handler belongs to: the handler's target, or, for a lambda that
        /// captured locals, the node its closure refers to.
        /// </summary>
        private static FlowNode NodeOf(Delegate handler)
        {
            object target = handler.Target;
            for (int depth = 0; depth < 3 && target != null; depth++)
            {
                if (target is FlowNode node)
                {
                    return node;
                }
                Type type = target.GetType();
                if (!closureNode.TryGetValue(type, out FieldInfo next))
                {
                    next = null;
                    if (type.IsDefined(typeof(CompilerGeneratedAttribute), false))
                    {
                        foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        {
                            if (typeof(FlowNode).IsAssignableFrom(field.FieldType))
                            {
                                next = field;
                                break;
                            }
                            if (next == null && field.FieldType.IsDefined(typeof(CompilerGeneratedAttribute), false))
                            {
                                next = field;
                            }
                        }
                    }
                    closureNode[type] = next;
                }
                if (next == null)
                {
                    return null;
                }
                target = next.GetValue(target);
            }
            return null;
        }

        /// <summary>
        /// Which step of the scene: its place in the graph, the same in every copy loaded from the
        /// game's asset (node UIDs are made anew on each load).
        /// </summary>
        private static string NodeKey(FlowNode node)
        {
            if (node.graph == null) return "?";
            string index = node.graph.allNodes.IndexOf(node).ToString(System.Globalization.CultureInfo.InvariantCulture);
            var actor = node.graph.agent?.GetComponent<WgoDataScript>();
            return actor?.wgoData?.id == MayorMask ? MayorMask + "/" + index : index;
        }

        internal static bool InReplay(FlowNode node)
        {
            Component agent = node.graph == null ? null : node.graph.agent;
            if (agent == null)
            {
                return false;
            }
            for (Transform t = agent.transform; t != null; t = t.parent)
            {
                if (replays.Contains(t.gameObject))
                {
                    return true;
                }
            }
            return false;
        }

        private static void Follow(string script)
        {
            trailScript = "[g_fs] " + script;
            trailUntil = Time.unscaledTime + 300f;
            trail.Clear();
        }

        private static void Trail(FlowNode[] nodes)
        {
            if (Time.unscaledTime > trailUntil)
            {
                trailScript = null;
                return;
            }
            foreach (FlowNode node in nodes)
            {
                Component agent = node == null || node.graph == null ? null : node.graph.agent;
                if (agent != null && agent.gameObject.name.StartsWith(trailScript, StringComparison.Ordinal))
                {
                    trail.Enqueue(node.GetType().Name.Replace("Flow_", string.Empty));
                    while (trail.Count > 12)
                    {
                        trail.Dequeue();
                    }
                }
            }
        }

        private static readonly FieldInfo PointerField = AccessTools.Field(typeof(FlowOutput), "pointer");

        // ---------------------------------------------------------------- sermons

        private static PlayerData sermonViewer;
        private static PlayerView sermonView;
        private static SermonResultData sermonBefore;

        private static string SermonOf(PlayerData player)
        {
            SermonResultData sermon = pendingScript == "System_Pray" && player != null ? player.currentSermon : null;
            return sermon == null ? string.Empty : sermon.id + "|" + (sermon.success ? "1" : "0");
        }

        /// <summary>
        /// A sermon plays on the viewer as it went for the preacher: its steps read "the current
        /// sermon", which the viewer lends for the length of the copy (its rewards stay with the
        /// preacher, those steps are skipped here).
        /// </summary>
        private static void LendSermon(string sermon)
        {
            string[] parts = (sermon ?? string.Empty).Split('|');
            PlayerData player = MainGame.PlayerData;
            if (parts.Length != 2 || player == null)
            {
                return;
            }
            try
            {
                var lent = new SermonResultData(parts[0], string.Empty, 0, parts[1] == "1", 0, 0);
                GiveSermonBack();
                sermonViewer = player;
                sermonView = MainGame.PlayerController?.View;
                sermonBefore = player.currentSermon;
                player.currentSermon = lent;
                if (sermonView && lent.Definition != null)
                {
                    sermonView.SetSermonIcon(lent.Definition.PrayIcon);
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Scene share: could not follow the sermon: " + ex.Message);
            }
        }

        private static void GiveSermonBack()
        {
            if (sermonViewer == null) return;
            // Exiting a replay can skip the animation that normally hides the sermon icon.
            CoopPlayerActions.HideSermon(sermonView);
            sermonViewer.currentSermon = sermonBefore;
            sermonViewer = null;
            sermonView = null;
            sermonBefore = null;
        }

        /// <summary>
        /// Skipped steps whose scene also waits for a second, later port: the sermon's success or
        /// failure plays its animation for the player holding it, then says it is done. The copy
        /// goes on after about as long.
        /// </summary>
        private static readonly Dictionary<string, KeyValuePair<string, float>> LaterPorts = new Dictionary<string, KeyValuePair<string, float>>(StringComparer.Ordinal)
        {
            ["Flow_FinishSermon"] = new KeyValuePair<string, float>("OnFinish", 2.5f),
        };

        private struct LaterCall
        {
            internal FlowOutput Port;
            internal Flow Flow;
            internal float At;
        }

        private static readonly List<LaterCall> laterCalls = new List<LaterCall>();

        private static void CallLaterPorts()
        {
            if (laterCalls.Count == 0)
            {
                return;
            }
            if (replays.Count == 0)
            {
                laterCalls.Clear();
                return;
            }
            for (int i = laterCalls.Count - 1; i >= 0; i--)
            {
                LaterCall call = laterCalls[i];
                if (Time.unscaledTime >= call.At)
                {
                    laterCalls.RemoveAt(i);
                    try
                    {
                        call.Port.Call(call.Flow);
                    }
                    catch (Exception ex)
                    {
                        log.LogWarning("Scene share: a later step of the scene failed here: " + ex.Message);
                    }
                }
            }
        }

        private static void ContinueAfter(FlowNode node, Flow f)
        {
            if (LaterPorts.TryGetValue(node.GetType().Name, out KeyValuePair<string, float> later))
            {
                foreach (FlowOutput output in node.GetOutputFlowPorts())
                {
                    if (string.Equals(output.name, later.Key, StringComparison.OrdinalIgnoreCase))
                    {
                        laterCalls.Add(new LaterCall { Port = output, Flow = f, At = Time.unscaledTime + later.Value });
                    }
                }
            }
            FlowOutput next = null;
            foreach (FlowOutput output in node.GetOutputFlowPorts())
            {
                if (string.Equals(output.name, "Out", StringComparison.OrdinalIgnoreCase))
                {
                    next = output;
                    break;
                }
                if (next == null)
                {
                    next = output;
                }
            }
            if (next != null)
            {
                next.Call(f);
            }
        }

        // ---------------------------------------------------------------- tests

        /// <summary>Tests: answer the offer on screen ("watch" or "decline").</summary>
        internal static string AnswerForTest(string answer)
        {
            if (answer == "preview" || answer == "preview-off")
            {
                return PreviewForTest(answer == "preview");
            }
            if (answer == "preview-yes" || answer == "preview-no")
            {
                // The answer playing out, without going anywhere.
                SetOffer(null);
                previewWatching = false;
                CoopScenePrompt.Answered(answer == "preview-yes");
                return "answer shown";
            }
            if (answer == "preview-watching")
            {
                previewWatching = true;
                return "watching panel";
            }

            if (answer == "stop")
            {
                return StopForTest();
            }
            if (answer.StartsWith("event:", StringComparison.Ordinal))
            {
                // One of the scene's own events, sent to the copy playing here.
                int sent = 0;
                foreach (GameObject go in replays)
                {
                    GlobalFlowScript script = go == null ? null : go.GetComponent<GlobalFlowScript>();
                    if (script != null)
                    {
                        script.FireEvent(answer.Substring(6));
                        sent++;
                    }
                }
                return "fired in " + sent + " replay(s)";
            }
            if (offer == null)
            {
                return "no offer";
            }
            if (answer == "watch" || answer == "decline")
                CoopScenePrompt.SetClickedForTest(answer == "watch");
            return "answered " + answer;
        }

        /// <summary>
        /// Tests: both windows on screen without a scene (the question with a long-lasting offer,
        /// and the watching panel), for checking every language fits; "off" takes them away.
        /// </summary>
        internal static string PreviewForTest(bool on)
        {
            if (!on)
            {
                previewWatching = false;
            }
            if (on)
            {
                SetOffer(new Offer { From = ulong.MaxValue, Name = "Host", Script = "Preview", Event = "preview", SceneId = string.Empty });
            }
            else if (offer != null && offer.Script == "Preview")
            {
                SetOffer(null);
                CoopScenePrompt.Withdraw();
            }
            return on ? "previewing" : "preview off";
        }

        /// <summary>Tests: press "Stop watching".</summary>
        internal static string StopForTest()
        {
            if (watching == null)
            {
                return "not watching";
            }
            stopClicked = true;
            return "stopping";
        }

        /// <summary>Tests: what is on screen.</summary>
        internal static string DescribePrompt()
        {
            return CoopScenePrompt.Describe() + " watching=" + CoopScenePrompt.DescribePanel();
        }

        /// <summary>A teleport to a place in a scene (the game's own go to way points or objects).</summary>
        internal sealed class PositionTeleport : TeleportDataBase
        {
            private readonly GameSceneData scene;
            private readonly Vector3 position;

            internal PositionTeleport(GameSceneData scene, Vector3 position, string preset, Action onLoaded)
                : base(string.IsNullOrEmpty(preset) ? "indoor" : preset, string.Empty, onLoaded, false, 0.3f)
            {
                this.scene = scene;
                this.position = position;
            }

            public override string GetDestinationId()
            {
                return scene.id;
            }

            public override GameSceneData GetDestinationSceneData()
            {
                return scene;
            }

            public override Vector3 GetPosition()
            {
                return position;
            }
        }
    }
}

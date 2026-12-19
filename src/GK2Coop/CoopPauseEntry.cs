using System;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using TMPro;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.UI;

namespace GK2Coop
{
    /// <summary>
    /// Co-op actions grouped into pages reached from the game's pause menu. The entry is a copy
    /// of Settings, wired to the same controller navigation as the rest of the pause menu.
    /// </summary>
    internal static class CoopPauseEntry
    {
        private enum Page { Root, Messages, Party, World, WorldSettings, SaveQuit, Appearance, Help, ControlHelp, Recovery, Tests, Server, ServerPlayers, Kick, Crew, ServerStop, ServerItems, ServerStory, RecoverGate, RecoverQuest, StoryMarkers, Contributions, Cutscenes, ZombiePoints }

        private static ManualLogSource log;
        private static GameObject entry;
        private static Component pauseWindow;
        private static bool entryClicked;
        private static bool open;
        private static Page page;
        private static Page worldSettingsParent;
        private static Page itemPickerParent;
        private static string messageDraft = string.Empty;
        private static string pairingDraft = string.Empty;
        private static bool pairingFormatError;
        private static ulong? kickTarget;
        private static CoopMenu.IMenuUi worldSettingsUi;
        private static float nextLook;
        private static readonly GameUiPanel panel = new GameUiPanel("GK2Coop.InGame") { PadNavigation = true };
        private static readonly CoopMenu.IMenuUi cutsceneUi = CoopMenu.ForPanel(panel);

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static bool IsOpen => open;
        internal static bool ShowingServerAdministration => open && (page == Page.Server || page == Page.ServerStop ||
            page == Page.ServerItems || page == Page.ServerStory || page == Page.RecoverGate || page == Page.RecoverQuest ||
            page == Page.StoryMarkers || page == Page.ZombiePoints);
        internal static bool TypingMessage => open && (page == Page.Messages || page == Page.Server || page == Page.ServerItems ||
            page == Page.RecoverQuest || page == Page.ZombiePoints) && panel.InputHasFocus;

        /// <summary>From the plugin's Update.</summary>
        internal static void Update(bool inSession)
        {
            if (!GameUi.Ready)
            {
                return;
            }
            if (entry == null && Time.unscaledTime >= nextLook)
            {
                nextLook = Time.unscaledTime + 2f;
                TryAddEntry();
            }
            if (entry != null && entry.activeSelf != inSession)
            {
                // Only in a co-op session.
                entry.SetActive(inSession);
            }
            if (entryClicked)
            {
                entryClicked = false;
                open = inSession;
                OpenPage(Page.Root);
                try
                {
                    (pauseWindow as UIGamePauseWindow)?.Close();
                }
                catch (Exception ex)
                {
                    log.LogWarning("Pause menu: could not close it: " + ex.Message);
                }
            }
            if (!inSession)
            {
                open = false;
                page = Page.Root;
                messageDraft = string.Empty;
                pairingDraft = string.Empty;
                pairingFormatError = false;
                kickTarget = null;
                CoopRecovery.Reset();
            }
            if (inSession && Input.GetKeyDown(KeyCode.F4) && !TypingMessage) ToggleStoryRecovery();
            if (open)
            {
                Draw();
            }
            else
            {
                panel.Hide();
            }
        }

        internal static bool ToggleStoryRecovery()
        {
            if (!CoopServerOperators.CanRecoverStory) return false;
            open = !open || (page != Page.ServerStory && page != Page.RecoverGate && page != Page.RecoverQuest &&
                page != Page.StoryMarkers);
            OpenPage(open ? Page.ServerStory : Page.Root);
            return true;
        }

        private static void TryAddEntry()
        {
            try
            {
                pauseWindow = null;
                foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(typeof(UIGamePauseWindow)))
                {
                    var component = found as Component;
                    if (component != null && component.gameObject.scene.IsValid())
                    {
                        pauseWindow = component;
                        break;
                    }
                }
                var settings = pauseWindow == null ? null : AccessTools.Field(typeof(UIGamePauseWindow), "settingsBtn").GetValue(pauseWindow) as Component;
                if (settings == null)
                {
                    return;
                }
                entry = UnityEngine.Object.Instantiate(settings.gameObject, settings.transform.parent, false);
                entry.name = "GK2CoopPauseButton";
                entry.transform.SetSiblingIndex(settings.transform.GetSiblingIndex() + 1);
                foreach (MonoBehaviour behaviour in entry.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    string typeName = behaviour == null ? string.Empty : behaviour.GetType().Name;
                    if (typeName.IndexOf("Locali", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Translat", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        UnityEngine.Object.DestroyImmediate(behaviour);
                    }
                }
                var button = entry.GetComponent<Button>();
                button.onClick = new Button.ButtonClickedEvent();
                button.onClick.AddListener(() => entryClicked = true);
                (button as LazyButton)?.SetCallbacksIntoGamepadNavigationItem();
                TextMeshProUGUI label = entry.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                {
                    label.text = L.T("Co-op");
                }
                GameUi.RefreshTextTransitions(button);
                log.LogInfo("Co-op entry added to the pause menu.");
            }
            catch (Exception ex)
            {
                entry = null;
                log.LogWarning("Pause menu: no co-op entry: " + ex.Message);
                nextLook = Time.unscaledTime + 30f;
            }
        }

        /// <summary>Keeps the label in the current language (the game restyles on a switch).</summary>
        internal static void RefreshLabel()
        {
            TextMeshProUGUI label = entry == null ? null : entry.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null && label.text != L.T("Co-op"))
            {
                label.text = L.T("Co-op");
            }
        }

        private static string Title(Page current, bool host)
        {
            switch (current)
            {
                case Page.Messages: return L.T("Messages");
                case Page.Party: return L.T("Party");
                case Page.Crew: return L.T("Crew");
                case Page.Contributions: return L.T("Contributions");
                case Page.World: return L.T("World");
                case Page.WorldSettings: return host || CoopServerOperators.CanEditWorld ? L.T("World settings") : L.T("World rules");
                case Page.Server: return L.T("Server administration");
                case Page.ServerStop: return L.T("Save and stop server");
                case Page.ServerPlayers: return L.T("Manage players");
                case Page.ServerItems: return L.T("Give items");
                case Page.ZombiePoints: return L.T("Grant zombie points");
                case Page.ServerStory: return L.T("Story recovery");
                case Page.RecoverGate: return L.T("Recover town gate");
                case Page.RecoverQuest: return L.T("Advance quest step");
                case Page.StoryMarkers: return L.T("Quest markers");
                case Page.Kick: return L.T("Remove player");
                case Page.SaveQuit: return L.T("Save and quit");
                case Page.Appearance: return L.T("Appearance & HUD");
                case Page.Cutscenes: return L.T("Cutscenes");
                case Page.Help: return L.T("Help & Recovery");
                case Page.ControlHelp: return L.T("Control help");
                case Page.Recovery: return L.T("Host recovery");
                case Page.Tests: return CoopTestTools.Title;
                default: return L.T("Co-op");
            }
        }

        private static void OpenPage(Page next)
        {
            if (next != Page.Messages) messageDraft = string.Empty;
            if (next != Page.Server)
            {
                pairingDraft = string.Empty;
                pairingFormatError = false;
            }
            if (next != Page.Kick) kickTarget = null;
            if (next == Page.ServerItems && page != Page.ServerItems)
            {
                itemPickerParent = page;
                CoopOperatorItemsMenu.Open();
            }
            if (next == Page.Contributions) CoopContributionStats.Open();
            if (next == Page.ZombiePoints && page != Page.ZombiePoints) CoopZombiePointsMenu.Open();
            if (next == Page.RecoverQuest) CoopQuestRecoveryMenu.Open();
            if (next == Page.WorldSettings && page != Page.WorldSettings) worldSettingsParent = page;
            page = next;
            panel.ResetNavigation();
        }

        private static Page ParentPage(Page current)
        {
            switch (current)
            {
                case Page.WorldSettings: return worldSettingsParent;
                case Page.Contributions: return Page.Crew;
                case Page.SaveQuit: return Page.World;
                case Page.ServerPlayers: return Page.Server;
                case Page.ServerItems: return itemPickerParent;
                case Page.ZombiePoints: return CoopServerOperators.CanUseHostTools ? Page.World : Page.Server;
                case Page.ServerStory: return CoopServerOperators.CanUseHostTools ? Page.World : Page.Server;
                case Page.RecoverGate: return Page.ServerStory;
                case Page.RecoverQuest: return Page.ServerStory;
                case Page.StoryMarkers: return NetworkManager.Singleton?.IsHost == true ? Page.World : Page.ServerStory;
                case Page.ServerStop: return Page.Server;
                case Page.Kick: return Page.ServerPlayers;
                case Page.ControlHelp:
                case Page.Recovery:
                case Page.Tests: return Page.Help;
                default: return Page.Root;
            }
        }

        private static void Draw()
        {
            Page current = page;
            var network = NetworkManager.Singleton;
            bool host = network?.IsHost == true;
            string title = Title(current, host);
            bool settings = current == Page.WorldSettings;
            bool cutscenes = current == Page.Cutscenes;
            bool compactSettings = settings && GameUi.Layer.rect.width < 485f;
            bool serverPage = current == Page.Server || current == Page.ServerPlayers || current == Page.Kick ||
                current == Page.ServerStop || current == Page.ServerItems || current == Page.ServerStory || current == Page.RecoverGate ||
                current == Page.RecoverQuest || current == Page.StoryMarkers || current == Page.ZombiePoints;
            float maxWidth = current == Page.Contributions ? 440f : serverPage ? 420f : current == Page.Messages || current == Page.Recovery ? 410f :
                current == Page.Root ? 250f : 300f;
            bool began = settings
                ? panel.BeginCentered(title, compactSettings ? 0.9f : CoopMenu.MenuWidthFraction,
                    CoopMenu.MenuHeaderHeight + (compactSettings ? 32f : 0f), stackHeader: compactSettings)
                : cutscenes ? panel.BeginCentered(title, CoopMenu.MenuWidthFraction, 0f)
                : panel.Begin(title, Vector2.zero, Mathf.Min(maxWidth, GameUi.Layer.rect.width - 24f));
            if (!began) return;

            if (!settings && !cutscenes)
            {
                RectTransform window = panel.Window;
                window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
                window.pivot = new Vector2(0.5f, 0.5f);
                window.anchoredPosition = Vector2.zero;
            }
            RefreshLabel();

            bool back = false;
            switch (current)
            {
                case Page.Root:
                    DrawRoot(host);
                    break;
                case Page.Messages:
                    DrawMessages();
                    break;
                case Page.Party:
                    DrawParty(network);
                    break;
                case Page.Crew:
                    if (panel.Button(L.T("Contributions"))) OpenPage(Page.Contributions);
                    CoopCrewActivities.Draw(panel);
                    break;
                case Page.Contributions:
                    CoopContributionStats.Draw(panel);
                    break;
                case Page.World:
                    DrawWorld();
                    break;
                case Page.WorldSettings:
                    back = DrawWorldSettings(compactSettings);
                    break;
                case Page.Server:
                    back = DrawServer();
                    break;
                case Page.ServerPlayers:
                    DrawServerPlayers(network);
                    break;
                case Page.ServerItems:
                    CoopOperatorItemsMenu.Draw(panel);
                    break;
                case Page.ZombiePoints:
                    CoopZombiePointsMenu.Draw(panel);
                    break;
                case Page.ServerStory:
                    DrawServerStory();
                    break;
                case Page.RecoverGate:
                    panel.Label(L.T("Advance the town gate quest to the crossroads after the first battle? This changes the shared story."));
                    if (panel.Button(L.T("Advance town gate quest"), enabled: StoryActionsReady()) && CoopServerOperators.RecoverGate())
                        OpenPage(Page.ServerStory);
                    break;
                case Page.RecoverQuest:
                    if (CoopQuestRecoveryMenu.Draw(panel, StoryActionsReady())) OpenPage(Page.ServerStory);
                    break;
                case Page.StoryMarkers:
                    panel.Label(L.T("Hide magnifying glasses tied to completed quests for everyone. Active and unrecognized markers stay visible."));
                    bool canCheck = host ? !CoopSceneShare.StoryOwnsScreen && !CoopSleepSync.Resting : StoryActionsReady();
                    if (panel.Button(L.T("Check quest markers"), enabled: canCheck && CoopStoryMarkers.Available))
                    {
                        if (host) CoopStoryMarkers.CheckOnServer(network);
                        else CoopServerOperators.CheckMarkers();
                    }
                    string report = host ? CoopStoryMarkers.CheckReport : CoopServerOperators.MarkerFeedback;
                    if (report != null) panel.Label(report);
                    break;
                case Page.ServerStop:
                    back = DrawServerStop();
                    break;
                case Page.Kick:
                    back = DrawKick();
                    break;
                case Page.SaveQuit:
                    panel.Label(L.T("Save the world and return to the main menu? Everyone will disconnect."));
                    if (panel.Button(L.T("Save and quit")))
                    {
                        if (CoopSaveBootstrap.SaveHostWorld(quit: true)) open = false;
                        else OpenPage(Page.World);
                    }
                    break;
                case Page.Appearance:
                    DrawAppearance();
                    break;
                case Page.Cutscenes:
                    CoopScenePreferences.Draw(cutsceneUi);
                    break;
                case Page.Help:
                    DrawHelp(host);
                    break;
                case Page.ControlHelp:
                    CoopControlHelp.DrawMenu(panel);
                    break;
                case Page.Recovery:
                    if (host) CoopRecovery.Draw(panel);
                    break;
                case Page.Tests:
                    CoopTestTools.Draw(panel, out bool closeForTest, out back);
                    if (closeForTest) open = false;
                    break;
            }

            // World Settings, the administrator forms, and the test tools supply their own navigation.
            if (current != Page.Root && !settings && current != Page.Tests &&
                current != Page.Server && current != Page.Kick && current != Page.ServerStop)
                back = panel.Button(L.T("Back"));
            panel.End();
            bool controllerBack = panel.BackPressed();
            if (panel.CloseClicked() || !open || current == Page.Root && controllerBack)
            {
                open = false;
                panel.Hide();
                OpenPage(Page.Root);
            }
            else if (back || controllerBack && (!settings || !CoopWorldSettingsMenu.CloseStackLimits(worldSettingsUi)))
            {
                if (current == Page.ServerItems && CoopOperatorItemsMenu.Back()) panel.ResetNavigation();
                else if (current == Page.ZombiePoints && CoopZombiePointsMenu.Back()) panel.ResetNavigation();
                else if (current != Page.Contributions || !CoopContributionStats.CloseDetail()) OpenPage(ParentPage(current));
            }
        }

        private static void DrawRoot(bool host)
        {
            if (CoopPartyCombat.HasInvitation)
            {
                if (panel.Button(L.T("Join battle")))
                {
                    CoopPartyCombat.RespondToInvitation(true);
                    open = false;
                }
                if (panel.Button(L.T("Stay here"))) CoopPartyCombat.RespondToInvitation(false);
            }
            if (CoopSceneShare.CanWatchLate(out string sceneOf) && panel.Button(L.F("Watch {0}'s scene", sceneOf)))
            {
                open = false;
                CoopSceneShare.WatchLate();
            }
            if (CoopChat.Enabled && panel.Button(L.T("Messages"))) OpenPage(Page.Messages);
            if (panel.Button(L.T("Party"))) OpenPage(Page.Party);
            if (CoopCrewActivities.Available && panel.Button(L.T("Crew"))) OpenPage(Page.Crew);
            if (host)
            {
                if (panel.Button(L.T("World"))) OpenPage(Page.World);
            }
            else if (!CoopServerOperators.IsOperator && panel.Button(L.T("World rules")))
                OpenPage(Page.WorldSettings);
            if (!host && CoopSession.IsServerAvatar(NetworkManager.ServerClientId) && CoopServerOperators.Available &&
                panel.Button(L.T("Server administration"))) OpenPage(Page.Server);
            if (panel.Button(L.T("Appearance & HUD"))) OpenPage(Page.Appearance);
            if (CoopSceneShare.Enabled && panel.Button(L.T("Cutscenes"))) OpenPage(Page.Cutscenes);
            if (panel.Button(L.T("Help & Recovery"))) OpenPage(Page.Help);
            if (panel.Button(L.T("Close"))) open = false;

            panel.Space(6f);
            panel.Label(CoopSaveBootstrap.LastSaveText(), GameUi.TextKind.Hint);
            panel.Label(L.F("Version {0}", Plugin.Version), GameUi.TextKind.Hint);
        }

        private static void DrawParty(NetworkManager network)
        {
            if (CoopSteamLobby.CanInvite && panel.Button(L.T("Invite friends")))
                CoopSteamLobby.OpenInviteDialog("Pause > Co-op > Party");
            if (network == null) return;

            if (CoopPartyRules.LeaderOnly)
                panel.Label(L.F("Story leader · {0}", CoopSession.NameFor(CoopPartyRules.StoryLeader)), GameUi.TextKind.Emphasis);
            bool otherPlayers = false;
            foreach (ulong player in CoopSession.PlayingIds)
            {
                if (player == network.LocalClientId) continue;
                otherPlayers = true;
                string playerName = CoopSession.NameFor(player);
                if (panel.Button(L.F("Go to {0}", playerName)))
                {
                    open = false;
                    CoopPartyTools.TeleportTo(player);
                }
                if (network.IsHost && panel.Button(L.F("Bring {0} here", playerName)))
                {
                    open = false;
                    CoopPartyTools.Bring(player);
                }
            }
            if (!otherPlayers) panel.Label(L.T("No other players are connected."), GameUi.TextKind.Hint);
        }

        private static bool DrawServer()
        {
            bool compact = GameUi.Layer.rect.height < 300f;
            if (CoopServerOperators.IsOperator)
            {
                var status = CoopServerOperators.SaveStatus;
                panel.Label(L.T("Operator access active"), GameUi.TextKind.Emphasis);
                panel.Label(L.F("Players online ({0})", CoopSession.PlayingIds.Length), GameUi.TextKind.Body);
                panel.Label(CoopSaveBootstrap.LastSaveText(), GameUi.TextKind.Body);
                panel.Space(6f);
                bool stopping = CoopServerOperators.StopStatus == CoopServerOperators.RequestStatus.Queued;
                bool canSave = !CoopServerOperators.RequestInFlight && status != CoopServerOperators.RequestStatus.Queued && !stopping;
                if (CoopServerOperators.CanSave &&
                    panel.Button(L.T("Save world"), selected: canSave, enabled: canSave)) CoopServerOperators.Save();
                if (compact) panel.BeginRow();
                if (panel.Button(CoopServerOperators.CanEditWorld ? L.T("World settings") : L.T("World rules")))
                    OpenPage(Page.WorldSettings);
                if (CoopServerOperators.CanManagePlayers && panel.Button(L.T("Manage players"))) OpenPage(Page.ServerPlayers);
                if (compact) panel.EndRow();
                if (CoopServerOperators.CanGiveItems && panel.Button(L.T("Give items"))) OpenPage(Page.ServerItems);
                if (CoopServerOperators.CanGrantZombiePoints && panel.Button(L.T("Grant zombie points"))) OpenPage(Page.ZombiePoints);
                if (CoopServerOperators.CanRecoverStory && panel.Button(L.T("Story recovery"))) OpenPage(Page.ServerStory);
                if (CoopServerOperators.CanStop)
                {
                    if (panel.Button(L.T("Save and stop server"), enabled: !stopping)) OpenPage(Page.ServerStop);
                }
                string feedback = stopping ? L.T("Saving before shutdown…") : CoopServerOperators.CanSave
                    ? RequestFeedback(status, pairing: false) : null;
                if (feedback != null) panel.Label(feedback, GameUi.TextKind.Body);
                return panel.Button(L.T("Back"));
            }

            panel.Label(L.T("Enter the one-time pairing code from the server owner."), GameUi.TextKind.Body);
            panel.Space(6f);
            panel.Label(L.T("Pairing code"), GameUi.TextKind.Emphasis);
            string updated = panel.Input(pairingDraft, 48, password: true);
            if (updated != pairingDraft) pairingFormatError = false;
            pairingDraft = updated;
            string pairingFeedback = pairingFormatError ? L.T("Enter the 32-character code.") :
                RequestFeedback(CoopServerOperators.PairStatus, pairing: true);
            if (pairingFeedback != null) panel.Label(pairingFeedback, GameUi.TextKind.Body);
            bool canPair = !CoopServerOperators.RequestInFlight;
            panel.BeginRow();
            if (panel.Button(L.T("Pair as operator"), selected: canPair) && canPair)
            {
                string code = pairingDraft.Trim().ToLowerInvariant();
                pairingFormatError = !CoopServerOperators.IsPairingCode(code);
                if (!pairingFormatError && CoopServerOperators.Pair(code))
                    pairingDraft = string.Empty;
            }
            bool back = panel.Button(L.T("Back"));
            panel.EndRow();
            return back;
        }

        private static bool StoryActionsReady() => CoopServerOperators.CanRecoverStory &&
            !CoopQuestRecovery.Pending && !CoopServerOperators.RequestInFlight && CoopServerOperators.StopStatus != CoopServerOperators.RequestStatus.Queued;

        private static void DrawServerStory()
        {
            if (!CoopServerOperators.CanRecoverStory)
            {
                panel.Label(L.T("Story recovery permission is required."));
                return;
            }
            bool ready = StoryActionsReady();
            bool localHost = CoopServerOperators.CanUseHostTools;
            if (!localHost && panel.Button(L.T("Continue server dialogue"), enabled: ready)) CoopServerOperators.ContinueScene();
            if (panel.Button(L.T("Advance quest step"), enabled: ready)) OpenPage(Page.RecoverQuest);
            if (!localHost && panel.Button(L.T("Recover town gate"), enabled: ready)) OpenPage(Page.RecoverGate);
            if (panel.Button(L.T("Regroup at scene end"), enabled: ready) && CoopServerOperators.RegroupParty() && localHost)
                open = false;
            if (!localHost && panel.Button(L.T("Quest markers"), enabled: ready)) OpenPage(Page.StoryMarkers);
            string feedback = CoopServerOperators.StoryFeedback;
            if (feedback != null) panel.Label(feedback);
        }

        private static bool DrawServerStop()
        {
            var status = CoopServerOperators.StopStatus;
            if (status == CoopServerOperators.RequestStatus.Queued)
            {
                panel.Label(L.T("Saving before shutdown…"), GameUi.TextKind.Emphasis);
                return panel.Button(L.T("Back"));
            }
            if (!CoopServerOperators.CanStop)
                return panel.Button(L.T("Back"));
            panel.Label(L.T("Save the world and stop the server? Everyone will disconnect."), GameUi.TextKind.Body);
            string feedback = RequestFeedback(status, pairing: false);
            if (feedback != null) panel.Label(feedback, GameUi.TextKind.Body);
            panel.BeginRow();
            bool cancel = panel.Button(L.T("Cancel"));
            if (panel.Button(L.T("Stop server"), enabled: !CoopServerOperators.RequestInFlight))
                CoopServerOperators.Stop();
            panel.EndRow();
            return cancel;
        }

        private static string RequestFeedback(CoopServerOperators.RequestStatus status, bool pairing)
        {
            switch (status)
            {
                case CoopServerOperators.RequestStatus.Sending: return L.T("Waiting for the server…");
                case CoopServerOperators.RequestStatus.Queued: return L.T("Server save queued.");
                case CoopServerOperators.RequestStatus.Declined: return pairing
                    ? L.T("Invalid or expired code. Ask the server owner for a new one.")
                    : L.T("The server declined the request.");
                case CoopServerOperators.RequestStatus.TimedOut: return L.T("The server didn’t reply. Try again.");
                default: return null;
            }
        }

        private static void DrawServerPlayers(NetworkManager network)
        {
            if (!CoopServerOperators.CanManagePlayers || network == null)
            {
                panel.Label(L.T("Server operator access removed."), GameUi.TextKind.Body);
                return;
            }
            bool others = false;
            bool singleLeader = CoopPartyRules.LeaderOnly;
            ulong leader = CoopPartyRules.StoryLeader;
            if (singleLeader)
                panel.Label(L.F("Story leader · {0}", CoopSession.NameFor(leader)), GameUi.TextKind.Emphasis);
            foreach (ulong player in CoopSession.PlayingIds)
            {
                string name = CoopSession.NameFor(player);
                if (singleLeader && player != leader &&
                    panel.Button(L.F("Make {0} story leader", name), enabled: !CoopServerOperators.RequestInFlight))
                    CoopServerOperators.AssignStoryLeader(player);
                if (player == network.LocalClientId) continue;
                others = true;
                if (panel.Button(L.F("Remove {0}", name)))
                {
                    kickTarget = player;
                    OpenPage(Page.Kick);
                }
            }
            if (!others) panel.Label(L.T("No other players are connected."), GameUi.TextKind.Body);
        }

        private static bool DrawKick()
        {
            if (!CoopServerOperators.CanManagePlayers || !kickTarget.HasValue ||
                Array.IndexOf(CoopSession.PlayingIds, kickTarget.Value) < 0)
            {
                panel.Label(L.T("This player is no longer available."), GameUi.TextKind.Body);
                return panel.Button(L.T("Back"));
            }
            ulong target = kickTarget.Value;
            panel.Label(L.F("Disconnect {0} from the server?", CoopSession.NameFor(target)), GameUi.TextKind.Emphasis);
            panel.Label(L.T("They can rejoin the server."), GameUi.TextKind.Body);
            panel.Space(6f);
            panel.BeginRow();
            bool cancel = panel.Button(L.T("Cancel"));
            bool canRemove = !CoopServerOperators.RequestInFlight;
            if (panel.Button(L.T("Remove player"), selected: canRemove) && canRemove && CoopServerOperators.Kick(target))
                OpenPage(Page.ServerPlayers);
            panel.EndRow();
            return cancel;
        }

        private static void DrawWorld()
        {
            if (panel.Button(L.T("Save world"))) CoopSaveBootstrap.SaveHostWorld();
            if (panel.Button(L.T("Save and quit"))) OpenPage(Page.SaveQuit);
            if (panel.Button(L.T("World settings"))) OpenPage(Page.WorldSettings);
            if (CoopStoryMarkers.Available && panel.Button(L.T("Check quest markers"))) OpenPage(Page.StoryMarkers);
            if (CoopServerOperators.CanUseHostTools)
            {
                if (panel.Button(L.T("Give items"))) OpenPage(Page.ServerItems);
                if (CoopServerOperators.CanGrantZombiePoints && panel.Button(L.T("Grant zombie points"))) OpenPage(Page.ZombiePoints);
                if (panel.Button(L.T("Story recovery"))) OpenPage(Page.ServerStory);
            }
        }

        private static bool DrawWorldSettings(bool compact)
        {
            if (worldSettingsUi == null) worldSettingsUi = CoopMenu.ForPanel(panel);
            panel.BeginHeader();
            bool back = CoopWorldSettingsMenu.DrawTabs(worldSettingsUi, compact);
            panel.EndHeader();
            CoopWorldSettingsMenu.Draw(worldSettingsUi, lobby: false,
                readOnly: !CoopWorldSettings.Hosting && !CoopServerOperators.CanEditWorld);
            return back;
        }

        private static void DrawAppearance()
        {
            if (panel.Button(L.T("Change your look")))
            {
                open = false;
                CoopAppearanceSync.OpenCustomizationWindow();
            }
            if (panel.Button(CoopHud.ShowNameTags ? L.T("Hide name tags") : L.T("Show name tags")))
                CoopHud.ShowNameTags = !CoopHud.ShowNameTags;
            if (panel.Button(CoopHud.ShowStatus ? L.T("Hide the status") : L.T("Show the status")))
                CoopHud.ShowStatus = !CoopHud.ShowStatus;
        }

        private static void DrawHelp(bool host)
        {
            panel.BeginRow();
            panel.Label(L.T("Control help"), fixedWidth: 200f);
            if (panel.Button(CoopControlHelp.Enabled ? L.T("On") : L.T("Off")))
                CoopControlHelp.Enabled = !CoopControlHelp.Enabled;
            panel.EndRow();
            if (CoopControlHelp.Enabled && panel.Button(L.T("Open Control Help"))) OpenPage(Page.ControlHelp);
            if (panel.Button(L.T("Unstuck: return home")))
            {
                open = false;
                CoopPartyTools.Unstuck();
            }
            if (panel.Button(L.T("Export diagnostics"))) CoopRecovery.Export();
            CoopRecovery.DrawExportResult(panel);
            if (host && panel.Button(L.T("Host recovery"))) OpenPage(Page.Recovery);
            if (CoopTestTools.Enabled && panel.Button("Test tools"))
            {
                CoopTestTools.Reset();
                OpenPage(Page.Tests);
            }
        }

        private static void DrawMessages()
        {
            bool canSend = CoopChat.CanSend;
            bool sent = false;
            if (!canSend) panel.Label(L.T("Connect another player to send messages."), GameUi.TextKind.Hint);
            panel.Label(L.T("Quick messages"), GameUi.TextKind.Emphasis);
            for (int i = 0; i < CoopChat.QuickLines.Length; i++)
            {
                if (panel.Button(L.T(CoopChat.QuickLines[i]), selected: canSend)) sent = CoopChat.SendQuick(i);
            }
            panel.Space(4f);
            panel.BeginRow((panel.Window.rect.width - 38f) * 2f);
            panel.Label(L.T("Say:"), fixedWidth: 90f);
            messageDraft = panel.Input(messageDraft, CoopChat.MaxLength);
            if (panel.Button(L.T("Send"), selected: canSend && !string.IsNullOrWhiteSpace(messageDraft)))
                sent = CoopChat.SendText(messageDraft);
            panel.EndRow();
            if (sent) open = false;
        }

        // ---------------------------------------------------------------- tests

        internal static string Describe()
        {
            return "entry=" + (entry == null ? "none" : entry.activeSelf + ":" + entry.GetComponentInChildren<TextMeshProUGUI>(true)?.text) +
                   " open=" + open + " panel=" + (panel.IsBuilt && panel.Window.gameObject.activeSelf ? panel.Describe() : "hidden") +
                   " pad=" + panel.DescribePad();
        }

        /// <summary>Tests: "click" the pause menu's Co-op entry, or "choose" an entry of the co-op window.</summary>
        internal static string ClickForTest(string what, string text)
        {
            if (what == "click")
            {
                entryClicked = true;
                return "entry clicked";
            }
            Button button = panel.FindButton(L.T(text));
            if (button == null)
            {
                return "no " + text;
            }
            GameUi.ClickForTest(button);
            return "chose " + text;
        }

        internal static string OpenPauseForTest()
        {
            if (pauseWindow == null)
            {
                return "no pause window";
            }
            (pauseWindow as UIGamePauseWindow)?.Open(null);
            return "pause opened";
        }
    }
}

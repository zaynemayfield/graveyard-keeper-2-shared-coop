using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using BepInEx.Configuration;
using BepInEx.Logging;
using LazyBearTechnology;
using UnityEngine;
using UnityEngine.UI;

namespace GK2Coop
{
    /// <summary>
    /// The co-op setup panel on the main menu, so nobody has to edit a config file to play
    /// together. Drawn with the game's own window, buttons and fonts (<see cref="GameUi"/>), from a
    /// "Co-op" button added to the main menu's list; IMGUI remains as the fallback when the game's
    /// parts cannot be found, so a changed game never leaves the player without the menu.
    ///
    /// Hosting starts a world through the game's own new-game or saved-game flow. Network startup
    /// waits for that world to become ready.
    ///
    /// Choices are written straight to the plugin's config, so they persist to the next session
    /// and remain editable by hand for anyone who prefers that.
    /// </summary>
    internal static class CoopMenu
    {
        /// <summary>What a page draws with: the game's own widgets, or IMGUI as a fallback.</summary>
        internal interface IMenuUi
        {
            /// <summary>True when the window has its own close cross, so pages need no Close button.</summary>
            bool HasOwnClose { get; }
            float ContentWidth { get; }
            void Label(string text, GameUi.TextKind kind = GameUi.TextKind.Body, float width = 0f);
            bool Button(string text, float width = 0f, bool selected = true, bool enabled = true);
            string Input(string value, int characterLimit, float width = 0f);
            void Space(float pixels);
            void BeginRow(float width = 0f);
            void EndRow();
            void ScrollToTop();
        }

        private sealed class ImguiUi : IMenuUi
        {
            public bool HasOwnClose => false;
            public float ContentWidth { get; set; }

            public void Label(string text, GameUi.TextKind kind = GameUi.TextKind.Body, float width = 0f)
            {
                GUIStyle style = kind == GameUi.TextKind.Hint ? hintStyle : kind == GameUi.TextKind.Notice ? noticeStyle :
                    kind == GameUi.TextKind.Emphasis ? emphasisStyle : bodyStyle;
                text = L.T(text);
                if (width > 0f) GUILayout.Label(text, style, GUILayout.Width(width + 10f));
                else GUILayout.Label(text, style);
            }

            public bool Button(string text, float width = 0f, bool selected = true, bool enabled = true)
            {
                text = L.T(text);
                bool wasEnabled = GUI.enabled;
                GUI.enabled = wasEnabled && enabled;
                try
                {
                    return GUILayout.Toggle(selected, text, "Button", width > 0f
                        ? GUILayout.Width(width + 4f) : GUILayout.Height(30f)) != selected;
                }
                finally { GUI.enabled = wasEnabled; }
            }

            public string Input(string value, int characterLimit, float width = 0f)
            {
                return width > 0f
                    ? GUILayout.TextField(value ?? string.Empty, characterLimit, GUILayout.Width(width))
                    : GUILayout.TextField(value ?? string.Empty, characterLimit);
            }
            public void Space(float pixels) { GUILayout.Space(pixels); }
            public void BeginRow(float width = 0f)
            {
                if (width > 0f) GUILayout.BeginHorizontal(GUILayout.Width(width));
                else GUILayout.BeginHorizontal();
            }
            public void EndRow() { GUILayout.EndHorizontal(); }
            public void ScrollToTop() { scroll = Vector2.zero; }
        }

        private sealed class GameStyleUi : IMenuUi
        {
            internal GameUiPanel Panel;
            public bool HasOwnClose => true;
            public float ContentWidth => Panel.Window.rect.width * 2f - 68f;
            public void Label(string text, GameUi.TextKind kind = GameUi.TextKind.Body, float width = 0f) { Panel.Label(L.T(text), kind, width); }
            public bool Button(string text, float width = 0f, bool selected = true, bool enabled = true) =>
                Panel.Button(L.T(text), width, selected, enabled: enabled);
            public string Input(string value, int characterLimit, float width = 0f) { return Panel.Input(value, characterLimit, width); }
            // Page spacing is written in 1080p pixels; the game's UI units are twice that size.
            public void Space(float pixels) { Panel.Space(pixels * 0.5f); }
            public void BeginRow(float width = 0f) { Panel.BeginRow(width); }
            public void EndRow() { Panel.EndRow(); }
            public void ScrollToTop() { Panel.ScrollToTop(); }
        }

        internal static IMenuUi ForPanel(GameUiPanel panel) => new GameStyleUi { Panel = panel };

        private static readonly ImguiUi imgui = new ImguiUi();
        private static readonly GameStyleUi gameUi = new GameStyleUi { Panel = new GameUiPanel("GK2Coop.Menu") { PadNavigation = true } };
        private static readonly GameUiPanel noticePanel = new GameUiPanel("GK2Coop.MenuNotice") { PadNavigation = true };

        /// <summary>Tests: what the controller has focused in the co-op window.</summary>
        internal static string DescribePadForTest()
        {
            return gameUi.Panel.DescribePad() + " owned=" + GameUiPanel.PadOwned;
        }
        private static bool usingGameUi;
        private static Image menuShade;
        private static GameObject entryButton;
        private static UnityEngine.UI.Button entryClick;
        private static TMPro.TextMeshProUGUI entryLabel;
        private static string entryLanguage;
        private static bool entryClicked;
        private static bool reportedGameUi;
        private static string dismissedNotice;
        private static Page shownPage = Page.Closed;

        /// <summary>
        /// From the plugin's Update: the menu in the game's own style — a "Co-op" button in the
        /// main menu's own list, and the co-op window framed like the game's dialogs. When the
        /// game's parts cannot be found the IMGUI panel in <see cref="Draw"/> takes over.
        /// </summary>
        internal static void Tick(Func<bool> onMainMenu)
        {
            if (!Enabled || startupMode == null)
            {
                return;
            }
            bool atMainMenu = onMainMenu();
            if (HostRequested)
            {
                // A launch abandoned before the world is ready should not host the next game.
                if (!atMainMenu) hostLaunchLeftMenu = true;
                else if (hostLaunchLeftMenu) HostRequested = false;
            }
            usingGameUi = GameUi.Ready;
            if (!usingGameUi)
            {
                HideMenuShade();
                return;
            }
            if (!reportedGameUi)
            {
                reportedGameUi = true;
                log.LogInfo("Co-op menu drawn in the game's own style.");
            }
            if (!atMainMenu)
            {
                page = Page.Closed;
                gameUi.Panel.Hide();
                HideMenuShade();
                noticePanel.Hide();
                return;
            }
            bool entryShown = EnsureEntryButton();
            if (entryLabel != null)
            {
                string wanted = CurrentModeLabel();
                if (entryLabel.text != wanted) entryLabel.text = wanted;
                // Japanese, Chinese and Korean need other fonts. The game's text styles pick them per
                // language; reapply the button's styles when the language changes, and if the font
                // still lacks a character, use a loaded font that has them all.
                string language = L.Language;
                if (language != entryLanguage)
                {
                    entryLanguage = language;
                    GameUi.RefreshTextTransitions(entryClick);
                }
                GameUi.EnsureGlyphs(entryLabel);
            }
            if (entryClicked)
            {
                entryClicked = false;
                if (page == Page.Closed) OpenChooser();
                else page = Page.Closed;
            }

            if (page == Page.Closed)
            {
                gameUi.Panel.Hide();
                HideMenuShade();
                string notice = CoopWorkshopUpdater.Notice;
                bool noticeWanted = !string.IsNullOrEmpty(notice) && notice != dismissedNotice;
                if (!entryShown || noticeWanted)
                {
                    // Without the main menu's list (a changed menu), this small window opens it.
                    if (noticePanel.Begin(L.T("Co-op"), new Vector2(12f, 32f), 220f))
                    {
                        if (noticeWanted) noticePanel.Label(notice, GameUi.TextKind.Notice);
                        if (!entryShown && noticePanel.Button(CurrentModeLabel()))
                        {
                            OpenChooser();
                        }
                        noticePanel.End();
                        if (noticePanel.CloseClicked()) dismissedNotice = notice;
                    }
                }
                else
                {
                    noticePanel.Hide();
                }
                return;
            }

            noticePanel.Hide();
            if (!gameUi.Panel.BeginCentered(MenuHeading(page), MenuWidthFraction, MenuHeaderHeight))
            {
                return;
            }
            ShowMenuShade(gameUi.Panel.Window);
            gameUi.Panel.BeginHeader();
            DrawMenuTabs(gameUi, page);
            gameUi.Panel.EndHeader();
            if (page != shownPage)
            {
                shownPage = page;
                gameUi.Panel.ScrollToTop();
            }
            DrawPage(gameUi, page);
            gameUi.Panel.SetTitle(MenuHeading(page));
            gameUi.Panel.End();
            if (gameUi.Panel.CloseClicked())
            {
                page = Page.Closed;
                gameUi.Panel.Hide();
                HideMenuShade();
                return;
            }
            if (gameUi.Panel.BackPressed() && (page != Page.WorldSettings || !CoopWorldSettingsMenu.CloseStackLimits(gameUi)))
            {
                if (page == Page.Dedicated && CoopDedicatedServerMenu.Back(gameUi)) return;
                // B on a controller: a section back to the start, the start closes the window.
                page = page == Page.WorldSettings || page == Page.HostSaves || page == Page.HostResult ? Page.Host :
                    page == Page.Root ? Page.Closed : Page.Root;
            }
        }

        private static void OpenChooser()
        {
            page = Page.Root;
            confirmation = string.Empty;
            localAddresses = null;
            showAddressHosting = !Steam || !CoopSteamTransportSwitch.UseSteam;
        }

        private static void ShowMenuShade(RectTransform window)
        {
            if (menuShade != null && menuShade.gameObject.activeSelf) return;
            if (menuShade == null)
            {
                // Block the main-menu controls visible around the centered window.
                RectTransform shade = GameUi.NewRect(window.parent, "GK2Coop.MenuShade");
                GameUi.Stretch(shade, 0f, 0f, 0f, 0f);
                menuShade = shade.gameObject.AddComponent<Image>();
                menuShade.color = new Color(0f, 0f, 0f, 0.4f);
            }
            menuShade.gameObject.SetActive(true);
            menuShade.transform.SetAsLastSibling();
            window.SetAsLastSibling();
        }

        private static void HideMenuShade()
        {
            if (menuShade != null && menuShade.gameObject.activeSelf) menuShade.gameObject.SetActive(false);
        }

        /// <summary>
        /// A copy of the main menu's own "Load" button, placed under it, that opens the co-op
        /// window. The copy loses the original's click handlers and any translation component, so
        /// it keeps the text given here.
        /// </summary>
        private static bool EnsureEntryButton()
        {
            if (entryButton != null)
            {
                return true;
            }
            try
            {
                Type menuType = Plugin.FindGameType("UIMainMenuWindow");
                Component menu = null;
                foreach (UnityEngine.Object found in Resources.FindObjectsOfTypeAll(menuType))
                {
                    var component = found as Component;
                    if (component != null && component.gameObject.scene.IsValid())
                    {
                        menu = component;
                        break;
                    }
                }
                var load = menu == null ? null : menuType.GetField("loadGameButton", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(menu) as Component;
                if (load == null)
                {
                    return false;
                }
                entryButton = UnityEngine.Object.Instantiate(load.gameObject, load.transform.parent, false);
                entryButton.name = "GK2CoopButton";
                entryButton.transform.SetSiblingIndex(load.transform.GetSiblingIndex() + 1);
                foreach (MonoBehaviour behaviour in entryButton.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    string typeName = behaviour == null ? string.Empty : behaviour.GetType().Name;
                    if (typeName.IndexOf("Locali", StringComparison.OrdinalIgnoreCase) >= 0 || typeName.IndexOf("Translat", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        UnityEngine.Object.DestroyImmediate(behaviour);
                    }
                }
                entryClick = entryButton.GetComponent<UnityEngine.UI.Button>();
                entryClick.onClick = new UnityEngine.UI.Button.ButtonClickedEvent();
                entryClick.onClick.AddListener(() => entryClicked = true);
                // A controller's A reaches the button through its navigation item, which the copy
                // has but which is wired only for the original (as UIMainMenuWindow.Init does).
                (entryClick as LazyBearTechnology.LazyButton)?.SetCallbacksIntoGamepadNavigationItem();
                entryLabel = entryButton.GetComponentInChildren<TMPro.TextMeshProUGUI>(true);
                if (entryLabel != null)
                {
                    entryLabel.text = CurrentModeLabel();
                }
                GameUi.RefreshTextTransitions(entryClick);
                log.LogInfo("Co-op button added to the main menu under " + load.name + ".");
                return true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not add the Co-op button to the main menu: " + ex.Message);
                entryButton = null;
                return false;
            }
        }

        /// <summary>Tests: open a page, describe the window, or press a button in it.</summary>
        internal static string TestUi(string action, string argument)
        {
            switch (action)
            {
                case "open":
                    page = (Page)Enum.Parse(typeof(Page), argument, true);
                    return "page=" + page;
                case "click":
                    if (argument == "entry")
                    {
                        if (entryClick == null) return "no entry button";
                        GameUi.ClickForTest(entryClick);
                        return "clicked entry";
                    }
                    UnityEngine.UI.Button button = gameUi.Panel.FindButton(L.T(argument));
                    if (button == null) return "no button '" + argument + "'";
                    GameUi.ClickForTest(button);
                    return "clicked " + argument;
                default:
                    return "gameUi=" + usingGameUi + " page=" + page +
                           " entry=" + (entryButton == null ? "none" : entryButton.activeInHierarchy + ":" + (entryLabel == null ? "?" : entryLabel.text)) +
                           " window=" + (gameUi.Panel.IsBuilt && gameUi.Panel.Window.gameObject.activeSelf ? gameUi.Panel.Describe() : "hidden");
            }
        }


        private enum Page
        {
            Closed,
            Root,
            Host,
            HostSaves,
            HostResult,
            WorldSettings,
            Join,
            Dedicated,
            Cutscenes
        }

        internal const float MenuWidthFraction = 0.75f;
        internal const float MenuHeaderHeight = 36f;
        private const float NoticeWidth = 430f;
        private const float FormRowWidth = 360f;
        private const float FormLabelWidth = 140f;

        private static ManualLogSource log;
        private static ConfigEntry<string> startupMode;
        private static ConfigEntry<string> address;
        private static ConfigEntry<int> port;
        private static ConfigEntry<string> playerName;
        private static Action armStartupAction;

        private static Page page = Page.Closed;
        private static string addressField = string.Empty;
        private static string portField = string.Empty;
        private static string nameField = string.Empty;
        private static string confirmation = string.Empty;
        private static List<(string Network, string Address)> localAddresses;
        private static Vector2 scroll;
        private static bool reportedFirstDraw;

        private static GUIStyle panelStyle;
        private static GUIStyle titleStyle;
        private static GUIStyle bodyStyle;
        private static GUIStyle emphasisStyle;
        private static GUIStyle hintStyle;
        private static GUIStyle noticeStyle;
        private static bool followBootstrap;

        // Below the game's own top-left menu icons, which the button used to sit underneath.
        private const float PanelLeft = 24f;
        private const float PanelTop = 64f;
        private static Texture2D panelBackground;

        internal static bool Enabled { get; set; }

        /// <summary>[Network] Transport and MaxPlayers, set by the plugin.</summary>
        internal static ConfigEntry<string> TransportSetting { get; set; }
        internal static ConfigEntry<int> MaxPlayersSetting { get; set; }
        internal static ConfigEntry<bool> SkipTutorialSetting { get; set; }
        internal static ConfigEntry<string> ListenAddressSetting { get; set; }
        internal static ConfigEntry<string> LastHostedSlot { get; set; }
        internal static bool HostRequested { get; set; }
        private static bool hostLaunchLeftMenu;
        private static List<SaveSlotData> hostSaves;

        /// <summary>Network.NightPasses: "Everyone" or "Host" (<see cref="CoopSleepSync.HostNightRule"/>).</summary>
        internal static ConfigEntry<string> NightSetting { get; set; }

        private static void DrawNightSetting(IMenuUi ui)
        {
            if (NightSetting == null)
            {
                return;
            }
            bool hostSleep = string.Equals(NightSetting.Value, "Host", StringComparison.OrdinalIgnoreCase);
            ui.Space(6f);
            ui.Label("Shared rest starts when", GameUi.TextKind.Body);
            ui.BeginRow();
            if (ui.Button("Everyone Sleeps", 180f, !hostSleep) && hostSleep)
            {
                NightSetting.Value = "Everyone";
                hostSleep = false;
            }
            if (ui.Button("Leader Sleeps", 180f, hostSleep) && !hostSleep)
            {
                NightSetting.Value = "Host";
                hostSleep = true;
            }
            ui.EndRow();
            // The default says itself; the other choice needs a word on what the others see.
            if (hostSleep)
            {
                ui.Label("Your sleep puts everyone to bed until energy is full.", GameUi.TextKind.Hint);
            }
        }

        private static List<KeyValuePair<string, Steamworks.CSteamID>> friendsHosting = new List<KeyValuePair<string, Steamworks.CSteamID>>();
        private static float nextFriendsRefresh;

        private static void UseTransport(string mode)
        {
            if (TransportSetting != null)
            {
                TransportSetting.Value = mode;
            }
            CoopSteamTransportSwitch.UseSteam = mode == "Steam";
        }

        internal static void Init(ManualLogSource source, ConfigEntry<string> mode, ConfigEntry<string> hostAddress,
            ConfigEntry<int> hostPort, ConfigEntry<string> name, Action armStartup)
        {
            log = source;
            startupMode = mode;
            address = hostAddress;
            port = hostPort;
            playerName = name;
            armStartupAction = armStartup;
            addressField = hostAddress.Value;
            portField = hostPort.Value.ToString();
            nameField = name.Value;
        }

        /// <summary>
        /// Drawn only on the main menu. In game the status panel and toasts carry the session, and
        /// a setup form there would only invite changing settings that are already in use.
        /// </summary>
        internal static void Draw(bool onMainMenu)
        {
            if (!Enabled || startupMode == null)
            {
                return;
            }
            if (!onMainMenu)
            {
                page = Page.Closed;
                return;
            }
            if (usingGameUi)
            {
                // Drawn by Tick in the game's own style.
                return;
            }
            if (!reportedFirstDraw)
            {
                reportedFirstDraw = true;
                log.LogInfo("Co-op menu is on screen; current mode is " + startupMode.Value + ".");
            }
            EnsureStyles();

            // IMGUI sizes are in pixels, so on a 1440p or 4K screen the panel shrank to a corner.
            // Scale everything from a 1080p layout instead.
            float scale = UiScale;
            Matrix4x4 saved = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            try
            {
                DrawScaled(Screen.width / scale, Screen.height / scale);
            }
            finally
            {
                GUI.matrix = saved;
            }
        }

        /// <summary>1 at 1080p and below, growing with the screen height.</summary>
        internal static float UiScale => Mathf.Clamp(Screen.height / 1080f, 1f, 3f);

        private static void DrawScaled(float screenWidth, float screenHeight)
        {
            if (page == Page.Closed)
            {
                if (GUI.Button(new Rect(PanelLeft, PanelTop, 170f, 34f), CurrentModeLabel()))
                {
                    OpenChooser();
                }
                if (!string.IsNullOrEmpty(CoopWorkshopUpdater.Notice))
                {
                    GUI.Label(new Rect(PanelLeft, PanelTop + 40f, NoticeWidth, 60f), CoopWorkshopUpdater.Notice, noticeStyle);
                }
                return;
            }

            Page drawingPage = page;
            float width = screenWidth * MenuWidthFraction;
            float height = Mathf.Min(drawingPage == Page.Root ? 230f : 620f, screenHeight - 24f);
            var area = new Rect((screenWidth - width) * 0.5f, (screenHeight - height) * 0.5f, width, height);
            GUI.Box(area, GUIContent.none, panelStyle);
            if (GUI.Button(new Rect(area.xMax - 40f, area.y + 8f, 32f, 30f), "X"))
            {
                page = Page.Closed;
                return;
            }
            imgui.ContentWidth = area.width - 28f;
            GUILayout.BeginArea(new Rect(area.x + 14f, area.y + 12f, area.width - 28f, area.height - 24f));
            GUILayout.Label(MenuHeading(drawingPage), titleStyle);
            GUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            DrawMenuTabs(imgui, drawingPage);
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            GUILayout.Space(8f);
            // Scrollbars appear only when the page is taller than the panel.
            scroll = GUILayout.BeginScrollView(scroll, false, false);

            DrawPage(imgui, drawingPage);
            GUILayout.EndScrollView();
            GUILayout.EndArea();
        }

        /// <summary>
        /// The main menu button says only "Co-op": the saved mode is the last choice, not something
        /// happening now, and the window's first page says what the next game will do.
        /// </summary>
        private static string CurrentModeLabel()
        {
            return L.T("Co-op");
        }

        /// <summary>The invite key's name, for the text that mentions it (set by the plugin).</summary>
        internal static string InviteKeyName { get; set; } = "F10";

        // Direct hosting is a transport selection. Direct joining expands a separate form.
        private static bool showAddressHosting;
        private static bool showAddressJoin;

        private static bool Steam => CoopSteamTransportSwitch.SteamAvailable();

        private static string MenuHeading(Page drawingPage) => drawingPage == Page.WorldSettings ? L.T("World settings") :
            drawingPage == Page.HostSaves ? L.T("Host Saved Game") :
            drawingPage == Page.Cutscenes ? L.T("Cutscenes") :
            drawingPage == Page.Dedicated ? CoopDedicatedServerMenu.Heading : L.T("Co-op");

        private static void DrawMenuTabs(IMenuUi ui, Page drawingPage)
        {
            if (drawingPage == Page.WorldSettings)
            {
                if (CoopWorldSettingsMenu.DrawTabs(ui)) page = Page.Host;
            }
            else if (drawingPage != Page.Dedicated || !CoopDedicatedServerMenu.DrawHeader(ui))
            {
                int columns = CoopDedicatedLauncher.Supported ? 3 : 2;
                DrawTabs(ui, Mathf.Min(260f, (ui.ContentWidth - 12f * (columns - 1)) / columns));
            }
        }

        private static void DrawTabs(IMenuUi ui, float width)
        {
            bool hostSelected = page == Page.Host || page == Page.HostSaves || page == Page.HostResult || page == Page.WorldSettings;
            bool joinSelected = page == Page.Join;
            bool dedicatedSelected = page == Page.Dedicated;
            if (ui.Button("Host a game", width, !joinSelected && !dedicatedSelected) && !hostSelected)
            {
                page = Page.Host;
                confirmation = string.Empty;
                followBootstrap = false;
                ui.ScrollToTop();
            }
            if (ui.Button("Join a game", width, !hostSelected && !dedicatedSelected) && !joinSelected)
            {
                page = Page.Join;
                confirmation = string.Empty;
                ui.ScrollToTop();
            }
            if (CoopDedicatedLauncher.Supported && ui.Button(L.T("Dedicated server"), width, dedicatedSelected) && !dedicatedSelected)
            {
                page = Page.Dedicated;
                CoopDedicatedServerMenu.Open();
                ui.ScrollToTop();
            }
        }

        private static void DrawPage(IMenuUi ui, Page drawingPage)
        {
            switch (drawingPage)
            {
                case Page.Root: DrawRoot(ui); break;
                case Page.Host: DrawHost(ui); break;
                case Page.HostSaves: DrawHostSaves(ui); break;
                case Page.WorldSettings: CoopWorldSettingsMenu.Draw(ui, lobby: true, readOnly: false); break;
                case Page.HostResult: DrawHostResult(ui); break;
                case Page.Join: DrawJoin(ui); break;
                case Page.Dedicated: CoopDedicatedServerMenu.Draw(ui); break;
                case Page.Cutscenes:
                    CoopScenePreferences.Draw(ui);
                    if (ui.Button("Back")) page = Page.Root;
                    break;
            }
        }

        private static void DrawRoot(IMenuUi ui)
        {
            ui.Label("Play in one world together. One player hosts, the others join.");
            if (CoopSceneShare.Enabled && ui.Button("Cutscenes")) page = Page.Cutscenes;
            string plan = PlannedSession();
            if (plan != null)
            {
                ui.Space(10f);
                ui.Label(plan);
                if (ui.Button("Cancel"))
                {
                    startupMode.Value = "None";
                    confirmation = L.T("Co-op is off. Your next game is single player.");
                }
            }
            if (!string.IsNullOrEmpty(confirmation))
            {
                ui.Space(6f);
                ui.Label(confirmation, GameUi.TextKind.Notice);
            }
            ui.Space(10f);
            ui.Label(L.F("Version {0}", Plugin.Version), GameUi.TextKind.Hint);
            if (!ui.HasOwnClose)
            {
                ui.Space(8f);
                if (ui.Button("Close"))
                {
                    page = Page.Closed;
                }
            }
        }

        /// <summary>What the next game will do, in a sentence, or null when co-op is off.</summary>
        private static string PlannedSession()
        {
            bool overSteam = CoopSteamTransportSwitch.UseSteam;
            if (string.Equals(startupMode.Value, "Host", StringComparison.OrdinalIgnoreCase))
            {
                return overSteam ? L.T("Your next game is hosted on Steam.") : L.F("Your next game is hosted on port {0}.", port.Value);
            }
            if (string.Equals(startupMode.Value, "Connect", StringComparison.OrdinalIgnoreCase))
            {
                return overSteam ? L.T("Your next game joins a Steam friend.") : L.F("Your next game joins {0}.", address.Value);
            }
            return null;
        }

        private static void DrawHost(IMenuUi ui)
        {
            DrawNameField(ui);
            DrawNightSetting(ui);
            if (SkipTutorialSetting != null)
            {
                ui.Space(6f);
                ui.Label("Skip opening tutorial for new games", GameUi.TextKind.Emphasis);
                if (ui.Button(SkipTutorialSetting.Value ? L.T("Enabled") : L.T("Disabled"), 150f))
                    SkipTutorialSetting.Value = !SkipTutorialSetting.Value;
                if (SkipTutorialSetting.Value) ui.Label("Start at the crossroads with starter gear. Later tutorials still play.", GameUi.TextKind.Hint);
            }
            ui.Space(6f);
            ui.Label("Who can advance the story?", GameUi.TextKind.Emphasis);
            int storyMode = CoopWorldSettings.Value(CoopWorldSettings.Option.LeaderOnly, lobby: true);
            bool singleLeader = storyMode == 1 || storyMode == 0 && CoopPartyRules.DefaultLeaderOnly;
            if (ui.Button(singleLeader ? L.T("Leader Only") : L.T("Anyone"), 150f))
                CoopWorldSettings.Set(CoopWorldSettings.Option.LeaderOnly, singleLeader ? 2 : 1, lobby: true);

            ui.Space(6f);
            int players = MaxPlayersSetting != null ? Mathf.Clamp(MaxPlayersSetting.Value, 2, 8) : 8;
            ui.BeginRow();
            ui.Label("Max Players:", GameUi.TextKind.Body, 160f);
            for (int option = 2; option <= 8; option++)
            {
                if (ui.Button(option.ToString(), 40f, players == option) && players != option)
                {
                    players = option;
                    if (MaxPlayersSetting != null) MaxPlayersSetting.Value = option;
                    CoopSteamLobby.MaxPlayers = option;
                }
            }
            ui.EndRow();

            bool steamAvailable = Steam;
            ui.Space(6f);
            ui.BeginRow(FormRowWidth);
            ui.Label("Host:", GameUi.TextKind.Body, FormLabelWidth);
            if (steamAvailable && ui.Button("Steam", 96f, !showAddressHosting)) showAddressHosting = false;
            if (ui.Button("LAN", 96f, !steamAvailable || showAddressHosting)) showAddressHosting = true;
            ui.EndRow();
            if (!steamAvailable || showAddressHosting)
            {
                ui.Space(6f);
                DrawPortField(ui);
                DrawHostAddresses(ui);
            }
            else
            {
                ui.Label("Friends join from their Steam friends list or through an invite.", GameUi.TextKind.Hint);
            }
            ui.Space(4f);
            if (ui.Button(L.T("World settings"))) page = Page.WorldSettings;
            // Keep the same button objects when the game changes resolution during menu input.
            if (ui.Button("Host New Game")) StartHostNewGame();
            if (ui.Button("Continue Hosted Game")) ContinueHostedGame();
            if (ui.Button("Host Saved Game")) OpenHostSaves();
            ui.Label("Friends can join after your world has loaded.", GameUi.TextKind.Hint);
            DrawFooter(ui);
        }

        private static void DrawHostAddresses(IMenuUi ui)
        {
            var listenAddress = ListenAddressSetting?.Value?.Trim();
            var addresses = string.IsNullOrEmpty(listenAddress) || listenAddress == "0.0.0.0"
                ? localAddresses ?? (localAddresses = CollectLocalAddresses())
                : new List<(string Network, string Address)> { ("", listenAddress) };
            if (addresses.Count == 0)
            {
                ui.Label("No usable address found.", GameUi.TextKind.Hint);
                return;
            }
            foreach (var entry in addresses)
            {
                ui.BeginRow();
                ui.Label("IP Address:", GameUi.TextKind.Body, FormLabelWidth);
                ui.Label(entry.Address, GameUi.TextKind.Body, 164f);
                if (addresses.Count > 1) ui.Label(L.T(entry.Network), GameUi.TextKind.Hint, 156f);
                if (ui.Button("Copy"))
                {
                    GUIUtility.systemCopyBuffer = entry.Address;
                    confirmation = L.T("Address copied.");
                }
                ui.EndRow();
            }
        }

        private static void DrawPortField(IMenuUi ui)
        {
            ui.BeginRow(FormRowWidth);
            ui.Label("Port", GameUi.TextKind.Body, FormLabelWidth);
            portField = ui.Input(portField, 5, 72f);
            ui.EndRow();
        }

        private static void ValidateHostPort()
        {
            if ((!Steam || showAddressHosting) && (!ushort.TryParse(portField, out ushort parsed) || parsed == 0))
                throw new InvalidOperationException(L.T("Enter a port from 1 to 65535."));
        }

        private static bool PrepareHost()
        {
            try
            {
                ValidateHostPort();
                UseTransport(!Steam || showAddressHosting ? "IP" : "Steam");
                CoopSteamLobby.MaxPlayers = CoopPartyRules.MaxPlayers;
                ApplyConnectionSettings("0.0.0.0");
                hostLaunchLeftMenu = false;
                HostRequested = true;
                armStartupAction?.Invoke();
                return true;
            }
            catch (Exception ex)
            {
                HostLaunchError(ex);
                return false;
            }
        }

        private static void HostLaunchError(Exception ex)
        {
            HostRequested = false;
            confirmation = L.F("Could not start hosting: {0}", Plugin.Unwrap(ex).Message);
            log.LogWarning(confirmation);
            page = Page.HostResult;
        }

        private static void StartHostNewGame()
        {
            if (!PrepareHost()) return;
            try
            {
                LazyUI.GetWindow<UIMainMenuWindow>().OnStartNewGameButtonClicked();
                page = Page.Closed;
            }
            catch (Exception ex) { HostLaunchError(ex); }
        }

        internal static IEnumerable<SaveSlotData> HostableSaves() => SaveSystem.SaveSlotDataList.Where(slot =>
            CoopSaveBootstrap.IsHostSaveName(slot?.slotName) && !slot.IsDemoSlotDeleted && SaveSystem.CanLoadSaveSlot(slot));

        private static void ContinueHostedGame()
        {
            string slotName = LastHostedSlot?.Value;
            SaveSlotData slot = string.IsNullOrEmpty(slotName) ? null : HostableSaves().FirstOrDefault(save => save.slotName == slotName);
            if (slot != null) LoadHostedGame(slot);
            else
            {
                confirmation = L.T("No hosted game to continue yet.");
                page = Page.HostResult;
            }
        }

        private static void OpenHostSaves()
        {
            hostSaves = HostableSaves().OrderByDescending(slot => slot.GetSaveDateTime()).ToList();
            page = Page.HostSaves;
        }

        private static void DrawHostSaves(IMenuUi ui)
        {
            if (hostSaves.Count == 0) ui.Label("No saved games available.");
            foreach (SaveSlotData slot in hostSaves)
            {
                if (ui.Button(L.F("Day {0} — {1}", slot.day, slot.GetSaveDateTime().ToString("g"))))
                {
                    LoadHostedGame(slot);
                    break;
                }
            }
            if (ui.Button("Back")) page = Page.Host;
        }

        private static void LoadHostedGame(SaveSlotData slot)
        {
            try
            {
                ValidateHostPort();
                page = Page.Closed;
                LoadWorldFromMenu(slot, PrepareHost, HostLaunchError);
            }
            catch (Exception ex) { HostLaunchError(ex); }
        }

        internal static void LoadWorldFromMenu(SaveSlotData slot, Func<bool> prepare, Action<Exception> failed)
        {
            // Use the game's loading overlay, save reader and world entry point.
            UILoadingOverlay overlay = LazyUI.Get<UILoadingOverlay>();
            overlay.Draw(new LoadingWindowData(MainGame.EntrySceneToLoad, () => SaveSystem.Load(slot, save =>
            {
                try
                {
                    if (save == null)
                    {
                        throw new InvalidOperationException(L.T("Could not load the selected saved game."));
                    }
                    if (prepare?.Invoke() == false) { overlay.Hide(); return; }
                    MainGame.Instance.ContinueGame(slot, save);
                    LazyUI.GetWindow<UIMainMenuWindow>().Close();
                }
                catch (Exception ex)
                {
                    overlay.Hide();
                    failed(ex);
                }
            })));
        }

        internal static void RememberHostedSlot(string slotName)
        {
            if (LastHostedSlot == null || !CoopSaveBootstrap.IsHostSaveName(slotName)) return;
            try { LastHostedSlot.Value = slotName; }
            catch (Exception ex) { log.LogWarning("Could not remember the hosted save: " + Plugin.Unwrap(ex).Message); }
        }

        private static void DrawHostResult(IMenuUi ui)
        {
            ui.Label(confirmation, GameUi.TextKind.Notice);
            if (ui.Button("Back")) { page = Page.Host; confirmation = string.Empty; }
        }

        /// <summary>Addresses joined before ("host:port", newest first), kept in the config.</summary>
        internal static BepInEx.Configuration.ConfigEntry<string> RecentAddresses { get; set; }

        private static List<string> Recent()
        {
            var list = new List<string>();
            foreach (string part in (RecentAddresses?.Value ?? string.Empty).Split(','))
            {
                string entry = part.Trim();
                if (entry.Length > 0 && !list.Contains(entry)) list.Add(entry);
            }
            return list;
        }

        private static void Remember(string address, int portNumber)
        {
            if (RecentAddresses == null)
            {
                return;
            }
            string entry = address + ":" + portNumber.ToString(System.Globalization.CultureInfo.InvariantCulture);
            List<string> list = Recent();
            list.Remove(entry);
            list.Insert(0, entry);
            if (list.Count > 4) list.RemoveRange(4, list.Count - 4);
            RecentAddresses.Value = string.Join(",", list.ToArray());
        }

        private static void DrawJoin(IMenuUi ui)
        {
            DrawNameField(ui);
            ui.Space(8f);
            if (ui.Button("Join by LAN", 0f, showAddressJoin)) showAddressJoin = !showAddressJoin;
            if (showAddressJoin) DrawLanJoin(ui);

            if (Steam)
            {
                if (Time.unscaledTime >= nextFriendsRefresh)
                {
                    nextFriendsRefresh = Time.unscaledTime + 3f;
                    try { friendsHosting = CoopSteamLobby.FriendsHosting(); } catch (Exception ex) { log.LogWarning("Could not read the Steam friends list: " + ex.Message); }
                }
                ui.Space(6f);
                ui.Label("Friends hosting now");
                if (friendsHosting.Count == 0)
                {
                    ui.Label("None right now. You can also accept an invite in Steam.", GameUi.TextKind.Hint);
                }
                foreach (KeyValuePair<string, Steamworks.CSteamID> friend in friendsHosting)
                {
                    ui.BeginRow();
                    ui.Label(friend.Key);
                    if (ui.Button("Join", 56f))
                    {
                        CoopSteamLobby.RequestJoin(friend.Value, "the co-op menu");
                        followBootstrap = true;
                    }
                    ui.EndRow();
                }
            }
            DrawFooter(ui);
        }

        private static void DrawLanJoin(IMenuUi ui)
        {
            ui.Space(6f);
            ui.BeginRow(FormRowWidth);
            ui.Label("IP Address:", GameUi.TextKind.Body, FormLabelWidth);
            addressField = ui.Input(addressField ?? string.Empty, 64, 176f);
            ui.EndRow();
            DrawPortField(ui);
            ui.Space(4f);
            if (ui.Button("Join")) JoinByAddress();
            ui.Label("You play in a copy of the host's world. Your own saves are not touched.", GameUi.TextKind.Hint);

            List<string> recent = Recent();
            if (recent.Count > 0)
            {
                ui.Space(6f);
                ui.Label("Recent", GameUi.TextKind.Hint);
                foreach (string entry in recent)
                {
                    if (!ui.Button(entry)) continue;
                    int colon = entry.LastIndexOf(':');
                    addressField = colon > 0 ? entry.Substring(0, colon) : entry;
                    if (colon > 0) portField = entry.Substring(colon + 1);
                }
            }
        }

        private static void JoinByAddress()
        {
            followBootstrap = false;
            string wanted = (addressField ?? string.Empty).Trim();
            if (wanted.Length == 0)
            {
                confirmation = L.T("Enter the host's address first.");
                return;
            }
            if (!ushort.TryParse(portField, out ushort wantedPort) || wantedPort == 0)
            {
                confirmation = L.T("Enter a port from 1 to 65535.");
                return;
            }
            try
            {
                UseTransport(wanted.StartsWith(CoopSteamTransportSwitch.SteamAddressPrefix, StringComparison.OrdinalIgnoreCase) ? "Steam" : "IP");
                CopyAndJoin(wanted);
                Remember(wanted, wantedPort);
            }
            catch (Exception ex)
            {
                confirmation = Plugin.Unwrap(ex).Message;
                log.LogWarning("Could not start save bootstrap: " + confirmation);
            }
        }

        internal static void JoinDedicated(string host, string serverPort)
        {
            addressField = host;
            portField = serverPort;
            showAddressJoin = true;
            page = Page.Join;
            JoinByAddress();
        }

        internal static void CancelJoin()
        {
            if (!CoopSaveBootstrap.Cancel()) return;
            startupMode.Value = "None";
            followBootstrap = false;
            confirmation = string.Empty;
            page = Page.Join;
        }

        internal static void DrawNameField(IMenuUi ui)
        {
            if (string.IsNullOrEmpty(nameField) && Steam)
            {
                try { nameField = Steamworks.SteamFriends.GetPersonaName(); } catch (Exception) { }
            }
            ui.BeginRow(FormRowWidth);
            ui.Label("Your name", GameUi.TextKind.Body, FormLabelWidth);
            nameField = ui.Input(nameField ?? string.Empty, 24, 208f);
            ui.EndRow();
        }

        private static void DrawFooter(IMenuUi ui)
        {
            if (followBootstrap && page == Page.Join)
            {
                // The transfer's own status, live, so the panel never claims it is still copying
                // after it has failed.
                ui.Space(8f);
                bool failed = CoopSaveBootstrap.HasFailed;
                string text = string.IsNullOrEmpty(CoopStatus.Detail) ? L.T("Copying the host's world…") : CoopStatus.Detail;
                ui.Label((failed ? L.T("Could not copy the host's world.") + " " : string.Empty) + text, failed ? GameUi.TextKind.Notice : GameUi.TextKind.Body);
                if (!GameUi.Ready && CoopSaveBootstrap.CanCancel && ui.Button("Cancel")) CancelJoin();
            }
            else if (!string.IsNullOrEmpty(confirmation))
            {
                ui.Space(8f);
                ui.Label(confirmation, GameUi.TextKind.Notice);
            }
            if (!ui.HasOwnClose)
            {
                ui.Space(8f);
                if (ui.Button("Close")) page = Page.Closed;
            }
        }

        /// <summary>
        /// "Copy host world and join" for a given address, as the button does — used by Steam
        /// invites and the friends list. Throws with a player-facing message when it cannot start.
        /// </summary>
        internal static void CopyAndJoin(string wanted)
        {
            addressField = wanted;
            Apply("Connect", wanted);
            CoopSaveBootstrap.Begin(wanted, (ushort)port.Value);
            confirmation = string.Empty;
            followBootstrap = true;
        }

        private static void Apply(string mode, string useAddress)
        {
            ApplyConnectionSettings(useAddress);
            HostRequested = false;
            startupMode.Value = mode;
            armStartupAction?.Invoke();
            log.LogInfo("Co-op menu set " + mode + " with address " + useAddress + ":" + port.Value + ".");
        }

        private static void ApplyConnectionSettings(string useAddress)
        {
            ushort parsedPort;
            if (ushort.TryParse(portField, out parsedPort) && parsedPort > 0)
            {
                port.Value = parsedPort;
            }
            else
            {
                portField = port.Value.ToString();
            }
            address.Value = useAddress;
            playerName.Value = (nameField ?? string.Empty).Trim();
            CoopSession.SetLocalName(playerName.Value);
        }

        /// <summary>
        /// Every address this machine can be reached on, labelled so a player can tell which is
        /// which. Read from the local adapters only — nothing is sent anywhere, and the public
        /// address is deliberately not fetched, because that would mean contacting a third party
        /// without being asked.
        /// </summary>
        internal static List<(string Network, string Address)> CollectLocalAddresses()
        {
            var found = new List<(string Network, string Address)>();
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                    {
                        continue;
                    }
                    foreach (UnicastIPAddressInformation ip in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (ip.Address.AddressFamily != AddressFamily.InterNetwork)
                        {
                            continue;
                        }
                        string text = ip.Address.ToString();
                        if (text.StartsWith("169.254", StringComparison.Ordinal))
                        {
                            // A self-assigned address means that adapter has no working network.
                            continue;
                        }
                        string label = Describe(adapter, text);
                        if (label != null)
                        {
                            found.Add((label, text));
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not read this machine's addresses: " + ex.Message);
            }
            found.Sort((left, right) => string.CompareOrdinal(left.Network, right.Network));
            return found;
        }

        /// <summary>A plain label for an address another player can use, or null for one they cannot.</summary>
        private static string Describe(NetworkInterface adapter, string ip)
        {
            string name = adapter.Name ?? string.Empty;
            string description = adapter.Description ?? string.Empty;
            if (ip.StartsWith("100.", StringComparison.Ordinal) ||
                name.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0 ||
                description.IndexOf("Tailscale", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "Tailscale";
            }
            foreach (string hidden in new[] { "VPN", "WireGuard", "Wintun", "TAP-Windows", "NordLynx", "OpenVPN", "Hyper-V", "vEthernet", "VirtualBox", "VMware" })
            {
                // A privacy VPN or a virtual machine's adapter cannot be reached by other players.
                if (name.IndexOf(hidden, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    description.IndexOf(hidden, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return null;
                }
            }
            return "Home network";
        }

        private static void EnsureStyles()
        {
            if (panelStyle != null)
            {
                return;
            }
            panelBackground = new Texture2D(1, 1);
            panelBackground.SetPixel(0, 0, new Color(0.05f, 0.05f, 0.06f, 0.92f));
            panelBackground.Apply();

            panelStyle = new GUIStyle(GUI.skin.box);
            panelStyle.normal.background = panelBackground;

            titleStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 18,
                fontStyle = FontStyle.Bold,
                wordWrap = false
            };
            titleStyle.normal.textColor = Color.white;

            bodyStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true };
            bodyStyle.normal.textColor = new Color(0.92f, 0.92f, 0.94f);
            emphasisStyle = new GUIStyle(bodyStyle) { fontStyle = FontStyle.Bold };

            hintStyle = new GUIStyle(bodyStyle) { fontSize = 11, fontStyle = FontStyle.Italic };
            hintStyle.normal.textColor = new Color(0.72f, 0.74f, 0.78f);

            // Readable over any menu background: the closed menu has no panel behind it.
            noticeStyle = new GUIStyle(bodyStyle) { padding = new RectOffset(8, 8, 6, 6) };
            noticeStyle.normal.background = panelStyle.normal.background;
            noticeStyle.normal.textColor = new Color(1f, 0.86f, 0.55f);
        }
    }
}

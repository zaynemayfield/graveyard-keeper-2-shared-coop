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
        private enum Page { Root, Messages, Party, World, WorldSettings, SaveQuit, Appearance, Help, ControlHelp, Recovery, Tests }

        private static ManualLogSource log;
        private static GameObject entry;
        private static Component pauseWindow;
        private static bool entryClicked;
        private static bool open;
        private static Page page;
        private static string messageDraft = string.Empty;
        private static CoopMenu.IMenuUi worldSettingsUi;
        private static float nextLook;
        private static readonly GameUiPanel panel = new GameUiPanel("GK2Coop.InGame") { PadNavigation = true };

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static bool IsOpen => open;
        internal static bool TypingMessage => open && page == Page.Messages && panel.InputHasFocus;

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
                CoopRecovery.Reset();
            }
            if (open)
            {
                Draw();
            }
            else
            {
                panel.Hide();
            }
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
                case Page.World: return L.T("World");
                case Page.WorldSettings: return host ? L.T("World settings") : L.T("World rules");
                case Page.SaveQuit: return L.T("Save and quit");
                case Page.Appearance: return L.T("Appearance & HUD");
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
            page = next;
            panel.ResetNavigation();
        }

        private static Page ParentPage(Page current, bool host)
        {
            switch (current)
            {
                case Page.WorldSettings: return host ? Page.World : Page.Root;
                case Page.SaveQuit: return Page.World;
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
            float maxWidth = current == Page.Messages || current == Page.Recovery ? 410f :
                current == Page.Root ? 250f : 300f;
            bool began = settings
                ? panel.BeginCentered(title, CoopMenu.MenuWidthFraction, CoopMenu.MenuHeaderHeight)
                : panel.Begin(title, Vector2.zero, Mathf.Min(maxWidth, GameUi.Layer.rect.width - 24f));
            if (!began) return;

            if (!settings)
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
                case Page.World:
                    DrawWorld();
                    break;
                case Page.WorldSettings:
                    back = DrawWorldSettings();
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

            // World Settings and the test tools already supply Back.
            if (current != Page.Root && !settings && current != Page.Tests) back = panel.Button(L.T("Back"));
            panel.End();
            bool close = panel.CloseClicked();
            bool controllerBack = panel.BackPressed();
            if (close || !open || current == Page.Root && controllerBack)
            {
                open = false;
                OpenPage(Page.Root);
            }
            else if (back || controllerBack && (!settings || !CoopWorldSettingsMenu.CloseStackLimits(worldSettingsUi)))
            {
                OpenPage(ParentPage(current, host));
            }
        }

        private static void DrawRoot(bool host)
        {
            if (CoopSceneShare.CanWatchLate(out string sceneOf) && panel.Button(L.F("Watch {0}'s scene", sceneOf)))
            {
                open = false;
                CoopSceneShare.WatchLate();
            }
            if (CoopChat.Enabled && panel.Button(L.T("Messages"))) OpenPage(Page.Messages);
            if (panel.Button(L.T("Party"))) OpenPage(Page.Party);
            if (host)
            {
                if (panel.Button(L.T("World"))) OpenPage(Page.World);
            }
            else if (panel.Button(L.T("World rules"))) OpenPage(Page.WorldSettings);
            if (panel.Button(L.T("Appearance & HUD"))) OpenPage(Page.Appearance);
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

            bool otherPlayers = false;
            foreach (ulong player in CoopSession.MemberIds)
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

        private static void DrawWorld()
        {
            if (panel.Button(L.T("Save world"))) CoopSaveBootstrap.SaveHostWorld();
            if (panel.Button(L.T("Save and quit"))) OpenPage(Page.SaveQuit);
            if (panel.Button(L.T("World settings"))) OpenPage(Page.WorldSettings);
        }

        private static bool DrawWorldSettings()
        {
            if (worldSettingsUi == null) worldSettingsUi = CoopMenu.ForPanel(panel);
            panel.BeginHeader();
            bool back = CoopWorldSettingsMenu.DrawTabs(worldSettingsUi);
            panel.EndHeader();
            CoopWorldSettingsMenu.Draw(worldSettingsUi, lobby: false, readOnly: !CoopWorldSettings.Hosting);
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

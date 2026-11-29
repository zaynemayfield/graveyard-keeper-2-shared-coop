using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GK2Coop
{
    /// <summary>
    /// A "Co-op" entry in the game's pause menu, for what the keyboard does with F6, F7, F10 and
    /// F11: a small window with invite friends, change your look, and the status and name tags on
    /// or off. It is how a controller reaches those; the entry is a copy
    /// of the pause menu's own Settings button, wired to the game's controller navigation as the
    /// pause menu wires its own.
    /// </summary>
    internal static class CoopPauseEntry
    {
        private static ManualLogSource log;
        private static GameObject entry;
        private static Component pauseWindow;
        private static bool entryClicked;
        private static bool open;
        private static bool messagesPage;
        private static string messageDraft = string.Empty;
        private static bool testPage;
        private static bool recoveryPage;
        private static bool worldSettingsPage;
        private static bool saveQuitPage;
        private static CoopMenu.IMenuUi worldSettingsUi;
        private static float nextLook;
        private static readonly GameUiPanel panel = new GameUiPanel("GK2Coop.InGame") { PadNavigation = true };

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static bool IsOpen => open;
        internal static bool TypingMessage => open && messagesPage && panel.InputHasFocus;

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
                open = true;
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
                saveQuitPage = worldSettingsPage = recoveryPage = messagesPage = testPage = false;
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

        private static void Draw()
        {
            string title = saveQuitPage ? L.T("Save and quit") : worldSettingsPage ? L.T("World settings") : recoveryPage ? L.T("Host recovery") : testPage ? CoopTestTools.Title : messagesPage ? L.T("Messages") : L.T("Co-op");
            float width = messagesPage ? Mathf.Min(410f, GameUi.Layer.rect.width - 24f) : recoveryPage ? 410f : 250f;
            bool began = worldSettingsPage
                ? panel.BeginCentered(title, CoopMenu.MenuWidthFraction, CoopMenu.MenuHeaderHeight)
                : panel.Begin(title, Vector2.zero, width);
            if (!began)
            {
                return;
            }
            RectTransform window = panel.Window;
            if (!worldSettingsPage)
            {
                window.anchorMin = window.anchorMax = new Vector2(0.5f, 0.5f);
                window.pivot = new Vector2(0.5f, 0.5f);
                window.anchoredPosition = Vector2.zero;
            }
            RefreshLabel();
            if (saveQuitPage)
            {
                panel.Label(L.T("Save the world and return to the main menu? Everyone will disconnect."));
                if (panel.Button(L.T("Cancel"))) saveQuitPage = false;
                if (panel.Button(L.T("Save and quit")))
                {
                    saveQuitPage = false;
                    if (CoopSaveBootstrap.SaveHostWorld(quit: true)) open = false;
                }
                panel.End();
                if (panel.CloseClicked() || panel.BackPressed()) saveQuitPage = false;
                return;
            }
            if (worldSettingsPage)
            {
                if (worldSettingsUi == null) worldSettingsUi = CoopMenu.ForPanel(panel);
                panel.BeginHeader();
                bool back = CoopWorldSettingsMenu.DrawTabs(worldSettingsUi);
                panel.EndHeader();
                CoopWorldSettingsMenu.Draw(worldSettingsUi, lobby: false, readOnly: !CoopWorldSettings.Hosting);
                panel.End();
                if (back || panel.BackPressed() && !CoopWorldSettingsMenu.CloseStackLimits(worldSettingsUi))
                {
                    worldSettingsPage = false;
                    panel.ScrollToTop();
                }
                if (panel.CloseClicked()) { worldSettingsPage = false; open = false; }
                return;
            }
            if (recoveryPage)
            {
                if (Unity.Netcode.NetworkManager.Singleton?.IsHost == true) CoopRecovery.Draw(panel);
                else recoveryPage = false;
                if (panel.Button(L.T("Back"))) recoveryPage = false;
                panel.End();
                if (panel.CloseClicked()) { recoveryPage = false; open = false; }
                if (panel.BackPressed()) recoveryPage = false;
                return;
            }
            if (testPage)
            {
                CoopTestTools.Draw(panel, out bool closeForTest, out bool backFromTest);
                panel.End();
                if (closeForTest || panel.CloseClicked())
                {
                    testPage = false;
                    open = false;
                }
                if (backFromTest || panel.BackPressed())
                {
                    testPage = false;
                }
                return;
            }
            if (messagesPage)
            {
                DrawMessages();
                return;
            }
            if (CoopSceneShare.CanWatchLate(out string sceneOf) && panel.Button(L.F("Watch {0}'s scene", sceneOf)))
            {
                open = false;
                CoopSceneShare.WatchLate();
            }
            if (CoopChat.Enabled && panel.Button(L.T("Messages")))
            {
                messagesPage = true;
                panel.ScrollToTop();
            }
            if (Unity.Netcode.NetworkManager.Singleton?.IsHost == true)
            {
                if (panel.Button(L.T("Save world"))) CoopSaveBootstrap.SaveHostWorld();
                if (panel.Button(L.T("Save and quit")))
                {
                    saveQuitPage = true;
                    panel.ScrollToTop();
                }
                if (panel.Button(L.T("Host recovery"))) recoveryPage = true;
            }
            if (panel.Button(CoopWorldSettings.Hosting ? L.T("World settings") : L.T("World rules")))
            {
                worldSettingsPage = true;
                panel.ScrollToTop();
            }
            if (panel.Button(L.T("Control help"))) { open = false; CoopControlHelp.Open(); }
            if (panel.Button(L.T("Export diagnostics"))) CoopRecovery.Export();
            CoopRecovery.DrawExportResult(panel);
            if (panel.Button(L.T("Unstuck: return home"))) { open = false; CoopPartyTools.Unstuck(); }
            foreach (ulong player in CoopSession.MemberIds)
            {
                if (player == Unity.Netcode.NetworkManager.Singleton.LocalClientId) continue;
                if (panel.Button(L.F("Go to {0}", CoopSession.NameFor(player)))) { open = false; CoopPartyTools.TeleportTo(player); }
                if (Unity.Netcode.NetworkManager.Singleton.IsHost && panel.Button(L.F("Bring {0} here", CoopSession.NameFor(player)))) { open = false; CoopPartyTools.Bring(player); }
            }
            if (CoopSteamLobby.CanInvite && panel.Button(L.T("Invite friends")))
            {
                CoopSteamLobby.OpenInviteDialog("Pause > Co-op");
            }
            if (panel.Button(L.T("Change your look")))
            {
                open = false;
                CoopAppearanceSync.OpenCustomizationWindow();
            }
            if (panel.Button(CoopHud.ShowNameTags ? L.T("Hide name tags") : L.T("Show name tags")))
            {
                CoopHud.ShowNameTags = !CoopHud.ShowNameTags;
            }
            if (panel.Button(CoopHud.ShowStatus ? L.T("Hide the status") : L.T("Show the status")))
            {
                CoopHud.ShowStatus = !CoopHud.ShowStatus;
            }
            if (CoopTestTools.Enabled && panel.Button("Test tools"))
            {
                CoopTestTools.Reset();
                testPage = true;
            }
            if (panel.Button(L.T("Close")))
            {
                open = false;
            }
            // As on the main menu's Co-op window: a player reporting a problem looks for it here.
            panel.Space(6f);
            panel.Label(CoopSaveBootstrap.LastSaveText(), GameUi.TextKind.Hint);
            panel.Label(L.F("Version {0}", Plugin.Version), GameUi.TextKind.Hint);
            panel.End();
            if (panel.CloseClicked() || panel.BackPressed())
            {
                open = false;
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
            bool back = panel.Button(L.T("Back"));
            panel.End();
            bool close = panel.CloseClicked();
            bool controllerBack = panel.BackPressed();
            if (sent || close || back || controllerBack)
            {
                messagesPage = false;
                messageDraft = string.Empty;
                panel.ScrollToTop();
                if (sent || close) open = false;
            }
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

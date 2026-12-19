using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using static GK2Coop.CoopDedicatedLauncher;
using Permission = GK2Coop.CoopServerOperators.Permission;

namespace GK2Coop
{
    internal static class CoopDedicatedServerMenu
    {
        private enum Page { Server, Settings, Saves, Rules, Operators, Grant, Edit, Revoke, Stop }
        private static Page page;
        private static Settings settings;
        private static Status status;
        private static float nextRefresh;
        private static string error, feedback;
        private static string label, operatorId, pairingCode, pairingInstance;
        private static DateTime codeExpires;
        private static Permission access;
        private static CoopDedicatedRules rules;
        private static string saveLabel;
        private static IReadOnlyList<SaveSlotData> saves;
        private static IReadOnlyList<(string Network, string Address)> addresses;
        private static IReadOnlyList<(string Id, string Label, Permission Access)> operators;
        private static readonly Permission[] permissionChoices =
            { Permission.Save, Permission.WorldSettings, Permission.ManagePlayers, Permission.GiveItems, Permission.GrantZombiePoints, Permission.StoryRecovery, Permission.StopServer };

        internal static void Open()
        {
            Navigate(Page.Server);
            Run(() =>
            {
                settings = ReadSettings();
                status = ReadStatus();
                saves = CoopMenu.HostableSaves().OrderByDescending(save => save.GetSaveDateTime()).ToArray();
                saveLabel = LabelFor(settings.Slot);
                addresses = CoopMenu.CollectLocalAddresses();
            });
        }

        private static void Navigate(Page next, CoopMenu.IMenuUi ui = null)
        {
            page = next;
            nextRefresh = 0;
            error = feedback = null;
            ui?.ScrollToTop();
        }

        private static bool Run(Action action)
        {
            try
            {
                error = null;
                action();
                return true;
            }
            catch (Exception ex)
            {
                error = Plugin.Unwrap(ex).Message;
                Plugin.Instance.LogSource.LogWarning("Dedicated server menu: " + error);
                return false;
            }
        }

        internal static string Heading
        {
            get
            {
                switch (page)
                {
                    case Page.Settings: return L.T("Server settings");
                    case Page.Saves: return L.T("Choose saved game");
                    case Page.Rules: return L.T("World settings");
                    case Page.Operators: case Page.Grant: case Page.Edit: case Page.Revoke: return L.T("Server operators");
                    case Page.Stop: return L.T("Save and stop server");
                    default: return L.T("Dedicated server");
                }
            }
        }

        internal static bool DrawHeader(CoopMenu.IMenuUi ui)
        {
            if (page != Page.Rules) return false;
            if (CoopWorldSettingsMenu.DrawTabs(ui)) Navigate(Page.Settings, ui);
            return true;
        }

        internal static bool Back(CoopMenu.IMenuUi ui)
        {
            switch (page)
            {
                case Page.Rules:
                    if (!CoopWorldSettingsMenu.CloseStackLimits(ui)) Navigate(Page.Settings, ui);
                    break;
                case Page.Saves: Navigate(Page.Settings, ui); break;
                case Page.Grant: case Page.Edit: case Page.Revoke: Navigate(Page.Operators, ui); break;
                case Page.Server: return false;
                default: Navigate(Page.Server, ui); break;
            }
            return true;
        }

        internal static void Draw(CoopMenu.IMenuUi ui)
        {
            if (Time.unscaledTime >= nextRefresh)
            {
                nextRefresh = Time.unscaledTime + 0.5f;
                try
                {
                    status = ReadStatus();
                    if (page == Page.Operators) operators = Operators().ToArray();
                }
                catch (Exception ex)
                {
                    status = new Status { State = "offline", Detail = Plugin.Unwrap(ex).Message };
                }
            }
            if (settings != null && status != null)
            {
                switch (page)
                {
                    case Page.Server: DrawServer(ui); break;
                    case Page.Settings: DrawSettings(ui); break;
                    case Page.Saves: DrawSaves(ui); break;
                    case Page.Rules: RunRules(ui); break;
                    case Page.Operators: DrawOperators(ui); break;
                    case Page.Grant: case Page.Edit: DrawPermissions(ui); break;
                    case Page.Revoke: DrawRevoke(ui); break;
                    case Page.Stop: DrawStop(ui); break;
                }
            }
            if (!string.IsNullOrEmpty(error)) ui.Label(error, GameUi.TextKind.Notice);
            else if (!string.IsNullOrEmpty(feedback)) ui.Label(feedback, GameUi.TextKind.Hint);
            if (page != Page.Rules && page != Page.Stop && page != Page.Revoke &&
                (page != Page.Server || !ui.HasOwnClose) && ui.Button(L.T("Back"))) Back(ui);
        }

        private static string StatusText(string state)
        {
            switch (state)
            {
                case "loading": return L.T("Starting server…");
                case "ready": return L.T("Server ready");
                case "saving": return L.T("Saving world…");
                case "saved": return L.T("Server ready · World saved");
                case "stopping": return L.T("Saving before shutdown…");
                case "stopped": return L.T("Server stopped");
                case "failed": return L.T("Server failed to start");
                default: return L.T("Server offline");
            }
        }

        private static string LabelFor(string slot)
        {
            var save = saves?.FirstOrDefault(entry => entry.slotName == slot);
            return save == null ? slot : L.F("Day {0} — {1}", save.day, save.GetSaveDateTime().ToString("g"));
        }

        private static void DrawServer(CoopMenu.IMenuUi ui)
        {
            ui.Label(StatusText(status.State), status.State == "failed" ? GameUi.TextKind.Notice : GameUi.TextKind.Emphasis);
            if (!string.IsNullOrEmpty(status.Detail)) ui.Label(status.Detail, GameUi.TextKind.Notice);
            if (!status.Active)
            {
                if (string.IsNullOrEmpty(saveLabel))
                    ui.Label(L.T("Choose a save to create a separate server world."), GameUi.TextKind.Hint);
                else
                    ui.Label(saveLabel);
                if (ui.Button(L.T("Server settings"))) Navigate(Page.Settings, ui);
                if (HasCopy(settings.Slot) && ui.Button(L.T("Start server"))) StartSelected();
                return;
            }
            if (!string.IsNullOrEmpty(status.Slot)) ui.Label(LabelFor(status.Slot));
            if (!status.CanCommand) return;
            int colon = status.Endpoint.LastIndexOf(':');
            if (colon > 0)
            {
                string bind = status.Endpoint.Substring(0, colon);
                string port = status.Endpoint.Substring(colon + 1);
                if (bind != "0.0.0.0") DrawAddress(ui, bind, port, "");
                else if (addresses != null)
                    foreach (var entry in addresses) DrawAddress(ui, entry.Address, port, entry.Network);
                ui.Space(10f);
                CoopMenu.DrawNameField(ui);
                if (ui.Button(L.T("Join server"))) CoopMenu.JoinDedicated(bind == "0.0.0.0" ? "127.0.0.1" : bind, port);
            }
            bool ready = status.State != "saving";
            ui.BeginRow();
            if (ui.Button(L.T("Save world"), enabled: ready)) Queue("save");
            if (ui.Button(L.T("Back up world"), enabled: ready)) Queue("backup");
            ui.EndRow();
            if (ui.Button(L.T("Server operators"))) Navigate(Page.Operators, ui);
            if (ui.Button(L.T("Save and stop server"))) Navigate(Page.Stop, ui);
        }

        private static void DrawAddress(CoopMenu.IMenuUi ui, string address, string port, string network)
        {
            ui.BeginRow();
            string endpoint = address + ":" + port;
            ui.Label(endpoint, GameUi.TextKind.Body, 220f);
            if (!string.IsNullOrEmpty(network)) ui.Label(network, GameUi.TextKind.Hint, Math.Min(180f, ui.ContentWidth * 0.28f));
            if (ui.Button(L.T("Copy")))
            {
                GUIUtility.systemCopyBuffer = endpoint;
                feedback = L.T("Address copied.");
            }
            ui.EndRow();
        }

        private static void Queue(string action)
        {
            if (Run(() => Command(action)))
            {
                nextRefresh = 0;
                feedback = L.T("Request queued.");
            }
        }

        private static void StartSelected()
        {
            if (Run(() => { Start(settings); status = ReadStatus(); }))
                Navigate(Page.Server);
        }

        private static void DrawSettings(CoopMenu.IMenuUi ui)
        {
            if (status.Active)
            {
                ui.Label(L.T("Stop the server to change startup settings."));
                return;
            }
            if (!string.IsNullOrEmpty(saveLabel)) ui.Label(saveLabel, GameUi.TextKind.Emphasis);
            bool copied = HasCopy(settings.Slot);
            bool oneRow = copied && ui.ContentWidth >= 730f;
            if (oneRow) ui.BeginRow();
            if (ui.Button(L.T("Choose saved game"))) Navigate(Page.Saves, ui);
            if (copied)
            {
                if (!oneRow) ui.BeginRow();
                if (ui.Button(L.T("World settings")) && Run(() => rules = new CoopDedicatedRules(settings.Slot)))
                    Navigate(Page.Rules, ui);
                if (ui.Button(L.T("Start server"))) StartSelected();
                ui.EndRow();
            }
            ui.Space(10f);
            float width = Mathf.Min(320f, ui.ContentWidth - 200f);
            settings.Port = Field(ui, L.T("Port"), settings.Port, width, 5);
            settings.Bind = Field(ui, L.T("Listen address"), settings.Bind, width, 15);
            settings.Autosave = Field(ui, L.T("Autosave interval (seconds)"), settings.Autosave, width, 10);
            settings.BackupInterval = Field(ui, L.T("Backup interval (seconds)"), settings.BackupInterval, width, 10);
            settings.BackupRetention = Field(ui, L.T("Backups to keep"), settings.BackupRetention, width, 3);
            ui.BeginRow();
            ui.Label(L.T("Pause when no one is playing"), GameUi.TextKind.Body, width);
            if (ui.Button(L.T("Off"), 78f, !settings.PauseWhenEmpty)) settings.PauseWhenEmpty = false;
            if (ui.Button(L.T("On"), 78f, settings.PauseWhenEmpty)) settings.PauseWhenEmpty = true;
            ui.EndRow();
            ui.Label(L.T("Use 0 to turn off automatic saves or backups."), GameUi.TextKind.Hint);
        }

        private static string Field(CoopMenu.IMenuUi ui, string text, string value, float width, int limit, float inputWidth = 168f)
        {
            ui.BeginRow();
            ui.Label(text, GameUi.TextKind.Body, width);
            value = ui.Input(value, limit, inputWidth);
            ui.EndRow();
            return value;
        }

        private static void DrawSaves(CoopMenu.IMenuUi ui)
        {
            ui.Label(L.T("The server uses its own copy of your save."), GameUi.TextKind.Hint);
            if (saves == null || saves.Count == 0) ui.Label(L.T("No saved games available."));
            if (status.Active || saves == null) return;
            foreach (var save in saves)
            {
                string display = LabelFor(save.slotName);
                if (HasCopy(save.slotName)) display = L.F("Server copy · {0}", display);
                if (!ui.Button(display)) continue;
                if (Run(() => PrepareCopy(save.slotName)))
                {
                    settings.Slot = save.slotName;
                    saveLabel = LabelFor(save.slotName);
                    Navigate(Page.Settings, ui);
                }
                break;
            }
        }

        private static void RunRules(CoopMenu.IMenuUi ui)
        {
            // Keep the menu drawable after a failed write so the player can correct the setup.
            try { CoopWorldSettingsMenu.DrawServer(ui, rules, status.Active); }
            catch (Exception ex) { error = Plugin.Unwrap(ex).Message; }
        }

        private static void DrawStop(CoopMenu.IMenuUi ui)
        {
            ui.Label(L.T("Save the world and stop the server? Everyone will disconnect."));
            ui.BeginRow();
            if (ui.Button(L.T("Cancel"))) Navigate(Page.Server, ui);
            if (ui.Button(L.T("Stop server"), enabled: status.CanCommand) && Run(() => Command("stop")))
            {
                Navigate(Page.Server, ui);
                status = new Status { State = "stopping", Active = true, Slot = status.Slot };
                // The child consumes the queued request on its next tick.
                nextRefresh = Time.unscaledTime + 1.5f;
            }
            ui.EndRow();
        }

        private static void DrawOperators(CoopMenu.IMenuUi ui)
        {
            if (status.CanCommand && ui.Button(L.T("Add operator")))
            {
                label = "";
                access = Permission.Standard;
                Navigate(Page.Grant, ui);
            }
            if (status.CanCommand && pairingCode != null && pairingInstance == status.Instance && DateTime.UtcNow < codeExpires)
            {
                ui.Label(L.T("Send the pairing code privately. It works once and expires after 10 minutes."), GameUi.TextKind.Hint);
                if (ui.Button(L.T("Copy pairing code")))
                {
                    GUIUtility.systemCopyBuffer = pairingCode;
                    feedback = L.T("Pairing code copied.");
                }
            }
            if (operators == null) return;
            foreach (var entry in operators)
            {
                if (!ui.Button(entry.Label, enabled: status.CanCommand)) continue;
                operatorId = entry.Id;
                label = entry.Label;
                access = entry.Access;
                Navigate(Page.Edit, ui);
                break;
            }
        }

        private static string PermissionLabel(Permission permission)
        {
            switch (permission)
            {
                case Permission.Save: return L.T("Save world");
                case Permission.WorldSettings: return L.T("World settings");
                case Permission.ManagePlayers: return L.T("Manage players");
                case Permission.GiveItems: return L.T("Give items");
                case Permission.GrantZombiePoints: return L.T("Grant zombie points");
                case Permission.StoryRecovery: return L.T("Story recovery");
                default: return L.T("Save and stop server");
            }
        }

        private static void DrawPermissions(CoopMenu.IMenuUi ui)
        {
            bool granting = page == Page.Grant;
            float width = Mathf.Min(320f, ui.ContentWidth - 180f);
            if (granting) label = Field(ui, L.T("Operator name"), label, width, 40, inputWidth: 150f);
            else ui.Label(label, GameUi.TextKind.Emphasis);
            foreach (var choice in permissionChoices)
            {
                bool on = (access & choice) == choice;
                ui.BeginRow();
                ui.Label(PermissionLabel(choice), GameUi.TextKind.Body, width);
                if (ui.Button(L.T("Off"), 72f, !on)) access &= ~choice;
                if (ui.Button(L.T("On"), 72f, on)) access |= choice;
                ui.EndRow();
            }
            if (ui.Button(granting ? L.T("Create pairing code") : L.T("Apply"), enabled: status.CanCommand && access != Permission.None))
            {
                bool sent = Run(() =>
                {
                    if (!granting) { Command(null, "permissions|" + operatorId + "|" + (byte)access); return; }
                    label = label.Trim();
                    if (!CoopServerOperators.ValidLabel(label)) throw new ArgumentException(L.T("Use letters, numbers, spaces, periods, hyphens, or underscores in the operator name."));
                    string code = CoopServerOperators.RandomHex();
                    Command(null, "grant|" + code + "|" + label + "|" + (byte)access);
                    pairingCode = code;
                    pairingInstance = status.Instance;
                    codeExpires = DateTime.UtcNow.AddMinutes(10);
                    GUIUtility.systemCopyBuffer = code;
                });
                if (sent)
                {
                    Navigate(Page.Operators, ui);
                    feedback = granting ? L.T("Pairing code copied.") : L.T("Request queued.");
                }
            }
            if (!granting && ui.Button(L.T("Revoke operator access"), enabled: status.CanCommand))
                Navigate(Page.Revoke, ui);
        }

        private static void DrawRevoke(CoopMenu.IMenuUi ui)
        {
            ui.Label(L.F("Revoke operator access for {0}?", label));
            ui.BeginRow();
            if (ui.Button(L.T("Cancel"))) Navigate(Page.Edit, ui);
            if (ui.Button(L.T("Revoke operator access"), enabled: status.CanCommand) && Run(() => Command(null, "revoke|" + operatorId)))
                Navigate(Page.Operators, ui);
            ui.EndRow();
        }
    }
}

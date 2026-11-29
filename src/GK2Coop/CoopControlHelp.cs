using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopControlHelp
    {
        private enum Recovery { None, Wake, StopRest, StopWatching, LeaveScene, StopWork }

        private const float HintSeconds = 5f;
        private static readonly GameUiPanel panel = new GameUiPanel("GK2Coop.ControlHelp");
        private static ManualLogSource log;
        private static bool open, styled, styleFailed;
        private static float hintUntil, movementSince = -1f, workAt = -10f, refusalAt = -10f;
        private static string hint, lastRefusal, workRefusal, previousBlock;
        private static Recovery displayedRecovery;
        private static string displayedText;

        internal static ConfigEntry<bool> Setting { get; set; }
        internal static bool Enabled
        {
            get => Setting?.Value == true;
            set
            {
                if (Setting != null) Setting.Value = value;
                if (!value) Reset();
            }
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.DeclaredMethod(typeof(ToolComponent), "CanProceedWork"),
                    postfix: new HarmonyMethod(typeof(CoopControlHelp), nameof(WorkChecked)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerInputHandler), nameof(PlayerInputHandler.UpdateInput)),
                    prefix: new HarmonyMethod(typeof(CoopControlHelp), nameof(CheckInteraction)));
            }
            catch (Exception ex) { log.LogWarning("Work feedback unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            open = styled = false;
            hintUntil = 0f;
            movementSince = -1f;
            workAt = refusalAt = -10f;
            hint = lastRefusal = workRefusal = previousBlock = null;
            displayedText = null;
            displayedRecovery = Recovery.None;
            panel.Hide();
        }

        internal static string Describe() => "Control help, last blocked input: " + (lastRefusal ?? "none");
        internal static void Open() => open = Enabled;

        private static bool Live(PlayerController player) => NetworkManager.Singleton?.IsListening == true &&
            MainGame.Instance?.gameState == MainGame.GameState.InGame && player != null;

        private static bool Locked(PlayerController player, TakenControlType type) => !player.IsControlEnabledByType(type);

        private static PlayerController LocalPlayer => MainGame.Instance != null ? MainGame.PlayerController : null;

        private static void CheckInteraction(PlayerInputHandler __instance)
        {
            if (!Enabled || CoopPauseEntry.IsOpen) return;
            var player = LocalPlayer;
            if (!Live(player) || player.PlayerInputHandler != __instance || !player.IsControlsEnabled ||
                !LazyInput.GetKeyDown(GameKey.Interaction)) return;
            var interaction = player.PlayerInteractionComponent;
            if (interaction == null || interaction.BigDropUnderInteraction || MainGame.PlayerData?.HasOverheadItem == true) return;
            var target = interaction.WgoUnderInteraction;
            if (!target) Hint(L.T("Nothing to interact with. Move closer and face the object."));
            else if (target.Data?.Events.Count == 0 && target.InteractionHandler?.HasInteraction(player) == false &&
                MainGame.Instance.GameSave?.questSystemData?.WgoHasReadyToFinishQuest(target.Id) == false)
                Hint(L.T("This object has no interaction available."));
        }

        private static void WorkChecked(ToolComponent __instance, Item toolItem, bool __result)
        {
            if (!Enabled || CoopPauseEntry.IsOpen) return;
            var player = LocalPlayer;
            if (__result || CoopPlayerContext.IsActive || !Live(player) || player.PlayerWorkComponent?.ToolComponent != __instance) return;
            string reason;
            switch (__instance.UseStatus)
            {
                case ToolComponent.ToolUseStatus.NotEnoughMastery:
                    reason = L.T("This job requires more mastery.");
                    var target = player.PlayerWorkComponent.Wgo?.Data;
                    if (target?.Definition != null)
                    {
                        var recipe = target.CraftComponent?.CurrentCraftElement?.Def;
                        int actual = player.GetMasteryLevelForTalentBranch(target.Definition.talent, recipe);
                        int required = recipe?.talentLock ?? target.Definition.MasteryLock;
                        if (required > actual) reason = L.F("This job requires mastery {0}. You have {1}.", required, actual);
                    }
                    break;
                case ToolComponent.ToolUseStatus.NotEnoughDurability:
                    reason = L.T("Your tool has no durability left for this job.");
                    break;
                case ToolComponent.ToolUseStatus.NotEnoughInsanity:
                    reason = L.T("You need more insanity for this job.");
                    break;
                case ToolComponent.ToolUseStatus.NeedAppropriateToolType:
                    reason = L.T("Equip the tool this job requires.");
                    break;
                case ToolComponent.ToolUseStatus.NotEnoughEnergy:
                    // The game uses the same value for OK and insufficient energy.
                    // The native method returned false, so this value means insufficient energy.
                    reason = L.T("You need more energy for this job.");
                    break;
                default:
                    if (toolItem != null && !toolItem.IsEmpty && __instance.UseStatus == ToolComponent.ToolUseStatus.CantUseTool)
                        reason = L.T("This job is unavailable right now.");
                    else return;
                    break;
            }
            workRefusal = reason;
            refusalAt = Time.unscaledTime;
            if (__instance.UseStatus != ToolComponent.ToolUseStatus.CantUseTool && LazyInput.GetKey(GameKey.Action)) Hint(reason);
        }

        private static string CurrentBlock(PlayerController player, out Recovery recovery)
        {
            recovery = Recovery.None;
            if (Locked(player, TakenControlType.BySceneLoading) || Locked(player, TakenControlType.ByTeleport))
                return L.T("Waiting for the area to load.");
            if (Locked(player, TakenControlType.ByDeath))
                return L.T("Waiting to respawn.");
            if (CoopSceneShare.CanReleaseView)
            {
                recovery = Recovery.StopWatching;
                return L.T("You are watching a shared scene.");
            }
            if (Locked(player, TakenControlType.ByFlow) || Locked(player, TakenControlType.ByCinematics))
            {
                if (CoopSceneShare.CanLeaveOwnedScene(player)) recovery = Recovery.LeaveScene;
                return L.T("A conversation or cutscene has control.");
            }
            var energy = MainGame.PlayerData?.energySystem;
            if (energy?.IsSleeping == true || Locked(player, TakenControlType.BySleep))
            {
                if (CoopSleepSync.CanCancelSleep) recovery = Recovery.Wake;
                return CoopSleepSync.StatusText() ?? L.T("You are sleeping.");
            }
            if (energy?.IsResting == true || Locked(player, TakenControlType.ByRest))
            {
                if (energy?.IsResting == true) recovery = Recovery.StopRest;
                return L.T("You are resting.");
            }
            if (Locked(player, TakenControlType.ByUI) || MainGame.IsGamePaused)
                return L.T("Close the open window or resume the game.");
            if (Locked(player, TakenControlType.ByFishing))
                return L.T("Fishing has control.");
            if (Locked(player, TakenControlType.ByLadder))
                return L.T("You are on a ladder.");
            if (Locked(player, TakenControlType.ByBuilding))
                return L.T("Building mode has control.");
            if (Locked(player, TakenControlType.ByAttack) || CoopPartyCombat.Participating)
                return L.T("Combat has control.");
            var work = player.PlayerWorkComponent;
            bool workPause = player.PlayerInteractionComponent?.IsPaused == true &&
                CoopDiagnostics.GetMember(player.PlayerInteractionComponent, "pauseMultiFlag") is MultiFlagAND<PlayerInteractionPauseType> flags &&
                !flags.GetFlag(PlayerInteractionPauseType.ByWork);
            if (Locked(player, TakenControlType.ByWork) || work?.IsMoving == true || work?.WorkInProgress == true || workPause)
            {
                recovery = Recovery.StopWork;
                return L.T("Work or interaction is holding your controls.");
            }
            return player.IsControlsEnabled && player.PlayerInteractionComponent?.IsPaused != true ? null : L.T("The game has paused your controls.");
        }

        private static string WorkTargetReason(PlayerController player)
        {
            var work = player.PlayerWorkComponent;
            var target = work?.Wgo ?? player.PlayerInteractionComponent?.WgoUnderInteraction;
            if (target?.Data?.Definition == null)
                return L.T("No work target selected. Face the object and try again.");
            var data = target.Data;
            var recipe = data.CraftComponent?.CurrentCraftElement?.Def;
            int required = recipe?.talentLock ?? data.Definition.MasteryLock;
            if (required > 0)
            {
                int actual = player.GetMasteryLevelForTalentBranch(data.Definition.talent, recipe);
                if (actual < required) return L.F("This job requires mastery {0}. You have {1}.", required, actual);
            }
            Item tool = player.GetToolForWorkOnCraft(data, recipe);
            return tool == null || tool.IsEmpty ? L.T("Equip the tool this job requires.") : null;
        }

        private static void Hint(string reason)
        {
            if (string.IsNullOrEmpty(reason)) return;
            hint = reason;
            hintUntil = Time.unscaledTime + HintSeconds;
            if (lastRefusal == reason) return;
            lastRefusal = reason;
            CoopIncidentTimeline.Record("Control help: " + reason);
        }

        internal static void Update()
        {
            if (!Enabled)
            {
                if (open || displayedText != null || lastRefusal != null) Reset();
                return;
            }
            if (CoopPauseEntry.IsOpen)
            {
                if (open || displayedText != null) Close();
                movementSince = -1f;
                workAt = -10f;
                return;
            }
            var player = LocalPlayer;
            if (!Live(player))
            {
                if (open || displayedText != null) Reset();
                return;
            }
            string block = CurrentBlock(player, out Recovery recovery);
            bool ask = Input.GetKeyDown(KeyCode.F5);
            if (ask && open)
            {
                if (recovery != Recovery.None) Recover();
                else Close();
            }
            else if (ask) Open();

            float now = Time.unscaledTime;
            if (!CoopChat.IsOpen && !GameUiPanel.PadOwned)
            {
                bool interact = CoopInput.KeyDown(GameKey.Interaction);
                bool work = CoopInput.KeyDown(GameKey.Action);
                if (work && block == null) workAt = now;
                if (block != null && block == previousBlock && (interact || work)) Hint(block);
                bool pressingMovement = block != null && block == previousBlock && LazyInput.GetDirection().sqrMagnitude > 0.15f;
                if (!pressingMovement) movementSince = -1f;
                else if (movementSince < 0f) movementSince = now;
                else if (now - movementSince > 0.7f) Hint(block);
            }

            if (workAt > -1f && now - workAt >= 0.27f)
            {
                if (refusalAt >= workAt - 0.12f) Hint(workRefusal);
                else if (block == null && player.PlayerWorkComponent?.ToolComponent?.IsActionActive != true) Hint(WorkTargetReason(player));
                workAt = -10f;
            }
            if (block != previousBlock && hint == previousBlock) hintUntil = 0f;
            previousBlock = block;

            displayedText = open ? block ?? (now < hintUntil ? hint : L.T("No input lock detected.")) :
                now < hintUntil ? hint : null;
            displayedRecovery = displayedText != null ? recovery : Recovery.None;
            UpdatePanel();
        }

        private static void UpdatePanel()
        {
            styled = false;
            if (displayedText == null) { panel.Hide(); return; }
            if (styleFailed) return;
            try
            {
                RectTransform layer = GameUi.Layer;
                if (layer == null || !layer.gameObject.activeInHierarchy) return;
                float width = Mathf.Min(410f, layer.rect.width - 24f);
                if (width < 160f || !panel.Begin(L.T("Control help"), new Vector2(14f, layer.rect.height * 0.5f), width)) return;
                panel.Window.SetAsLastSibling();
                panel.Label(displayedText);
                if (displayedRecovery != Recovery.None) panel.Button(RecoveryLabel(displayedRecovery), onClick: Recover);
                if (open) panel.Label(L.T("F9 saves diagnostics."), GameUi.TextKind.Hint);
                panel.End();
                styled = panel.Window.gameObject.activeInHierarchy;
                if (panel.CloseClicked()) Close();
            }
            catch (Exception ex)
            {
                styleFailed = true;
                panel.Hide();
                log.LogWarning("Control help panel: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void DrawMenu(GameUiPanel menu)
        {
            var player = LocalPlayer;
            if (!Enabled || !Live(player)) return;
            string block = CurrentBlock(player, out Recovery recovery);
            menu.Label(block ?? L.T("No input lock detected."));
            if (recovery != Recovery.None && menu.Button(RecoveryLabel(recovery))) Recover();
            menu.Label(L.T("F9 saves diagnostics."), GameUi.TextKind.Hint);
        }

        internal static void DrawPlain()
        {
            if (!Enabled || styled || displayedText == null) return;
            var area = new Rect(14f, Screen.height * 0.5f, Mathf.Min(370f, Screen.width - 28f), 140f);
            GUILayout.BeginArea(area, GUI.skin.box);
            GUILayout.Label(L.T("Control help"));
            GUILayout.Label(displayedText);
            if (displayedRecovery != Recovery.None && GUILayout.Button(RecoveryLabel(displayedRecovery))) Recover();
            if (GUILayout.Button(L.T("Close"))) Close();
            GUILayout.EndArea();
        }

        private static string RecoveryLabel(Recovery recovery)
        {
            switch (recovery)
            {
                case Recovery.Wake: return L.T("Wake up");
                case Recovery.StopRest: return L.T("Stop resting");
                case Recovery.StopWatching: return L.T("Release my scene view");
                case Recovery.LeaveScene: return L.T("Leave stuck scene");
                default: return L.T("Release work controls");
            }
        }

        private static void Close()
        {
            open = false;
            hintUntil = 0f;
            displayedText = null;
            panel.Hide();
        }

        private static void Recover()
        {
            var player = LocalPlayer;
            if (!Enabled || !Live(player)) return;
            CurrentBlock(player, out Recovery action);
            switch (action)
            {
                case Recovery.Wake:
                    CoopSleepSync.CancelSleep();
                    break;
                case Recovery.StopRest:
                    MainGame.PlayerData.energySystem.StopResting();
                    break;
                case Recovery.StopWatching:
                    CoopSceneShare.ReleaseView();
                    break;
                case Recovery.LeaveScene:
                    if (!CoopSceneShare.LeaveOwnedScene()) return;
                    break;
                case Recovery.StopWork:
                    player.PlayerWorkComponent.StopInteraction();
                    if (Locked(player, TakenControlType.ByWork)) player.SetControlTakenType(TakenControlType.ByWork, true);
                    player.PlayerInteractionComponent.SetPauseState(PlayerInteractionPauseType.ByWork, false);
                    break;
                default:
                    return;
            }
            CoopIncidentTimeline.Record("Control help recovery: " + action);
            Close();
        }
    }
}

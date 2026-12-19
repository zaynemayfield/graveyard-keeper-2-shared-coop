using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopWorkHold
    {
        internal static ConfigEntry<KeyCode> Key;

        private static ManualLogSource log;
        private static bool installed;
        private static PlayerController owner;
        private static GameScene scene;
        private static Wgo target;
        private static bool crafting;

        internal static void Init(ManualLogSource source) => log = source;

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.PropertyGetter(typeof(WorkPlayerState), nameof(WorkPlayerState.IsActive)),
                    transpiler: new HarmonyMethod(typeof(CoopWorkHold), nameof(ReplaceHeldKeyRead)));
                harmony.Patch(AccessTools.Method(typeof(PlayerWorkComponent), nameof(PlayerWorkComponent.TryStartInteraction)),
                    postfix: new HarmonyMethod(typeof(CoopWorkHold), nameof(AfterWorkStart)));
                installed = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Work hold is unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static IEnumerable<CodeInstruction> ReplaceHeldKeyRead(IEnumerable<CodeInstruction> instructions)
        {
            // Change the game's held work input only. Pressing F can also drop items or interact in menus.
            var read = AccessTools.Method(typeof(LazyInput), nameof(LazyInput.GetKey), new[] { typeof(GameKey) });
            var replacement = AccessTools.Method(typeof(CoopWorkHold), nameof(ReadWorkKey));
            bool patched = false;
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(read))
                {
                    instruction.operand = replacement;
                    patched = true;
                }
                yield return instruction;
            }
            if (!patched) throw new InvalidOperationException("The game's held work input changed.");
        }

        internal static void Update()
        {
            if (!installed || CoopDedicatedHost.Enabled) return;
            KeyCode key = Key.Value;
            if (key == KeyCode.None)
            {
                Reset();
                return;
            }
            if (Input.GetKeyDown(key)) Toggle();
            if (owner != null) CheckHeldTarget();
        }

        internal static bool Toggle()
        {
            if (owner != null)
            {
                Reset();
                CoopStatus.Announce(L.T("Work hold off"), seconds: 2f);
                return false;
            }

            var player = MainGame.Instance == null ? null : MainGame.PlayerController;
            if (!installed || CoopDedicatedHost.Enabled || Key.Value == KeyCode.None ||
                !CanUseWorkInput(player) || IsGameBinding(Key.Value)) return false;

            var work = player.PlayerWorkComponent;
            var candidate = work.Wgo != null && player.Ssm.CurState is WorkPlayerState
                ? work.Wgo : FindWorkTarget(player);
            if (candidate == null || !candidate.HasData || candidate.IsDespawning ||
                !candidate.Data.IsInteractable) return false;

            crafting = HasManualCraft(candidate.Data);
            if (!HasWork(candidate.Data)) return false;

            owner = player;
            scene = player.CurrentGameScene;
            target = candidate;
            CoopStatus.Announce(L.F("Work hold on · {0} to stop", Key.Value), seconds: 3f);
            return true;
        }

        private static bool IsGameBinding(KeyCode key)
        {
            foreach (var binding in LazyInput.GameBindings.keyBindings)
            {
                if (binding.keyCode == key || Array.IndexOf(binding.additionalKeyCodes ?? Array.Empty<KeyCode>(), key) >= 0)
                    return true;
            }
            return false;
        }

        private static bool CanUseWorkInput(PlayerController player)
        {
            return player != null && player.CurrentGameScene != null && player.IsControlsEnabled &&
                (player.Ssm?.CurState is FreePlayerState || player.Ssm?.CurState is WorkPlayerState) &&
                !player.PlayerData.HasOverheadItem &&
                player.PlayerInteractionComponent.BigDropUnderInteraction?.InteractionHandler.HasInteraction2() != true &&
                !MainGame.IsGamePaused && !CoopChat.IsOpen && !CoopPauseEntry.IsOpen &&
                !CoopKeyboard.IsOpen && !GameUiPanel.PadOwned && !CoopSceneShare.StoryOwnsScreen &&
                !CoopSleepSync.InPartyBed && !CoopSleepSync.Resting &&
                !CoopPartyCombat.Participating && LazySingleton<FightingGameController>.Instance.CurrentFightState != FightState.ActiveFight &&
                LazyInput.GetDirection().sqrMagnitude < 0.01f;
        }

        private static bool HasManualCraft(WgoData data)
            => data.CraftComponent.IsManualActualCraftable && data.CraftComponent.HasCraftsInQueue;

        private static bool HasHarvestWork(WgoData data)
        {
            var hp = data.HpComponent;
            var activity = data.Definition.playerHpActivityMod;
            return !hp.isDeathDelayed && (activity > 0 && hp.Hp > 0 || activity < 0 && hp.Hp < hp.MaxHpValue);
        }

        private static bool HasWork(WgoData data)
            => crafting ? HasManualCraft(data) : !HasManualCraft(data) && HasHarvestWork(data);

        private static bool RefillingDeposit(WgoData data) => !crafting && data.Definition.reviveOnDie &&
            data.Definition.playerHpActivityMod > 0 && data.HpComponent.isDeathDelayed;

        private static Wgo FindWorkTarget(PlayerController player)
        {
            var nearby = player.PlayerInteractionComponent.WgoUnderInteraction;
            var work = player.PlayerWorkComponent.FindWgoToWorkNoAssign(nearby == null ? null : new List<Wgo> { nearby });
            return nearby == null || nearby == work ? work : null;
        }

        private static bool CheckHeldTarget()
        {
            if (owner == null || MainGame.Instance == null || owner != MainGame.PlayerController || !CanUseWorkInput(owner) ||
                owner.CurrentGameScene != scene || target == null || target.IsDespawning || !target.HasData ||
                !target.Data.IsInteractable)
            {
                Reset();
                return false;
            }
            bool refilling = RefillingDeposit(target.Data);
            var current = owner.PlayerWorkComponent.Wgo;
            // Keep the hold armed through the native refill. With no selection, wait so F cannot start another job.
            if (refilling && current == null) return false;
            if ((refilling || HasWork(target.Data)) && (current == null ? FindWorkTarget(owner) : current) == target)
                return true;
            Reset();
            return false;
        }

        private static bool ReadWorkKey(GameKey key)
            => LazyInput.GetKey(key) || (key == GameKey.Action && owner != null && CheckHeldTarget());

        private static void AfterWorkStart(PlayerWorkComponent __instance, bool __result)
        {
            if (!__result && owner != null && __instance == owner.PlayerWorkComponent &&
                (target == null || !target.HasData || !RefillingDeposit(target.Data))) Reset();
        }

        internal static void Reset()
        {
            owner = null;
            target = null;
            scene = null;
        }
    }
}

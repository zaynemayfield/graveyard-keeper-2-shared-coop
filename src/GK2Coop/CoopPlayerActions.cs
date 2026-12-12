using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Presentation driven outside the native networked movement record.</summary>
    internal static class CoopPlayerActions
    {
        private const byte LineVisible = 1;
        private const byte FishBiting = 2;
        private const byte SermonSuccess = 1;
        private const byte SermonFailure = 2;
        private enum CombatSound : byte { None, Sword, Spear, BowAim, BowShot }
        private static FieldInfo ladderProgress, fishingSplash, sermonContainer;
        private static PlayerView planter, preacher;
        private static ushort plantCue, sermonCue, combatCue;
        private static float plantUntil, sermonUntil, combatUntil;
        private static byte sermonResult;
        private static CombatSound combatSound;
        private static bool combatGuarded;

        internal struct Frame
        {
            internal AnimationState Action;
            internal byte Pace, Fishing, Sermon;
            internal byte CombatLayer;
            internal int CombatState;
            internal byte CombatPhase;
            internal ushort PlantCue, SermonCue;
            internal ushort CombatCue;
            private CombatSound combatSound;
            internal float Climb;
            internal Vector3 Bob;

            internal bool Matches(Frame other) => !TransitionFrom(other) &&
                Pace == other.Pace && Climb == other.Climb && Bob == other.Bob && CombatPhase == other.CombatPhase;

            internal bool TransitionFrom(Frame other) => Action != other.Action || Fishing != other.Fishing ||
                PlantCue != other.PlantCue || Sermon != other.Sermon || SermonCue != other.SermonCue ||
                CombatLayer != other.CombatLayer || CombatState != other.CombatState || CombatCue != other.CombatCue;

            internal void Write(FastBufferWriter writer)
            {
                writer.WriteValueSafe((ushort)Action);
                writer.WriteValueSafe(Pace);
                writer.WriteValueSafe(Fishing);
                writer.WriteValueSafe(PlantCue);
                writer.WriteValueSafe(Sermon);
                writer.WriteValueSafe(SermonCue);
                writer.WriteValueSafe(CombatLayer);
                if (CombatLayer != 0)
                {
                    writer.WriteValueSafe(CombatState);
                    writer.WriteValueSafe(CombatPhase);
                }
                writer.WriteValueSafe(CombatCue);
                if (CombatCue != 0) writer.WriteValueSafe((byte)combatSound);
                if (Action == AnimationState.Climbing) writer.WriteValueSafe(Climb);
                if ((Fishing & LineVisible) != 0) writer.WriteValueSafe(Bob);
            }

            internal static bool TryRead(FastBufferReader reader, out Frame frame)
            {
                frame = default;
                reader.ReadValueSafe(out ushort action);
                frame.Action = (AnimationState)action;
                reader.ReadValueSafe(out frame.Pace);
                reader.ReadValueSafe(out frame.Fishing);
                reader.ReadValueSafe(out frame.PlantCue);
                reader.ReadValueSafe(out frame.Sermon);
                reader.ReadValueSafe(out frame.SermonCue);
                reader.ReadValueSafe(out frame.CombatLayer);
                if (!Allowed(frame.Action) || frame.Pace > 20 || frame.Fishing > 3 ||
                    frame.Fishing != 0 && !IsFishing(frame.Action) || frame.Sermon > SermonFailure ||
                    frame.CombatLayer > 2) return false;
                if (frame.CombatLayer != 0)
                {
                    reader.ReadValueSafe(out frame.CombatState);
                    reader.ReadValueSafe(out frame.CombatPhase);
                    if (frame.CombatState == 0) return false;
                }
                reader.ReadValueSafe(out frame.CombatCue);
                if (frame.CombatCue != 0)
                {
                    reader.ReadValueSafe(out byte sound);
                    if (sound == 0 || sound > (byte)CombatSound.BowShot) return false;
                    frame.combatSound = (CombatSound)sound;
                }
                if (frame.Action == AnimationState.Climbing)
                {
                    reader.ReadValueSafe(out frame.Climb);
                    if (!(Mathf.Abs(frame.Climb) <= 8192f)) return false;
                }
                if ((frame.Fishing & LineVisible) != 0)
                {
                    reader.ReadValueSafe(out frame.Bob);
                    if (!(frame.Bob.sqrMagnitude <= 400f)) return false;
                }
                return true;
            }

            internal void SetCombatCue(float now)
            {
                if (now >= combatUntil) return;
                CombatCue = combatCue;
                combatSound = CoopPlayerActions.combatSound;
            }

            internal void PlayCombatSound(PlayerAnimation animation)
            {
                string sound = combatSound == CombatSound.Sword ? "sword_attack" :
                    combatSound == CombatSound.Spear ? "spear_attack" :
                    combatSound == CombatSound.BowShot ? "bow_aim_shot" : "bow_aim_start";
                LazyAudio.PlayAtGameObject(sound, animation.transform, SpatialType.sound3D, checkDelay: false);
            }
        }

        internal sealed class Display
        {
            private Frame previous;
            private bool overridden;
            private float climbPhase;
            private float sermonVisibleUntil;
            internal ushort PlayedCombatCue { get; private set; }

            internal Display(ushort playedCombatCue = 0) { PlayedCombatCue = playedCombatCue; }

            internal void Draw(PlayerView view, PlayerData data, Frame frame, bool workGuarded = true)
            {
                var animation = view?.PlayerAnimation;
                if (!animation || !animation.Animator || data == null) return;
                var animator = animation.Animator;
                AnimationState action = frame.Action;
                if (IsCombat(action) && !CanDrawCombat(action) || IsWork(action) && !workGuarded)
                    action = AnimationState.Idle;
                AnimationState desired = action == AnimationState.Climbing || action == AnimationState.Idle
                    ? data.charState.Value : action;
                bool startsClimb = action == AnimationState.Climbing && previous.Action != AnimationState.Climbing;
                if (startsClimb) climbPhase = frame.Climb;
                if (action == AnimationState.Climbing)
                {
                    climbPhase = Mathf.Lerp(climbPhase, frame.Climb, 1f - Mathf.Exp(-24f * Time.unscaledDeltaTime));
                    // Match LadderClimbController, which uses the actual controller layer name.
                    animator.Play(animator.GetLayerName(0) + ".Climb", 0, climbPhase);
                }
                else if (previous.Action == AnimationState.Climbing)
                {
                    animator.Play(animator.GetLayerName(0) + ".Idle", 0, 0f);
                }
                if ((overridden || action != AnimationState.Idle) && animation.GetState() != desired)
                    animation.SetState(desired);
                if (IsCombat(previous.Action) && !IsCombat(action)) animation.CancelBowAimLoop();
                overridden = action != AnimationState.Idle;

                if (combatGuarded && (frame.CombatLayer != 0 || previous.CombatLayer != 0))
                    DrawCombatLayer(animation, frame);
                if (combatGuarded && frame.CombatCue != 0 && frame.CombatCue != PlayedCombatCue)
                {
                    PlayedCombatCue = frame.CombatCue;
                    frame.PlayCombatSound(animation);
                }
                if (frame.Pace != previous.Pace)
                    animation.SetWalkAnimationSpeedMultiplier(1.5f * (1f + frame.Pace * 0.1f));
                if (action == AnimationState.Planting && (previous.Action != action || frame.PlantCue != previous.PlantCue))
                    WorldFX.Spawn(view.transform.position, "planting");
                if (IsFishing(action) || IsFishing(previous.Action))
                    DrawFishing(view, frame);
                if (frame.Sermon != previous.Sermon || frame.SermonCue != previous.SermonCue)
                {
                    DrawSermon(view, frame.Sermon);
                    sermonVisibleUntil = frame.Sermon == 0 ? 0f : Time.unscaledTime + 2f;
                }
                else if (sermonVisibleUntil != 0f && Time.unscaledTime >= sermonVisibleUntil)
                {
                    DrawSermon(view, 0);
                    sermonVisibleUntil = 0f;
                }
                previous = frame;
            }

            private void DrawCombatLayer(PlayerAnimation animation, Frame frame)
            {
                int layer = CombatAnimatorLayer(frame.CombatLayer);
                int oldLayer = CombatAnimatorLayer(previous.CombatLayer);
                if (oldLayer != 0 && oldLayer != layer)
                {
                    animation.SetLayerWeight(oldLayer, 0f);
                    animation.CancelBowAimLoop();
                }
                var animator = animation.Animator;
                if (layer == 0 || animator.layerCount <= layer || !animator.HasState(layer, frame.CombatState)) return;
                animation.SetLayerWeight(layer, 1f);
                // Let the animator advance between poses. Repeatedly seeking into the same
                // swing can cross an animation event twice on a jittery link.
                if (frame.CombatState != previous.CombatState || layer != oldLayer ||
                    frame.CombatPhase + 38 < previous.CombatPhase)
                    animator.Play(frame.CombatState, layer, frame.CombatPhase / 255f);
            }

            private void DrawFishing(PlayerView view, Frame frame)
            {
                var container = view.FishingContainer;
                if (!container) return;
                bool show = (frame.Fishing & LineVisible) != 0;
                bool wasShown = (previous.Fishing & LineVisible) != 0;
                if (container.gameObject.activeSelf != show) container.gameObject.SetActive(show);
                if (!show)
                {
                    if (IsFishing(previous.Action) && !IsFishing(frame.Action) && container.Bob && container.CastStartPoint)
                        container.Bob.transform.position = container.CastStartPoint.position;
                    return;
                }
                if (!container.Bob) return;
                var bob = container.Bob.transform;
                var player = view.GetComponentInParent<PlayerController>();
                if (!player) return;
                Vector3 target = player.transform.position + frame.Bob;
                bob.position = !wasShown ? target :
                    Vector3.Lerp(bob.position, target, 1f - Mathf.Exp(-24f * Time.unscaledDeltaTime));
                if ((!wasShown || (frame.Fishing & FishBiting) != 0 && (previous.Fishing & FishBiting) == 0) &&
                    view.PlayerAnimation.Animator.TryGetComponent<FXContainerEventListener>(out var effects))
                {
                    var fishing = player.FishingComponent;
                    if (fishing && fishingSplash?.GetValue(fishing) is Transform splash && splash)
                    {
                        splash.position = target;
                        effects.PlayFx("fishing_catch");
                    }
                }
            }
        }

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            ladderProgress = AccessTools.Field(typeof(LadderClimbController), "progress");
            fishingSplash = AccessTools.Field(typeof(PlayerFishingComponent), "fishingCatchFx");
            sermonContainer = AccessTools.Field(typeof(PlayerView), "sermonContainer");
            Patch(harmony, log, typeof(GardenInteractionHandler), nameof(GardenInteractionHandler.PlayPlantingFeedback), nameof(Planting), false);
            Patch(harmony, log, typeof(PlayerView), nameof(PlayerView.FinishSermon), nameof(SermonEnded), false);
            Patch(harmony, log, typeof(PlayerView), nameof(PlayerView.DisplayFishingRope), nameof(LocalFishingEvent), true);
            Patch(harmony, log, typeof(PlayerController), nameof(PlayerController.SetControlTakenType), nameof(TravelStarted), false);
            Patch(harmony, log, typeof(PlayerWorkComponent), nameof(PlayerWorkComponent.TryStartInteraction), nameof(WorkStarted), false);
            Patch(harmony, log, typeof(CraftInteractionHandler), nameof(CraftInteractionHandler.Interact), nameof(WorkshopOpened), false);
            combatGuarded = Patch(harmony, log, typeof(PlayerAnimation), nameof(PlayerAnimation.OnSwordAttack), nameof(LocalCombatEvent), true) &
                Patch(harmony, log, typeof(PlayerAnimation), nameof(PlayerAnimation.OnSpearAttack), nameof(LocalCombatEvent), true) &
                Patch(harmony, log, typeof(PlayerAnimation), nameof(PlayerAnimation.OnBowAimStart), nameof(LocalCombatEvent), true) &
                Patch(harmony, log, typeof(PlayerAnimation), nameof(PlayerAnimation.OnBowAimShot), nameof(LocalCombatEvent), true);
        }

        private static bool Patch(Harmony harmony, ManualLogSource log, Type owner, string method, string hook, bool prefix)
        {
            try
            {
                var patch = new HarmonyMethod(typeof(CoopPlayerActions), hook);
                var target = AccessTools.DeclaredMethod(owner, method);
                harmony.Patch(target, prefix: prefix ? patch : null, postfix: prefix ? null : patch);
                return true;
            }
            catch (Exception ex)
            {
                log.LogWarning($"Remote animation hook {method}: {Plugin.Unwrap(ex).Message}");
                return false;
            }
        }

        private static bool LocalFishingEvent(PlayerView __instance) =>
            NetworkManager.Singleton?.IsListening != true || MainGame.PlayerController?.View == __instance;

        private static void TravelStarted(PlayerController __instance, TakenControlType t, bool isEnabled)
        {
            if (t == TakenControlType.ByTeleport && !isEnabled && __instance == MainGame.PlayerController)
                InterruptFishing(__instance);
        }

        internal static void InterruptFishing(PlayerController player)
        {
            var fishing = player?.FishingComponent;
            if (NetworkManager.Singleton?.IsListening != true || CoopPlayerContext.IsActive ||
                !fishing || player.IsControlEnabledByType(TakenControlType.ByFishing)) return;

            // The cast and catch routines otherwise keep running against the old spot and
            // can reopen the fishing window after the player has arrived somewhere else.
            fishing.StopAllCoroutines();
            fishing.MiniGame?.CancelGame();
            fishing.MiniGame = null;
            fishing.StopActivity();
        }

        private static bool LocalCombatEvent(PlayerAnimation __instance, MethodBase __originalMethod)
        {
            if (NetworkManager.Singleton?.IsListening != true) return true;
            // Only the local native callback can spend stamina or use a weapon. Remote
            // sounds come from the actor's numbered cue, independent of animator seeks.
            if (MainGame.PlayerController?.View?.PlayerAnimation != __instance) return false;
            if (!combatGuarded || CoopSceneShare.Replaying) return true;
            combatSound = __originalMethod.Name == nameof(PlayerAnimation.OnSwordAttack) ? CombatSound.Sword :
                __originalMethod.Name == nameof(PlayerAnimation.OnSpearAttack) ? CombatSound.Spear :
                __originalMethod.Name == nameof(PlayerAnimation.OnBowAimShot) ? CombatSound.BowShot : CombatSound.BowAim;
            if (++combatCue == 0) combatCue++;
            combatUntil = Time.unscaledTime + 0.6f;
            return true;
        }

        private static void Planting()
        {
            if (NetworkManager.Singleton?.IsListening != true || CoopPlayerContext.IsActive) return;
            planter = MainGame.PlayerController?.View;
            plantCue++;
            plantUntil = Time.unscaledTime + 0.38f;
        }

        private static void SermonEnded(PlayerView __instance, bool isSuccess)
        {
            if (!LocalFishingEvent(__instance) || NetworkManager.Singleton?.IsListening != true || CoopSceneShare.Replaying) return;
            preacher = __instance;
            sermonCue++;
            sermonResult = isSuccess ? SermonSuccess : SermonFailure;
            sermonUntil = Time.unscaledTime + 1.8f;
        }

        private static void DrawSermon(PlayerView view, byte result)
        {
            if (!(sermonContainer?.GetValue(view) is Transform container) || !container) return;
            container.gameObject.SetActive(result != 0);
            if (result != 0) view.FinishSermon(result == SermonSuccess);
        }

        internal static void HideSermon(PlayerView view)
        {
            if (view) DrawSermon(view, 0);
        }

        private static void WorkStarted(PlayerWorkComponent __instance, bool __result)
        {
            var player = MainGame.PlayerController;
            if (__result && player?.PlayerWorkComponent == __instance) ClearGardenSelection(player, __instance.Wgo?.Data);
        }

        private static void WorkshopOpened(PlayerController interactor, Wgo ___assignedWgo, bool __result)
        {
            if (__result && interactor == MainGame.PlayerController) ClearGardenSelection(interactor, ___assignedWgo?.Data);
        }

        private static void ClearGardenSelection(PlayerController player, WgoData target)
        {
            if (NetworkManager.Singleton?.IsListening != true || CoopPlayerContext.IsActive || target == null ||
                CoopGardenSync.IsPlot(target)) return;
            var data = player?.PlayerData;
            if (data?.HasInteractingItem == true && (data.interactingItem.IsSeed || data.interactingItem.IsFertilizer))
                data.RemoveInteractingItem();
        }

        internal static void Reset()
        {
            planter = preacher = null;
            plantUntil = sermonUntil = combatUntil = 0f;
            plantCue = sermonCue = combatCue = 0;
            sermonResult = 0;
        }

        internal static Frame ReadLocal(PlayerController player, AnimationState movement, bool workGuarded)
        {
            var view = player?.View;
            var animation = view?.PlayerAnimation;
            if (!animation || CoopSceneShare.Replaying) return default;
            var frame = new Frame();
            var visible = animation.GetState();
            float now = Time.unscaledTime;
            var ladder = player.LadderClimbController;
            var energy = player.PlayerData?.energySystem;
            if (ladder && ladder.IsClimbActive && ladderProgress?.GetValue(ladder) is float phase)
            {
                frame.Action = AnimationState.Climbing;
                frame.Climb = phase;
            }
            else if (IsFishing(visible))
            {
                frame.Action = visible;
                var fishing = view.FishingContainer;
                if (fishing && fishing.gameObject.activeInHierarchy && fishing.Bob)
                {
                    Vector3 offset = fishing.Bob.transform.position - player.transform.position;
                    if (offset.sqrMagnitude <= 400f)
                    {
                        frame.Fishing = LineVisible;
                        frame.Bob = offset;
                        if (player.FishingComponent?.MiniGame?.CurrentStage == FishingMiniGame.Stage.Biting)
                            frame.Fishing |= FishBiting;
                    }
                }
            }
            else if (workGuarded && IsWork(visible) && player.PlayerWorkComponent?.ToolComponent?.IsActionActive == true)
                frame.Action = visible;
            else if (view == planter && now < plantUntil)
            {
                frame.Action = AnimationState.Planting;
                frame.PlantCue = plantCue;
            }
            else if (energy?.IsResting == true || energy?.IsSleeping == true)
                frame.Action = AnimationState.Wait;
            else if (IsCombat(visible) && CanDrawCombat(visible) || CoopSceneShare.StoryOwnsScreen && IsScripted(visible))
                frame.Action = visible;

            if (movement == AnimationState.Walk && frame.Action == AnimationState.Idle)
                frame.Pace = CoopInventoryRules.LocalWalkPace;
            if (combatGuarded && (frame.Action == AnimationState.Idle || IsCombat(frame.Action)))
            {
                ReadCombatLayer(animation.Animator, ref frame);
                frame.SetCombatCue(now);
            }
            if (view == preacher && now < sermonUntil)
            {
                frame.Sermon = sermonResult;
                frame.SermonCue = sermonCue;
            }
            return frame;
        }

        private static int CombatAnimatorLayer(byte layer) => layer == 0 ? 0 :
            layer == 1 ? (int)AnimationComponent.Layers.SwordAttack : (int)AnimationComponent.Layers.BowAttack;

        private static void ReadCombatLayer(Animator animator, ref Frame frame)
        {
            for (byte selected = 1; selected <= 2; selected++)
            {
                int layer = CombatAnimatorLayer(selected);
                if (animator.layerCount <= layer || animator.GetLayerWeight(layer) < 0.5f) continue;
                var state = animator.GetCurrentAnimatorStateInfo(layer);
                if (state.fullPathHash == 0) continue;
                frame.CombatLayer = selected;
                frame.CombatState = state.fullPathHash;
                float progress = state.loop ? Mathf.Repeat(state.normalizedTime, 1f) : Mathf.Clamp01(state.normalizedTime);
                frame.CombatPhase = (byte)Mathf.RoundToInt(progress * 255f);
                break;
            }
        }

        private static bool IsFishing(AnimationState state) =>
            state >= AnimationState.FishingStart && state <= AnimationState.FishingCatch;

        private static bool IsWork(AnimationState state) =>
            state >= AnimationState.ToolAxe && state <= AnimationState.ToolHammer || state == AnimationState.WorkHands;

        private static bool IsCombat(AnimationState state) =>
            state >= AnimationState.AttackCommon && state <= AnimationState.AttackMelee ||
            state == AnimationState.Death || state == AnimationState.FocusedWalk;

        private static bool CanDrawCombat(AnimationState state) =>
            combatGuarded && (state != AnimationState.Death || CoopRemoteBodyGuard.Enabled);

        private static bool IsScripted(AnimationState state) => state == AnimationState.Wait || state == AnimationState.Bath;

        private static bool Allowed(AnimationState state) => state == AnimationState.Idle ||
            state == AnimationState.Climbing || state == AnimationState.Planting ||
            IsScripted(state) || IsFishing(state) || IsWork(state) || IsCombat(state);
    }
}

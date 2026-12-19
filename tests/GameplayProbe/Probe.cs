using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using UnityEngine;

// Temporary integration-test plugin. Never include in a release package.
// Commands run on Unity's main thread against a disposable AutoStartNewGame session.
[BepInPlugin("com.fabio.gk2coop.gameplayprobe", "GK2 Gameplay Probe", "0.1.0")]
public sealed partial class GameplayProbe : BaseUnityPlugin
{
    private static bool holdBootstrapAcks;
    private static bool holdTransferRequests;
    private static bool holdTransferReceipts;
    private static int captureDefenseRun;
    private static bool HoldBootstrapAck() => !holdBootstrapAcks;
    private static bool HoldTransferReceipt(byte[] packet) => !holdTransferReceipts || packet[0] != 3;
    private static bool HoldTransferRequest(Unity.Netcode.FastBufferReader reader)
    {
        if (!holdTransferRequests) return true;
        int position = reader.Position;
        reader.ReadValueSafe(out byte kind);
        reader.Seek(position);
        return kind >= 3 && kind != 6;
    }
    private static int delayedAppearanceAttempts;
    private static bool DelayAppearanceDraw(ref bool __result)
    {
        if (delayedAppearanceAttempts <= 0) return true;
        delayedAppearanceAttempts--;
        __result = false;
        return false;
    }

    private static void PatchTestPrefix(MethodInfo target, string prefix)
        => PatchTestMethod(target, prefix, isPrefix: true);

    private static void PatchTestPostfix(MethodInfo target, string postfix)
        => PatchTestMethod(target, postfix, isPrefix: false);

    private static void PatchTestMethod(MethodInfo target, string callback, bool isPrefix)
    {
        Type harmonyType = T("HarmonyLib.Harmony"), methodType = T("HarmonyLib.HarmonyMethod");
        object harmony = Activator.CreateInstance(harmonyType, "gk2.reliability." + callback);
        object descriptor = Activator.CreateInstance(methodType, typeof(GameplayProbe).GetMethod(callback, Flags));
        var patch = harmonyType.GetMethods().Single(m => m.Name == "Patch" && m.GetParameters().Length == 5);
        patch.Invoke(harmony, new[] { (object)target, isPrefix ? descriptor : null, isPrefix ? null : descriptor, null, null });
    }
    private string commandPath;
    private float nextPoll;
    private string scheduled;
    private long dueTicks;
    private string continueSlot;
    private bool menuConnectAllowed;
    private bool continueStarted;
    private float nextContinueCheck;
    // Quiet mode: tests running beside someone's own game stay a small, silent, slow window.
    private bool quiet;
    private static UIVendorWindowData vendorWindow;
    private static Trading vendorTrading;
    private float nextQuiet;
    // A slow game on purpose (fps|3): what a hitch or a busy PC does to the mod's input timing.
    private static int slowFps;
    private static byte[] lastTransferRequest;
    private static bool forceTransferOverflow, overflowPatched;
    private static void TransferOverflowPrefix(ref int __state)
    {
        __state=-1;
        if(!forceTransferOverflow || MainGame.PlayerData==null) return;
        forceTransferOverflow=false;__state=MainGame.PlayerData.inventory.Data.InventorySize;
        MainGame.PlayerData.inventory.Data.InventorySize=0;
    }
    private static void TransferOverflowFinalizer(int __state)
    {
        if(__state>=0 && MainGame.PlayerData!=null) MainGame.PlayerData.inventory.Data.InventorySize=__state;
    }
    private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    private void Awake()
    {
        continueSlot = Environment.GetEnvironmentVariable("GK2COOP_TEST_CONTINUE_SLOT");
        menuConnectAllowed = Environment.GetEnvironmentVariable("GK2COOP_TEST_MENU_CONNECT") == "1";
        quiet = Environment.GetEnvironmentVariable("GK2COOP_TEST_QUIET") == "1";
        KeepQuiet();
        if (!string.IsNullOrEmpty(continueSlot) &&
            !System.Text.RegularExpressions.Regex.IsMatch(continueSlot, @"^GK2Coop_Test_[A-Za-z0-9_]+$"))
        {
            Logger.LogError("Probe refused an unsafe test save slot name.");
            enabled = false;
            return;
        }
        string config = File.ReadAllText(Path.Combine(Paths.ConfigPath, "com.fabio.gk2coop.cfg"));
        if (string.IsNullOrEmpty(continueSlot) && !menuConnectAllowed &&
            !System.Text.RegularExpressions.Regex.IsMatch(config, @"(?m)^AutoStartNewGame\s*=\s*true\s*$"))
        {
            Logger.LogWarning("Probe disabled: only disposable AutoStartNewGame runs are allowed.");
            enabled = false;
            return;
        }
        commandPath = Path.Combine(Paths.BepInExRootPath, "GK2Coop.Probe.command");
        if (Environment.GetEnvironmentVariable("GK2COOP_TEST_TRACE_HUD") == "1") TraceNotificationHud();
        Logger.LogInfo("Temporary gameplay probe ready." + (continueSlot == null ? "" : " Test continuation slot: " + continueSlot));
    }

    private void KeepQuiet()
    {
        if (!quiet || Time.unscaledTime < nextQuiet) return;
        nextQuiet = Time.unscaledTime + 0.5f;
        try
        {
            AudioListener.volume = 0f;
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = slowFps > 0 ? slowFps : Application.isBatchMode ? 10 : 20;
            Application.runInBackground = true;
            if (!Application.isBatchMode && (Screen.fullScreenMode != FullScreenMode.Windowed || Screen.width > 640))
            {
                Screen.SetResolution(640, 360, FullScreenMode.Windowed);
            }
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Quiet mode: " + ex.Message);
        }
    }

    // The test's language (GK2COOP_TEST_LANG), set once the game's settings exist: all test games
    // share one registry, and a game started while another had switched languages would otherwise
    // start in that one.
    private bool testLangApplied;
    private float nextTestLangCheck;

    private void ApplyTestLanguage()
    {
        if (testLangApplied || Time.unscaledTime < nextTestLangCheck) return;
        nextTestLangCheck = Time.unscaledTime + 0.5f;
        string lang = Environment.GetEnvironmentVariable("GK2COOP_TEST_LANG");
        if (string.IsNullOrEmpty(lang)) { testLangApplied = true; return; }
        try
        {
            object settings = G(Named("GameSettings"), "Instance");
            if (settings == null) return;
            if (Convert.ToString(G(Named("LLBase"), "CurrentLang")) != lang)
            {
                settings.GetType().GetField("language", Flags).SetValue(settings, lang);
                settings.GetType().GetMethod("ApplyLanguageSettings", Flags).Invoke(settings, new object[] { false });
            }
            testLangApplied = true;
        }
        catch (Exception)
        {
            // The game is not far enough yet; try again shortly.
        }
    }

    // Pictures: a run of frames at a steady pace, for a short GIF ("burst|folder|count|seconds").
    private static string burstFolder;
    private static int burstLeft;
    private static int burstIndex;
    private static float burstEvery;
    private static float burstNext;

    // Pictures: a pose held every frame (the player controller sets Idle again when not moving).
    private static object heldPose;
    private static WgoData soloWorkTarget;
    private static string animationFile;
    private static float animationEnd, nextAnimationFrame;
    private static readonly StringBuilder animationRows = new StringBuilder();
    private static string animationPicture, animationPicturePose;
    private static ulong animationPictureOwner;
    private static readonly Dictionary<string, int> combatEffects = new Dictionary<string, int>();
    private static readonly Dictionary<string, int> combatBlinks = new Dictionary<string, int>();
    private static readonly Dictionary<int, int> swordEvents = new Dictionary<int, int>();
    private static readonly Dictionary<int, int> swordSounds = new Dictionary<int, int>();
    private static readonly Dictionary<string, int> swordContacts = new Dictionary<string, int>();
    private static bool combatEventsInstalled;
    private static GameObject testLadder;

    private static void CountCombatEffect(SGuid guid)
    {
        string id = guid.ToString();
        combatEffects[id] = combatEffects.TryGetValue(id, out int count) ? count + 1 : 1;
    }

    private static void CountSwordEvent(PlayerAnimation __instance)
    {
        int id = __instance.GetInstanceID();
        swordEvents[id] = swordEvents.TryGetValue(id, out int count) ? count + 1 : 1;
    }

    private static void CountSwordSound(string id, Transform obj)
    {
        if (id != "sword_attack" || !obj || !obj.TryGetComponent<PlayerAnimation>(out var animation)) return;
        int actor = animation.GetInstanceID();
        swordSounds[actor] = swordSounds.TryGetValue(actor, out int count) ? count + 1 : 1;
    }

    private static void CountSwordContact(Collider other)
    {
        var target = other.GetComponentInParent<Wgo>();
        if (!target) return;
        string id = target.CombatEntityUID.ToString();
        swordContacts[id] = swordContacts.TryGetValue(id, out int count) ? count + 1 : 1;
    }

    private static void CountCombatBlink(DamageEffectComponent __instance)
    {
        string id = G(__instance, "attachedSguid")?.ToString();
        if (string.IsNullOrEmpty(id)) return;
        combatBlinks[id] = combatBlinks.TryGetValue(id, out int count) ? count + 1 : 1;
    }

    private static bool PauseTestCombatAi() => false;

    private static void ResetCombatEvents()
    {
        if (!combatEventsInstalled)
        {
            PatchTestPrefix(typeof(DamageEffectComponent).GetMethod(nameof(DamageEffectComponent.TryPlayEffect),
                new[] { typeof(SGuid), typeof(Vector3), typeof(Vector3), typeof(DamageEffectSettings) }), nameof(CountCombatEffect));
            PatchTestPrefix(typeof(PlayerAnimation).GetMethod(nameof(PlayerAnimation.OnSwordAttack)), nameof(CountSwordEvent));
            PatchTestPrefix(typeof(LazyBearTechnology.LazyAudio).GetMethod("PlayAtGameObject",
                new[] { typeof(string), typeof(Transform), typeof(LazyBearTechnology.SpatialType), typeof(bool) }), nameof(CountSwordSound));
            PatchTestPrefix(typeof(SwordHitBox).GetMethod("OnTriggerEnter", Flags), nameof(CountSwordContact));
            PatchTestPrefix(typeof(DamageEffectComponent).GetMethod("PlayColorBlink", Flags), nameof(CountCombatBlink));
            combatEventsInstalled = true;
        }
        combatEffects.Clear();
        combatBlinks.Clear();
        swordEvents.Clear();
        swordSounds.Clear();
        swordContacts.Clear();
    }

    private static IEnumerator StartCombatSwing(long startAt, bool swing, string screenshot)
    {
        while (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() < startAt) yield return null;
        var controller = MainGame.PlayerController;
        if (swing) controller.Ssm.ForceEnterState<AttackSwordDefaultPlayerState>();
        if (!string.IsNullOrEmpty(screenshot))
        {
            yield return new WaitForSecondsRealtime(0.13f);
            T("UnityEngine.ScreenCapture").GetMethod("CaptureScreenshot", new[] { typeof(string) }).Invoke(null, new object[] { screenshot });
        }
    }

    private static IEnumerator DriveMovement(Vector2 direction)
    {
        var controller = MainGame.PlayerController;
        float until = Time.unscaledTime + 1f;
        while (controller && controller.IsControlsEnabled && Time.unscaledTime < until)
        {
            controller.PhysicalBody.MoveByDirection(direction);
            yield return new WaitForFixedUpdate();
        }
    }

    private static IEnumerator DefendCapturePoint(Vector2 point, float seconds, int run)
    {
        var player = MainGame.PlayerController;
        var fight = LazyBearTechnology.LazySingleton<FightingGameController>.Instance;
        string level = fight.CurrentLevelId;
        var keys = (IList)G(T("GK2Coop.CoopInput"), "injected");
        var attack = typeof(LazyBearTechnology.GameKey).GetField("Attack").GetValue(null);
        float until = Time.unscaledTime + seconds;
        float nextSwing = 0f, nextHeal = 0f, nextTarget = 0f;
        Wgo enemy = null;
        var interval = new WaitForFixedUpdate();
        while (run == captureDefenseRun && player && fight.CurrentFightState == FightState.ActiveFight && fight.CurrentLevelId == level &&
            Time.unscaledTime < until && MainGame.PlayerData.hpComponent.Hp > 0)
        {
            if (player.IsControlsEnabled)
            {
                float now = Time.unscaledTime;
                var world = player.transform.position;
                var here = new Vector2(world.x, world.z);
                var center = point - here;
                if (now >= nextHeal && MainGame.PlayerData.hpComponent.Hp < 70)
                {
                    nextHeal = now + 0.8f;
                    var potion = MainGame.PlayerData.Inventory.GetItemById("heal_potion");
                    if (potion != null && !potion.IsEmpty) MainGame.PlayerData.UseItem(potion);
                }
                if (now >= nextTarget)
                {
                    nextTarget = now + 0.2f;
                    enemy = fight.TargetsDatabase.AllTargets
                        .Where(target => target.Team == LazyConsts.Fighting.TeamType.WildZombie)
                        .Select(target => target.entity).OfType<Wgo>()
                        .Where(target => target && target.CombatEntityHpComponent?.Hp > 0 &&
                            Vector3.SqrMagnitude(target.transform.position - world) <= 9f)
                        .OrderBy(target => Vector3.SqrMagnitude(target.transform.position - world)).FirstOrDefault();
                }
                if (center.sqrMagnitude > 1.44f)
                {
                    player.PhysicalBody.MoveByDirection(center.normalized);
                }
                else if (enemy && now >= nextSwing)
                {
                    var at = enemy.transform.position;
                    var aim = new Vector2(at.x, at.z) - here;
                    if (aim.sqrMagnitude < 3.61f && aim.sqrMagnitude > 0.01f)
                    {
                        player.PhysicalBody.SetFacingDirection(aim.normalized);
                        keys.Add(attack);
                        nextSwing = now + 0.45f;
                    }
                    else if ((new Vector2(at.x, at.z) - point).sqrMagnitude < 2.25f)
                        player.PhysicalBody.MoveByDirection(aim.normalized);
                }
            }
            yield return interval;
        }
    }

    private void LateUpdate()
    {
        if (animationFile == null || Time.unscaledTime < nextAnimationFrame) return;
        if (Time.unscaledTime >= animationEnd)
        {
            File.WriteAllText(animationFile, animationRows.ToString());
            animationFile = null;
            return;
        }
        nextAnimationFrame = Time.unscaledTime + 0.04f;
        var net = Unity.Netcode.NetworkManager.Singleton;
        foreach (var component in (Component[])T("GK2Coop.CoopBodies").GetMethod("All", Flags).Invoke(null, null))
        {
            if (!(component is PlayerPhysicalBody body) || !body.gameObject.activeInHierarchy) continue;
            var data = G(body, "playerData") as PlayerData;
            if (net == null || data == null) continue;
            bool local = ReferenceEquals(data, MainGame.PlayerData);
            object[] owner = { data, 0UL };
            if (!local && !(bool)T("GK2Coop.CoopHud").GetMethod("TryResolveClientId", Flags).Invoke(null, owner)) continue;
            var animation = body.PlayerView?.PlayerAnimation;
            if (animation == null || !(G(animation, "animator") is Animator animator)) continue;
            var clip = string.Join("+", animator.GetCurrentAnimatorClipInfo(0).Select(state => state.clip.name));
            var preset = G(animation, "skinPreset") as SkinPresetGK2;
            var armor = G(T("PlayerSkinHelper"), "ArmorPreset") as SkinPresetGK2;
            int ownerLayer = -1;
            foreach (int layer in new[] { 7, 8, 9, 10, 18 })
                if (animator.layerCount > layer && animator.GetLayerWeight(layer) > 0.5f) ownerLayer = layer;
            string combat = "";
            foreach (int layer in new[] { 11, 12 })
                if (animator.layerCount > layer && animator.GetLayerWeight(layer) > 0.5f)
                    combat += string.Join("+", animator.GetCurrentAnimatorClipInfo(layer).Select(state => state.clip.name));
            ulong ownerId = local ? net.LocalClientId : (ulong)owner[1];
            var carryViews = new List<DropViewAtomMesh> { G(animation, "dropView") as DropViewAtomMesh };
            var extraCarryViews = typeof(AnimationComponentBase).GetField("extraOverheadDropViews", Flags);
            if (extraCarryViews?.GetValue(animation) is IEnumerable<DropViewAtomMesh> extras) carryViews.AddRange(extras);
            var visibleCarry = carryViews.Where(drop => drop && drop.gameObject.activeInHierarchy &&
                drop.MeshElement && drop.MeshElement.gameObject.activeInHierarchy).Select(drop => drop.MeshElement).ToArray();
            string carried = string.Join("+", visibleCarry.Select(element => element.name.Replace("(Clone)", "")));
            string carryPalette = string.Join("+", visibleCarry.Select(element =>
                element.object3D?.Object3DMeshes?.FirstOrDefault()?.GetSubMesh(0)?.LutTexture?.name ?? ""));
            bool overhead = animator.GetLayerWeight((int)AnimationComponent.Layers.Overhead) > 0.5f;
            bool visibleLine = body.PlayerView.FishingContainer?.gameObject.activeInHierarchy == true;
            bool visibleArmor = armor != null && preset?.body?.id == armor.body?.id;
            float phase = animator.GetCurrentAnimatorStateInfo(0).normalizedTime;
            bool sermon = G(body.PlayerView, "sermonContainer") is Transform s && s.gameObject.activeInHierarchy;
            var facing = body.PlayerView.GetAnimationDirection();
            var weapon = local ? MainGame.PlayerController.AttackComponent.weapon?.ItemDef?.id : "";
            var position = body.transform.position;
            swordEvents.TryGetValue(animation.GetInstanceID(), out int swordCount);
            swordSounds.TryGetValue(animation.GetInstanceID(), out int swordSoundCount);
            combatEffects.TryGetValue(body.CombatEntityUID.ToString(), out int hitCount);
            combatBlinks.TryGetValue(body.CombatEntityUID.ToString(), out int blinkCount);
            animationRows.AppendLine(FormattableString.Invariant(
                $"{Time.unscaledTime:F3},{ownerId},{data.charState.Value},{animation.GetState()},{clip},{animator.GetFloat("walk_speed"):F2},{visibleLine},{visibleArmor},{ownerLayer},{combat},{phase:F3},{sermon},{facing.x:F2},{facing.y:F2},{weapon},{swordCount},{hitCount},{data.hpComponent.Hp},{blinkCount},{swordSoundCount},{overhead},{carried},{position.x:F2},{position.z:F2},{carryPalette}"));
            if (animationPicture != null && ownerId == animationPictureOwner && System.Text.RegularExpressions.Regex.IsMatch(
                $"{animation.GetState()} {clip} {visibleLine} {overhead} {carried}", animationPicturePose))
            {
                CaptureFrame(animationPicture);
                animationPicture = null;
            }
        }
    }

    private static void CaptureFrame(string path) =>
        T("UnityEngine.ScreenCapture").GetMethod("CaptureScreenshot", new[] { typeof(string) }).Invoke(null, new object[] { path });

    // Someone at the PC: their keys and clicks reach a test game that has the focus (a menu closed by
    // itself, a new game started). Logged, so a failed run can say so; the probe's own presses go
    // through the game's input, not Unity's, and are not counted.
    private float nextRealInputLog;
    private int realInputs;
    private Vector3? lastMouse;
    private void NoticeRealInput()
    {
        try
        {
            if (!Application.isFocused) { lastMouse = null; return; }
            bool key = Input.anyKeyDown;
            // A moved mouse counts too: hovering a menu button selects it (A then pressed Settings, not Co-op).
            Vector3 at = Input.mousePosition;
            bool moved = lastMouse.HasValue && (at - lastMouse.Value).sqrMagnitude > 4f;
            lastMouse = at;
            bool mouse = moved || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1) || Input.mouseScrollDelta != Vector2.zero;
            if (!key && !mouse) return;
            realInputs++;
            if (Time.unscaledTime < nextRealInputLog) return;
            nextRealInputLog = Time.unscaledTime + 2f;
            Logger.LogWarning("Real input reached this test game (" + (key ? "a key" : moved ? "the mouse moved" : "a click") + "; " + realInputs + " so far): someone is using the PC.");
        }
        catch (Exception)
        {
        }
    }

    private void Update()
    {
        KeepQuiet();
        ApplyTestLanguage();
        NoticeRealInput();
        if (heldPose != null)
        {
            try
            {
                object poseData = G(T("MainGame"), "PlayerData");
                object poseState = G(poseData, "charState");
                if (!Equals(G(poseState, "Value"), heldPose)) poseState.GetType().GetProperty("Value").SetValue(poseState, heldPose, null);
                object poseAnimation = G(G(G(T("MainGame"), "PlayerController"), "View"), "PlayerAnimation");
                poseAnimation?.GetType().GetMethod("SetState", new[] { heldPose.GetType() })?.Invoke(poseAnimation, new[] { heldPose });
            }
            catch (Exception)
            {
                heldPose = null;
            }
        }
        if (burstLeft > 0 && Time.unscaledTime >= burstNext)
        {
            T("UnityEngine.ScreenCapture").GetMethod("CaptureScreenshot", new[] { typeof(string) }).Invoke(null, new object[] { Path.Combine(burstFolder, "frame-" + burstIndex.ToString("D3") + ".png") });
            burstIndex++;
            burstLeft--;
            burstNext = Time.unscaledTime + burstEvery;
        }
        if (!continueStarted && continueSlot != null && Time.unscaledTime >= nextContinueCheck)
        {
            nextContinueCheck = Time.unscaledTime + 2f;
            TryContinueTestSave();
        }
        if (scheduled != null && DateTime.UtcNow.Ticks >= dueTicks)
        {
            string due = scheduled;
            scheduled = null;
            // "a && b": both in this frame, one after the other (a pickup asked, then the bag filled
            // before the answer can come).
            foreach (string part in due.Split(new[] { " && " }, StringSplitOptions.RemoveEmptyEntries)) Execute(part);
        }
        if (Time.unscaledTime < nextPoll) return;
        nextPoll = Time.unscaledTime + 0.25f;
        if (!File.Exists(commandPath)) return;
        string command = File.ReadAllText(commandPath).Trim();
        File.Delete(commandPath);
        if (command.StartsWith("at|"))
        {
            string[] parts = command.Split(new[] { '|' }, 3);
            dueTicks = long.Parse(parts[1]);
            scheduled = parts[2];
            File.WriteAllText(commandPath + ".result", command + "\nSCHEDULED");
            return;
        }
        Execute(command);
    }

    private void TryContinueTestSave()
    {
        try
        {
            // The test slot carries an old date, so it is never what a player's own Continue opens;
            // the mod points Continue at it here.
            T("GK2Coop.CoopSaveBootstrap").GetMethod("ForceActiveSlotForTest", Flags).Invoke(null, new object[] { continueSlot });
            Type saveSystem = T("SaveSystem");
            object slot = saveSystem.GetMethod("GetActiveSaveData", Flags).Invoke(null, null);
            if (!string.Equals(Convert.ToString(G(slot, "slotName")), continueSlot, StringComparison.Ordinal)) return;
            MonoBehaviour menu = FindAll(T("UIMainMenuWindow"))
                .OfType<MonoBehaviour>().FirstOrDefault(w => w.gameObject.activeInHierarchy);
            if (menu == null) return;
            continueStarted = true;
            menu.GetType().GetMethod("OnContinueButtonClicked", Flags).Invoke(menu, null);
            Logger.LogInfo("Invoked the game's Continue button for isolated slot " + continueSlot + ".");
        }
        catch (Exception ex)
        {
            Logger.LogWarning("Could not continue test slot yet: " + ex.GetBaseException().Message);
        }
    }

    private void Execute(string command)
    {
        string result;
        try
        {
            // Also for a game started on a test slot: it goes back to the menu and continues again.
            if (command.StartsWith("menu-continue|", StringComparison.Ordinal) && (menuConnectAllowed || continueSlot != null))
            {
                string slot = command.Substring("menu-continue|".Length);
                if (!System.Text.RegularExpressions.Regex.IsMatch(slot, @"^GK2Coop_Test_[A-Za-z0-9_]+$"))
                    throw new Exception("Unsafe test slot name");
                continueSlot = slot;
                continueStarted = false;
                nextContinueCheck = 0f;
                result = "MENU-CONTINUE queued=" + slot;
            }
            else result = Run(command.Split('|'));
        }
        catch (Exception ex) { result = "ERROR " + ex; }
        File.WriteAllText(commandPath + ".result", command + "\n" + result);
        Logger.LogInfo("PROBE " + command + "\n" + result);
    }

    private static UnityEngine.Object[] FindAll(Type type) => type == null ? new UnityEngine.Object[0] : (Resources.FindObjectsOfTypeAll(type) ?? new UnityEngine.Object[0]);
    private static void DumpTree(Transform t, int depth, StringBuilder into)
    {
        var rt = t as RectTransform;
        into.Append(new string(' ', depth * 2)).Append(t.name).Append(t.gameObject.activeSelf ? "" : " (off)");
        if (rt != null) into.Append(" anchors=" + rt.anchorMin + "-" + rt.anchorMax + " pivot=" + rt.pivot + " pos=" + rt.anchoredPosition + " size=" + rt.sizeDelta + " rect=" + rt.rect.size);
        foreach (Component c in t.GetComponents<Component>())
        {
            if (c == null || c is Transform) continue;
            into.Append(" [" + c.GetType().Name);
            string[] keys = { "padding", "spacing", "childControlWidth", "childForceExpandWidth", "horizontalFit", "minWidth", "preferredWidth", "flexibleWidth", "ignoreLayout", "fontSize", "text" };
            foreach (string key in keys)
            {
                object value = G(c, key);
                if (value != null && !(value is string && ((string)value).Length > 30)) into.Append(" " + key + "=" + value);
            }
            into.Append("]");
        }
        into.AppendLine();
        if (depth < 6) foreach (Transform child in t) DumpTree(child, depth + 1, into);
    }
    private static Type Named(string simpleName) => AppDomain.CurrentDomain.GetAssemblies().SelectMany(a => { try { return a.GetTypes(); } catch { return new Type[0]; } }).FirstOrDefault(t => t.Name == simpleName);
    private static string PathOf(Transform t) { string p = t.name; while (t.parent != null) { t = t.parent; p = t.name + "/" + p; } return p; }
    private static string DescribeGraphic(object graphic)
    {
        if (graphic == null) return "none";
        object sprite = G(graphic, "sprite");
        return graphic.GetType().Name + "(sprite=" + (sprite == null ? "none" : ((UnityEngine.Object)sprite).name + " border=" + G(sprite, "border") + " rect=" + G(sprite, "rect") + " tex=" + ((UnityEngine.Object)G(sprite, "texture"))?.name) +
               " type=" + G(graphic, "type") + " color=" + G(graphic, "color") + " mat=" + ((UnityEngine.Object)G(graphic, "material"))?.name + ")";
    }
    private static string DescribeText(object text)
    {
        if (text == null) return "none";
        Component c = (Component)text;
        object styleComponent = c.GetComponent(Named("TextStyleComponent"));
        object style = styleComponent == null ? null : G(styleComponent, "CurrentTextStyle");
        return "TMP(font=" + ((UnityEngine.Object)G(text, "font"))?.name + " size=" + G(text, "fontSize") + " color=" + G(text, "color") + " mat=" + ((UnityEngine.Object)G(text, "fontSharedMaterial"))?.name +
               " style=" + (style == null ? "none" : ((UnityEngine.Object)style).name) + " text='" + G(text, "text") + "')";
    }
    private static string UiKitReport()
    {
        var lines = new StringBuilder("UI-KIT" + Environment.NewLine);
        Type dialogType = Named("UIDialogWindow");
        UnityEngine.Object[] dialogs = FindAll(dialogType);
        lines.AppendLine("DIALOG windows=" + dialogs.Length);
        foreach (UnityEngine.Object dialogObject in dialogs.Take(2))
        {
            Component dialog = (Component)dialogObject;
            lines.AppendLine("DIALOG path=" + PathOf(dialog.transform) + " scene=" + dialog.gameObject.scene.IsValid() + " size=" + G(dialog.transform, "rect"));
            lines.AppendLine("DIALOG header " + DescribeText(G(dialog, "header")));
            lines.AppendLine("DIALOG information " + DescribeText(G(dialog, "information")));
            lines.AppendLine("DIALOG informationBot " + DescribeText(G(dialog, "informationBotText")));
            object button = G(dialog, "buttonPrefab");
            if (button != null)
            {
                object lazy = G(button, "lazyButton");
                lines.AppendLine("DIALOG button path=" + PathOf(((Component)button).transform) + " size=" + G(((Component)button).transform, "rect") + " graphic=" + DescribeGraphic(G(lazy, "targetGraphic")) + " label=" + DescribeText(G(button, "label")));
                object transitions = G(lazy, "textTransitions");
                if (transitions is System.Collections.IEnumerable list)
                    foreach (object tr in list)
                        lines.AppendLine("DIALOG button transition default=" + ((UnityEngine.Object)G(tr, "defaultStyle"))?.name + " highlighted=" + ((UnityEngine.Object)G(tr, "highlightedStyle"))?.name + " pressed=" + ((UnityEngine.Object)G(tr, "pressedStyle"))?.name + " disabled=" + ((UnityEngine.Object)G(tr, "disabledStyle"))?.name);
                lines.AppendLine("DIALOG button transition=" + G(lazy, "transition") + " sprites=" + G(lazy, "spriteState") + " colors=" + G(lazy, "colors"));
            }
            object layout = G(dialog, "genericWindowLayout");
            if (layout != null && G(layout, "backgroundImages") is Array backgrounds)
                foreach (object image in backgrounds)
                    lines.AppendLine("DIALOG background " + PathOf(((Component)image).transform) + " " + DescribeGraphic(image) + " size=" + G(((Component)image).transform, "rect"));
            foreach (Component graphic in dialog.GetComponentsInChildren(T("UnityEngine.UI.Image"), true).Cast<Component>().Take(40))
                lines.AppendLine("DIALOG image " + PathOf(graphic.transform).Replace(PathOf(dialog.transform), "~") + " " + DescribeGraphic(graphic));
        }
        foreach (Component input in FindAll(T("TMPro.TMP_InputField")).Cast<Component>().Take(12))
            lines.AppendLine("INPUT " + PathOf(input.transform) + " scene=" + input.gameObject.scene.IsValid() + " graphic=" + DescribeGraphic(input.GetComponent(T("UnityEngine.UI.Image"))) + " text=" + DescribeText(G(input, "textComponent")));
        foreach (Component toggle in FindAll(T("UnityEngine.UI.Toggle")).Cast<Component>().Take(6))
            lines.AppendLine("TOGGLE " + PathOf(toggle.transform) + " graphic=" + DescribeGraphic(G(toggle, "targetGraphic")) + " check=" + DescribeGraphic(G(toggle, "graphic")));
        UnityEngine.Object[] styles = FindAll(Named("TextStyle"));
        lines.AppendLine("STYLES " + styles.Length + ": " + string.Join(", ", styles.Select(o => o.name).OrderBy(n => n).ToArray()));
        foreach (UnityEngine.Object font in FindAll(T("TMPro.TMP_FontAsset")))
            lines.AppendLine("FONT " + font.name + " source=" + ((UnityEngine.Object)G(font, "sourceFontFile"))?.name);
        foreach (UnityEngine.Object menu in FindAll(Named("UIMainMenuWindow")).Take(1))
        {
            object load = G(menu, "loadGameButton");
            if (load != null) lines.AppendLine("MAINMENU button path=" + PathOf(((Component)load).transform) + " size=" + G(((Component)load).transform, "rect") + " graphic=" + DescribeGraphic(G(load, "targetGraphic")) + " label=" + DescribeText(((Component)load).GetComponentInChildren(T("TMPro.TextMeshProUGUI"), true)));
        }
        foreach (string windowName in new[] { "UIConnectToHostGameWindow", "UINotificationWindow", "UIHintWindow" })
            lines.AppendLine("WINDOW " + windowName + " loaded=" + (Named(windowName) == null ? "no type" : FindAll(Named(windowName)).Length.ToString()));
        return lines.ToString();
    }
    private static Type T(string name) => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(name)).First(t => t != null);
    private static void Dump(object value, StringBuilder into, int depth, System.Collections.Generic.HashSet<object> seen)
    {
        if (value == null || depth > 5 || into.Length > 60000) return;
        Type type = value.GetType();
        if (type.IsPrimitive || type.IsEnum || value is string) { into.Append(value); return; }
        if (!type.IsValueType && !seen.Add(value)) { into.Append("<seen>"); return; }
        string pad = new string(' ', depth * 2);
        if (value is System.Collections.IEnumerable list)
        {
            int n = 0;
            into.Append("[" + Environment.NewLine);
            foreach (object item in list)
            {
                if (n++ > 200) break;
                into.Append(pad + "  - ");
                Dump(item, into, depth + 1, seen);
                into.Append(Environment.NewLine);
            }
            into.Append(pad + "]");
            return;
        }
        into.Append(type.Name + " {" + Environment.NewLine);
        foreach (FieldInfo f in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (typeof(Delegate).IsAssignableFrom(f.FieldType) || typeof(UnityEngine.Object).IsAssignableFrom(f.FieldType)) continue;
            into.Append(pad + "  " + f.Name + " = ");
            object v; try { v = f.GetValue(value); } catch { v = "?"; }
            Dump(v, into, depth + 1, seen);
            into.Append(Environment.NewLine);
        }
        into.Append(pad + "}");
    }
    private static object FightController()
    {
        Type type = T("FightingGameController");
        for (Type t = type; t != null; t = t.BaseType)
        {
            PropertyInfo instance = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static);
            if (instance != null) return instance.GetValue(null, null);
        }
        throw new Exception("No FightingGameController");
    }

    private static object MainGameBody()
    {
        object controller = G(T("MainGame"), "PlayerController");
        return controller as Component == null ? null : ((Component)controller).GetComponent(T("PlayerPhysicalBody"));
    }

    private static object G(object obj, string name)
    {
        if (obj == null) return null;
        Type type = obj as Type ?? obj.GetType();
        object target = obj is Type ? null : obj;
        return type.GetProperty(name, Flags)?.GetValue(target, null) ?? type.GetField(name, Flags)?.GetValue(target);
    }
    private static object Call(object obj, string name, params object[] args)
    {
        MethodInfo method = obj.GetType().GetMethods(Flags).Single(m => m.Name == name && m.GetParameters().Length == args.Length
            && m.GetParameters().Select((p, i) => args[i] == null || p.ParameterType.IsInstanceOfType(args[i])).All(x => x));
        return method.Invoke(obj, args);
    }
    private static IEnumerable List(object obj, string name) => G(obj, name) as IEnumerable ?? new object[0];
    private static string Id(object obj) => Convert.ToString(G(G(obj, "UniqueId"), "Id"));
    private static string Items(object inv) => string.Join(";", List(G(inv, "Data"), "Inventory").Cast<object>().Select(i => G(i, "id") + "x" + G(i, "Count")));
    // The items an inventory takes, as the game decides it for an add (empty slots count, bags
    // too): up to max of them, the given id first when it is taken.
    private static System.Collections.Generic.List<string> AcceptedItems(object inventoryData, int max, string first)
    {
        var result = new System.Collections.Generic.List<string>();
        System.Collections.Generic.IEnumerable<string> ids = List(G(T("GameBalance"), "Me"), "itemDefs").Cast<object>().Select(d => Convert.ToString(G(d, "id")));
        if (first != null) ids = new[] { first }.Concat(ids.Where(i => i != first));
        foreach (string id in ids)
        {
            bool ok;
            try { ok = Convert.ToBoolean(Call(inventoryData, "CanAddItemToInventory", Item(id, 1), true, false)); }
            catch { continue; }
            if (ok) { result.Add(id); if (result.Count >= max) break; }
        }
        return result;
    }
    // One item with its nested items and extra properties (durability, quality…), the parts a
    // plain "id x count" copy loses.
    private static string Describe(object item, int depth)
    {
        var text = new StringBuilder(G(item, "id") + "x" + G(item, "Count"));
        var properties = G(item, "properties") as System.Collections.IDictionary;
        if (properties != null && properties.Count > 0)
            text.Append(" props=" + string.Join(",", properties.Keys.Cast<object>().Select(k => ((Type)k).Name).ToArray()));
        var nested = G(item, "inventory") as System.Collections.IEnumerable;
        var children = nested == null ? new object[0] : nested.Cast<object>().ToArray();
        if (children.Length > 0)
            text.Append(depth > 3 ? " [" + children.Length + " nested]" : " [" + string.Join("; ", children.Select(c => Describe(c, depth + 1)).ToArray()) + "]");
        return text.ToString();
    }
    private static void RemoveById(object inventory, string id, int count)
    {
        var remove = inventory.GetType().GetMethods(Flags).First(m => m.Name == "RemoveItemById" && m.GetParameters().Length == 5);
        remove.Invoke(inventory, new object[] { id, count, null, null, false });
    }
    private static object Item(string id, int count) => Activator.CreateInstance(T("Item"), id, count);
    // What the craft window builds when a craft button is pressed.
    private static object NewCraftElement(string craftId, object wgo)
    {
        object parameters = Activator.CreateInstance(T("CraftParamsData"), craftId, wgo, Enum.ToObject(T("CraftParamsData").GetNestedType("CraftParamsType"), 0), -1);
        // With the recipe's ingredients: the (id, count, params) constructor makes a free craft.
        object definition = T("GameBalance").GetMethod("GetCraftDefBase", Flags, null, new[] { typeof(string) }, null).Invoke(null, new object[] { craftId });
        object needs = Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(T("NeedItemData")), G(definition, "needItems"));
        return Activator.CreateInstance(T("CraftElement"), craftId, 1, needs, parameters);
    }

    // A tool of the type the bed is worked with, as PlayerController.HasToolForWork asks for.
    private static string GiveToolFor(object player, object craft, object bed)
    {
        object toolType = G(craft, "customItemTypeAction");
        if (toolType == null || Convert.ToString(toolType) == "None") toolType = G(G(G(bed, "Definition"), "toolAction"), "actionableTool");
        if (toolType == null || Convert.ToString(toolType) == "None") return "none";
        object toolDef = List(G(T("GameBalance"), "Me"), "itemDefs").Cast<object>().FirstOrDefault(d => Equals(G(d, "type"), toolType));
        if (toolDef == null) return "none";
        string id = Convert.ToString(G(toolDef, "id"));
        var belt = (Inventory)G(player, "toolBeltInventory");
        if (belt.Data.GetItemByType((ItemType)toolType).IsEmpty)
            belt.AddItemToInventory(new Item(id, 1));
        return id;
    }

    private static string Run(string[] args)
    {
        if (args[0] == "gameplay-catalog") return GameplayCatalog(args[1]);
        if (args[0] == "audit-drops") return AuditDrops(args);
        if (args[0] == "audit-harvest") return AuditHarvest(args);
        if (args[0] == "audit-fish") return AuditNativeFishing(args);
        if (args[0] == "audit-equipment") return AuditEquipment(args[1]);
        if (args[0] == "audit-equipment-use") return AuditEquipmentUse(args);
        if (args[0] == "audit-craft") return AuditCraft(args);
        if (args[0] == "audit-town") return AuditTown(args);
        if (args[0] == "audit-special") return AuditSpecial(args);
        if (args[0] == "production") return ProductionMilestones(args);
        if (args[0] == "contributions") return ContributionStats(args);
        if (args[0] == "audit-station") return AuditStation(args);
        if (args[0] == "sample-animations")
        {
            animationFile = args[1];
            float duration = float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
            animationEnd = Time.unscaledTime + duration;
            nextAnimationFrame = 0f;
            animationRows.Clear();
            animationPicture = args.Length >= 6 ? args[3] : null;
            animationPictureOwner = args.Length >= 6 ? ulong.Parse(args[4]) : 0;
            animationPicturePose = args.Length >= 6 ? args[5] : null;
            animationRows.AppendLine("time,owner,record,view,clip,pace,line,armor,armorLayer,combat,phase,sermon,facingX,facingY,weapon,swordEvents,hitEffects,hp,blinks,swordSounds,overhead,carried,x,z,carryPalette");
            return "ANIMATION SAMPLE";
        }
        if (args[0] == "arms-state")
        {
            ulong watched = ulong.Parse(args[1]);
            var net = Unity.Netcode.NetworkManager.Singleton;
            Type coopHud = T("GK2Coop.CoopHud");
            foreach (PlayerPhysicalBody body in ((Component[])T("GK2Coop.CoopBodies").GetMethod("All", Flags).Invoke(null, null)).OfType<PlayerPhysicalBody>())
            {
                if (!body || !body.gameObject.activeInHierarchy || G(body, "playerData") is not PlayerData data) continue;
                object[] owner = { data, 0UL };
                bool local = ReferenceEquals(data, MainGame.PlayerData);
                if (!local && !(bool)coopHud.GetMethod("TryResolveClientId", Flags).Invoke(null, owner)) continue;
                if ((local ? net.LocalClientId : (ulong)owner[1]) != watched) continue;
                var animation = body.PlayerView?.PlayerAnimation;
                var preset = G(animation, "skinPreset") as SkinPresetGK2;
                var arm = (G(animation, "spriteRenderers") as List<SpriteRenderer>)?.FirstOrDefault(sprite => sprite && sprite.name == "arm");
                if (!arm || !preset) return "ARMS no player rig";
                string before = arm.sprite ? arm.sprite.name : "missing";
                if (args.Length > 2 && args[2] == "redraw") animation.ChangeSkinPreset(preset);
                return $"ARMS owner={watched} state={animation.GetState()} rig={preset.arms?.id} visible={arm.enabled && !arm.forceRenderingOff && arm.gameObject.activeInHierarchy && arm.sprite} before={before} sprite={(arm.sprite ? arm.sprite.name : "missing")}";
            }
            return "ARMS no keeper";
        }
        if (args[0] == "hair-state")
        {
            var lines = new List<string>();
            var net = Unity.Netcode.NetworkManager.Singleton;
            Type coopHud = T("GK2Coop.CoopHud");
            foreach (PlayerPhysicalBody body in ((Component[])T("GK2Coop.CoopBodies").GetMethod("All", Flags).Invoke(null, null)).OfType<PlayerPhysicalBody>())
            {
                if (!body || !body.gameObject.activeInHierarchy || G(body, "playerData") is not PlayerData data) continue;
                object[] owner = { data, 0UL };
                bool local = ReferenceEquals(data, MainGame.PlayerData);
                if (!local && !(bool)coopHud.GetMethod("TryResolveClientId", Flags).Invoke(null, owner)) continue;
                var hair = (G(body.PlayerView?.PlayerAnimation, "skinPreset") as SkinPresetGK2)?.hairstyle;
                var texture = hair?.palette;
                uint colors = 2166136261;
                if (texture && texture.isReadable)
                    foreach (var color in texture.GetPixels32()) colors = unchecked((colors ^ (uint)color.GetHashCode()) * 16777619);
                lines.Add($"HAIR owner={(local ? net.LocalClientId : (ulong)owner[1])} style={data.customization?.GetCustomizationPartId(CustomizablePartType.Hair)} " +
                    $"color={data.customization?.GetColorCustomizationIndexByType(PlayerColorCustomizationType.Hed)} rig={hair?.id} palette={(texture && texture.isReadable ? colors.ToString("x8") : "unreadable")}");
            }
            return string.Join("\n", lines);
        }
        if (args[0] == "hair-edit")
        {
            var local = MainGame.PlayerData;
            var catalog = PlayerSkinHelper.CharacterCustomizationData;
            local.customization.UnlockHairAndBeardCustomization(catalog);
            T("GK2Coop.CoopAppearanceSync").GetMethod("OpenCustomizationWindow", Flags).Invoke(null, null);
            var window = LazyBearTechnology.LazyUI.GetWindow<UICustomizationWindow>();
            var preview = window.newCustomizationData;
            if (args[1] != "color")
            {
                string prior = preview.GetCustomizationPartId(CustomizablePartType.Hair);
                var styles = ((IEnumerable<CustomizablePart>)Call(window, "GetUnlockedCustomizablePartsForType", CustomizablePartType.Hair)).Select(part => part.name).ToArray();
                string choice = styles.FirstOrDefault(id => id != prior && id != "hrs_9000") ?? styles.First(id => id != prior);
                Call(window, "SetCustomizationPart", new PlayerCustomizationPartData(choice, CustomizablePartType.Hair));
            }
            if (args[1] != "style")
            {
                int previous = preview.GetColorCustomizationIndexByType(PlayerColorCustomizationType.Hed);
                int skin = preview.GetPartSkinIdForColorCustomizationType(PlayerColorCustomizationType.Hed);
                int color = preview.GetUnlockedColorIndices(PlayerColorCustomizationType.Hed, skin, catalog).First(index => index != previous);
                window.SetColorPaletteByIndex(color, PlayerColorCustomizationType.Hed);
            }
            Call(window, args.Length > 2 && args[2] == "cancel" ? "OnBackPressed" : "OnApplyPressed");
            return $"HAIR EDIT style={local.customization.GetCustomizationPartId(CustomizablePartType.Hair)} color={local.customization.GetColorCustomizationIndexByType(PlayerColorCustomizationType.Hed)}";
        }
        if (args[0] == "animation-fixture")
        {
            var actor = MainGame.PlayerController;
            var animation = actor.View.PlayerAnimation;
            switch (args[1])
            {
                case "fishing-start":
                    var spot = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    var reservoir = GameScene.GetWgoViewGlobal(spot.UniqueId);
                    if (!reservoir) return "FISH reservoir view unavailable";
                    actor.FishingComponent.StartActivity(reservoir);
                    var rod = GameBalance.Me.itemDefs.First(item => item.type == ItemType.FishingRod);
                    var fish = FishingDef.GetAllForReservoir(spot.id).First();
                    if (args.Length > 3 && args[3] == "wait")
                        fish.waitTimeRange = new[] { 45f, 45f }; // Keep the test cast between bites.
                    actor.FishingComponent.RunMiniGame(fish, spot, rod);
                    return "FISH native cast";
                case "fishing-end":
                    actor.FishingComponent.StopActivity(true);
                    return "FISH native stop";
                case "fishing-state":
                    return $"FISH activity={actor.FishingComponent.IsMiniGameActive} line={actor.View.FishingContainer.gameObject.activeInHierarchy} " +
                        $"window={LazyBearTechnology.LazyUI.GetWindow<UIFishingWindow>().IsShown} " +
                        $"input={actor.IsControlEnabledByType(TakenControlType.ByFishing)} pose={animation.GetState()}";
                case "armor":
                    bool on = bool.Parse(args[2]);
                    actor.SetControlTakenType(TakenControlType.ByFlow, !on);
                    actor.SetArmorView(on, withHelmet: args.Length < 4 || bool.Parse(args[3]));
                    return "ARMOR " + G(actor, "isArmorViewActive");
                case "rest":
                    if (args[2] == "start")
                    {
                        var energy = PlayerEnergyGameResSystem.GetSystem();
                        energy.Set(energy.Max * 0.25f);
                        actor.PlayerData.energySystem.StartResting();
                    }
                    else actor.PlayerData.energySystem.StopResting();
                    return "REST " + actor.PlayerData.energySystem.IsResting;
                case "ladder":
                    var ladderController = actor.LadderClimbController;
                    if (args[2] == "start")
                    {
                        var ladder = FindAll(typeof(Ladder)).OfType<Ladder>().FirstOrDefault(value =>
                            value.gameObject.activeInHierarchy && value.BotPart && value.TopPart);
                        if (!ladder)
                        {
                            testLadder = new GameObject("Private test ladder");
                            testLadder.transform.position = actor.transform.position;
                            ladder = testLadder.AddComponent<Ladder>();
                            for (int edgeIndex = 0; edgeIndex < 2; edgeIndex++)
                            {
                                var edge = new GameObject("Climb edge").AddComponent<LadderEdgePart>();
                                edge.transform.SetParent(testLadder.transform, false);
                                edge.transform.localPosition = 4f * edgeIndex * Vector3.up;
                                typeof(LadderEdgePart).GetField("startPoint", Flags).SetValue(edge, edge.transform);
                                typeof(LadderEdgePart).GetField("tpPoint", Flags).SetValue(edge, edge.transform);
                                typeof(Ladder).GetField(edgeIndex == 0 ? "botPart" : "topPart", Flags).SetValue(ladder, edge);
                            }
                        }
                        actor.PhysicalBody.enabled = false;
                        actor.PhysicalBody.Rb.isKinematic = true;
                        ladderController.StartClimb(0f, () => true, () => false, ladder, actor.PhysicalBody.Rb);
                    }
                    else
                    {
                        if (ladderController.IsClimbActive) ladderController.StopClimb();
                        actor.PhysicalBody.enabled = true;
                        actor.PhysicalBody.Rb.isKinematic = false;
                        if (testLadder) Destroy(testLadder);
                    }
                    return "LADDER " + ladderController.IsClimbActive;
                case "sprint":
                case "walk":
                    // Player movement uses the native direction input. Supply the Shift pace
                    // separately because the private test desktop cannot hold physical Shift.
                    var input = T("GK2Coop.CoopInput");
                    float direction = args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 1f;
                    input.GetMethod("StickForTest", Flags).Invoke(null, new object[] { direction, 0f, 2f });
                    if (args[1] == "walk") return "WALK hold";
                    float until = Time.unscaledTime + 2f;
                    var rules = T("GK2Coop.CoopInventoryRules");
                    rules.GetField("sprintUntil", Flags).SetValue(null, until);
                    rules.GetField("sprintPace", Flags).SetValue(null, (byte)8);
                    return "SPRINT hold";
                case "sermon":
                    (G(actor.View, "sermonContainer") as Transform).gameObject.SetActive(true);
                    actor.View.FinishSermon(bool.Parse(args[2]));
                    return "SERMON native finish";
                case "player-icons":
                    var shownSermon = G(actor.View, "sermonContainer") as Transform;
                    var itemBubble = G(actor.View, "interactingItem") as UIInteractingItem;
                    return "PLAYER-ICONS sermon=" + (shownSermon && shownSermon.gameObject.activeInHierarchy) +
                        " selected=" + (actor.PlayerData.interactingItem?.id ?? "none") +
                        " bubble=" + (itemBubble && itemBubble.gameObject.activeInHierarchy);
                case "player-bubbles":
                    var health = actor.PlayerData.hpComponent;
                    if (args.Length > 2 && args[2] == "damage") health.ApplyDamage(10);
                    if (args.Length > 2 && args[2] == "heal") health.RestoreFullHp();
                    var manager = UIObjectBubbleManager.Instance;
                    bool hasBubble = manager.TryGetDisplayedBubble(actor.PlayerData.Guid, out var healthBubble);
                    string target = !hasBubble ? "none" : ReferenceEquals(healthBubble.Target, actor.View) ? "local" : "other";
                    return $"PLAYER-BUBBLES hp={health.Hp}/{health.MaxHpValue} target={target}";
                case "sermon-replay-cleanup":
                    var sermonShare = T("GK2Coop.CoopSceneShare");
                    var originalSermon = actor.PlayerData.currentSermon;
                    var sermonDefinition = GameBalance.GetSermonDef("prayer_base:1");
                    sermonShare.GetMethod("LendSermon", Flags).Invoke(null, new object[] { sermonDefinition.id + "|1" });
                    actor.View.SetSermonContainerActive(true);
                    var icon = (Transform)G(actor.View, "sermonContainer");
                    bool visibleBefore = icon.gameObject.activeInHierarchy;
                    var cleanup = sermonShare.GetMethod(args[2] == "stop" ? "StopWatching" : "OnReplayFinished", Flags);
                    if (args[2] == "stop") cleanup.Invoke(null, null);
                    else cleanup.Invoke(null, new[] { Activator.CreateInstance(sermonShare.GetNestedType("Offer", Flags), true) });
                    return $"SERMON REPLAY before={visibleBefore} after={icon.gameObject.activeInHierarchy} restored={ReferenceEquals(originalSermon, actor.PlayerData.currentSermon)}";
                case "select-garden-item":
                    var selectedSeed = new Item(args[2], 1);
                    var seedBag = actor.PlayerData.inventory;
                    if (seedBag.Data.GetTotalCountInInventory(selectedSeed.id) < 4)
                        seedBag.AddItemToInventory(new Item(selectedSeed.id, 4));
                    actor.PlayerData.SetInteractingItem(selectedSeed);
                    return "SELECTED " + (actor.PlayerData.interactingItem?.id ?? "none");
                case "icon-station":
                    var iconStation = GameScene.GetWgoViewGlobal(SGuid.Parse(args[3]));
                    bool accepted = false;
                    if (iconStation && args[2] == "open" && iconStation.InteractionHandler.HasInteraction(actor))
                        accepted = iconStation.InteractionHandler.Interact(actor);
                    else if (iconStation && args[2] == "work")
                    {
                        var work = actor.PlayerWorkComponent;
                        accepted = work.Wgo == iconStation && work.TryStartInteraction();
                    }
                    return "ICON-STATION accepted=" + accepted;
                case "carry-limit":
                    actor.PlayerData.SetOverheadStackLimit(int.Parse(args[2]));
                    return "CARRY LIMIT " + actor.PlayerData.OverheadStackLimit;
                case "carry-icon":
                    return "CARRY ICON " + GameBalance.Me.GetData<ItemDef>(args[2]).iconId;
                case "remove-tool":
                    var belt = actor.PlayerData.toolBeltInventory;
                    var type = (ItemType)Enum.Parse(typeof(ItemType), args[2]);
                    var equipped = belt.GetItemByType(type);
                    if (equipped == null || equipped.IsEmpty) return "TOOL ALREADY EMPTY";
                    belt.RemoveItemById(equipped.id, 1);
                    return "TOOL REMOVED " + equipped.id;
                case "remote-sermon":
                    ulong peer = ulong.Parse(args[2]);
                    var resolve = T("GK2Coop.CoopHud").GetMethod("TryResolveClientId", Flags);
                    foreach (var remote in ((Component[])T("GK2Coop.CoopBodies").GetMethod("All", Flags).Invoke(null, null)).OfType<PlayerPhysicalBody>())
                    {
                        if (!remote || remote == actor.PhysicalBody) continue;
                        object[] owner = { G(remote, "playerData"), 0UL };
                        if (!(bool)resolve.Invoke(null, owner) || (ulong)owner[1] != peer) continue;
                        return "SERMON active=" + ((G(remote.PlayerView, "sermonContainer") as Transform)?.gameObject.activeInHierarchy == true);
                    }
                    return "SERMON missing peer";
                case "sword":
                    animation.SetLayerWeight(AnimationComponent.Layers.SwordAttack, 1f);
                    animation.SetTrigger("attack");
                    return "SWORD native trigger";
                case "sword-end":
                    animation.SetLayerWeight(AnimationComponent.Layers.SwordAttack, 0f);
                    return "SWORD ended";
                case "replay-window":
                    var share = T("GK2Coop.CoopSceneShare");
                    var playing = (System.Collections.Generic.HashSet<GameObject>)G(share, "replays");
                    var replay = new GameObject("Replay window fixture");
                    playing.Add(replay);
                    try
                    {
                        if (args.Length > 2 && args[2] == "tech")
                            LazyBearTechnology.LazyUI.GetWindow<CharacterWindow>().Open(
                                new CharacterWindowData(MainGame.Instance.GameSave, CharacterWindowData.CharPage.TechTree));
                        else
                            LazyBearTechnology.LazyUI.GetWindow<UIDialogWindow>().Open(
                                new UIDialogWindowData("ui_death", "ui_youre_dead",
                                    new UIDialogWindowData.ButtonData(() => { }, "btn_ok", null)),
                                _ => throw new InvalidOperationException("Replay window callback ran during cleanup"));
                        bool locked = !actor.IsControlEnabledByType(TakenControlType.ByUI);
                        playing.Remove(replay);
                        share.GetMethod("ReturnViewer", Flags).Invoke(null, null);
                        return "REPLAY WINDOW locked=" + locked +
                            " released=" + actor.IsControlEnabledByType(TakenControlType.ByUI) +
                            " modal=" + LazyBearTechnology.LazyWindowsStackController.HasAnyModalWindowOpened;
                    }
                    finally
                    {
                        playing.Remove(replay);
                        Destroy(replay);
                    }
            }
            return "ANIMATION unknown fixture";
        }
        if (args[0] == "quit")
        {
            Application.Quit();
            return "QUIT requested";
        }
        if (args[0] == "sprites")
        {
            // Loaded sprites whose name matches a pattern: art the mod could borrow.
            var regex = new System.Text.RegularExpressions.Regex(args[1], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            var list = new StringBuilder("SPRITES lang=" + G(Named("LLBase"), "CurrentLang") + Environment.NewLine);
            foreach (Sprite sprite in FindAll(typeof(Sprite)).OfType<Sprite>().Where(sp => regex.IsMatch(sp.name)).OrderBy(sp => sp.name).Take(400))
                list.AppendLine("SPRITE " + sprite.name + " rect=" + sprite.rect + " tex=" + (sprite.texture == null ? "-" : sprite.texture.name) + " border=" + sprite.border);
            return list.ToString();
        }
        if (args[0] == "sprite-save")
        {
            // Writes one sprite to a PNG so its look can be checked.
            Sprite sprite = FindAll(typeof(Sprite)).OfType<Sprite>().First(sp => sp.name == args[1]);
            Rect r = sprite.textureRect;
            var target = RenderTexture.GetTemporary(sprite.texture.width, sprite.texture.height);
            Graphics.Blit(sprite.texture, target);
            RenderTexture previous = RenderTexture.active;
            RenderTexture.active = target;
            var copy = new Texture2D((int)r.width, (int)r.height, TextureFormat.RGBA32, false);
            copy.ReadPixels(new Rect(r.x, r.y, r.width, r.height), 0, 0);
            copy.Apply();
            RenderTexture.active = previous;
            RenderTexture.ReleaseTemporary(target);
            byte[] png = (byte[])T("UnityEngine.ImageConversion").GetMethod("EncodeToPNG", new[] { typeof(Texture2D) }).Invoke(null, new object[] { copy });
            File.WriteAllBytes(args[2], png);
            return "SPRITE-SAVE " + args[1] + " " + r;
        }
        if (args[0] == "ui-tree")
        {
            // A UI object's hierarchy: components, anchors, size, and layout settings.
            Transform found = null;
            foreach (UnityEngine.Object candidate in FindAll(typeof(RectTransform)))
            {
                var rt = candidate as RectTransform;
                if (rt != null && rt.gameObject.scene.IsValid() && PathOf(rt).EndsWith(args[1])) { found = rt; break; }
            }
            if (found == null) return "UI-TREE none " + args[1];
            var tree = new StringBuilder("UI-TREE " + PathOf(found) + Environment.NewLine);
            DumpTree(found, 0, tree);
            return tree.ToString();
        }
        if (args[0] == "resolution")
        {
            // Through the game's own resolution list and settings, as its options menu does: each
            // entry carries the pixel size the UI is scaled by. The test restores saved settings.
            Type config = Named("ResolutionConfig");
            var list = (System.Collections.IList)config.GetField("hardcodedResolutions", Flags).GetValue(null);
            int w = int.Parse(args[1]), h = int.Parse(args[2]);
            object chosen = list.Cast<object>().FirstOrDefault(c => Convert.ToInt32(G(c, "ListedWidth")) == w && Convert.ToInt32(G(c, "ListedHeight")) == h);
            if (chosen == null) chosen = Activator.CreateInstance(config, w, h);
            config.GetField("currentResolution", Flags).SetValue(null, chosen);
            object settings = G(Named("GameSettings"), "Instance");
            settings.GetType().GetMethod("ApplyScreenSettings", Flags).Invoke(settings, null);
            return "RESOLUTION requested " + w + "x" + h + " pixelSize=" + G(config, "PixelSize") + " ui=" + G(config, "Width") + "x" + G(config, "Height") + " screen=" + Screen.width + "x" + Screen.height;
        }
        if (args[0] == "ui-scale")
        {
            // The game's UI scale is its resolution's pixel size (x2 at 1080p, x4 at 4K), so its
            // layout space is the window divided by it. Setting it the way the game does
            // reproduces another resolution's layout in this window.
            float factor = float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
            foreach (Component scaler in FindAll(T("UnityEngine.UI.CanvasScaler")).OfType<Component>().Where(c => c.gameObject.scene.IsValid()))
                scaler.GetType().GetProperty("scaleFactor").SetValue(scaler, factor, null);
            MethodInfo lazy = Named("LazyUI").GetMethod("SetCanvasScaleFactor", Flags);
            if (lazy != null) lazy.Invoke(null, new object[] { factor });
            RectTransform layerRect = FindAll(typeof(RectTransform)).OfType<RectTransform>().FirstOrDefault(r => r.name == "GK2Coop.UI" && r.gameObject.scene.IsValid());
            return "UI-SCALE " + factor + " layout=" + (layerRect == null ? "?" : layerRect.rect.width.ToString("F0") + "x" + layerRect.rect.height.ToString("F0"));
        }
        if (args[0] == "ui-box")
        {
            // The mod lays out everything inside its two layers. Sizing them to another
            // resolution's layout space (the window divided by the game's pixel size) shows the
            // mod's UI exactly as it is laid out there; "full" puts them back.
            var sized = new StringBuilder("UI-BOX " + args[1]);
            foreach (RectTransform layerRect in FindAll(typeof(RectTransform)).OfType<RectTransform>().Where(r => (r.name == "GK2Coop.UI" || r.name == "GK2Coop.HUD") && r.gameObject.scene.IsValid()))
            {
                if (args[1] == "full")
                {
                    layerRect.anchorMin = Vector2.zero; layerRect.anchorMax = Vector2.one;
                    layerRect.offsetMin = Vector2.zero; layerRect.offsetMax = Vector2.zero;
                }
                else
                {
                    layerRect.anchorMin = layerRect.anchorMax = new Vector2(0.5f, 0.5f);
                    layerRect.sizeDelta = new Vector2(float.Parse(args[1]), float.Parse(args[2]));
                    layerRect.anchoredPosition = Vector2.zero;
                }
                sized.Append(" " + layerRect.name + "=" + layerRect.rect.width.ToString("F0") + "x" + layerRect.rect.height.ToString("F0"));
            }
            return sized.ToString();
        }
        if (args[0] == "pad")
        {
            // Pretend a controller is in use (pad|Xbox_XboxController, pad|Sony_DualSense), or stop.
            Type input = T("LazyBearTechnology.LazyInput");
            if (args[1] == "off")
            {
                input.GetMethod("ClearGamepadActivityState", Flags).Invoke(null, null);
                input.GetMethod("ClearForcedGamepadType", Flags).Invoke(null, null);
            }
            else
            {
                object type = T("LazyBearTechnology.GamepadType").GetField(args[1], BindingFlags.Public | BindingFlags.Static).GetValue(null);
                input.GetMethod("ForceDebugGamepadType", Flags).Invoke(null, new[] { type });
                input.GetMethod("ForceGamepadActivityState", Flags).Invoke(null, new object[] { true });
                input.GetMethod("NotifyInputChanged", Flags)?.Invoke(null, null);
            }
            return "PAD " + args[1] + " active=" + G(input, "IsGamepadActive") + " type=" + G(input, "CurrentGamepadType");
        }
        if (args[0] == "mem")
        {
            // For long sessions: managed heap, process memory, frame time and object counts.
            int objects = UnityEngine.Object.FindObjectsOfType<GameObject>().Length;
            long unity = (long)T("UnityEngine.Profiling.Profiler").GetMethod("GetTotalAllocatedMemoryLong").Invoke(null, null);
            return "MEM heapMB=" + (GC.GetTotalMemory(false) / 1048576L) + " workingMB=" + (unity / 1048576L) +
                   " frameMs=" + (Time.smoothDeltaTime * 1000f).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) +
                   " objects=" + objects + " time=" + Time.realtimeSinceStartup.ToString("F0", System.Globalization.CultureInfo.InvariantCulture);
        }
        if (args[0] == "scan-cost")
        {
            // What finding objects of a type costs here (scan-cost|PlayerPhysicalBody): the whole
            // memory, the scenes with inactive objects, the active ones; each the median of three.
            Type type = Named(args[1]);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            Func<Func<int>, string> time = find =>
            {
                var runs = new double[3];
                int found = 0;
                for (int i = 0; i < 3; i++)
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    found = find();
                    runs[i] = watch.Elapsed.TotalMilliseconds;
                }
                Array.Sort(runs);
                return found + " in " + runs[1].ToString("0.00", inv) + " ms";
            };
            return "SCAN-COST " + args[1] +
                   " all=" + time(() => Resources.FindObjectsOfTypeAll(type).Length) +
                   "; scenes+inactive=" + time(() => UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Include, FindObjectsSortMode.None).Length) +
                   "; active=" + time(() => UnityEngine.Object.FindObjectsByType(type, FindObjectsInactive.Exclude, FindObjectsSortMode.None).Length) +
                   "; monobehaviours=" + time(() => Resources.FindObjectsOfTypeAll(typeof(MonoBehaviour)).Length) +
                   "; objects=" + time(() => Resources.FindObjectsOfTypeAll(typeof(UnityEngine.Object)).Length);
        }
        if (args[0] == "tabs")
        {
            // The locked tabs of the character window and the tech tree (tabs|lock|TechTree,Map|Farming).
            object knowledge = T("GK2Coop.CoopKnowledgeSync").GetMethod("Knowledge", Flags).Invoke(null, null);
            Type system = knowledge.GetType();
            if (args.Length > 2 && args[1] == "lock")
            {
                foreach (string page in args[2].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                    system.GetMethod("LockCharTab", Flags).Invoke(knowledge, new[] { Enum.Parse(T("CharacterWindowData+CharPage"), page) });
                if (args.Length > 3)
                    foreach (string tab in args[3].Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
                        system.GetMethod("LockTechTab", Flags).Invoke(knowledge, new[] { Enum.Parse(T("TechTreeTab"), tab) });
            }
            var charTabs = ((IEnumerable)system.GetField("lockedCharacterWindowTabs", Flags).GetValue(knowledge)).Cast<object>().Select(o => o.ToString());
            var techTabs = ((IEnumerable)system.GetField("lockedTechTabs", Flags).GetValue(knowledge)).Cast<object>().Select(o => o.ToString());
            return "TABS locked=[" + string.Join(",", charTabs.ToArray()) + "] techLocked=[" + string.Join(",", techTabs.ToArray()) + "]";
        }
        if (args[0] == "knowledge-send-all")
        {
            // The host sends everything it knows to one player, as it does when that player joins.
            T("GK2Coop.CoopKnowledgeSync").GetMethod("SendAllTo", Flags).Invoke(null, new object[] { ulong.Parse(args[1]) });
            return "KNOWLEDGE-SEND-ALL " + args[1];
        }
        if (args[0] == "perf")
        {
            // The mod's profiler ([Diagnostics] Profiler): totals since the last reset; "perf|reset", "perf|last".
            return "PERF " + T("GK2Coop.CoopProfiler").GetMethod("ReportForTest", Flags).Invoke(null, new object[] { args.Length > 1 ? args[1] : string.Empty });
        }
        if (args[0] == "tween-guard")
        {
            if (args.Length == 1)
            {
                bool character = FindAll(typeof(CharacterWindow)).OfType<CharacterWindow>().Any(w => w.IsShown);
                bool pause = FindAll(typeof(UIGamePauseWindow)).OfType<UIGamePauseWindow>().Any(w => w.IsShown);
                return "TWEEN UI character=" + character + " pause=" + pause + " controls=" + MainGame.PlayerController.IsControlsEnabled;
            }
            if (args[1] == "press")
            {
                var key = args[2] == "pause" ? LazyBearTechnology.GameKey.InGameMenu : LazyBearTechnology.GameKey.CharacterWindow;
                typeof(LazyBearTechnology.LazyInput).GetMethod("AddPressed", Flags)
                    .Invoke(G(typeof(LazyBearTechnology.LazyInput), "Instance"), new object[] { key });
                try { MainGame.PlayerController.PlayerInputHandler.UpdateInput(); }
                finally { LazyBearTechnology.LazyInput.ClearKeyDown(key); }
                return "TWEEN sent " + args[2] + " through the native input handler";
            }
            int killed = 0;
            float value = 0;
            var tween = DG.Tweening.TweenSettingsExtensions.OnKill(DG.Tweening.DOTween.To(() => value, x => value = x, 1f, 0.25f),
                () => killed++);
            var manager = T("DG.Tweening.Core.TweenManager");
            var type = typeof(DG.Tweening.Tween);
            var batch = new System.Collections.Generic.List<DG.Tweening.Tween> { tween, tween };
            manager.GetMethod("DespawnActiveTweens", Flags).Invoke(null, new object[] { batch });
            manager.GetMethod("RemoveActiveTween", Flags, null, new[] { type }, null).Invoke(null, new object[] { tween });
            var healthy = DG.Tweening.DOTween.To(() => value, x => value = x, 1f, 0.25f);
            DG.Tweening.TweenSettingsExtensions.SetUpdate(healthy, DG.Tweening.UpdateType.Manual);
            DG.Tweening.DOTween.ManualUpdate(0.5f, 0.5f);
            DG.Tweening.DOTween.ManualUpdate(0.5f, 0.5f);
            return "TWEEN killed=" + killed + " laterCompleted=" + (value == 1f) + " " +
                T("GK2Coop.CoopTweenGuard").GetMethod("Describe", Flags).Invoke(null, null);
        }
        if (args[0] == "pause-coop")
        {
            // The pause menu's co-op entry: describe, or open the pause menu.
            Type entry = T("GK2Coop.CoopPauseEntry");
            if (args.Length > 1 && args[1] == "open") return "PAUSE-COOP " + entry.GetMethod("OpenPauseForTest", Flags).Invoke(null, null);
            if (args.Length > 2 && (args[1] == "click" || args[1] == "choose")) return "PAUSE-COOP " + entry.GetMethod("ClickForTest", Flags).Invoke(null, new object[] { args[1], args[2] });
            if (args.Length > 2 && args[1] == "draft")
            {
                var window = GameObject.Find("GK2Coop.InGame");
                var field = window == null ? null : window.GetComponentInChildren(T("TMPro.TMP_InputField"));
                if (field == null) return "PAUSE-COOP no visible input";
                if (!Equals(G(field, "isFocused"), true))
                {
                    field.GetType().GetMethod("ActivateInputField", Flags).Invoke(field, null);
                    return "PAUSE-COOP focusing input";
                }
                field.GetType().GetProperty("text", Flags).SetValue(field, args[2]);
                return "PAUSE-COOP draft entered";
            }
            return "PAUSE-COOP " + entry.GetMethod("Describe", Flags).Invoke(null, null);
        }
        if (args[0] == "cutscene-control")
        {
            var entry = T("GK2Coop.CoopPauseEntry");
            var panel = G(entry, "panel");
            var button = Call(panel, "FindButton", args[2]) as UnityEngine.UI.Button;
            if (!button) return "CUTSCENE-CONTROL missing";
            Canvas.ForceUpdateCanvases();
            var label = button.GetComponentInChildren(T("TMPro.TextMeshProUGUI"));
            bool usable = button.gameObject.activeInHierarchy && button.IsInteractable();
            if (usable && args[1] == "activate")
                T("GK2Coop.GameUi").GetMethod("ClickForTest", Flags).Invoke(null, new object[] { button });
            var item = List(panel, "items").Cast<object>().First(entryItem => ReferenceEquals(G(entryItem, "Button"), button));
            return "CUTSCENE-CONTROL usable=" + usable + " fits=" + !(G(label, "isTextOverflowing") is true) + " clicked=" + G(item, "Clicked");
        }
        if (args[0] == "stick")
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "STICK " + T("GK2Coop.CoopInput").GetMethod("StickForTest", Flags).Invoke(null, new object[] { float.Parse(args[1], inv), float.Parse(args[2], inv), float.Parse(args[3], inv) });
        }
        if (args[0] == "pad-hold")
            return "PAD-HOLD " + T("GK2Coop.CoopInput").GetMethod("HoldForTest", Flags).Invoke(null, new object[] { args[1], float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) });
        if (args[0] == "menu-click")
        {
            // A main menu button as a click would (menu-click|Credits, menu-click|GameSettings).
            Type menuType = Named("UIMainMenuWindow");
            var menu = Resources.FindObjectsOfTypeAll(menuType).OfType<Component>().FirstOrDefault(w => w.gameObject.activeInHierarchy);
            if (menu == null) return "MENU-CLICK no main menu shown";
            menuType.GetMethod("On" + args[1] + "ButtonClicked", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(menu, null);
            return "MENU-CLICK " + args[1];
        }
        if (args[0] == "fps")
        {
            slowFps = int.Parse(args[1]);
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = slowFps > 0 ? slowFps : 20;
            return "FPS " + Application.targetFrameRate;
        }
        if (args[0] == "pad-button")
            return "PAD-BUTTON " + T("GK2Coop.CoopInput").GetMethod("PressForTest", Flags).Invoke(null, new object[] { args[1] });
        if (args[0] == "menu-recent")
        {
            T("GK2Coop.CoopMenu").GetMethod("Remember", Flags).Invoke(null, new object[] { args[1], int.Parse(args[2]) });
            return "MENU-RECENT remembered " + args[1] + ":" + args[2];
        }
        if (args[0] == "keyboard")
            return "KEYBOARD " + T("GK2Coop.CoopKeyboard").GetMethod("PressForTest", Flags).Invoke(null, new object[] { args.Length > 1 ? args[1] : "describe" });
        if (args[0] == "menu-pad")
            return "MENU-PAD " + T("GK2Coop.CoopMenu").GetMethod("DescribePadForTest", Flags).Invoke(null, null) +
                   " page=" + T("GK2Coop.CoopMenu").GetField("page", Flags).GetValue(null);
        if (args[0] == "pad-press")
        {
            // A controller press as the game would read it: the game key goes on the pressed list
            // for the next frame (pad-press|DpadDown, pad-press|Select, pad-press|Back).
            Type input = T("LazyBearTechnology.LazyInput");
            Type keyType = T("LazyBearTechnology.GameKey");
            object key = keyType.GetField(args[1], BindingFlags.Public | BindingFlags.Static).GetValue(null);
            object instance = G(input, "Instance");
            MethodInfo add = input.GetMethod("AddPressed", Flags);
            add.Invoke(add.IsStatic ? null : instance, new[] { key });
            return "PAD-PRESS " + args[1];
        }
        if (args[0] == "nav-info")
        {
            // Controller navigation: the game's navigation controllers that are active, what they
            // hold and which item is focused; and whether the mod's buttons carry navigation items.
            Type itemType = T("LazyBearTechnology.GamepadNavigationItem");
            Type controllerType = T("LazyBearTechnology.GamepadNavigationController");
            var info = new StringBuilder("NAV-INFO" + Environment.NewLine);
            foreach (Component c in FindAll(controllerType).OfType<Component>().Where(c => c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy))
            {
                var items = ((System.Collections.IEnumerable)G(c, "selectableItems") ?? new object[0]).Cast<Component>().ToList();
                Component focused = G(c, "FocusedItem") as Component;
                info.AppendLine("CONTROLLER " + PathOf(c.transform) + " enabled=" + G(c, "IsEnabled") + " items=" + items.Count +
                    " focused=" + (focused == null ? "-" : PathOf(focused.transform)) +
                    " coop=" + items.Any(i => i != null && PathOf(i.transform).Contains("GK2Coop")));
            }
            foreach (Component item in FindAll(itemType).OfType<Component>().Where(i => i.gameObject.scene.IsValid() && PathOf(i.transform).Contains("GK2Coop")))
                info.AppendLine("MODITEM " + PathOf(item.transform) + " active=" + item.gameObject.activeInHierarchy + " controller=" + (G(item, "controller") is Component owner ? PathOf(owner.transform) : "-") +
                    " frame=" + (G(item, "focusFrame") is GameObject frame ? frame.name : "-") + " focused=" + G(item, "IsFocused"));
            return info.ToString();
        }
        if (args[0] == "pad-bindings")
        {
            // Controller buttons and the game keys they trigger, by name, plus the icon library in use.
            Type input = T("LazyBearTechnology.LazyInput");
            object bindings = G(input, "GameBindings");
            Func<object, string> nameOf = o =>
            {
                if (o == null) return "null";
                object v = G(o, "value");
                foreach (FieldInfo f in o.GetType().GetFields(BindingFlags.Public | BindingFlags.Static))
                    if (f.FieldType == o.GetType() && Equals(G(f.GetValue(null), "value"), v)) return f.Name;
                return o.GetType().Name + "#" + v;
            };
            var list = new StringBuilder("PAD-BINDINGS gamepad=" + G(input, "IsGamepadActive") + " type=" + G(input, "CurrentGamepadType") + " icons=" + G(input, "ControllerIconLibrary") + Environment.NewLine);
            foreach (object b in (System.Collections.IEnumerable)G(bindings, "gamepadBindings"))
                list.AppendLine("PAD " + nameOf(G(b, "gamepadButton")) + " -> " + nameOf(G(b, "gameKey")) + " " + G(b, "localeId"));
            foreach (object b in (System.Collections.IEnumerable)G(bindings, "keyBindings"))
                list.AppendLine("KEY " + G(b, "keyCode") + " -> " + nameOf(G(b, "gameKey")) + " " + G(b, "localeId"));
            object icons = G(input, "ControllerIconLibrary");
            if (icons != null)
                foreach (MethodInfo m in icons.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                    list.AppendLine("ICONS " + m);
            return list.ToString();
        }
        if (args[0] == "bindings")
        {
            // The game's key bindings, as far as reflection shows them (for choosing the mod's keys).
            object bindings = G(T("LazyBearTechnology.LazyInput"), "GameBindings");
            var dump = new StringBuilder("BINDINGS " + (bindings == null ? "null" : bindings.GetType().FullName) + Environment.NewLine);
            Dump(bindings, dump, 0, new System.Collections.Generic.HashSet<object>());
            return dump.ToString();
        }
        if (args[0] == "panel-fit")
        {
            // One of the mod's windows: on screen, and every text in it fits its box (no text
            // cut off, no button label wider than its button).
            RectTransform layer = FindAll(typeof(RectTransform)).OfType<RectTransform>().FirstOrDefault(r => r.name == "GK2Coop.UI" && r.gameObject.scene.IsValid());
            RectTransform panel = FindAll(typeof(RectTransform)).OfType<RectTransform>().FirstOrDefault(r => r.name == args[1] && r.gameObject.scene.IsValid() && r.gameObject.activeInHierarchy);
            if (panel == null || layer == null) return "PANEL-FIT " + args[1] + " not shown";
            var lc = new Vector3[4]; layer.GetWorldCorners(lc);
            var pc = new Vector3[4]; panel.GetWorldCorners(pc);
            bool inside = pc.Min(c => c.x) >= lc.Min(c => c.x) - 1f && pc.Min(c => c.y) >= lc.Min(c => c.y) - 1f && pc.Max(c => c.x) <= lc.Max(c => c.x) + 1f && pc.Max(c => c.y) <= lc.Max(c => c.y) + 1f;
            var problems = new System.Collections.Generic.List<string>();
            Type tmp = T("TMPro.TMP_Text");
            foreach (Component text in panel.GetComponentsInChildren(tmp, false))
            {
                var rt = (RectTransform)text.transform;
                string shown = Convert.ToString(G(text, "text"));
                if (string.IsNullOrEmpty(shown)) continue;
                bool overflowing = G(text, "isTextOverflowing") is bool o && o;
                bool wraps = G(text, "enableWordWrapping") is bool w && w;
                float preferred = Convert.ToSingle(G(text, "preferredWidth"));
                // A window's heading has room for one line only.
                int lines = Convert.ToInt32(G(G(text, "textInfo"), "lineCount"));
                if (!PathOf(rt).Contains("/Viewport/") && lines > 1)
                    problems.Add("heading \"" + shown + "\" on " + lines + " lines");
                else if (overflowing || (!wraps && preferred > rt.rect.width + 2f))
                    problems.Add("\"" + shown + "\" " + preferred.ToString("F0") + ">" + rt.rect.width.ToString("F0"));
            }
            return "PANEL-FIT " + args[1] + " size=" + panel.rect.width.ToString("F0") + "x" + panel.rect.height.ToString("F0") + (inside ? " in" : " OUT") +
                   (problems.Count == 0 ? " texts fit" : " TOO LONG " + string.Join(" ; ", problems.ToArray()));
        }
        if (args[0] == "ui-bounds")
        {
            // Where the mod's windows are on screen, in pixels, and whether they fit.
            // Measured against the mod's layer, which is the screen unless a test sized it.
            RectTransform box = FindAll(typeof(RectTransform)).OfType<RectTransform>().FirstOrDefault(r => r.name == "GK2Coop.UI" && r.gameObject.scene.IsValid());
            var boxCorners = new Vector3[4];
            box.GetWorldCorners(boxCorners);
            float boxMinX = boxCorners.Min(c => c.x), boxMaxX = boxCorners.Max(c => c.x), boxMinY = boxCorners.Min(c => c.y), boxMaxY = boxCorners.Max(c => c.y);
            var bounds = new StringBuilder("UI-BOUNDS screen=" + Screen.width + "x" + Screen.height + " box=" + box.rect.width.ToString("F0") + "x" + box.rect.height.ToString("F0"));
            foreach (string name in new[] { "GK2Coop.Menu", "GK2Coop.Status", "Column", "GK2Coop.Chat", "GK2CoopButton" })
            {
                RectTransform found = FindAll(typeof(RectTransform)).OfType<RectTransform>()
                    .FirstOrDefault(r => r.name == name && r.gameObject.scene.IsValid() && r.gameObject.activeInHierarchy && PathOf(r).Contains("UIRoot"));
                if (found == null) continue;
                var corners = new Vector3[4];
                found.GetWorldCorners(corners);
                float minX = corners.Min(c => c.x), maxX = corners.Max(c => c.x), minY = corners.Min(c => c.y), maxY = corners.Max(c => c.y);
                bool inside = minX >= boxMinX - 1f && minY >= boxMinY - 1f && maxX <= boxMaxX + 1f && maxY <= boxMaxY + 1f;
                bounds.Append(" " + name + "=[" + minX.ToString("F0") + "," + minY.ToString("F0") + " " + (maxX - minX).ToString("F0") + "x" + (maxY - minY).ToString("F0") + (inside ? " in" : " OUT") + "]");
            }
            return bounds.ToString();
        }
        if (args[0] == "canvases")
        {
            var list = new StringBuilder("CANVASES" + Environment.NewLine);
            foreach (Component canvas in FindAll(T("UnityEngine.Canvas")).OfType<Component>().Where(c => c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy))
                list.AppendLine("CANVAS " + PathOf(canvas.transform) + " mode=" + G(canvas, "renderMode") + " root=" + G(canvas, "isRootCanvas") +
                                " override=" + G(canvas, "overrideSorting") + " layer=" + G(canvas, "sortingLayerName") + " order=" + G(canvas, "sortingOrder") +
                                " camera=" + ((UnityEngine.Object)G(canvas, "worldCamera"))?.name + " plane=" + G(canvas, "planeDistance"));
            return list.ToString();
        }
        if (args[0] == "languages")
        {
            // The game's languages: id, ISO code and name.
            var names = new StringBuilder("LANGUAGES current=" + G(Named("LLBase"), "CurrentLang") + Environment.NewLine);
            object available = G(Named("LLBase"), "AvailableLanguages");
            foreach (object entry in (System.Collections.IEnumerable)available)
            {
                // A dictionary of id to info, or a plain list of infos.
                object info = G(entry, "Value") ?? entry;
                object id = G(entry, "Key") ?? G(info, "id");
                names.AppendLine("LANGUAGE " + id + " iso=" + G(info, "iso") + " name=" + G(info, "name"));
            }
            return names.ToString();
        }
        if (args[0] == "game-lang")
        {
            // Switch the game's own language as its options do, without saving the setting.
            object settings = G(Named("GameSettings"), "Instance");
            settings.GetType().GetField("language", Flags).SetValue(settings, args[1]);
            settings.GetType().GetMethod("ApplyLanguageSettings", Flags).Invoke(settings, new object[] { false });
            return "GAME-LANG " + G(Named("LLBase"), "CurrentLang");
        }
        if (args[0] == "font-of")
        {
            // The font, its fallbacks and the label's components, for one label by path end.
            Component label = FindAll(T("TMPro.TMP_Text")).OfType<Component>().FirstOrDefault(c => c.gameObject.scene.IsValid() && PathOf(c.transform).EndsWith(args[1]));
            if (label == null) return "FONT-OF none " + args[1];
            object font = G(label, "font");
            object fallbacks = G(font, "fallbackFontAssetTable");
            return "FONT-OF " + PathOf(label.transform) + " text='" + G(label, "text") + "' font=" + ((UnityEngine.Object)font).name + "#" + ((UnityEngine.Object)font).GetInstanceID() +
                   " atlasMode=" + G(font, "atlasPopulationMode") + " fallbacks=" + (fallbacks is System.Collections.IEnumerable list ? string.Join(",", list.Cast<object>().Select(f => f == null ? "null" : ((UnityEngine.Object)f).name + "#" + ((UnityEngine.Object)f).GetInstanceID()).ToArray()) : "-") +
                   " components=" + string.Join(",", label.GetComponents<Component>().Select(c => c.GetType().Name).ToArray());
        }
        if (args[0] == "glyphs")
        {
            // Every character the mod shows must exist in the font it is drawn with (or its fallbacks).
            var report = new StringBuilder("GLYPHS");
            int texts = 0, missingTotal = 0;
            Type tmpText = T("TMPro.TMP_Text");
            foreach (Component label in FindAll(tmpText).OfType<Component>().Where(c => c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy))
            {
                string path = PathOf(label.transform);
                if (!path.Contains("GK2Coop")) continue;
                string text = Convert.ToString(G(label, "text"));
                if (string.IsNullOrEmpty(text)) continue;
                object font = G(label, "font");
                MethodInfo has = font.GetType().GetMethods().First(m => m.Name == "HasCharacters" && m.GetParameters().Length == 4 && m.GetParameters()[1].ParameterType.IsByRef);
                object[] hasArgs = { text, null, true, false };
                has.Invoke(font, hasArgs);
                var missing = hasArgs[1] as System.Collections.IList;
                texts++;
                if (missing != null && missing.Count > 0)
                {
                    missingTotal += missing.Count;
                    object fallbacks = G(font, "fallbackFontAssetTable");
                    string fallbackNames = fallbacks is System.Collections.IEnumerable list ? string.Join(",", list.Cast<object>().Select(f => f == null ? "null" : ((UnityEngine.Object)f).name + "#" + ((UnityEngine.Object)f).GetInstanceID()).ToArray()) : "-";
                    report.Append(" MISSING[" + ((UnityEngine.Object)font).name + "#" + ((UnityEngine.Object)font).GetInstanceID() + " fallbacks=" + fallbackNames + " path=" + path + ": " + string.Join("", missing.Cast<object>().Select(c => c.ToString()).Distinct().ToArray()) + " in '" + (text.Length > 30 ? text.Substring(0, 30) : text) + "']");
                }
            }
            return report.Insert(6, " texts=" + texts + " missing=" + missingTotal).ToString();
        }
        if (args[0] == "announce")
        {
            // A message in the current language, as the mod would show it.
            Type text = T("GK2Coop.L");
            string message = args.Length > 2
                ? (string)text.GetMethod("F", Flags).Invoke(null, new object[] { args[1], args.Skip(2).Cast<object>().ToArray() })
                : (string)text.GetMethod("T", Flags).Invoke(null, new object[] { args[1] });
            T("GK2Coop.CoopStatus").GetMethod("Announce", Flags).Invoke(null, new object[] { message, args[1].StartsWith("Could"), 30f });
            return "ANNOUNCE " + message;
        }
        if (args[0] == "script-names")
        {
            // Every global flow script the game can run, from the Addressables catalog.
            const string prefix = "Assets/AddressableAssets/VisualScripts/GlobalScripts/";
            var names = new System.Collections.Generic.SortedSet<string>();
            object locators = G(T("UnityEngine.AddressableAssets.Addressables"), "ResourceLocators");
            foreach (object locator in (System.Collections.IEnumerable)locators)
                foreach (object key in (System.Collections.IEnumerable)G(locator, "Keys"))
                {
                    string k = key as string;
                    if (k != null && k.StartsWith(prefix)) names.Add(k.Substring(prefix.Length));
                }
            var filter = args.Length > 1 ? new System.Text.RegularExpressions.Regex(args[1], System.Text.RegularExpressions.RegexOptions.IgnoreCase) : null;
            var picked = names.Where(n => filter == null || filter.IsMatch(n)).ToArray();
            return "SCRIPT-NAMES total=" + names.Count + " shown=" + picked.Length + Environment.NewLine + string.Join(Environment.NewLine, picked);
        }
        if (args[0] == "script-catalog")
        {
            // Every global script's graph, loaded without running it: which cutscene nodes it has
            // (control, cinematic bars, camera, fades, dialogue) and the events it listens for.
            const string prefix = "Assets/AddressableAssets/VisualScripts/GlobalScripts/";
            Type policy = Named("FlowScriptAssetLoadPolicy");
            MethodInfo load = policy.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).First(m => m.Name == "Load" && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(string));
            MethodInfo release = policy.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).FirstOrDefault(m => m.Name == "ReleaseGraph");
            var keys = new System.Collections.Generic.SortedSet<string>();
            foreach (object locator in (System.Collections.IEnumerable)G(T("UnityEngine.AddressableAssets.Addressables"), "ResourceLocators"))
                foreach (object key in (System.Collections.IEnumerable)G(locator, "Keys"))
                    if (key is string k && k.StartsWith(prefix) && k.EndsWith(".asset")) keys.Add(k);
            var filter = args.Length > 1 ? new System.Text.RegularExpressions.Regex(args[1], System.Text.RegularExpressions.RegexOptions.IgnoreCase) : null;
            var report = new StringBuilder("SCRIPT-CATALOG" + Environment.NewLine);
            var allTypes = new System.Collections.Generic.Dictionary<string, int>();
            var typeScripts = new System.Collections.Generic.Dictionary<string, int>();
            foreach (string key in keys)
            {
                string name = key.Substring(prefix.Length, key.Length - prefix.Length - ".asset".Length);
                if (filter != null && !filter.IsMatch(name)) continue;
                try
                {
                    object[] loadArgs = load.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
                    loadArgs[0] = prefix + name;
                    object graph = load.Invoke(null, loadArgs);
                    if (graph == null) { report.AppendLine("SCRIPT " + name + " (not loaded)"); continue; }
                    PropertyInfo allNodes = graph.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First(pi => pi.Name == "allNodes");
                    var nodes = ((System.Collections.IEnumerable)allNodes.GetValue(graph, null)).Cast<object>().ToList();
                    var counts = new System.Collections.Generic.Dictionary<string, int>();
                    var events = new System.Collections.Generic.SortedSet<string>();
                    var eventTypes = new System.Collections.Generic.SortedSet<string>();
                    foreach (object node in nodes)
                    {
                        string type = node.GetType().Name;
                        counts[type] = counts.TryGetValue(type, out int c) ? c + 1 : 1;
                        if (type.IndexOf("Event", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        eventTypes.Add(type);
                        // The event's name: a field of the node, often a BBParameter<string> holding it.
                        for (Type t = node.GetType(); t != null && t != typeof(object); t = t.BaseType)
                            foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                            {
                                if (f.Name.IndexOf("name", StringComparison.OrdinalIgnoreCase) < 0 && f.Name.IndexOf("event", StringComparison.OrdinalIgnoreCase) < 0) continue;
                                object raw = f.GetValue(node);
                                if (raw == null) continue;
                                object value = raw;
                                if (!(raw is string))
                                {
                                    // BBParameter<T> redeclares "value"; take the most derived one.
                                    PropertyInfo valueProperty = raw.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
                                        .Where(pi => pi.Name == "value" && pi.GetIndexParameters().Length == 0)
                                        .OrderBy(pi => pi.DeclaringType == raw.GetType() ? 0 : 1).FirstOrDefault();
                                    try { value = valueProperty?.GetValue(raw, null); } catch (Exception) { value = null; }
                                }
                                string text = value as string;
                                if (!string.IsNullOrEmpty(text)) events.Add(text);
                            }
                    }
                    foreach (var kv in counts)
                    {
                        allTypes[kv.Key] = (allTypes.TryGetValue(kv.Key, out int total) ? total : 0) + kv.Value;
                        typeScripts[kv.Key] = (typeScripts.TryGetValue(kv.Key, out int inScripts) ? inScripts : 0) + 1;
                    }
                    Func<string, int> n = t => counts.Where(kv => kv.Key.StartsWith(t)).Sum(kv => kv.Value);
                    report.AppendLine("SCRIPT " + name + " nodes=" + nodes.Count +
                        " control=" + n("Flow_SetControlActive") + " cinematic=" + n("Flow_Cinematic") +
                        " camera=" + (n("Flow_CameraFly") + n("Flow_SetCameraTarget") + n("Flow_CameraAnim")) +
                        " fade=" + (n("Flow_Fade") + n("Flow_SleepFade") + n("Flow_TextScreenFade")) +
                        " dialogue=" + (n("Flow_MultiTalk") + n("Flow_Talk") + n("Flow_MultiAnswer")) +
                        " teleport=" + counts.Where(kv => kv.Key.IndexOf("Teleport", StringComparison.OrdinalIgnoreCase) >= 0).Sum(kv => kv.Value) +
                        " events=[" + string.Join(",", events.ToArray()) + "] eventNodes=[" + string.Join(",", eventTypes.ToArray()) + "]");
                    if (release != null) release.Invoke(null, new[] { graph });
                }
                catch (Exception ex)
                {
                    report.AppendLine("SCRIPT " + name + " (error " + (ex.InnerException ?? ex).Message + ")");
                }
            }
            foreach (var kv in allTypes.OrderByDescending(kv => typeScripts[kv.Key]))
                report.AppendLine("TYPE " + kv.Key + " nodes=" + kv.Value + " scripts=" + typeScripts[kv.Key]);
            return report.ToString();
        }
        if (args[0] == "script-graph")
        {
            // One script's flowchart: each step, what it names, and which steps follow it.
            string prefix = args.Length > 2 && args[2] == "wgo"
                ? WgoDataScript.WGO_DATA_SCRIPTS_RELATIVE_PATH
                : "Assets/AddressableAssets/VisualScripts/GlobalScripts/";
            Type policy = Named("FlowScriptAssetLoadPolicy");
            MethodInfo load = policy.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).First(m => m.Name == "Load" && m.GetParameters().Length >= 1 && m.GetParameters()[0].ParameterType == typeof(string));
            object[] loadArgs = load.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
            loadArgs[0] = prefix + args[1];
            object graph = load.Invoke(null, loadArgs);
            if (graph == null) return "SCRIPT-GRAPH " + args[1] + " not loaded";
            PropertyInfo allNodes = graph.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).First(pi => pi.Name == "allNodes");
            var nodes = ((System.Collections.IEnumerable)allNodes.GetValue(graph, null)).Cast<object>().ToList();
            var report = new StringBuilder("SCRIPT-GRAPH " + args[1] + " nodes=" + nodes.Count + Environment.NewLine);
            for (int i = 0; i < nodes.Count; i++)
            {
                object node = nodes[i];
                var detail = new System.Collections.Generic.List<string>();
                if (node is Flow_MultiAnswer choice)
                    detail.Add("choices=" + string.Join(",", choice.AnswerOptions.Select(option => option.id)));
                for (Type t = node.GetType(); t != null && t != typeof(object) && !t.Name.StartsWith("Node"); t = t.BaseType)
                    foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    {
                        if (typeof(Delegate).IsAssignableFrom(f.FieldType) || f.FieldType.Name.StartsWith("Flow") || f.FieldType.Name.StartsWith("Value")) continue;
                        object raw; try { raw = f.GetValue(node); } catch { continue; }
                        if (raw == null) continue;
                        object value = raw;
                        if (raw.GetType().Name.StartsWith("BBParameter"))
                        {
                            PropertyInfo vp = raw.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public).Where(pi => pi.Name == "value" && pi.GetIndexParameters().Length == 0).OrderBy(pi => pi.DeclaringType == raw.GetType() ? 0 : 1).FirstOrDefault();
                            try { value = vp?.GetValue(raw, null); } catch { value = null; }
                        }
                        if (value == null) continue;
                        string text;
                        if (value is string || value.GetType().IsPrimitive || value.GetType().IsEnum) text = value.ToString();
                        else if (value is Array arr) text = "[" + arr.Length + "]" + (arr.Length > 0 && arr.GetValue(0) is string ? " " + string.Join(",", arr.Cast<object>().Take(4).Select(x => Convert.ToString(x)).ToArray()) : string.Empty);
                        else continue;
                        if (text.Length == 0) continue;
                        detail.Add(f.Name + "=" + (text.Length > 40 ? text.Substring(0, 40) : text));
                    }
                // Values typed into the node's inputs (ids of NPCs, points, texts)
                FieldInfo portValues = null;
                for (Type t = node.GetType(); t != null && portValues == null; t = t.BaseType)
                    portValues = t.GetField("_inputPortValues", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
                if (portValues?.GetValue(node) is System.Collections.IDictionary inputs)
                    foreach (System.Collections.DictionaryEntry kv in inputs)
                    {
                        string text = Convert.ToString(kv.Value, System.Globalization.CultureInfo.InvariantCulture);
                        if (!string.IsNullOrEmpty(text)) detail.Add(kv.Key + "=" + (text.Length > 40 ? text.Substring(0, 40) : text));
                    }
                var outs = new System.Collections.Generic.List<string>();
                foreach (object connection in (System.Collections.IEnumerable)G(node, "outConnections"))
                {
                    object target = G(connection, "targetNode");
                    string port = null;
                    try { port = Convert.ToString(G(connection, "sourcePortID")); } catch { }
                    outs.Add((string.IsNullOrEmpty(port) ? string.Empty : port + ">") + nodes.IndexOf(target));
                }
                report.AppendLine(i + " " + node.GetType().Name.Replace("Flow_", string.Empty) + " {" + string.Join(" ", detail.ToArray()) + "} -> " + string.Join(", ", outs.ToArray()));
            }
            return report.ToString();
        }
        if (args[0] == "headless-retreat-answer-input")
        {
            if (!Equals(G(T("GK2Coop.CoopDedicatedHost"), "Enabled"), true))
                throw new InvalidOperationException("This fixture requires a private dedicated server.");
            var graph = FindAll(typeof(GlobalFlowScript)).OfType<GlobalFlowScript>()
                .Where(active => active.ScriptName == "Event_03_Intro-Defence_After_Fight")
                .Select(active => G(active.GetComponent(Named("FlowScriptController")), "graph"))
                .First(candidate => Equals(G(candidate, "isRunning"), true));
            var question = List(graph, "allNodes").OfType<Flow_MultiAnswer>()
                .Single(node => node.AnswerOptions.Any(option => option.id == args[1]));
            object entry = List(question, "inConnections").Cast<object>().First();
            object predecessor = G(entry, "sourceNode");
            var ports = (System.Collections.IEnumerable)Call(predecessor, "GetOutputFlowPorts");
            object port = ports.Cast<object>().Single(output => Equals(G(output, "ID"), G(entry, "sourcePortID")));
            Call(port, "Call", new FlowCanvas.Flow());
            return "RETREAT native input " + args[1];
        }
        if (args[0] == "keeper-tutorial-window")
        {
            var window = LazyBearTechnology.LazyUI.GetWindow<UITutorialWindow>();
            if (args.Length > 1 && args[1] == "dismiss")
            {
                if (window.IsShown) window.Close();
            }
            else if (args.Length > 1)
                window.Open(new UITutorialWindowData("tut_energy_hdr", () => Debug.Log("Tutorial window fixture closed"), true));
            return "KEEPER-TUTORIAL shown=" + window.IsShown + " ui=" +
                MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByUI);
        }
        if (args[0] == "close-windows")
        {
            // Closes the game's open windows (a "bonus content" notice on load, a tutorial page).
            var closed = new System.Collections.Generic.List<string>();
            foreach (MonoBehaviour window in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
            {
                Type t = window.GetType();
                Type b = t;
                while (b != null && !(b.IsGenericType && b.GetGenericTypeDefinition().Name == "LazyWindow`1")) b = b.BaseType;
                if (b == null) continue;
                if (!(G(window, "IsShown") is bool shown) || !shown) continue;
                MethodInfo close = b.GetMethods(BindingFlags.Instance | BindingFlags.Public).Where(m => m.Name == "Close").OrderBy(m => m.GetParameters().Length).First();
                close.Invoke(window, close.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : (pi.ParameterType.IsValueType ? Activator.CreateInstance(pi.ParameterType) : null)).ToArray());
                closed.Add(t.Name);
            }
            return "CLOSE-WINDOWS " + string.Join(",", closed.ToArray());
        }
        if (args[0] == "answers" || args[0] == "answer-pick" || args[0] == "answer-click" || args[0] == "answer-details")
        {
            // answer-pick drives the flow callback. answer-click also runs the native option's
            // inventory cost and reward handling before it invokes that callback.
            Type multi = Named("UIMultiAnswer");
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var shown = ((System.Collections.IEnumerable)multi.GetField("multiAnswers", all).GetValue(null)).Cast<object>().ToList();
            if (shown.Count == 0) return "ANSWERS none";
            var ids = ((System.Collections.IEnumerable)multi.GetField("visualData", all).GetValue(shown[0])).Cast<object>().Select(a => Convert.ToString(G(a, "id"))).ToList();
            if (args[0] == "answers") return "ANSWERS " + string.Join(" ; ", ids.ToArray());
            if (args[0] == "answer-details")
            {
                var options = ((System.Collections.IEnumerable)multi.GetField("answerOptions", all).GetValue(shown[0])).Cast<UIMultiAnswerOption>();
                return string.Join("\n", options.Select(option =>
                {
                    var data = G(G(option, "visualData"), "answerData") as AnswerData;
                    string Describe(SmartRes res) => res == null ? "" :
                        string.Join(",", (res.items?.Select(i => i.itemId + "=" + i.count) ?? Enumerable.Empty<string>())
                            .Concat(res.gameRes?.List?.Select(atom => atom.type + "=" + atom.value) ?? Enumerable.Empty<string>()));
                    return "ANSWER " + option.AnswerId + " accepts=" + option.AcceptsChoice + " locked=" + data?.notAvailable +
                        " lock=" + Describe(data?.lockRes) + " cost=" + Describe(data?.costRes) + " day=" + data?.dayNumber + " order=" + data?.order;
                }));
            }
            string pick = ids[int.Parse(args[1])];
            if (args[0] == "answer-click")
            {
                var option = ((System.Collections.IEnumerable)multi.GetField("answerOptions", all).GetValue(shown[0]))
                    .Cast<UIMultiAnswerOption>().First(entry => entry.AnswerId == pick);
                if (!option.Available || !(bool)G(option, "interactableByAnimation")) return "ANSWER-CLICK unavailable " + pick;
                option.OnItemPress();
                return "ANSWER-CLICK " + pick;
            }
            multi.GetMethod("OnAnswerSelect", all).Invoke(shown[0], new object[] { pick });
            return "ANSWER-PICK " + pick;
        }
        if (args[0] == "trace-story")
        {
            Type system = T("GK2Coop.CoopSceneShare");
            Call(G(system, "trail"), "Clear");
            system.GetField("trailScript", Flags).SetValue(null, args[1]);
            system.GetField("trailUntil", Flags).SetValue(null, Time.unscaledTime + 300f);
            return "TRACE-STORY " + args[1];
        }
        if (args[0] == "say")
            return "SAY " + T("GK2Coop.CoopSpeechShare").GetMethod("SayForTest", Flags).Invoke(null, new object[] { args[1], args[2] });
        if (args[0] == "fight-watch")
            return "FIGHT-WATCH " + T("GK2Coop.CoopFightWatch").GetMethod(args.Length > 1 ? "SimulateForTest" : "Describe", Flags).Invoke(null, args.Length > 1 ? new object[] { args[1] } : null);
        if (args[0] == "active-slot")
        {
            // What the main menu's Continue would open, and the world copies in the save folder.
            object active = T("SaveSystem").GetMethod("GetActiveSaveData", Flags).Invoke(null, null);
            string folder = Convert.ToString(T("SaveSystem").GetProperty("SaveFolder", BindingFlags.Public | BindingFlags.Static).GetValue(null, null));
            var copies = Directory.GetFiles(folder, "GK2Coop_*.info").Select(f => Path.GetFileNameWithoutExtension(f) + "@" +
                System.Text.RegularExpressions.Regex.Match(File.ReadAllText(f), "\"saveDateTime\":\"([^\"]*)\"").Groups[1].Value);
            return "ACTIVE-SLOT " + G(active, "slotName") + " copies=" + string.Join(";", copies.ToArray());
        }
        if (args[0] == "test-tools")
            return "TEST-TOOLS " + T("GK2Coop.CoopTestTools").GetMethod(args.Length > 1 ? "RunForTest" : "Describe", Flags).Invoke(null, args.Length > 1 ? new object[] { args[1] } : null);
        if (args[0] == "night-rule")
        {
            // The host's "The night passes when" setting, as its buttons set it: Everyone or Host.
            object setting = T("GK2Coop.CoopMenu").GetProperty("NightSetting", Flags).GetValue(null, null);
            setting.GetType().GetProperty("Value").SetValue(setting, args[1], null);
            return "NIGHT-RULE " + setting.GetType().GetProperty("Value").GetValue(setting, null);
        }
        if (args[0] == "menu-host")
        {
            // As the co-op menu's Host button does: the next world loaded is hosted.
            T("GK2Coop.CoopMenu").GetMethod("Apply", Flags).Invoke(null, new object[] { "Host", "0.0.0.0" });
            return "MENU-HOST armed";
        }
        if (args[0] == "menu-host-port")
        {
            T("GK2Coop.CoopMenu").GetField("portField", Flags).SetValue(null, args[1]);
            return "MENU-HOST-PORT " + args[1];
        }
        if (args[0] == "menu-test-newgame")
        {
            if (Environment.GetEnvironmentVariable("GK2COOP_TEST_MENU_CONNECT") != "1" || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GK2COOP_TEST_SAVE_FOLDER")))
                throw new InvalidOperationException("An isolated menu test is required.");
            MainGame.Instance.StartNewGame(true);
            return "MENU-TEST-NEWGAME started";
        }
        if (args[0] == "host-feedback")
        {
            var status = T("GK2Coop.CoopStatus");
            return "HOST-FEEDBACK " + G(status, "Phase") + " " + G(status, "Detail") + " hud=" +
                T("GK2Coop.CoopHud").GetMethod("BuildStatusText", Flags).Invoke(null, null);
        }
        if (args[0] == "watchdog")
            return "WATCHDOG " + T("GK2Coop.CoopWatchdog").GetMethod("CheckForTest", Flags).Invoke(null, null);
        if (args[0] == "tag-centres")
            return "TAG-CENTRES " + T("GK2Coop.CoopHud").GetMethod("TagCentresForTest", Flags).Invoke(null, null);
        if (args[0] == "tag-trace")
        {
            Type hud = T("GK2Coop.CoopHud");
            if (args.Length > 1) return "TAG-TRACE " + hud.GetMethod("TraceTagsForTest", Flags).Invoke(null, new object[] { int.Parse(args[1]) });
            return "TAG-TRACE " + hud.GetMethod("TraceResultForTest", Flags).Invoke(null, null);
        }
        if (args[0] == "view-rebuild")
        {
            Type sync = T("GK2Coop.CoopAppearanceSync");
            PatchTestPrefix(sync.GetMethod("Draw", Flags), nameof(DelayAppearanceDraw));
            PlayerData local = MainGame.PlayerData;
            var remote = FindAll(typeof(PlayerPhysicalBody)).Cast<PlayerPhysicalBody>()
                .First(body => body != null && body.gameObject.activeInHierarchy &&
                    G(body, "playerData") is PlayerData data && !ReferenceEquals(data, local));
            remote.PlayerView.SetPlayerPreset(PlayerSkinHelper.CurrentPreset, onlyForCustomizationCharacter: false);
            delayedAppearanceAttempts = 2;
            return "VIEW rebuilt with the viewer's preset and two unavailable draws";
        }
        if (args[0] == "view-rebuild-state")
            return "VIEW remaining=" + delayedAppearanceAttempts;
        if (args[0] == "look-draw")
        {
            // (Not "looks": that one, further down, fingerprints each player's customization.)
            // Each player body's drawn preset: whether each part has a colour palette (without one it
            // is drawn in the raw source colours: blue hair, pink clothes), and whether a remote body
            // shares a palette or part with the local player's preset.
            object local = G(T("MainGame"), "PlayerData");
            object localPreset = G(T("PlayerSkinHelper"), "CurrentPreset");
            var lines = new System.Collections.Generic.List<string>();
            foreach (Component body in FindAll(T("PlayerPhysicalBody")).Cast<Component>().Where(b => b != null && b.gameObject.activeInHierarchy))
            {
                object data = G(body, "playerData");
                object animation = G(G(body, "playerView"), "PlayerAnimation");
                object preset = null;
                for (Type t = animation?.GetType(); t != null && preset == null; t = t.BaseType)
                    preset = t.GetField("skinPreset", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetValue(animation);
                var parts = new System.Collections.Generic.List<string>();
                int missing = 0, shared = 0;
                foreach (string part in new[] { "head", "hairstyle", "beard", "body", "arms" })
                {
                    object p = G(preset, part);
                    object palette = G(p, "palette");
                    object localPart = G(localPreset, part);
                    bool isLocalBody = ReferenceEquals(data, local);
                    // Missing: no palette where the local player's same part has one (the game leaves the head without).
                    bool usesPalette = G(localPart, "palette") != null;
                    if (p != null && palette == null && usesPalette) missing++;
                    if (!isLocalBody && p != null && (ReferenceEquals(p, localPart) || (palette != null && ReferenceEquals(palette, G(localPart, "palette"))))) shared++;
                    parts.Add(part + "=" + (p == null ? "-" : (palette == null ? (usesPalette ? "NO-PALETTE" : "own") : "palette#" + ((UnityEngine.Object)palette).GetInstanceID())));
                }
                string who = ReferenceEquals(data, local) ? "local" : "remote";
                // As drawn: the game's colour-replace shader takes its tint from the material's _Color, other sprites from the renderer.
                float alpha = body.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r.enabled && r.sprite != null).Select(r => (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name == "Sprites/ColorReplace" && r.sharedMaterial.HasProperty("_Color") ? r.sharedMaterial.GetColor("_Color").a : 1f) * r.color.a).DefaultIfEmpty(1f).Max();
                string tint = string.Join(",", body.GetComponentsInChildren<SpriteRenderer>(true).Where(r => r.enabled && r.sprite != null && r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Color")).Take(1).Select(r => r.sharedMaterial.GetColor("_Color").ToString("F2")));
                lines.Add($"LOOK {who} alpha={alpha.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)} tint={tint.Replace(" ", "")} preset={(preset == null ? "none" : "yes")} missing={missing} shared-with-local={shared} {string.Join(" ", parts)}");
            }
            return lines.Count == 0 ? "LOOK none" : string.Join("\n", lines);
        }
        if (args[0] == "zombie-look" || args[0] == "body-pose")
        {
            // Experiment: a player's body drawn with a zombie's skin preset (as the game rolls one for a
            // new zombie), and posed in one animation state, to see which keeper animations a zombie look has.
            bool wantLocal = args[1] == "local";
            object localData = G(T("MainGame"), "PlayerData");
            Component body = FindAll(T("PlayerPhysicalBody")).Cast<Component>().FirstOrDefault(b => b != null && b.gameObject.activeInHierarchy && b.gameObject.scene.IsValid() && ReferenceEquals(G(b, "playerData"), localData) == wantLocal);
            if (body == null) return "ZOMBIE-LOOK no " + args[1] + " body";
            object view = G(body, "playerView");
            object animation = G(view, "PlayerAnimation");
            Vector3 screen = Camera.main == null ? Vector3.zero : Camera.main.WorldToScreenPoint(body.transform.position);
            string at = " screen=" + ((int)screen.x) + "," + (Screen.height - (int)screen.y) + " of " + Screen.width + "x" + Screen.height;
            if (args[0] == "body-pose")
            {
                Type stateType = T("AnimationState");
                object state = Enum.Parse(stateType, args[2]);
                animation.GetType().GetMethod("SetState", new[] { stateType }).Invoke(animation, new[] { state });
                return "BODY-POSE " + args[1] + " " + state + at;
            }
            if (args[2] == "off")
            {
                // The player's own look back: the local one as the game applies it, a remote one through the appearance sync.
                if (wantLocal) localData.GetType().GetMethod("ApplyCustomization").Invoke(localData, new[] { G(localData, "customization") });
                else
                {
                    Type sync = T("GK2Coop.CoopAppearanceSync");
                    ((System.Collections.IDictionary)sync.GetField("drawn", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null)).Clear();
                    sync.GetField("nextTick", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, 0f);
                }
                return "ZOMBIE-LOOK " + args[1] + " off" + at;
            }
            Type helper = T("ZombieSkinHelper");
            object rolled = helper.GetMethod("RollZombie").Invoke(null, new object[] { args[2] });
            object b1 = G(rolled, "Item1"), h1 = G(rolled, "Item2"), bl = G(rolled, "Item3"), hl = G(rolled, "Item4");
            object preset = helper.GetMethod("GetPresetForCustomizationData").Invoke(null, new[] { args[2], b1, h1, bl, hl });
            view.GetType().GetMethod("SetPlayerPreset").Invoke(view, new[] { preset, (object)false });
            object changer = null;
            for (Type t = animation.GetType(); t != null && changer == null; t = t.BaseType)
                changer = t.GetField("skinChanger", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)?.GetValue(animation);
            changer?.GetType().GetMethod("ApplyShaderParameters")?.Invoke(changer, null);
            return "ZOMBIE-LOOK " + args[1] + " " + args[2] + " body=" + b1 + " head=" + h1 + " bodyLut=" + bl + " headLut=" + hl + " changer=" + (changer != null) + at;
        }
        if (args[0] == "colliders-near")
        {
            // Every active, solid physics collider within a radius of the local player (what could hold
            // them in), by object path, sorted, so two calls can be compared.
            object localData = G(T("MainGame"), "PlayerData");
            Component body = FindAll(T("PlayerPhysicalBody")).Cast<Component>().FirstOrDefault(b => b != null && b.gameObject.activeInHierarchy && b.gameObject.scene.IsValid() && ReferenceEquals(G(b, "playerData"), localData));
            if (body == null) return "COLLIDERS no local body";
            float radius = args.Length > 1 ? float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : 4f;
            Type physics = Type.GetType("UnityEngine.Physics, UnityEngine.PhysicsModule");
            Type colliderType = Type.GetType("UnityEngine.Collider, UnityEngine.PhysicsModule");
            MethodInfo overlap = physics.GetMethods().First(m => m.Name == "OverlapSphere" && m.GetParameters().Length == 2);
            var found = ((Array)overlap.Invoke(null, new object[] { body.transform.position, radius })).Cast<Component>()
                .Where(c => c != null && !c.transform.IsChildOf(body.transform))
                .Select(c => PathOf(c.transform) + "[" + c.GetType().Name + (Convert.ToBoolean(colliderType.GetProperty("isTrigger").GetValue(c, null)) ? " trigger" : "") + "]")
                .Distinct().OrderBy(x => x).ToArray();
            return "COLLIDERS at " + body.transform.position.ToString("F1") + " r=" + radius + " n=" + found.Length + "\n" + string.Join("\n", found.Select(x => "COLLIDER " + x));
        }
        if (args[0] == "arena")
            return "ARENA " + T("GK2Coop.CoopArenaRescue").GetMethod("Describe", Flags).Invoke(null, null);
        if (args[0] == "wisp")
            return "WISP " + T("GK2Coop.CoopWispFollow").GetMethod("DescribeForTest", Flags).Invoke(null, null);
        if (args[0] == "dialog")
        {
            // The game's dialog window (the one "you're dead" uses): shown or not, and its header.
            Component dialog = FindAll(Named("UIDialogWindow")).Cast<Component>().FirstOrDefault(c => c != null && c.gameObject.scene.IsValid());
            if (dialog == null) return "DIALOG none";
            object shown = dialog.GetType().GetProperty("IsShown", Flags)?.GetValue(dialog, null);
            return "DIALOG shown=" + shown + " active=" + dialog.gameObject.activeInHierarchy + " header='" + G(G(dialog, "header"), "text") + "' guard=" + T("GK2Coop.CoopRemoteBodyGuard").GetMethod("Describe", Flags).Invoke(null, null);
        }
        if (args[0] == "fight-lock")
        {
            Type fightLock = T("GK2Coop.CoopFightLock");
            if (args.Length > 2 && args[1] == "choose") return "FIGHT-LOCK " + fightLock.GetMethod("ChooseForTest", Flags).Invoke(null, new object[] { args[2], false });
            if (args.Length > 2 && args[1] == "choose-at-once") return "FIGHT-LOCK " + fightLock.GetMethod("ChooseForTest", Flags).Invoke(null, new object[] { args[2], true });
            object engine = G(G(G(G(T("MainGame"), "Instance"), "GameSave"), "environmentData"), "EnvironmentEngine");
            object env = G(G(G(T("MainGame"), "Instance"), "GameSave"), "environmentData");
            return "FIGHT-LOCK " + fightLock.GetMethod("Describe", Flags).Invoke(null, null) + "; paused=" + G(engine, "IsPaused") + " time=" + G(env, "TimeOfDay");
        }
        if (args[0] == "work-lock")
        {
            Type lockType = T("GK2Coop.CoopBodySync");
            string what = args.Length > 1 ? args[1] : "describe";
            if (what == "find") return "WORK-LOCK " + lockType.GetMethod("FindForTest", Flags).Invoke(null, new object[] { args[2] });
            if (what == "interact") return "WORK-LOCK " + lockType.GetMethod("InteractForTest", Flags).Invoke(null, new object[] { args[2] });
            if (what == "close") return "WORK-LOCK " + lockType.GetMethod("CloseForTest", Flags).Invoke(null, null);
            return "WORK-LOCK " + lockType.GetMethod("Describe", Flags).Invoke(null, null);
        }
        if (args[0] == "sermon-prepare")
        {
            // As the pray window does before firing sermon_start: the sermon about to be held.
            object sermonDef = List(G(T("GameBalance"), "Me"), "sermonDefs").Cast<object>().FirstOrDefault();
            if (sermonDef == null) return "SERMON no sermon definitions";
            string sermonId = Convert.ToString(G(sermonDef, "id"));
            object sermon = Activator.CreateInstance(T("SermonResultData"), new object[] { sermonId, string.Empty, 3, true, 1, 1 });
            object playerData = G(T("MainGame"), "PlayerData");
            playerData.GetType().GetField("currentSermon", Flags).SetValue(playerData, sermon);
            return "SERMON prepared " + sermonId;
        }
        if (args[0] == "sermon-window")
        {
            bool report = args[1] == "report";
            var window = FindAll(Named(report ? "UIPrayReportWindow" : "UIPrayWindow")).OfType<Component>()
                .FirstOrDefault(candidate => candidate.gameObject.activeInHierarchy && candidate.gameObject.scene.IsValid());
            if (window == null) return "SERMON WINDOW not open";
            if (report)
            {
                Call(window, "Close");
                return "SERMON WINDOW report closed";
            }

            string prayer = args[2];
            if (MainGame.PlayerData.inventory.Data.GetTotalCountInInventory(prayer) <= 0)
                return "SERMON WINDOW prayer is not in the backpack";
            var definition = GameBalance.GetSermonDef(prayer);
            if (definition == null) return "SERMON WINDOW missing prayer definition";
            var data = (UIPrayWindowData)G(window, "data");
            Call(data, "CreateCraftElementForChosenSermon", definition);
            Call(window, "Redraw");
            bool started = (bool)Call(window, "OnPrayStartPress");
            return started ? "SERMON WINDOW started=True" : "SERMON WINDOW started=False visitors=" + data.ResultVisitors +
                " needed=" + definition.minParishioners + " status=" + data.PrayingStand.CraftComponent.GetStartCraftStatus(data.CraftQueueElement);
        }
        if (args[0] == "sermon-ready-fixture")
        {
            var config = GameBalance.Me.GetData<SermonConfigDef>("church_tribune");
            var stand = MainGame.WorldData.GetWgoData("church_tribune");
            var church = MainGame.WorldData.GetGameSceneDataById(stand.WorldId).GetWorldZoneDataById(config.curWorldZoneId);
            int visitors = GameBalance.GetSermonDef(args[1]).minParishioners + 20;
            church.AdditionalQuality += visitors - (int)church.GetTotalQuality();
            MainGame.PlayerData.SetRes("happiness", visitors);
            return "SERMON FIXTURE church=" + church.id + " quality=" + church.GetTotalQuality() + " visitors=" + visitors;
        }
        if (args[0] == "speech")
            return "SPEECH " + T("GK2Coop.CoopSpeechShare").GetMethod("Describe", Flags).Invoke(null, null);
        if (args[0] == "bubbles")
        {
            // Speech bubbles on screen: what they say and what keeps them there.
            Type bubbleType = T("LazyBearTechnology.UISpeechBubble");
            const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var report = new StringBuilder("BUBBLES paused=" + bubbleType.GetField("isPaused", all)?.GetValue(null));
            var active = bubbleType.GetField("activeBubbles", all)?.GetValue(null) as System.Collections.IDictionary;
            report.Append(" active=" + (active == null ? "?" : active.Count.ToString()));
            foreach (UnityEngine.Object o in UnityEngine.Object.FindObjectsOfType(bubbleType))
            {
                var c = (UnityEngine.Component)o;
                if (!c.gameObject.activeInHierarchy) continue;
                Func<string, object> f = n => bubbleType.GetField(n, all)?.GetValue(o);
                string text = Convert.ToString(f("text"));
                report.Append(Environment.NewLine + "BUBBLE " + c.GetType().Name + " text=" + (text.Length > 50 ? text.Substring(0, 50) : text) +
                    " showTime=" + f("bubbleShowTime") + " pauseCounter=" + f("bubblePauseCounter") + " disappearing=" + f("disappearing") +
                    " canSkip=" + f("canSkipBubble") + " disableCounter=" + f("disableBubbleCounter") + " pos=" + ((RectTransform)c.transform).position +
                    " voice=" + f("voiceOverLocalKey") + " skipCondition=" + (f("customDialogSkipCondition") != null));
            }
            return report.ToString();
        }
        if (args[0] == "scene-share")
            return "SCENE-SHARE " + T("GK2Coop.CoopSceneShare").GetMethod("Describe", Flags).Invoke(null, null) +
                   " prompt=" + T("GK2Coop.CoopSceneShare").GetMethod("DescribePrompt", Flags).Invoke(null, null);
        if (args[0] == "scene-answer")
            return "SCENE-ANSWER " + T("GK2Coop.CoopSceneShare").GetMethod("AnswerForTest", Flags).Invoke(null, new object[] { args[1] });
        if (args[0] == "scene-stop-button")
        {
            T("GK2Coop.CoopScenePrompt").GetMethod("SetStopForTest", Flags).Invoke(null, null);
            return "SCENE-STOP button clicked";
        }
        if (args[0] == "scene-test-offer")
        {
            var share = T("GK2Coop.CoopSceneShare");
            if (args[1] == "ask")
                share.GetProperty("AskBeforeTeleport", Flags).SetValue(null, true);
            else
            {
                var pendingScene = G(share, "offer");
                if (pendingScene == null) return "SCENE-TEST no pending offer";
                pendingScene.GetType().GetField("SceneId", Flags).SetValue(pendingScene, "GK2Coop_InvalidTestScene");
            }
            return "SCENE-TEST " + args[1];
        }
        if (args[0] == "host-finish-scene")
        {
            if (!Convert.ToBoolean(G(G(T("Unity.Netcode.NetworkManager"), "Singleton"), "IsHost")))
                throw new Exception("Host required");
            foreach (var script in FindAll(typeof(GlobalFlowScript)).OfType<GlobalFlowScript>().Where(f => f.ScriptName == args[1]))
                script.Terminate(false);
            if (args.Length > 2 && args[2] == "orphan")
                return "HOST-SCENE terminated with its original control state";
            MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, true);
            LazyBearTechnology.LazyUI.Get<UICinematic>()?.DisableCinematic(instant: true);
            LazyBearTechnology.LazyUI.Get<UIFade>()?.FadeOutInstant(FadeFlag.All);
            LazyBearTechnology.LazyUI.Get<UISleepFade>()?.FadeOut(null, instant: true);
            return "HOST-SCENE finished presentation";
        }
        if (args[0] == "fire-script-event")
        {
            // As the game starts a story scene: run the script and fire one of its events.
            if (args.Length > 3 && args[3] == "inherited-bars")
                LazyBearTechnology.LazyUI.Get<UICinematic>()?.EnableCinematic(instant: true);
            Named("GlobalScriptsManager").GetMethod("FireEvent", BindingFlags.Static | BindingFlags.Public).Invoke(null, new object[] { args[1], args[2], null });
            return "FIRE-SCRIPT-EVENT " + args[1] + " " + args[2];
        }
        if (args[0] == "run-script")
        {
            T("GameScriptUtility").GetMethod("RunGlobalScript", new[] { typeof(string), typeof(Action) }).Invoke(null, new object[] { args[1], null });
            return "RUN-SCRIPT " + args[1];
        }
        if (args[0] == "cutscene-trace")
            return "CUTSCENE-TRACE " + T("GK2Coop.CoopCutsceneTrace").GetMethod("Describe", Flags).Invoke(null, null) + Environment.NewLine +
                   T("GK2Coop.CoopCutsceneTrace").GetMethod("Recent", Flags).Invoke(null, null);
        if (args[0] == "game-keys")
        {
            // The game's own translation keys matching a pattern, with their text in the current language.
            var regex = new System.Text.RegularExpressions.Regex(args[1], System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            Type lang = Named("LLBase");
            // The current language's instance: a static field of the class's own type.
            object current = null;
            var statics = new StringBuilder();
            string currentId = Convert.ToString(G(lang, "CurrentLang"));
            foreach (Type owner in new[] { lang, Named("LL") })
                foreach (FieldInfo f in owner.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    object v = f.GetValue(null);
                    statics.Append(" " + owner.Name + "." + f.Name + ":" + (v == null ? "null" : v.GetType().Name));
                    if (current == null && v != null && lang.IsInstanceOfType(v)) current = v;
                    if (current == null && v is System.Collections.IDictionary d && d.Contains(currentId) && lang.IsInstanceOfType(d[currentId])) current = d[currentId];
                }
            object ids = current == null ? null : (lang.GetField("dictionary", Flags)?.GetValue(current) ?? lang.GetField("txtIds", Flags)?.GetValue(current));
            var found = new StringBuilder("GAME-KEYS");
            int count = 0;
            System.Collections.IEnumerable keys = ids is System.Collections.IDictionary dict ? dict.Keys : ids as System.Collections.IEnumerable;
            if (keys != null)
                foreach (object key in keys)
                {
                    string k = Convert.ToString(key);
                    bool byValue = args.Length > 2 && args[2] == "value";
                    if (!byValue && !regex.IsMatch(k)) continue;
                    string value = Convert.ToString(lang.GetMethod("L", new[] { typeof(string) }).Invoke(null, new object[] { k }));
                    if (byValue && !regex.IsMatch(value)) continue;
                    found.Append(" | " + k + "=" + (value.Length > 40 ? value.Substring(0, 40) : value));
                    if (++count >= 80) break;
                }
            return found.Insert(9, " count=" + count + " source=" + (ids == null ? "none" : ids.GetType().Name) + (ids == null ? " statics=" + statics : "")).ToString();
        }
        if (args[0] == "places")
        {
            // Every scene of the world with the name the mod shows for it, and whether that name is
            // the game's own translation.
            var names = new StringBuilder("PLACES");
            object placesWorld = G(G(G(T("MainGame"), "Instance"), "GameSave"), "worldData");
            object placeScenes = G(placesWorld, "gameSceneDataList");
            Type text = T("GK2Coop.L");
            if (placeScenes is System.Collections.IEnumerable list)
                foreach (object scene in list)
                {
                    string id = Convert.ToString(G(scene, "id"));
                    string shown = (string)text.GetMethod("Place", Flags).Invoke(null, new object[] { id });
                    bool fromGame = false;
                    foreach (string key in new[] { "wz_" + id, id, "scene_" + id, "location_" + id })
                        if (text.GetMethod("Game", Flags).Invoke(null, new object[] { key }) != null) { fromGame = true; break; }
                    names.Append(" " + id + "=" + shown + (fromGame ? "(game)" : ""));
                }
            return names.ToString();
        }
        if (args[0] == "lang")
        {
            T("GK2Coop.L").GetProperty("Forced", Flags).SetValue(null, args[1] == "game" ? null : args[1], null);
            return "LANG " + args[1] + " game=" + T("GK2Coop.L").GetProperty("Language", Flags).GetValue(null, null);
        }
        if (args[0] == "pose" || args[0] == "face")
        {
            // Pictures: the local player in a pose (a work animation) or looking one way. Both are
            // what the game sends to the others with every move, so everyone sees it.
            object data = G(T("MainGame"), "PlayerData");
            object controller = G(T("MainGame"), "PlayerController");
            if (args[0] == "face")
            {
                Vector2 look = new Vector2(float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
                data.GetType().GetProperty("Direction").SetValue(data, look, null);
                return "FACE " + look;
            }
            Type stateType = T("AnimationState");
            object state = Enum.Parse(stateType, args[1]);
            heldPose = args[1] == "Idle" ? null : state;
            object charState = G(data, "charState");
            charState.GetType().GetProperty("Value").SetValue(charState, state, null);
            object animation = G(G(controller, "View"), "PlayerAnimation");
            animation?.GetType().GetMethod("SetState", new[] { stateType })?.Invoke(animation, new[] { state });
            return "POSE " + state;
        }
        if (args[0] == "walk")
        {
            // Pictures: the local player walks (path and walking animation) to a spot this far away.
            object controller = G(T("MainGame"), "PlayerController");
            Vector3 from = ((Component)controller).transform.position;
            Vector3 to = from + new Vector3(float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), 0f, float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
            object movement = G(controller, "PlayerLocalAreaMovement");
            MethodInfo start = movement.GetType().GetMethods(Flags).First(m => m.Name == "StartMovement" && m.GetParameters().Length == 2);
            start.Invoke(movement, new object[] { to, Enum.ToObject(start.GetParameters()[1].ParameterType, 0) });
            return "WALK " + from.ToString("F2") + " -> " + to.ToString("F2");
        }
        if (args[0] == "burst")
        {
            burstFolder = args[1];
            Directory.CreateDirectory(burstFolder);
            burstIndex = 0;
            burstLeft = int.Parse(args[2]);
            burstEvery = float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
            burstNext = Time.unscaledTime;
            return "BURST " + burstLeft + " frames every " + burstEvery + " s into " + burstFolder;
        }
        if (args[0] == "time")
        {
            // Pictures: the time of day (0..1; 0.45 is late morning). On the host; the clock sync
            // brings the others along.
            object engine = G(G(G(G(T("MainGame"), "Instance"), "GameSave"), "environmentData"), "EnvironmentEngine");
            if (args.Length > 1) engine.GetType().GetMethod("SetTimeOfDay", new[] { typeof(float) }).Invoke(engine, new object[] { float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) });
            object environment = G(G(G(T("MainGame"), "Instance"), "GameSave"), "environmentData");
            return "TIME " + Convert.ToString(G(environment, "TimeOfDay"), System.Globalization.CultureInfo.InvariantCulture) +
                   " day=" + G(environment, "Day");
        }
        if (args[0] == "look-set")
        {
            // Pictures: the local player's colours (hair, three clothes), one index per colour group,
            // through the game's own customization data; the appearance sync sends it to the others.
            object customization = G(G(T("MainGame"), "PlayerData"), "customization");
            Type helper = T("PlayerSkinHelper");
            object characterData = G(helper, "CharacterCustomizationData");
            var elements = (System.Collections.IList)G(characterData, "customizationElements");
            object preset = G(helper, "CurrentPreset");
            var set = new StringBuilder("LOOK-SET");
            for (int i = 0; i < elements.Count && i + 1 < args.Length; i++)
            {
                object element = elements[i];
                object type = G(element, "playerColorCustomizationType");
                int skin = Convert.ToInt32(preset.GetType().GetMethod("GetSkinPresetPartId").Invoke(preset, new[] { type }));
                int count = Math.Max(1, Convert.ToInt32(element.GetType().GetMethod("GetPalettesCountForSkin").Invoke(element, new object[] { skin })));
                int index = int.Parse(args[i + 1]) % count;
                customization.GetType().GetMethod("SetColorCustomizationIndexForType").Invoke(customization, new[] { type, (object)index });
                set.Append(" " + type + "=" + index + "/" + count);
            }
            helper.GetMethod("ApplySkin").Invoke(null, new[] { customization, (object)false });
            helper.GetMethod("ApplyPlayerColorsByData").Invoke(null, new[] { customization, (object)false });
            return set.ToString();
        }
        if (args[0] == "go-to-menu")
        {
            // As Pause > main menu does: the game's own way back to the main menu.
            object mainGame = G(T("MainGame"), "Instance");
            MethodInfo goToMenu = mainGame.GetType().GetMethod("GoToMenu", Flags);
            goToMenu.Invoke(mainGame, new object[] { null, false, Enum.ToObject(goToMenu.GetParameters()[2].ParameterType, 0) });
            return "GO-TO-MENU requested";
        }
        if (args[0] == "game-state")
        {
            object mainGame = G(T("MainGame"), "Instance");
            return "GAME-STATE " + (mainGame == null ? "none" : Convert.ToString(G(mainGame, "gameState")));
        }
        if (args[0] == "status-ui")
        {
            if (args.Length > 1 && args[1] != "describe")
                T("GK2Coop.CoopProgressWindow").GetMethod("ShowForTest", Flags).Invoke(null, new object[] { args[1], args.Length > 2 ? args[2] : "" });
            return "STATUS-UI " + T("GK2Coop.CoopProgressWindow").GetMethod("Describe", Flags).Invoke(null, null);
        }
        if (args[0] == "hud-ui")
            return "HUD-UI " + T("GK2Coop.CoopHud").GetMethod("DescribeGameUi", Flags).Invoke(null, null);
        if (args[0] == "chat-ui")
            return "CHAT-UI " + T("GK2Coop.CoopChat").GetMethod("DescribeGameUi", Flags).Invoke(null, null);
        if (args[0] == "chat-open")
        {
            T("GK2Coop.CoopChat").GetMethod("OpenForTest", Flags).Invoke(null, null);
            return "CHAT-OPEN";
        }
        if (args[0] == "menu-ui")
            return "MENU-UI " + T("GK2Coop.CoopMenu").GetMethod("TestUi", Flags).Invoke(null, new object[] { args.Length > 1 ? args[1] : "describe", args.Length > 2 ? args[2] : "" });
        if (args[0] == "server-operator" && args.Length > 1 && args[1] == "header-close")
            return ServerOperator(args);
        if (args[0] == "dedicated-menu")
            return DedicatedMenu(args);
        if (args[0] == "shot")
        {
            T("UnityEngine.ScreenCapture").GetMethod("CaptureScreenshot", new[] { typeof(string) }).Invoke(null, new object[] { args[1] });
            return "SHOT " + args[1];
        }
        if (args[0] == "menu-status")
        {
            object network = G(T("LazyNetwork"), "NetworkManager");
            object netcode = G(T("Unity.Netcode.NetworkManager"), "Singleton");
            return "MENU network=" + (network == null ? "missing" : network.GetType().Name) +
                " netcode=" + (netcode == null ? "missing" : netcode.GetType().Name) +
                " listening=" + G(netcode, "IsListening") + " connected=" + G(netcode, "IsConnectedClient") +
                " gameState=" + G(G(T("MainGame"), "Instance"), "gameState");
        }
        if (args[0] == "menu-connect")
        {
            object network = G(T("LazyNetwork"), "NetworkManager");
            if (network == null) throw new Exception("LazyNetwork is not initialized on the menu");
            return "MENU-CONNECT started=" + Call(network, "ConnectToHost", args[1], ushort.Parse(args[2]));
        }
        if (args[0].StartsWith("steam-")) return SteamSpike.Run(args);
        if (args[0] == "transport")
        {
            Type wire = T("GK2Coop.CoopSteamTransportSwitch");
            return "TRANSPORT " + wire.GetProperty("ActiveName", Flags).GetValue(null, null) + " " + wire.GetMethod("Describe", Flags).Invoke(null, null);
        }
        if (args[0] == "menu-bootstrap")
        {
            Type menu = T("GK2Coop.CoopMenu");
            menu.GetField("nameField", Flags).SetValue(null, args.Length > 3 ? args[3] : "BootstrapGuest");
            menu.GetField("portField", Flags).SetValue(null, args[2]);
            menu.GetMethod("Apply", Flags).Invoke(null, new object[] { "Connect", args[1] });
            Type bootstrap = T("GK2Coop.CoopSaveBootstrap");
            bootstrap.GetMethod("Begin", Flags).Invoke(null, new object[] { args[1], ushort.Parse(args[2]) });
            object localName = T("GK2Coop.CoopSession").GetProperty("LocalName", Flags).GetValue(null, null);
            return "MENU-BOOTSTRAP started localName=" + localName;
        }
        if (args[0] == "profile-test-new-key")
        {
            T("GK2Coop.CoopPlayerProfiles").GetField("localKey", Flags).SetValue(null, Guid.NewGuid().ToString("N"));
            return "PROFILE-TEST fresh identity for next isolated join";
        }
        if (args[0] == "intro-skip-setting")
        {
            var setting = G(T("GK2Coop.CoopIntroSkip"), "NewGamesSetting");
            setting.GetType().GetProperty("Value").SetValue(setting, bool.Parse(args[1]), null);
            return "INTRO-SKIP setting=" + G(setting, "Value");
        }
        if (args[0] == "test-new-game")
        {
            if (MainGame.Instance.gameState.ToString() != "MainMenu") throw new Exception("New game requires the isolated main menu");
            MainGame.Instance.StartNewGame(skipMainScene: true);
            return "TEST-NEW-GAME invoked native entry point";
        }
        if (args[0] == "menu-disconnect")
        {
            object network = G(T("LazyNetwork"), "NetworkManager");
            Call(network, "DisconnectFromHost");
            return "MENU-DISCONNECT requested";
        }
        if (args[0] == "menu-return")
        {
            MainGame.Instance.GoToMenu();
            return "MENU-RETURN requested";
        }
        object game = G(T("MainGame"), "Instance");
        object save = G(game, "GameSave");
        object player = G(T("MainGame"), "PlayerData");
        if (save == null || player == null) throw new Exception("World not ready");
        object world = G(save, "worldData");
        object dropSystem = G(game, "dropSystem");
        object quests = G(save, "questSystemData");
        var scenes = List(world, "gameSceneDataList").Cast<object>().ToArray();
        var wgos = scenes.SelectMany(s => List(s, "wgoDataList").Cast<object>()).ToArray();
        var drops = scenes.SelectMany(s => List(s, "droppedItems").Cast<object>()).ToArray();
        switch (args[0])
        {
            case "native-regrowth":
            {
                WgoData growth;
                if (args[1] == "fixture")
                {
                    string recipeId = args[3];
                    var template = wgos.OfType<WgoData>().FirstOrDefault(wgo =>
                        wgo.SpawnWGOComponent?.FindStageById(recipeId) != null);
                    if (template == null) return "GROWTH missing template " + recipeId;
                    growth = new WgoData(args[2], MainGame.PlayerData.position.Value + new Vector3(float.Parse(args[4]), 0, 0),
                        MainGame.PlayerData.currentGameSceneId);
                    growth.SpawnWGOComponent.SpawnStages = template.SpawnWGOComponent.SpawnStages;
                    growth.CraftComponent.AddToQueue(new CraftElement(recipeId, 1, new CraftParamsData(recipeId, growth)));
                    T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags).Invoke(null,
                        new object[] { MainGame.PlayerController.CurrentGameScene, growth });
                }
                else
                {
                    growth = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    if (growth == null) return "GROWTH missing " + args[2];
                    if (args[1] == "advance")
                    {
                        var craft = growth.CraftComponent;
                        for (int frame = 0; frame < 4 && MainGame.WorldData.GetWgoData(growth.UniqueId) == growth; frame++)
                        {
                            craft.Update(100000f);
                            if (craft.HasPreFinishUpdate) craft.PreFinishUpdate(1f);
                        }
                        growth = MainGame.WorldData.GetWgoData(growth.UniqueId);
                        if (growth == null) return "GROWTH removed without a successor";
                    }
                }
                return "GROWTH " + growth.UniqueId.Id + " type=" + growth.id + " scene=" + growth.WorldId +
                    " next=" + (growth.CraftComponent.CurrentCraftElement?.CraftId ?? "none") +
                    " stages=" + growth.SpawnWGOComponent.SpawnStages.Count + " view=" + (GameScene.GetWgoViewGlobal(growth.UniqueId) != null);
            }
            case "nun-walk-fixture":
            {
                var nun = MainGame.WorldData.GetWgoDataByCustomTag("npc_nun");
                if (nun == null) return "NUN missing";
                if (args.Length > 1)
                {
                    var cult = System.Globalization.CultureInfo.InvariantCulture;
                    nun.MovementComponent.ForceStop();
                    nun.Position = new Vector3(float.Parse(args[1], cult), float.Parse(args[2], cult), float.Parse(args[3], cult));
                }
                return "NUN scene=" + nun.WorldId + " position=" + nun.Position.ToString("F2") + " moving=" + nun.MovementComponent.IsMoving;
            }
            case "session-repair":
            {
                if (args[1] == "waystones")
                    return string.Join("\n", wgos.OfType<WgoData>()
                        .Where(wgo => wgo.id.StartsWith("teleport_milestone_", StringComparison.Ordinal))
                        .Select(wgo => "WAYSTONE " + wgo.UniqueId + " " + wgo.id + " " + wgo.WorldId));
                if (args[1] == "open-waystone")
                {
                    var stone = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    var destination = MainGame.WorldData.GetWgoData(SGuid.Parse(args[3]));
                    MainGame.PlayerData.SetRes("milestones_activated", 2);
                    stone.SetGameRes("activated_milestone", 1);
                    destination.SetGameRes("activated_milestone", 1);
                    var handler = (TeleportMilestoneInteractionHandler)GameScene.GetWgoViewGlobal(stone.UniqueId)?.InteractionHandler;
                    return "WAYSTONE opened=" + (handler?.Interact(MainGame.PlayerController) == true);
                }
                if (args[1] == "press-waystone")
                {
                    var window = LazyBearTechnology.LazyUI.GetWindow<UIMapWindow>();
                    var marker = window.GetComponentsInChildren<UIMapMilestone>(false)
                        .FirstOrDefault(m => m.IsInteractable && m.WgoData?.UniqueId.Id == args[2]);
                    if (!window.IsShown || marker == null) return "WAYSTONE destination unavailable";
                    marker.OnClick();
                    return "WAYSTONE selected=True";
                }
                var station = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                if (args[1] == "zombie-indicator")
                {
                    var zombie = MainGame.ZombieSystemData.GetZombie(SGuid.Parse(args[3])) as ZombieWgoData;
                    if (zombie == null || zombie.AttachedWgoData != null || station.CraftComponent.CurrentCraftElement == null)
                        return "ZOMBIE-INDICATOR fixture unavailable";
                    var widget = FindAll(typeof(UICraftHintWidget)).OfType<UICraftHintWidget>()
                        .First(view => G(view, "craftResultItem") is Component result && result != null);
                    var dataField = typeof(UICraftHintWidget).BaseType.GetField("data", Flags);
                    var previous = dataField.GetValue(widget);
                    try
                    {
                        dataField.SetValue(widget, new UICraftHintWidgetData(station.CraftComponent));
                        bool low = (bool)typeof(UICraftHintWidget).GetMethod("TryUpdateZombieNotEnoughMasteryStatusIcon", Flags)
                            .Invoke(widget, new object[] { zombie });
                        return "ZOMBIE-INDICATOR updated=True low=" + low;
                    }
                    finally { dataField.SetValue(widget, previous); }
                }
                if (args[1] == "container-limit") station.Inventory.Data.InventorySize = 1;
                if (args[1] == "container" || args[1] == "container-limit")
                    return "CONTAINER fill=" + station.Inventory.Data.InventoryFillSize + " items=" + Items(station.Inventory);
                throw new ArgumentException("Unknown session repair action " + args[1]);
            }
            case "stability-hold-bootstrap":
                if (!holdBootstrapAcks && args[1] == "true")
                    PatchTestPrefix(T("GK2Coop.CoopSaveBootstrap").GetMethod("ReceiveAck", Flags), nameof(HoldBootstrapAck));
                holdBootstrapAcks = bool.Parse(args[1]);
                return "BOOTSTRAP hold=" + holdBootstrapAcks;
            case "stability-hold-transfer":
                if (!holdTransferRequests && args[1] == "true")
                    PatchTestPrefix(T("GK2Coop.CoopTransfers").GetMethod("Receive", Flags), nameof(HoldTransferRequest));
                holdTransferRequests = bool.Parse(args[1]);
                return "TRANSFER hold=" + holdTransferRequests;
            case "stability-hold-receipt":
                if (!holdTransferReceipts && args[1] == "true")
                    PatchTestPrefix(T("GK2Coop.CoopTransfers").GetMethod("Send", Flags), nameof(HoldTransferReceipt));
                holdTransferReceipts = bool.Parse(args[1]);
                return "RECEIPT hold=" + holdTransferReceipts;
            case "stability-flow":
                MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, bool.Parse(args[1]));
                return "FLOW set";
            case "stability-sequence":
            {
                // Isolate the wire order from a particular script's timing. Both offers use
                // the same native script name but have different instance numbers and positions.
                var share = T("GK2Coop.CoopSceneShare");
                share.GetField("nextPulse", Flags).SetValue(null, Time.unscaledTime + 40f);
                var offerType = share.GetNestedType("Offer", Flags);
                var landingType = share.GetNestedType("Landing", Flags);
                var net = Unity.Netcode.NetworkManager.Singleton;
                Vector3 at = MainGame.PlayerController.transform.position;
                string scene = MainGame.PlayerData.currentGameSceneId;
                for (uint index = 1; index <= 2; ++index)
                {
                    object offer = Activator.CreateInstance(offerType, true);
                    offerType.GetField("Sequence", Flags).SetValue(offer, index + 8100);
                    offerType.GetField("Script", Flags).SetValue(offer, "Event_124_Village_Money");
                    offerType.GetField("Event", Flags).SetValue(offer, "124_village_money_chest_1");
                    offerType.GetField("Name", Flags).SetValue(offer, "SequenceHost");
                    offerType.GetField("SceneId", Flags).SetValue(offer, scene);
                    offerType.GetField("Position", Flags).SetValue(offer, at);
                    if (args[1] == "rejoin")
                    {
                        offerType.GetField("Sequence", Flags).SetValue(offer, 8103u);
                        offerType.GetField("Name", Flags).SetValue(offer, "ReconnectHost");
                        share.GetField("ownedOffer", Flags).SetValue(null, offer);
                        share.GetField("nextPulse", Flags).SetValue(null, Time.unscaledTime + 180f);
                        return "SEQUENCE reconnect offer armed";
                    }
                    share.GetMethod("Send", Flags).Invoke(null, new[] { (object)net, offer, null, null });
                }
                object landing = Activator.CreateInstance(landingType);
                landingType.GetField("Scene", Flags).SetValue(landing, scene);
                landingType.GetField("Preset", Flags).SetValue(landing, "outdoor");
                landingType.GetField("Position", Flags).SetValue(landing, at + Vector3.right * (args[1] == "first" ? 2 : 5));
                share.GetMethod("SendEnd", Flags).Invoke(null, new[] { (object)net, net.LocalClientId, args[1] == "first" ? 8101u : 8102u, 1f, null, landing, false });
                return "SEQUENCE end=" + args[1] + " x=" + ((Vector3)landingType.GetField("Position", Flags).GetValue(landing)).x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            }
            case "scene-teleport-fixture":
            {
                var share = T("GK2Coop.CoopSceneShare");
                var net = Unity.Netcode.NetworkManager.Singleton;
                uint sequence = uint.Parse(args[1]);
                object landing = share.GetMethod("CurrentLanding", Flags).Invoke(null, null);
                var landingType = landing.GetType();
                Vector3 at = (Vector3)landingType.GetField("Position", Flags).GetValue(landing);
                bool completed = args[2] == "completed";
                bool local = args[2] == "offer-here" || completed;
                Vector3 destination = local ? at : at + Vector3.right * (sequence - 8100) * 2f;
                landingType.GetField("Position", Flags).SetValue(landing, destination);
                if (args[2] == "offer" || args[2] == "offer-here")
                {
                    share.GetField("nextPulse", Flags).SetValue(null, Time.unscaledTime + 25f);
                    var offerType = share.GetNestedType("Offer", Flags);
                    object offer = Activator.CreateInstance(offerType, true);
                    offerType.GetField("From", Flags).SetValue(offer, net.LocalClientId);
                    offerType.GetField("Sequence", Flags).SetValue(offer, sequence);
                    offerType.GetField("Script", Flags).SetValue(offer, args.Length > 3 ? args[3] : "Event_124_Village_Money");
                    offerType.GetField("Event", Flags).SetValue(offer, args.Length > 4 ? args[4] : "124_village_money_chest_1");
                    offerType.GetField("Name", Flags).SetValue(offer, "TeleportHost");
                    offerType.GetField("SceneId", Flags).SetValue(offer, MainGame.PlayerData.currentGameSceneId);
                    offerType.GetField("Position", Flags).SetValue(offer, destination);
                    share.GetMethod("Send", Flags).Invoke(null, new[] { (object)net, offer, null, null });
                }
                else
                {
                    share.GetMethod("SendEnd", Flags).Invoke(null, new[] { (object)net, net.LocalClientId, sequence, 1f, null, landing, completed });
                }
                return "TELEPORT-FIXTURE x=" + destination.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            }
            case "scene-bonfire-fixture":
            {
                var share = T("GK2Coop.CoopSceneShare");
                share.GetMethod("FireEventPrefix", Flags).Invoke(null, new object[] { "Event_07_Village-Head", "7_intro_village_foreman_1", null });
                GlobalScriptsManager.FireEvent("Guards_Bonfire", "disable");
                return "BONFIRE preserves=" + share.GetField("pendingScript", Flags).GetValue(null);
            }
            case "scene-teleport-position":
                return "TELEPORT-POSITION scene=" + MainGame.PlayerData.currentGameSceneId +
                    " x=" + MainGame.PlayerController.transform.position.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            case "stability-end-second":
            {
                var share = T("GK2Coop.CoopSceneShare");
                var net = Unity.Netcode.NetworkManager.Singleton;
                object landing = share.GetMethod("CurrentLanding", Flags).Invoke(null, null);
                uint sequence = args.Length > 1 ? uint.Parse(args[1]) : 8102u;
                share.GetMethod("SendEnd", Flags).Invoke(null, new[] { (object)net, net.LocalClientId, sequence, 1f, null, landing, false });
                if (sequence == 8103u)
                {
                    share.GetField("ownedOffer", Flags).SetValue(null, null);
                    share.GetField("nextPulse", Flags).SetValue(null, 0f);
                }
                return "SEQUENCE second ended";
            }
            case "stability-sequence-state":
            {
                var share = T("GK2Coop.CoopSceneShare");
                string OfferState(object instance) => instance == null ? "none" : G(instance, "Sequence") + ":" + G(instance, "SourceEnded");
                return "SEQUENCE waiting=" + OfferState(G(share, "offer")) + " missed=" + OfferState(G(share, "missedHostScene")) +
                    " queued=" + string.Join(",", ((IEnumerable)G(share, "sceneQueue")).Cast<object>().Select(OfferState));
            }
            case "dialogue-reflection":
            {
                Type nodeType = T("GK2.FlowCanvasNodes.Flow_FireEventOnWgoData");
                object node = Activator.CreateInstance(nodeType);
                Type portType = T("FlowCanvas.ValueInput`1").MakeGenericType(typeof(string));
                object port = Activator.CreateInstance(portType, node, "eventName", "eventName");
                nodeType.GetField("eventName", Flags).SetValue(node, port);
                bool legacyAmbiguous = false;
                try { portType.GetProperty("value", Flags); } catch (AmbiguousMatchException) { legacyAmbiguous = true; }
                var checker = T("GK2Coop.CoopSceneShare").GetMethod("IsSharedBodyDelivery", Flags);
                var result = new StringBuilder("REFLECTION legacyAmbiguous=" + legacyAmbiguous);
                foreach (string label in new[]{"add_body","drop_body","interact"})
                {
                    portType.GetMethods(Flags | BindingFlags.DeclaredOnly).Single(m => m.Name == "SetDefaultAndSerializedValue").Invoke(port, new object[]{label});
                    result.Append(" " + label + "=" + checker.Invoke(null, new[]{node}));
                }
                return result.ToString();
            }
            case "dialogue-reuse":
            {
                Type guard = T("GK2Coop.CoopDialogueGuard");
                var enabled = guard.GetProperty("Enabled", Flags);
                bool original = (bool)enabled.GetValue(null, null);
                var presets = G(G(T("Bubble"), "instance"), "speechBubblePresets") as IList;
                var preset = (LazyBearTechnology.SpeechBubblePreset)presets[2];
                var counts = new int[2];
                var continuation = new int[2];
                try
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        enabled.SetValue(null, pass == 1, null);
                        int count = 0, speaker = 891761 + pass;
                        Action previous = () =>
                        {
                            count++;
                            // Bound the unguarded baseline: reproduce the native re-entry without crashing.
                            if (count < 5) LazyBearTechnology.UISpeechBubble.ShowMessage(speaker, "5_intro_graveyard_autopsy_14", new Vector2(300,300), preset, onDisappeared: () => continuation[pass]++);
                        };
                        LazyBearTechnology.UISpeechBubble.ShowMessage(speaker, "5_intro_graveyard_autopsy_13", new Vector2(300,300), preset, onDisappeared: previous);
                        var last = LazyBearTechnology.UISpeechBubble.ShowMessage(speaker, "5_intro_graveyard_autopsy_14", new Vector2(300,300), preset, onDisappeared: () => { });
                        typeof(LazyBearTechnology.UISpeechBubble).GetMethod("ForceHide", Flags).Invoke(last, null); counts[pass] = count;
                    }
                }
                finally { enabled.SetValue(null, original, null); }
                return "REUSE baseline=" + counts[0] + " guarded=" + counts[1] + " lostContinuation=" + continuation[0] +
                    " recoveredContinuation=" + continuation[1] + " " + guard.GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "tavern-quest-fixture":
            {
                var questSystem = MainGame.Instance.GameSave.questSystemData;
                if (args[1] == "meet") questSystem.StartQuest("7_village_head_meet");
                else if (args[1] == "foreman") questSystem.CompleteQuest("7_village_head_foreman");
                return "TAVERN " + string.Join(", ", questSystem.questCollection.quests
                    .Where(q => q.id.StartsWith("7_village_head", StringComparison.Ordinal)).Select(q => q.id + "=" + q.status));
            }
            case "village-story":
            {
                if (args[1] == "prerequisite")
                {
                    MainGame.Instance.GameSave.questSystemData.CompleteQuest("7_village_head_trading_tutorial");
                    return "VILLAGE prerequisite completed through the native quest system";
                }
                if (args[1] == "quests")
                    return "VILLAGE " + string.Join(", ", MainGame.Instance.GameSave.questSystemData.questCollection.quests
                        .Where(q => q.id.StartsWith("8_village_trader", StringComparison.Ordinal) ||
                            q.id.StartsWith("9_village_brothers", StringComparison.Ordinal) || q.id == "12_village_boat_brothers")
                        .Select(q => q.id + "=" + q.status));
                var storyWorld = MainGame.WorldData;
                var npc = storyWorld.GetWgoDataByCustomTag(args[2]) ?? storyWorld.GetWgoDataList(args[2])?.FirstOrDefault();
                if (npc == null) return "ACTOR missing";
                if (args[1] == "post")
                {
                    var post = storyWorld.gdPointsData.GetGDPointDataById(args[3]);
                    return "ACTOR-POST at=" + (post != null && npc.WorldId == post.GameSceneDataId &&
                        (npc.Position - post.Position).sqrMagnitude < 0.04f) + " hidden=" + npc.IsHidden +
                        " view=" + (GameScene.GetWgoViewGlobal(npc.UniqueId) != null);
                }
                if (args[1] == "sync")
                {
                    var tracked = (IDictionary)G(T("GK2Coop.CoopStoryNpcSync"), "actors");
                    var actor = tracked.Values.Cast<object>().FirstOrDefault(value => G(value, "Definition") as string == npc.id);
                    var pose = G(actor, "State");
                    return "ACTOR-SYNC native=" + npc.Position.ToString("F2") + " direction=" + npc.MovableDirection.ToString("F2") +
                        " tracked=" + (actor != null) + " remaining=" + (actor == null ? 0 : (float)G(actor, "Until") - Time.unscaledTime).ToString("F1") +
                        " sentOrReceived=" + G(pose, "Position") + " moving=" + G(pose, "Moving");
                }
                if (args[1] == "stale")
                {
                    npc.MovementComponent.ForceStop();
                    npc.Position += Vector3.right * 8f;
                    npc.IsHidden = true;
                }
                var actorView = GameScene.GetWgoViewGlobal(npc.UniqueId);
                return "ACTOR " + npc.id + " world=" + npc.WorldId + " position=" + npc.Position.ToString("F2") +
                    " hidden=" + npc.IsHidden + " moving=" + npc.MovementComponent.IsMoving + " view=" + (actorView != null);
            }
            case "recovery-state":
                return "RECOVERY report=" + G(T("GK2Coop.CoopRecovery"), "LastReport") + "\nerror=" + G(T("GK2Coop.CoopRecovery"), "LastError") + "\n" +
                    string.Join("\n", (string[])T("GK2Coop.CoopRecovery").GetMethod("StatusLines", Flags).Invoke(null, null));
            case "diagnostics-f9":
                Call(G(T("GK2Coop.Plugin"), "Instance"), "CaptureF9");
                return "F9 requested";
            case "diagnostics-marker":
            {
                var logger = (BepInEx.Logging.ManualLogSource)G(G(T("GK2Coop.Plugin"), "Instance"), "LogSource");
                logger.LogInfo("BepInEx marker " + args[1] + " " + new string('\u754c', 400));
                UnityEngine.Debug.Log("Unity marker " + args[1]);
                return "Diagnostics markers written";
            }
            case "diagnostics-relay":
                T("GK2Coop.CoopLogRelay").GetProperty("Enabled", Flags).SetValue(null, bool.Parse(args[1]), null);
                return "Diagnostics relay set";
            case "diagnostics-input":
                MainGame.PlayerController.SetControlTakenType(TakenControlType.BySelf, bool.Parse(args[1]));
                return "Diagnostic input lock set";
            case "native-movement-lock":
            {
                var body = MainGame.PlayerController.PhysicalBody;
                if (args.Length > 1) body.LockMovement(bool.Parse(args[1]));
                return $"NATIVE-MOTION locked={G(body, "isMovementLocked")} kinematic={body.Rb.isKinematic}";
            }
            case "native-work-docks":
            {
                var playerController = MainGame.PlayerController;
                var localPath = playerController.PlayerLocalAreaMovement;
                var targetView = FindAll(typeof(Wgo)).OfType<Wgo>()
                    .First(view => view.Data?.id == args[1] && view.gameObject.activeInHierarchy);
                var ownTester = playerController.PhysicalBody.GetComponentInChildren<PlayerColliderTester>();
                var currentTester = (Collider)typeof(PlayerColliderTester).GetField("thisCollider", Flags).GetValue(null);
                var savedCollider = currentTester == null ? "missing" :
                    ownTester != null && currentTester.gameObject == ownTester.gameObject ? "local" : "remote";
                localPath.RescanPlayerGraph();
                return $"WORK-DOCKS body={playerController.transform.position:F2} data={playerController.PlayerData.position.Value:F2} " +
                    $"count={targetView.DockPoints.Count} colliders={targetView.MainWgoPart.InteractableColliders?.Count} tester={savedCollider} localTester={ownTester != null}\n" +
                    string.Join("\n", targetView.DockPoints.Select(point =>
                        $"DOCK {point.transform.position:F2} {point.Direction} active={point.gameObject.activeInHierarchy} reachable={localPath.IsReachable(point.transform.position)}"));
            }
            case "tx-nested-move":
            case "tx-move":
            {
                var chest = (Inventory)G(wgos.First(w => Id(w) == args[1]), "Inventory");
                if (args[0] == "tx-nested-move") chest = new Inventory(chest.Data.Inventory.First(i => i.id == "body_corpse"));
                var bag = MainGame.PlayerData.inventory;
                var txFrom = args[2] == "take" ? chest : bag;
                var txTo = args[2] == "take" ? bag : chest;
                var txItem = txFrom.Data.Inventory.FirstOrDefault(i => i.id == args[3]);
                if (txItem == null) return "TX no txItem";
                var template = FindAll(typeof(UIItemCell)).OfType<UIItemCell>().First(c => c.gameObject.scene.IsValid());
                var cell = UnityEngine.Object.Instantiate(template);
                try
                {
                    typeof(UIItemCell).GetField("displayingItem", Flags).SetValue(cell, txItem);
                    var handler = new InventoryUIItemMoveOpHandler(() => txFrom, () => txTo);
                    typeof(InventoryUIItemMoveOpHandler).GetMethod("TryMoveItem", Flags).Invoke(handler, new object[] { cell, int.Parse(args[4]), txFrom, txTo });
                    if (args.Length > 5) typeof(InventoryUIItemMoveOpHandler).GetMethod("TryMoveItem", Flags).Invoke(handler, new object[] { cell, int.Parse(args[4]), txFrom, txTo });
                    lastTransferRequest = G(T("GK2Coop.CoopTransfers"),"request") as byte[];
                }
                finally { UnityEngine.Object.Destroy(cell.gameObject); }
                return "TX requested busy=" + G(T("GK2Coop.CoopTransfers"), "Busy");
            }
            case "tx-give":
            {
                var txItem = MainGame.PlayerData.inventory.Data.Inventory.First(i => i.id == args[2]);
                T("GK2Coop.CoopTransfers").GetMethod("GiveTo", Flags).Invoke(null, new object[] { ulong.Parse(args[1]), txItem, int.Parse(args[3]) });
                return "TX gift requested";
            }
            case "tx-state": return "TX busy=" + G(T("GK2Coop.CoopTransfers"), "Busy") + " settled=" + G(T("GK2Coop.CoopPlayerProfiles"), "settled") + " bag=" + Items(G(player, "inventory"));
            case "tx-repeat":
                if(lastTransferRequest==null) return "TX no cached request";
                T("GK2Coop.CoopTransfers").GetMethod("Send",Flags).Invoke(null,new object[]{(ulong)0,lastTransferRequest});
                return "TX repeated the same packet";
            case "tx-arm-overflow":
            {
                if(!overflowPatched)
                {
                    var harmonyType=T("HarmonyLib.Harmony");var methodType=T("HarmonyLib.HarmonyMethod");
                    var patcher=Activator.CreateInstance(harmonyType,new object[]{"com.fabio.gk2coop.test.overflow"});
                    var prefix=Activator.CreateInstance(methodType,new object[]{typeof(GameplayProbe).GetMethod("TransferOverflowPrefix",Flags)});
                    var finalizer=Activator.CreateInstance(methodType,new object[]{typeof(GameplayProbe).GetMethod("TransferOverflowFinalizer",Flags)});
                    harmonyType.GetMethods().First(m=>m.Name=="Patch" && m.GetParameters().Length==5).Invoke(patcher,new object[]{T("GK2Coop.CoopTransfers").GetMethod("Receive",Flags),prefix,null,null,finalizer});
                    overflowPatched=true;
                }
                forceTransferOverflow=true;return "TX overflow armed for the next receipt";
            }
            case "reliability-chest": return "CHEST "+Items(G(wgos.First(w=>Id(w)==args[1]),"Inventory"));
            case "drop-count": return "DROP-COUNT "+args[1]+"="+drops.Where(d=>Convert.ToString(G(d,"Id"))==args[1]).Sum(d=>Convert.ToInt32(G(d,"Count")));
            case "party-map-open":
                LazyBearTechnology.LazyUI.GetWindow<UIMapWindow>().Open(new MapPageWidgetData(MainGame.Instance.GameSave, false, null));
                return "MAP opened";
            case "party-map-state":
                return "MAP " + string.Join(";", FindAll(typeof(RectTransform)).OfType<RectTransform>().Where(t=>t.name.StartsWith("GK2CoopMap_")).Select(t=>t.name+"="+t.gameObject.activeInHierarchy+"@"+t.anchoredPosition));
            case "party-map-close":
                LazyBearTechnology.LazyUI.GetWindow<UIMapWindow>().Close(); return "MAP closed";
            case "tx-menu":
            {
                var selectedItem = MainGame.PlayerData.inventory.Data.Inventory.First(i=>i.id==args[1]);
                var menuData = new UIContextMenuWindowData { Options = new System.Collections.Generic.List<UIContextMenuWindowWidgetData>() };
                var fill=typeof(PlayerInventoryUIItemOpHandler).GetMethod("FillContextPressData",Flags);
                fill.Invoke(new PlayerInventoryUIItemOpHandler(MainGame.PlayerData), new object[]{null,selectedItem,menuData});
                bool primaryGives=menuData.Options.Any(o=>o.name.StartsWith("Give to "));
                if(args.Length>2 && args[2]=="primary") return "PRIMARY gives="+primaryGives;
                menuData.Options.Clear();
                T("GK2Coop.CoopTransfers").GetMethod("ContextStart",Flags).Invoke(null,null);
                try{fill.Invoke(new PlayerInventoryUIItemOpHandler(MainGame.PlayerData), new object[]{null,selectedItem,menuData});}
                finally{T("GK2Coop.CoopTransfers").GetMethod("ContextEnd",Flags).Invoke(null,null);}
                return "TXMENU " + string.Join(";",menuData.Options.Select(o=>o.name+"="+o.enabled));
            }
            case "party-go":
                T("GK2Coop.CoopPartyTools").GetMethod(args[1], Flags).Invoke(null, args.Length > 2 ? new object[] { ulong.Parse(args[2]) } : null);
                return "PARTY-TOOLS " + args[1];
            case "scene-expire-owner":
            {
                var type=T("GK2Coop.CoopSceneShare");
                var watched=G(type,"watching");
                if(watched==null) return "SCENE no active viewer";
                ulong owner=(ulong)G(watched,"From");
                var pulses=(System.Collections.IDictionary)G(type,"ownerPulses");
                pulses[owner]=Time.unscaledTime-21f;
                return "SCENE owner heartbeat expired";
            }
            case "reliability-near":
            {
                var wgo = (WgoData)wgos.First(w => Id(w) == args[1]);
                var scene = MainGame.Instance.GameSave.worldData.GetGameSceneDataById(wgo.WorldId);
                var travelType = T("GK2Coop.CoopSceneShare+PositionTeleport");
                var travel = (TeleportDataBase)Activator.CreateInstance(travelType, Flags, null, new object[] { scene, wgo.Position + new Vector3(0,0,-1), "outdoor", null }, null);
                PlayerController.Teleport(travel);
                return "NEAR " + args[1];
            }
            case "reliability-objects":
                return string.Join("\n", wgos.Where(w => args.Length == 1 || Convert.ToString(G(w, "id")).Contains(args[1])).Take(100).Select(w => "OBJ " + Id(w) + " " + G(w,"id") + " " + G(w,"WorldId") + " " + G(w,"Position")));
            case "repair-catalog":
                return string.Join("\n", List(G(T("GameBalance"),"Me"),"craftDefs").Cast<object>().Where(c=>!string.IsNullOrEmpty(Convert.ToString(G(c,"replaceWgoId")))).Take(150).Select(c=>G(c,"id")+" -> "+G(c,"replaceWgoId")));
            case "study-catalog":
                return string.Join("\n", GameBalance.Me.surveyDefs.Where(def => !def.isScienceFuelCraft && !def.surveyedAtStart &&
                    !MainGame.Instance.GameSave.knowledgeSystem.IsSurveyCompleted(def) &&
                    def.onCraftEndExpressions.Any(expr => expr.GetRawExpressionString().Contains("OpenSurveyResultWindow"))).Take(14)
                    .Select(def => $"STUDY {def.id} once={def.isOneTimeCraft} items={string.Join(",", def.GetSurveyedItemDefs().Take(4).Select(item => item.id))} needs={string.Join(",", def.needItems.Select(need => need.id))} hooks={string.Join(";", def.onCraftEndExpressions.Select(expr => G(expr, "expressionStringUnparsed")))}"));
            case "station-upgrade-state":
            {
                var building = GameBalance.Me.GetData<BuildingDef>(args[1]);
                var knowledge = MainGame.Instance.GameSave.knowledgeSystem;
                return $"UPGRADE {building.id} locked={knowledge.lockedBuildings.Contains(building.id)} objects={string.Join(",", wgos.OfType<WgoData>().Where(candidate => candidate.id == args[2]).Select(candidate => candidate.UniqueId.Id + "@" + candidate.WorldId))}";
            }
            case "station-blueprint":
            {
                if (args.Length > 2)
                    T("GK2Coop.CoopKnowledgeSync").GetField("nextCheck", Flags).SetValue(null,
                        Time.unscaledTime + float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
                var knowledge = MainGame.Instance.GameSave.knowledgeSystem;
                return "BLUEPRINT " + args[1] + " unlocked=" + knowledge.unlockedBuildings.Contains(args[1]);
            }
            case "station-upgrade-setup":
            {
                var building = GameBalance.Me.GetData<BuildingDef>(args[1]);
                var knowledge = MainGame.Instance.GameSave.knowledgeSystem;
                knowledge.UnlockBuilding(building.id);
                if (args.Length > 2 && args[2] == "locked") knowledge.LockBuilding(building.id);
                else foreach (var need in building.needItems) MainGame.PlayerData.inventory.AddItemToInventory(new Item(need.id, need.GetCount()));
                return "UPGRADE prepared " + building.id;
            }
            case "station-upgrade-click":
            {
                var def = GameBalance.Me.GetData<BuildingDef>(args[1]);
                var builderView = GameScene.GetWgoViewGlobal(((WgoData)wgos.First(candidate => Id(candidate) == args[2])).UniqueId);
                var window = LazyBearTechnology.LazyUI.GetWindow<UIBuildingWindow>();
                var build = BuildData.GetDataForBuild(def);
                var data = new UIBuildingWindowData(builderView, MainGame.PlayerData, new System.Collections.Generic.List<BuildData> { build },
                    (_, __) => throw new InvalidOperationException("Unpatched scripted purchase"), (_, __) => true);
                window.Open(data);
                typeof(UIBuildingWindow).GetMethod("OnBuildPressed", Flags).Invoke(window, new object[] { build, def.needItems });
                return "UPGRADE clicked " + def.id;
            }
            case "station-targeted-upgrade":
            {
                var upgradeBuilderView = GameScene.GetWgoViewGlobal(((WgoData)wgos.First(candidate => Id(candidate) == args[1])).UniqueId);
                var upgradeTarget = GameScene.GetWgoViewGlobal(((WgoData)wgos.First(candidate => Id(candidate) == args[2])).UniqueId);
                var def = GameBalance.Me.GetData<BuildingDef>("conveyor_storage_upgrade_u");
                var area = upgradeTarget.GetComponentsInChildren<BuildArea>(true).FirstOrDefault(value => value.Id == def.customBuildAreaId);
                if (area == null) return "UPGRADE no native target area";
                var manager = LazyBearTechnology.LazySingleton<BuildManager>.Instance;
                var desk = typeof(BuildManager).GetField("currentBuildDesk", Flags);
                var hint = typeof(BuildController).GetField("currentFullCoverSoftHintArea", Flags);
                object savedDesk = desk.GetValue(manager);
                object savedHint = hint.GetValue(manager.BuildController);
                var control = new GameObject("Private test upgrade pointer");
                try
                {
                    desk.SetValue(manager, upgradeBuilderView);
                    hint.SetValue(manager.BuildController, area);
                    var pointer = control.AddComponent<UpgradeBuildPointer>();
                    pointer.Init(BuildData.GetDataForBuild(def), "");
                    typeof(BuildPointerObject).GetField("shownAsActive", Flags).SetValue(pointer, true);
                    var input = control.AddComponent<BuildPointer>();
                    typeof(BuildPointer).GetField("pointerObject", Flags).SetValue(input, pointer);
                    return "UPGRADE pointer accepted=" + input.TryBuildActionInput();
                }
                finally
                {
                    desk.SetValue(manager, savedDesk);
                    hint.SetValue(manager.BuildController, savedHint);
                    UnityEngine.Object.Destroy(control);
                }
            }
            case "station-recover":
                T("GK2Coop.CoopStationUpgrades").GetMethod("Recover", Flags).Invoke(null, new[] { save });
                T("GK2Coop.CoopStationWork").GetMethod("RecoverSavedWorkers", Flags).Invoke(null, new[] { save });
                return "STATION recovery invoked";
            case "station-study-state":
            {
                var survey = GameBalance.GetSurveyDef(args[1]);
                return "STUDY completed=" + MainGame.Instance.GameSave.knowledgeSystem.IsSurveyCompleted(survey) +
                    " result=" + G(LazyBearTechnology.LazyUI.GetWindow<UISurveyResultWindow>(), "IsShown");
            }
            case "station-study-close":
                LazyBearTechnology.LazyUI.GetWindow<UISurveyResultWindow>().Close();
                return "STUDY result closed";
            case "station-study":
            {
                var station = (WgoData)wgos.First(candidate => Id(candidate) == args[1]);
                var survey = GameBalance.GetSurveyDef(args[2]);
                var itemDef = survey.GetSurveyedItemDefs()[0];
                foreach (var need in survey.needItems)
                    MainGame.PlayerData.inventory.AddItemToInventory(new Item(need.id, need.GetCount(station)));
                foreach (var need in survey.needItemsFromWgo)
                    station.Inventory.AddItemToInventory(new Item(need.id, need.GetCount(station)));
                var studyItem = new Item(itemDef.id);
                station.TrySetWorker(MainGame.PlayerController);
                var data = new UIResourceBasedCraftWindowData(station);
                var course = (CraftElementSurvey)typeof(UIResourceBasedCraftWindowData).GetMethod("CreateCraftElement", Flags).Invoke(data, new object[] { studyItem, survey, station });
                CraftStatus startCheck = station.CraftComponent.GetStartCraftStatus(course);
                typeof(UIResourceBasedCraftWindowData).GetField("currentSurveyDef", Flags).SetValue(data, survey);
                typeof(UIResourceBasedCraftWindowData).GetField("currentCraftElement", Flags).SetValue(data, course);
                typeof(UIResourceBasedCraftWindowData).GetMethod("OnStartSurvey", Flags).Invoke(data, null);
                var active = station.CraftComponent.CurrentCraftElement;
                if (active?.IsStarted != true) return "STUDY start=False status=" + station.CraftComponent.Status + " check=" + startCheck;
                active.UpdateActualOutputBeforeFinish();
                station.CraftComponent.TryFinishCurCraft();
                return "STUDY finish=" + station.CraftComponent.Status + " assignedWorker=" + (station.Worker != null);
            }
            case "station-worker":
            {
                var station = (WgoData)wgos.First(candidate => Id(candidate) == args[1]);
                var field = typeof(WgoData).GetField("workerId", Flags);
                if (args.Length > 2) field.SetValue(station, new SGuid());
                return "STATION workerEmpty=" + ((SGuid)field.GetValue(station)).IsEmpty;
            }
            case "station-remote-worker":
            {
                var station = (WgoData)wgos.First(candidate => Id(candidate) == args[1]);
                object remotePlayer = T("GK2Coop.CoopDropSync").GetMethod("ResolvePlayerDataFor", Flags)
                    .Invoke(null, new object[] { ulong.Parse(args[2]) });
                var remoteWorker = (PlayerController)T("GK2Coop.CoopToolSync").GetMethod("ResolveController", Flags)
                    .Invoke(null, new[] { remotePlayer });
                bool acquired = false;
                T("GK2Coop.CoopPlayerContext").GetMethod("Run", Flags).Invoke(null,
                    new[] { remotePlayer, remoteWorker, "station test", (Action)(() => acquired = station.TrySetWorker(remoteWorker)) });
                return "STATION assigned=" + acquired + " workerEmpty=" + ((SGuid)typeof(WgoData).GetField("workerId", Flags).GetValue(station)).IsEmpty;
            }
            case "tx-nested-fixture":
            {
                var rootBag = (Inventory)G(wgos.First(w => Id(w) == args[1]), "Inventory");
                var corpse = new Item("body_corpse", 1);
                typeof(Item).GetField("inventory", Flags).SetValue(corpse, new System.Collections.Generic.List<Item>{new Item("nails_copper", 1)});
                rootBag.AddItemToInventory(corpse);
                return "NESTED fixture body_corpse with nails_copper";
            }
            case "repair-fixture":
            {
                string wanted=args.Length>1?args[1]:"power_switch_table_broken";
                var def=GameBalance.Me.GetDataOrNull<WGODef>(wanted);
                if(def==null) return "REPAIR no definition "+wanted;
                var data=new WgoData(wanted, MainGame.PlayerData.position.Value+new Vector3(2,0,0),MainGame.PlayerData.currentGameSceneId);
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlace",Flags).Invoke(null,new object[]{MainGame.PlayerController.CurrentGameScene,data});
                return "REPAIR "+data.UniqueId+" "+wanted;
            }
            case "repair-state":
            {
                var match=wgos.OfType<WgoData>().FirstOrDefault(w=>w.UniqueId.Id==args[1]);
                if(match==null) return "REPAIR missing";
                return "REPAIR "+match.UniqueId+" "+match.id+" view="+(GameScene.GetWgoViewGlobal(match.UniqueId)!=null);
            }
            case "tx-profile":
            case "tx-stale-upload":
            {
                var profileType = T("GK2Coop.CoopPlayerProfiles");
                var keys = (System.Collections.IDictionary)G(profileType,"keysByClient");
                ulong peer = ulong.Parse(args[1]);
                string profilePath = (string)profileType.GetMethod("ProfilePath",Flags).Invoke(null,new[]{keys[peer]});
                byte[] packed = File.ReadAllBytes(profilePath);
                var gzip = T("GK2Coop.Gzip");
                var raw = (byte[])gzip.GetMethod("Decompress",Flags).Invoke(null,new object[]{packed});
                var savedPlayer = (PlayerData)profileType.GetMethod("Deserialize",Flags).Invoke(null,new object[]{raw});
                int revision = savedPlayer.GetResInt("coop_transfer_revision");
                string originalItems = Items(savedPlayer.inventory);
                if(args[0]=="tx-stale-upload")
                {
                    savedPlayer.SetRes("coop_transfer_revision",Math.Max(0,revision-1));savedPlayer.inventory.Clear();
                    raw=(byte[])profileType.GetMethod("Serialize",Flags).Invoke(null,new object[]{savedPlayer});
                    var oldPacket=(byte[])gzip.GetMethod("Compress",Flags).Invoke(null,new object[]{raw});
                    profileType.GetMethod("StoreUpload",Flags).Invoke(null,new object[]{peer,oldPacket});
                    return "STALE unchanged="+packed.SequenceEqual(File.ReadAllBytes(profilePath));
                }
                return "PROFILE revision="+revision+" bag="+originalItems;
            }
            case "battle-sweep":
            {
                MainGame.PlayerData.hpComponent.IsImmuneToDamage=true;
                var fight=LazyBearTechnology.LazySingleton<FightingGameController>.Instance;
                var enemies=fight.TargetsDatabase.AllTargets.Where(t=>t.Team==LazyConsts.Fighting.TeamType.WildZombie).Select(t=>t.entity).OfType<Wgo>().ToArray();
                foreach(var enemy in enemies) if(enemy!=null) enemy.CombatEntityHpComponent.ApplyDamage(100000);
                var clock=(FightingLevelPresetProcessor)G(fight,"presetProcessor");
                return "SWEEP enemies="+enemies.Length+" state="+fight.CurrentFightState+" progress="+clock.CurrentProgress+" duration="+clock.TotalDuration+" paused="+fight.IsPaused+" playing="+clock.IsPlaying;
            }
            case "battle-confirm":
            {
                var win=LazyBearTechnology.LazyUI.GetWindow<FightWinWindow>();
                var lose=LazyBearTechnology.LazyUI.GetWindow<FightLoseWindow>();
                if(win.gameObject.activeInHierarchy) {win.Close();return "BATTLE win confirmed";}
                if(lose.gameObject.activeInHierarchy) {lose.Close();return "BATTLE loss confirmed";}
                return "BATTLE pending";
            }
            case "battle-sync-check":
            {
                var combat = T("GK2Coop.CoopPartyCombat");
                var worldSync = T("GK2Coop.CoopWorldSync");
                var fight = (FightingGameController)FightController();
                var enemies = fight.TargetsDatabase.AllTargets
                    .Where(target => target.Team == LazyConsts.Fighting.TeamType.WildZombie)
                    .Select(target => target.entity).OfType<Wgo>().ToArray();
                var owns = combat.GetMethod("OwnsBattleDeath", Flags);
                int tracked = enemies.Count(enemy => (bool)owns.Invoke(null, new object[] { enemy.Data }));
                var health = MainGame.PlayerData.hpComponent;
                var uiWin = LazyBearTechnology.LazyUI.GetWindow<FightWinWindow>();
                var uiLose = LazyBearTechnology.LazyUI.GetWindow<FightLoseWindow>();
                return $"BATTLE-SYNC state={fight.CurrentFightState} enemies={enemies.Length} tracked={tracked}" +
                    $" win={uiWin.IsShown} loss={uiLose.IsShown} hp={health.Hp}/{health.MaxHpValue}" +
                    $" control={MainGame.PlayerController.IsControlsEnabled} " +
                    worldSync.GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "battle-enemy-ids":
            {
                var fight = (FightingGameController)FightController();
                var replicaIds = (IDictionary)G(T("GK2Coop.CoopPartyCombat"), "replicaIds");
                return "BATTLE-ENEMY-IDS " + string.Join(",", fight.TargetsDatabase.AllTargets
                    .Where(target => target.Team == LazyConsts.Fighting.TeamType.WildZombie)
                    .Select(target => target.entity).OfType<Wgo>().Where(wgo => wgo != null)
                    .Select(wgo => replicaIds[wgo] as string ?? wgo.Data.UniqueId.Id).OrderBy(id => id, StringComparer.Ordinal));
            }
            case "battle-casualty-fixture":
            {
                string folder = Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"));
                var fight = (FightingGameController)FightController();
                if (string.IsNullOrEmpty(folder) || !Unity.Netcode.NetworkManager.Singleton.IsHost ||
                    fight.CurrentFightState != FightState.ActiveFight)
                    return "BATTLE-CASUALTY requires an isolated hosted battle";
                var casualty = fight.CurrentLevel.AlliesSpawns.SelectMany(spawn => spawn.Fighters)
                    .Single(data => data.id == args[1]);
                int hp = casualty.HpComponent.Hp;
                if (hp > 0) casualty.HpComponent.ApplyDamage(hp);
                return $"BATTLE-CASUALTY {casualty.id} id={casualty.UniqueId.Id} hp={casualty.HpComponent.Hp}";
            }
            case "battle-prefight":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIPrefightWindow>();
                if (!window.IsShown || G(window, "data") is not UIPrefightWindowData data)
                    return "BATTLE prefight closed";
                bool started = args.Length > 1 && args[1] == "start" && (bool)Call(window, "OnStartPressed");
                return "BATTLE prefight level=" + data.FightDefinition.id + " allowClose=" + data.AllowClose +
                    " ready=" + data.HasEnoughDefencePower + " started=" + started +
                    " defense=" + data.CurrentDefencePower + "/" + data.FightDefinition.defencePowerLock +
                    " defenses=" + data.BuildingsQuality + " squads=" + data.CurrentSquadCount + "/" + data.FightDefinition.squads;
            }
            case "battle-roster":
            {
                var fight = (FightingGameController)FightController();
                var roster = MainGame.Instance.GameSave.militaryBaseData.fighterContainersSelectedForFight;
                var allies = fight.CurrentLevel?.AlliesSpawns.SelectMany(spawn => spawn.Fighters)
                    .Select(fighter => fighter.id + ":" + fighter.UniqueId);
                return $"BATTLE-ROSTER selected={string.Join(",", roster)} allies={string.Join(",", allies ?? Enumerable.Empty<string>())}";
            }
            case "battle-planner-catalog":
                return string.Join("\n", GameBalance.Me.fightDefinitions
                    .Where(definition => args.Length < 2 || definition.id.StartsWith(args[1], StringComparison.Ordinal))
                    .Select(definition => $"BATTLE-PLAN {definition.id} defense={definition.defencePowerLock} " +
                        $"squads={definition.squads} towers={!definition.isTowersUnavailable} " +
                        $"barricades={!definition.isBarricadesUnavailable} next={definition.onWinNextFightId}"));
            case "battle-squad-slots":
                return string.Join("\n", MainGame.Instance.GameSave.militaryBaseData.fighterContainers.Select(id =>
                {
                    var slot = MainGame.WorldData.GetWgoData(id);
                    var flag = slot == null ? null : MainGame.WorldData.GetWgoData(SGuid.Parse(slot.GameResStr.Get("fighters_flag")));
                    var members = slot?.MainWgoPartData?.DockPointDataList.Where(dock => dock.IsOccupied)
                        .Select(dock => MainGame.ZombieSystemData.GetZombie(dock.OccupiedBy))
                        .Where(zombie => zombie != null)
                        .Select(zombie => $"{zombie.UniqueId.Id}:{zombie.ZombieType}:{zombie.Weapon.id}/{zombie.Armor.id}");
                    return $"SQUAD-SLOT {id} kind={slot?.id} flagVisible={flag?.IsHidden == false} " +
                        $"members={string.Join(",", members ?? Enumerable.Empty<string>())}";
                }));
            case "battle-select-squad":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIPrefightWindow>();
                var squad = window.GetComponentsInChildren<UIPrefightSquadWidget>(true)
                    .FirstOrDefault(widget => widget.Data?.WgoData?.UniqueId.Id == args[1]);
                if (!window.IsShown || squad == null || !squad.Data.CanBeTurnedOn || !squad.Data.HasAnyFighterInSquad)
                    return "BATTLE squad cannot be selected";
                Call(squad, "OnPressedDefault");
                return $"BATTLE squad selected={squad.Data.IsTurnedOn} power={squad.Data.SquadPower}";
            }
            case "battle-build-input":
                return "BATTLE-BUILD active=" + BuildController.Instance.IsBuildModeActive +
                    " control=" + MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByBuilding) +
                    " menu=" + LazyBearTechnology.LazyUI.GetWindow<UIBuildingWindow>().IsShown;
            case "battle-sectors":
            {
                var level = ((FightingGameController)FightController()).CurrentLevel;
                if (level == null) return "BATTLE-SECTORS no current level";
                string State(FightingCapturePoint point) =>
                    $"owner={point.OwnedByTeam} position={point.transform.position:F2} " +
                    $"locked={point.LockedForCapture} progress={point.CurrentProgress:F2} " +
                    $"allies={point.allies.Count} enemies={point.enemies.Count}";
                var sectors = level.FightingLines.SelectMany(line => line.sectors.Select(sector =>
                    $"SECTOR {line.lineIdx}:{sector.sectorIdx} kind={(sector.point.isBasePoint ? "base" : "forward")} " + State(sector.point)));
                if (level.BaseCapturePoint != null) sectors = sectors.Prepend("HOME " + State(level.BaseCapturePoint));
                return string.Join("\n", sectors);
            }
            case "battle-banners":
            {
                var playerController = MainGame.PlayerController;
                var closestStands = playerController.CurrentGameScene.Wgos
                    .Where(wgo => wgo.InteractionHandler is FlagStandInteractionHandler && wgo.gameObject.activeInHierarchy)
                    .OrderBy(wgo => (wgo.transform.position - playerController.transform.position).sqrMagnitude)
                    .Take(8);
                return "BANNER held=" + ((Wgo)G(playerController, "attachedWgo"))?.Data.UniqueId.Id + "\n" +
                    string.Join("\n", closestStands.Select(stand =>
                        $"STAND {stand.Data.UniqueId.Id} flag={stand.Data.GameResStr.Get(FlagStandInteractionHandler.GAME_RES_STR_KEY)} " +
                        $"position={stand.transform.position:F2}"));
            }
            case "battle-banner-views":
            {
                var localBody = MainGame.PlayerController.PhysicalBody;
                return string.Join("\n", FindAll(typeof(PlayerPhysicalBody)).OfType<PlayerPhysicalBody>()
                    .Where(body => body.gameObject.activeInHierarchy)
                    .Select(body => (Body: body, View: body.GetComponentInChildren<PlayerView>(true)))
                    .Where(record => record.View?.Banner != null)
                    .Select(record => $"BANNER-VIEW local={record.Body == localBody} visible={record.View.Banner.IsVisible} " +
                        $"style={(record.View.Banner.IsVisible ? record.View.Banner.GetCurVariationId() : "hidden")} " +
                        $"worldPosition={record.Body.transform.position:F2}"));
            }
            case "battle-open-builder":
            case "battle-start-prepared":
            {
                var fight = (FightingGameController)FightController();
                if (fight.CurrentFightState != FightState.InPreFight || fight.CurrentLevelId != args[1] ||
                    !MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByTeleport))
                    return "BATTLE arena not ready";
                var playerController = MainGame.PlayerController;
                var builder = playerController.CurrentGameScene.Wgos
                    .Where(wgo => wgo.Data?.Definition?.interactionType == WGODef.InteractionType.FightBuilder && wgo.gameObject.activeInHierarchy)
                    .OrderBy(wgo => (wgo.transform.position - playerController.transform.position).sqrMagnitude).FirstOrDefault();
                if (builder == null) return "BATTLE arena builder not loaded";
                playerController.SetPosition(builder.transform.position + new Vector3(0, 0, -0.8f));
                builder.InteractionHandler.Interact(playerController);
                var window = LazyBearTechnology.LazyUI.GetWindow<UIBuildingWindow>();
                if (!window.IsShown) return "BATTLE arena blueprint did not open";
                if (args[0] == "battle-open-builder")
                {
                    var menu = (UIBuildingWindowData)G(window, "data");
                    return "BATTLE builder=" + builder.Id + " options=" + string.Join(",",
                        menu.TabSortedBuilds.Values.SelectMany(entries => entries)
                            .Where(entry => entry.Definition != null).Select(entry => entry.Definition.id));
                }
                Call(window, "StartFight");
                return "BATTLE arena started=" + args[1] + " builder=" + builder.Id;
            }
            case "armor-view-enable":
                MainGame.PlayerController.SetArmorView(true);
                return "ARMOR-VIEW active=" + G(MainGame.PlayerController, "isArmorViewActive");
            case "intro-skip-state":
            {
                var p = MainGame.PlayerData;
                var r = (LazyBearTechnology.GameRes)G(p,"res");
                string gear = string.Join(",",new[]{"axe_0","pickaxe_0","sword_0","armor_0"}.Select(id=> id + "=" + p.toolBeltInventory.Data.GetTotalCountInInventory(id)));
                string q = string.Join(",",MainGame.Instance.GameSave.questSystemData.questCollection.quests.Where(x=>new[]{"1_intro_prison_start","3_intro_base_town_gate","4_intro_base_crossroad","4_intro_base_church","4_intro_base_find","4_intro_base_home","insp_bridges"}.Contains(x.id)).Select(x=>x.id+"="+x.status));
                return "INTRO-SKIP marker=" + r.GetWithoutSystemsCheck("gk2coop_intro_crossroads_v1",0) + " kit=" + r.GetWithoutSystemsCheck("gk2coop_intro_starter_kit_v1",0) +
                    " scene=" + p.currentGameSceneId + " position=" + MainGame.PlayerController.transform.position.ToString("F2") + " control=" + MainGame.PlayerController.IsControlsEnabled +
                    " fade=" + LazyBearTechnology.LazyUI.Get<UIFade>()?.IsFadeShowing + " gear=" + gear + " bag=" + Items(p.inventory) + " quests=" + q;
            }
            case "intro-work-hints":
            {
                var hud = LazyBearTechnology.LazyUI.Get<HUD>();
                var tracked = (IDictionary)G(hud, "trackedWorkEventTargets");
                var hints = MainGame.WorldData.gameSceneDataList.SelectMany(scene => scene.wgoDataList)
                    .Where(wgo => wgo.Events != null && wgo.Events.Count > 0)
                    .Select(wgo => $"HINT {wgo.WorldId} {wgo.id} tag={wgo.CustomTag} tracked={tracked?.Contains(wgo.UniqueId) == true} events=" +
                        string.Join(",", wgo.Events.Select(entry => entry.str + (entry.isFake ? ":fake" : ""))));
                return "INTRO HINTS\n" + string.Join("\n", hints);
            }
            case "scout-bridge-overlap":
            {
                var questSystem = MainGame.Instance.GameSave.questSystemData;
                const string bridgeQuest = "2_intro_scout_road_to_bridge";
                questSystem.ResetQuestToAvailable(bridgeQuest);
                questSystem.StartQuest(bridgeQuest);
                GlobalScriptsManager.FireEvent("Event_02_Intro-Scout", "2_intro_scout_cross_the_corner_1");
                bool dialogue = MainGame.PlayerData.GetResInt("2_intro_scout_cross_the_corner_in_progress") > 0;
                GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.PlayerEnterGDZone, "GDZone_Intro_Scout_Road_To_Bridge");
                return "BRIDGE priorDialogue=" + dialogue + " completed=" + questSystem.IsQuestInStatus(bridgeQuest, QuestStatus.Completed);
            }
            case "scout-bridge-direct":
            {
                MainGame.PlayerData.SetRes("2_intro_scout_cross_the_corner_in_progress", 1);
                var bridge = GlobalScriptsManager.RunFlowScript("GDZone_Intro_Scout_Road_To_Bridge", null);
                bridge.FireEvent("2_intro_scout_road_to_bridge");
                return "BRIDGE direct control=" + MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByFlow);
            }
            case "scout-bridge-position":
            {
                var north = MainGame.WorldData.GetGameSceneDataById("NorthRuinedTemple");
                var teleportType = T("GK2Coop.CoopSceneShare+PositionTeleport");
                var position = new Vector3(71.60f, args.Length > 1 ? -45f : 4.79f, 93.66f);
                if (args.Length > 1) MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, false);
                var teleport = (TeleportDataBase)Activator.CreateInstance(teleportType, Flags, null,
                    new object[] { north, position, "outdoor", null }, null);
                return "BRIDGE teleport=" + PlayerController.Teleport(teleport);
            }
            case "scout-bridge-ground":
            {
                var location = MainGame.PlayerController.transform.position;
                string scenesLoaded = string.Join(",", LazyBearTechnology.LazySingleton<GameSceneManager>.Instance.LoadedGameScenes.Select(scene => scene.Id));
                bool grounded = Physics.Raycast(location + Vector3.up * 0.5f, Vector3.down, 1.5f, 6144, QueryTriggerInteraction.Ignore);
                return $"BRIDGE scene={MainGame.PlayerData.currentGameSceneId} scenes={scenesLoaded} ground={grounded} y={location.y:F2} control={MainGame.PlayerController.IsControlsEnabled}";
            }
            case "intro-legacy-prompts":
            {
                var resources = (LazyBearTechnology.GameRes)G(MainGame.PlayerData, "res");
                if (resources.GetWithoutSystemsCheck("gk2coop_intro_crossroads_v1", 0) != 1)
                    throw new InvalidOperationException("Legacy prompt fixture needs a skipped intro save");
                resources.SetWithoutSystemsCheck("gk2coop_intro_prompts_cleaned_v1", 0);
                var scoutToilet = MainGame.WorldData.GetWgoDataByCustomTag("intro_scout_toilet");
                scoutToilet.AddInteractionEvent("work", true);
                scoutToilet.AddInteractionEvent("work", true);
                return "INTRO added legacy scout prompts to the isolated world";
            }
            case "autopsy-recovery-ready":
                MainGame.Instance.GameSave.questSystemData.StartQuest("5_intro_graveyard_place_body");
                return "AUTOPSY-RECOVERY quest started normally";
            case "autopsy-recovery-reset":
                MainGame.Instance.GameSave.questSystemData.ResetQuestToAvailable("5_intro_graveyard_place_body");
                return "AUTOPSY-RECOVERY quest reset for isolated early-placement fixture";
            case "autopsy-recovery-state":
            {
                var table = MainGame.WorldData.gameSceneDataList.SelectMany(s=>s.wgoDataList).First(w=>w.id=="autopsy_table_1");
                var autopsyView = GameScene.GetWgoViewGlobal(table.UniqueId);
                var q = MainGame.Instance.GameSave.questSystemData.questCollection.quests.First(x=>x.id=="5_intro_graveyard_place_body");
                return "AUTOPSY-RECOVERY quest="+q.status+" bodies="+table.Inventory.Data.GetTotalCountInInventory("body_corpse")+" data="+table.id+" def="+table.Definition.id+" view="+autopsyView?.Id;
            }
            case "intro-quest-defs":
            {
                var lines = new StringBuilder();
                string pattern = args.Length > 1 ? args[1] : "intro_|^insp_bridge";
                var filter = new System.Text.RegularExpressions.Regex(pattern);
                foreach (var def in GameBalance.Me.questDefs.Where(d => filter.IsMatch(d.id)))
                {
                    lines.AppendLine("QUESTDEF " + def.id + " parents=" + string.Join(",",def.parents) + " pos=" + def.TreePos);
                    foreach (var expr in def.execExpressionsStart) lines.AppendLine(" START " + G(expr,"expressionStringUnparsed"));
                    foreach (var expr in def.execExpressionsFinish) lines.AppendLine(" FINISH " + G(expr,"expressionStringUnparsed"));
                    foreach (var check in new object[]{def.startCheck,def.finishCheck})
                        foreach(var field in check.GetType().GetFields(Flags))
                        {
                            object v=field.GetValue(check);
                            object description = v;
                            if (v is LazyBearTechnology.LazyExpressionBase)
                                description = G(v, "expressionStringUnparsed");
                            else if (v is IEnumerable<LazyBearTechnology.LazyExpressionBase> expressions)
                                description = string.Join(" && ", expressions.Select(expression => G(expression, "expressionStringUnparsed")));
                            lines.AppendLine(" CHECK " + check.GetType().Name + "." + field.Name + "=" + description);
                        }
                }
                return lines.ToString();
            }
            case "armor-view-state":
                return "ARMOR-VIEW active=" + G(MainGame.PlayerController, "isArmorViewActive") + " " + T("GK2Coop.CoopVisualState").GetMethod("Describe", Flags).Invoke(null, null);
            case "tutorial-axe-acquire":
                MainGame.PlayerData.inventory.AddItemToInventory(new Item("axe_0", 1));
                return "TUTORIAL-AXE acquired normally";
            case "medallion-acquire":
                MainGame.PlayerData.inventory.AddItemToInventory(new Item("intro_prison_medallion", 1));
                return "MEDALLION acquired through native inventory";
            case "medallion-remove":
                Call(MainGame.PlayerData.inventory, "RemoveItemById", "intro_prison_medallion", 1, null, null, false);
                return "MEDALLION removed through native inventory";
            case "medallion-legacy-fixture":
            {
                Call(MainGame.PlayerData.inventory, "RemoveItemById", "intro_prison_medallion", 1, null, null, false);
                var medallionResources = (LazyBearTechnology.GameRes)G(MainGame.PlayerData, "res");
                medallionResources.SetWithoutSystemsCheck("gk2coop_earned_intro_prison_medallion", 0);
                medallionResources.SetWithoutSystemsCheck("gk2coop_story_medallion_v1", 0);
                T("GK2Coop.CoopTutorialGear").GetMethod("ResetSession", Flags).Invoke(null, null);
                return "MEDALLION legacy fixture: missing host item, world flag and personal claim; recorded guest profile retained";
            }
            case "medallion-state":
            {
                var medallionPlayer = MainGame.PlayerData;
                var medallionResources = (LazyBearTechnology.GameRes)G(medallionPlayer, "res");
                return "MEDALLION count=" + medallionPlayer.inventory.Data.GetTotalCountInInventory("intro_prison_medallion") +
                    " claim=" + medallionResources.GetWithoutSystemsCheck("gk2coop_story_medallion_v1", 0) +
                    " earned=" + medallionResources.GetWithoutSystemsCheck("gk2coop_earned_intro_prison_medallion", 0);
            }
            case "tutorial-gear-ready":
            {
                var gearQuest = MainGame.Instance.GameSave.questSystemData.questCollection.quests.First(q => q.id == "3_intro_defence_no_armour");
                typeof(QuestData).GetField("status", Flags).SetValue(gearQuest, Enum.Parse(gearQuest.status.GetType(), "Completed"));
                return "TUTORIAL-GEAR completed world fixture";
            }
            case "fishing-rod-reward":
            {
                var rodPlayer = MainGame.PlayerData;
                var bag = rodPlayer.inventory.Data;
                if (args.Length > 1 && args[1] == "full") bag.InventorySize = bag.InventoryFillSize;
                if (args.Length > 1 && args[1] == "room") bag.InventorySize = bag.InventoryFillSize + 1;
                var rodResources = (LazyBearTechnology.GameRes)G(rodPlayer, "res");
                return "ROD count=" + (bag.GetTotalCountInInventory("basic_rod") +
                    rodPlayer.toolBeltInventory.Data.GetTotalCountInInventory("basic_rod")) +
                    " claim=" + rodResources.GetWithoutSystemsCheck("gk2coop_story_fishing_rod_v1", 0f) +
                    " space=" + bag.CanAddItemCountToInventory(new Item("basic_rod", 1));
            }
            case "tutorial-gear-upgrades":
                MainGame.PlayerData.EquipItem(new Item("sword_1", 1));
                MainGame.PlayerData.EquipItem(new Item("armor_1", 1));
                return "TUTORIAL-GEAR existing upgrades equipped";
            case "tutorial-gear-state":
            {
                var gearPlayer = MainGame.PlayerData;
                var gearResources = (LazyBearTechnology.GameRes)G(gearPlayer, "res");
                return "TUTORIAL-GEAR sword=" + (gearPlayer.inventory.Data.GetTotalCountInInventory("sword_0") + gearPlayer.toolBeltInventory.Data.GetTotalCountInInventory("sword_0")) +
                    " armor=" + (gearPlayer.inventory.Data.GetTotalCountInInventory("armor_0") + gearPlayer.toolBeltInventory.Data.GetTotalCountInInventory("armor_0")) +
                    " pickaxe=" + (gearPlayer.inventory.Data.GetTotalCountInInventory("pickaxe_0") + gearPlayer.toolBeltInventory.Data.GetTotalCountInInventory("pickaxe_0")) +
                    " axe=" + (gearPlayer.inventory.Data.GetTotalCountInInventory("axe_0") + gearPlayer.toolBeltInventory.Data.GetTotalCountInInventory("axe_0")) +
                    " bag=" + gearPlayer.inventory.Data.GetTotalCountInInventory("sword_0") + "/" + gearPlayer.inventory.Data.GetTotalCountInInventory("armor_0") +
                    " equipped=" + gearPlayer.toolBeltInventory.GetItemByType(ItemType.Sword).id + "/" + gearPlayer.toolBeltInventory.GetItemByType(ItemType.BodyArmor).id +
                    " marks=" + gearResources.GetWithoutSystemsCheck("gk2coop_tutorial_weapon_v1", 0f) + "/" + gearResources.GetWithoutSystemsCheck("gk2coop_tutorial_armor_v1", 0f);
            }
            case "profile-upload-now":
                T("GK2Coop.CoopPlayerProfiles").GetMethod("UploadNow", Flags).Invoke(null, new object[] { "test roundtrip" });
                return "PROFILE-UPLOAD requested";
            case "server-operator":
                return ServerOperator(args);
            case "starter-catalog":
                return string.Join("\n", GameBalance.Me.itemDefs.Where(d => d.type == ItemType.Sword || d.type == ItemType.BodyArmor || d.type == ItemType.Axe || d.type == ItemType.Pickaxe)
                    .Select(d => "GEAR " + d.id + " type=" + d.type + " talent bonus=" + d.talentBonus));
            case "meeting-state":
            {
                var meetingPosition = MainGame.PlayerController.transform.position;
                return "MEETING scene=" + MainGame.PlayerData.currentGameSceneId +
                    " x=" + meetingPosition.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                    " y=" + meetingPosition.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture) +
                    " z=" + meetingPosition.z.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            }
            case "interaction-audit":
            {
                var auditTarget = FindAll(typeof(Wgo)).OfType<Wgo>().FirstOrDefault(w => w.Data?.id == args[1] && w.gameObject.activeInHierarchy);
                return "INTERACTION-AUDIT " + T("GK2Coop.CoopDiagnostics").GetMethod("DescribeInteraction", Flags).Invoke(null, new object[] { auditTarget });
            }
            case "story-advance":
            {
                // Advance the game's dialogue/cinematic through its own completion callbacks.
                var active = G(typeof(LazyBearTechnology.UISpeechBubble), "activeBubbles") as IDictionary;
                int count = 0;
                if (active != null)
                    foreach (object bubble in active.Values.Cast<object>().ToArray())
                    {
                        Call(typeof(LazyBearTechnology.UISpeechBubble).GetField("textAnimator", Flags).GetValue(bubble), "Complete");
                        typeof(LazyBearTechnology.UISpeechBubble).GetField("bubbleShowTime", Flags).SetValue(bubble, -1f);
                        count++;
                    }
                bool movie = CinematicsSceneDisplayManager.Instance?.Cancel() ?? false;
                return "STORY-ADVANCE bubbles=" + count + " movie=" + movie;
            }
            case "scout-sleep-setup":
            {
                MainGame.Instance.GameSave.questSystemData.AwaitQuest("2_intro_scout_wake_up");
                var bar = PlayerEnergyGameResSystem.GetSystem(); bar.Set(bar.Max);
                return "SCOUT-SLEEP setup ready";
            }
            case "sleep-state":
            {
                var state = new StringBuilder("SLEEP-STATE control=" + MainGame.PlayerController.IsControlsEnabled + " " +
                    T("GK2Coop.CoopSleepSync").GetMethod("Describe", Flags).Invoke(null, null) +
                    " sleepFade=" + LazyBearTechnology.LazyUI.Get<UISleepFade>()?.IsFadeShowing +
                    " sceneFade=" + LazyBearTechnology.LazyUI.Get<UIFade>()?.IsFadeShowing +
                    " flow=" + MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByFlow) +
                    " teleport=" + MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByTeleport) +
                    " interactionPaused=" + MainGame.PlayerController.PlayerInteractionComponent.IsPaused);
                foreach (QuestData q in MainGame.Instance.GameSave.questSystemData.questCollection.quests.Where(q => q.id == "2_intro_scout_wake_up"))
                    state.AppendLine(" QUEST " + q.id + " " + q.status);
                return state.ToString();
            }
            case "rest-energy":
            {
                var bar = PlayerEnergyGameResSystem.GetSystem();
                bar.Set(bar.Max * float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
                if (args.Length > 2 && bool.Parse(args[2])) MainGame.Instance.GameSave.perkSystemData.AddPerk("lack_of_sleep_debuff");
                return "REST energy set=" + args[1];
            }
            case "rest-state":
            {
                var bar = PlayerEnergyGameResSystem.GetSystem();
                return "REST full=" + bar.HasMax() + " tired=" + MainGame.Instance.GameSave.perkSystemData.HasPerk("lack_of_sleep_debuff") + " " +
                    T("GK2Coop.CoopSleepSync").GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "sleep-wake-button":
            {
                object sleepPanel = G(T("GK2Coop.CoopSleepSync"), "panel");
                string wakeText = Convert.ToString(T("GK2Coop.L").GetMethod("T", Flags).Invoke(null, new object[] { "Wake up" }));
                var wakeButton = (UnityEngine.UI.Button)sleepPanel.GetType().GetMethod("FindButton", Flags).Invoke(sleepPanel, new object[] { wakeText });
                if (wakeButton == null || !wakeButton.gameObject.activeInHierarchy || !wakeButton.interactable) throw new InvalidOperationException("Wake button unavailable");
                wakeButton.onClick.Invoke();
                return "WAKE clicked visible button";
            }
            case "sleep-panel":
            {
                object sleepPanel = G(T("GK2Coop.CoopSleepSync"), "panel");
                return "SLEEP-PANEL " + sleepPanel.GetType().GetMethod("Describe", Flags).Invoke(sleepPanel, null);
            }
            case "save-destination":
            {
                const string variable = "GK2COOP_TEST_SAVE_FOLDER";
                string isolated = Environment.GetEnvironmentVariable(variable);
                if (string.IsNullOrEmpty(isolated)) throw new InvalidOperationException("An isolated save folder is required.");
                if (args[1] == "block")
                {
                    string blocked = Path.Combine(isolated, "blocked-save-target");
                    File.WriteAllText(blocked, "Private test fixture");
                    Environment.SetEnvironmentVariable(variable, blocked);
                }
                else if (Path.GetFileName(isolated) == "blocked-save-target")
                    Environment.SetEnvironmentVariable(variable, Path.GetDirectoryName(isolated));
                return "SAVE-DESTINATION " + args[1];
            }
            case "player-collisions":
            {
                var collisionBodies = FindAll(typeof(PlayerPhysicalBody)).OfType<PlayerPhysicalBody>().Where(b=>b.gameObject.activeInHierarchy).ToArray();
                int pairs=0, ignored=0;
                for(int i=0;i<collisionBodies.Length;i++) for(int j=i+1;j<collisionBodies.Length;j++)
                    foreach(var a in collisionBodies[i].GetComponentsInChildren<Collider>()) foreach(var b in collisionBodies[j].GetComponentsInChildren<Collider>())
                    { if(a.isTrigger||b.isTrigger||!a.enabled||!b.enabled)continue; pairs++; if(Physics.GetIgnoreCollision(a,b))ignored++; }
                return "PLAYER-COLLISIONS pairs="+pairs+" ignored="+ignored;
            }
            case "inspiration-ready":
            {
                bool paid=args.Length>1 && args[1]=="paid";
                var inspiration = TalentSystemCache.Instance.inspirations.Values.First(i=>!i.isAllLevelsBought && (InspirationDef.GetDataForLevel(i.id,i.curLevel).completionPrice>0)==paid && InspirationDef.GetDataForLevel(i.id,i.curLevel).completionExp>0);
                MainGame.Instance.GameSave.talentSystemData.AddToInspiration(inspiration.id, Math.Max(1,inspiration.completionGoalValue-inspiration.curProgressValue));
                return "INSPIRATION id="+inspiration.id+" level="+inspiration.curLevel+" price="+InspirationDef.GetDataForLevel(inspiration.id,inspiration.curLevel).completionPrice;
            }
            case "inspiration-get":
            {
                var inspiration=TalentSystemCache.Instance.inspirations[args[1]];
                var nativeWidget=new InspirationWidgetData(inspiration);
                nativeWidget.OnPress?.Invoke();
                return "INSPIRATION Get pressed level="+inspiration.curLevel;
            }
            case "inspiration-state":
            {
                var inspiration=TalentSystemCache.Instance.inspirations[args[1]];
                string talentId=GameBalance.Me.inspirationLevelsCache[args[1]].talentId;
                var branch=MainGame.Instance.GameSave.talentSystemData.GetTalentBranch(talentId);
                return "INSPIRATION level="+inspiration.curLevel+" all="+inspiration.isAllLevelsBought+" bought="+inspiration.PurchasedInspirations.Count+" branch="+talentId+" exp="+branch.curExp+" points="+branch.talentExpPoints+" levels="+string.Join(",",branch.studiedLevelUps)+" faith="+MainGame.PlayerData.inventory.Data.GetTotalCountInInventory("faith")+" progress="+inspiration.curProgressValue+" goal="+inspiration.completionGoalValue;
            }
            case "inspiration-stale":
            {
                // An isolated fixture for a Get clicked before another peer's claim arrived.
                var stale=TalentSystemCache.Instance.inspirations[args[1]];
                stale.curLevel=int.Parse(args[2]); stale.isAllLevelsBought=false;
                stale.completionGoalValue=InspirationDef.GetDataForLevel(stale.id,stale.curLevel).completionGoalValue;
                stale.curProgressValue=Math.Max(stale.curProgressValue,stale.completionGoalValue);
                new InspirationWidgetData(stale).OnPress?.Invoke();
                return "INSPIRATION stale Get requested";
            }
            case "talent-ready":
            {
                var definition=GameBalance.Me.talentLevelUpDefs.First(d=>!d.availableAtStart && !d.isZombiePerk && !string.IsNullOrEmpty(d.linkedPerk) && d.ParentsUnlocked && !MainGame.Instance.GameSave.talentSystemData.GetTalentBranch(d.talentId).studiedLevelUps.Contains(d.id));
                MainGame.Instance.GameSave.talentSystemData.GetTalentBranch(definition.talentId).talentExpPoints=10;
                return "TALENT id="+definition.id+" perk="+definition.linkedPerk;
            }
            case "talent-get":
                MainGame.Instance.GameSave.talentSystemData.PurchaseLevel(args[1]);
                return "TALENT requested";
            case "talent-state":
            {
                var definition=GameBalance.Me.GetData<TalentLevelUpDef>(args[1]);
                var branch=MainGame.Instance.GameSave.talentSystemData.GetTalentBranch(definition.talentId);
                return "TALENT owned="+branch.studiedLevelUps.Count(x=>x==args[1])+" perk="+MainGame.Instance.GameSave.perkSystemData.HasPerk(definition.linkedPerk)+" points="+branch.talentExpPoints;
            }
            case "personal-tools":
                return "TOOLS "+string.Join(",",new[]{"hammer_0","shovel_0"}.Select(id=>id+"="+(MainGame.PlayerData.inventory.Data.GetTotalCountInInventory(id)+MainGame.PlayerData.toolBeltInventory.Data.GetTotalCountInInventory(id))));
            case "personal-tools-acquire":
                foreach(string toolId in new[]{"hammer_0","shovel_0"}) MainGame.PlayerData.inventory.AddItemToInventory(new Item(toolId,1));
                return "TOOLS acquired through native inventory";
            case "grave-fixture":
            {
                var graveZone = MainGame.WorldData.GetWorldZoneDataById("graveyard");
                var local = MainGame.PlayerData;
                var graveScene = MainGame.PlayerController.CurrentGameScene;
                if (args[1] == "place")
                {
                    Vector3 graveSite = graveZone.Center;
                    if (graveZone.CustomQualityZonesRectList.Count > 0)
                    {
                        var center = graveZone.CustomQualityZonesRectList[0].center;
                        graveSite = new Vector3(center.x, graveSite.y, center.y);
                    }
                    var newGrave = new WgoData("grave_empty_place", graveSite, local.currentGameSceneId);
                    T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags).Invoke(null, new object[] { graveScene, newGrave });
                    return "GRAVE placed=" + newGrave.UniqueId.Id;
                }
                var grave = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                if (args[1] == "dig" || args[1] == "cover")
                {
                    grave.HpComponent.ApplyDamage(10000);
                    return "GRAVE worked at " + args[2];
                }
                if (args[1] == "insert")
                {
                    local.AddOverheadItem(new Item("body_corpse", 1));
                    MainGame.WorldData.ChangeWgoData(grave, "grave_body");
                    local.InsertOverheadItemTo(grave);
                    return "GRAVE inserted";
                }
                var sign = (CraftElement)NewCraftElement("set_grave_top_wd_0", grave);
                sign.BindCraftable(grave);
                sign.CraftInput.Add(new Item("grave_top_wd_0", 1));
                sign.UpdateActualOutputBeforeFinish();
                grave.OnCraftEnd(sign);
                return "GRAVE sign installed";
            }
            case "grave-state":
            {
                var locations = wgos.OfType<WgoData>().Where(d => d.id == "grave_empty_place" || d.id == "grave_empty" ||
                    d.id == "grave_body" || d.id == "grave_ground").ToArray();
                var graveZone = MainGame.WorldData.GetWorldZoneDataById("graveyard");
                return "GRAVE count=" + locations.Length +
                    " zone=" + graveZone.GetTotalQuality().ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "\n" +
                    string.Join("\n", locations.OrderBy(d => d.UniqueId.Id).Select(d => "SITE id=" + d.UniqueId.Id + " type=" + d.id +
                        " body=" + d.Inventory.Data.GetTotalCountInInventory("body_corpse") +
                        " quality=" + d.Quality.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) +
                        " inventory=" + Items(d.Inventory) +
                        " corpse=" + string.Join(",", d.Inventory.Data.Inventory.Where(i => i.id == "body_corpse").Select(i => i.UniqueId.Id)) +
                        " parts=" + string.Join(",", d.AdditionalWgoPartsData.Select(part => part.id))));
            }
            case "graveyard-rating-fixture":
            {
                var zone = MainGame.WorldData.GetWorldZoneDataById("graveyard");
                int rating = int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
                zone.AdditionalQuality += rating - (int)zone.GetTotalQuality();
                return "GRAVEYARD-RATING " + zone.GetTotalQuality().ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            case "work-recipe-definition":
            {
                if (args[1] == "conveyor-replacements")
                    return string.Join("\n", GameBalance.Me.craftsInCache.OrderBy(pair => pair.Key).SelectMany(pair =>
                        pair.Value.OfType<CraftDef>().Where(def => def.HasOnCraftEndFunction("SpawnConveyorWgoOnThis"))
                            .Select(def => $"WORK-RECIPE {pair.Key} {def.id} end=" +
                                string.Join(";", def.onCraftEndExpressions.Select(e => e.GetRawExpressionString())))));
                var definition = GameBalance.GetCraftDefBase(args[1]) as CraftDef;
                if (definition == null) return "WORK-RECIPE missing";
                return $"WORK-RECIPE {definition.id} auto={definition.isAuto} star={definition.isStarCraft} " +
                    $"autopsy={definition.isAutopsyCraft} skipQueue={definition.skipQueue} destroy={definition.isObjDestroyCraft} " +
                    $"replace={definition.replaceWgoId} script={definition.globalScriptOnCraftEnd} " +
                    "end=" + string.Join(";", definition.onCraftEndExpressions.Select(e => e.GetRawExpressionString()));
            }
            case "work-hold":
            {
                var feature = T("GK2Coop.CoopWorkHold");
                var controller = MainGame.PlayerController;
                if (args.Length > 1 && args[1] == "toggle")
                    feature.GetMethod("Toggle", Flags).Invoke(null, null);
                if (args.Length > 1 && args[1] == "move")
                    T("GK2Coop.CoopInput").GetMethod("StickForTest", Flags).Invoke(null, new object[] { -1f, 0f, 0.7f });
                var key = (KeyCode)G(G(feature, "Key"), "Value");
                bool bound = (bool)feature.GetMethod("IsGameBinding", Flags).Invoke(null, new object[] { key });
                return "WORK HOLD key=" + key + " bound=" + bound + " enabled=" + G(feature, "installed") +
                    " active=" + (G(feature, "owner") != null) + " target=" + (G(feature, "target") as Wgo)?.Data?.UniqueId +
                    " state=" + controller.Ssm.CurState?.GetType().Name +
                    " energy=" + MainGame.PlayerData.GetRes("energy").ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            case "work-progress":
            {
                var job = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                if (job == null) return "WORK missing";
                var craft = job.CraftComponent;
                var controller = MainGame.PlayerController;
                switch (args[1])
                {
                    case "fixture-lock":
                        job.IsInteractable = false;
                        return "WORK locked=" + !job.IsInteractable;
                    case "stand":
                    case "face":
                        var stationView = GameScene.GetWgoViewGlobal(job.UniqueId);
                        var dock = stationView?.TryGetDockPointForWorker(findNearest: true, searcherPosition: controller.transform.position);
                        if (dock == null) return "WORK no dock";
                        controller.PlayerWorkComponent.StopInteraction();
                        controller.SetPosition(dock.transform.position);
                        controller.PhysicalBody.SetFacingDirection(dock.Direction.ConvertToVector2XZ());
                        var energy = PlayerEnergyGameResSystem.GetSystem();
                        energy.Set(energy.Max);
                        if (args[1] == "stand")
                            controller.PlayerWorkComponent.FindWgoToWork(new System.Collections.Generic.List<Wgo> { stationView });
                        return "WORK selected=" + controller.PlayerWorkComponent.Wgo?.Data?.UniqueId + " control=" + controller.IsControlsEnabled;
                    case "recipe":
                        var craftDef = GameBalance.GetCraftDefBase(args[3]);
                        if (args.Length > 4 && args[4] == "learn")
                            MainGame.Instance.GameSave.knowledgeSystem.unlockedCrafts.Add(craftDef.id);
                        var preview = craftDef.GetOutputPreview(job);
                        return "RECIPE " + craftDef.id + " auto=" + craftDef.isAuto + " output=" + preview?.itemId + ":" + preview?.count +
                            " requirements=" + string.Join(",", craftDef.needItems.Select(need => need.id + ":" + need.GetCount(job))) +
                            " supported=" + (craft.AvailableCrafts.Any(d => d.id == craftDef.id)) +
                            " shared=" + T("GK2Coop.CoopCraftSync").GetMethod("IsShared", Flags).Invoke(null, new object[] { craft });
                    case "start":
                        var recipe = craft.AvailableCrafts.First(r => r.id == args[3]);
                        if (args.Length < 5 || args[4] != "use-stock")
                            foreach (NeedItemData need in recipe.needItems)
                                MainGame.PlayerData.inventory.AddItemToInventory(new Item(need.id, need.GetCount(job)));
                        job.TrySetWorker(controller);
                        try
                        {
                            var element = new CraftElement(recipe, new CraftParamsData(recipe.id, job));
                            if (args.Length > 5) element.Count = int.Parse(args[5]);
                            var startCheck = craft.GetStartCraftStatus(element);
                            bool started = craft.TryStartCraft(element);
                            return "WORK start=" + started + " status=" + craft.Status + " qualification=" + startCheck;
                        }
                        finally { job.ClearWorker(); }
                    case "start-menu":
                        var singleCraft = LazyBearTechnology.LazyUI.GetWindow<UISingleCraftWindow>();
                        var menuData = G(singleCraft, "data") as UIBaseCraftSelectionWindowData;
                        var startButton = G(singleCraft, "startCraftButton") as UnityEngine.UI.Button;
                        if (!singleCraft.IsShown || menuData?.WgoData != job || menuData.CraftDefinition?.id != args[3] ||
                            startButton?.IsInteractable() != true)
                            return "WORK menu=unavailable";
                        startButton.onClick.Invoke();
                        return "WORK menu=submitted";
                    case "queue-timed":
                    {
                        var timedRecipe = craft.AvailableCrafts.First(r => r.id == args[3]);
                        int quantity = int.Parse(args[4]);
                        var requirements = timedRecipe.needItems.Select(need =>
                            need.IsGroup ? new NeedItemData(AuditIngredient(need), need.count) : need).ToList();
                        foreach (var need in requirements)
                            MainGame.PlayerData.inventory.AddItemToInventory(new Item(need.id, quantity * need.GetCount(job)));
                        job.TrySetWorker(controller);
                        try
                        {
                            var parameters = new CraftParamsData(timedRecipe.id, job);
                            parameters.RecalculateParams(requirements, controller);
                            var pending = new CraftElement(timedRecipe.id, quantity, requirements, parameters);
                            var status = craft.GetStartCraftStatus(pending);
                            craft.AddToQueue(pending);
                            return "TIMED queued=" + quantity + " status=" + status + " cost=" +
                                string.Join(",", requirements.Select(need => need.id + ":" + need.GetCount(job)));
                        }
                        finally { job.ClearWorker(); }
                    }
                    case "timed-action":
                    {
                        var station = GameScene.GetWgoViewGlobal(job.UniqueId);
                        if (!(station?.InteractionHandler is CraftInteractionHandler handler)) return "TIMED no view";
                        handler.HasInteraction(controller);
                        return "TIMED pressed=" + (handler.HasInteraction2(controller) && handler.Interact2(controller));
                    }
                    case "equip":
                        foreach (string equipment in new[] { "hammer_0", "shovel_0", "axe_0", "pickaxe_0" })
                            MainGame.PlayerData.EquipItem(new Item(equipment, 1));
                        return "WORK tools equipped";
                    case "qualify-harvest":
                        string harvestTalent = job.Definition.talent;
                        int mastery = controller.GetMasteryLevelForTalentBranch(harvestTalent);
                        int required = job.Definition.MasteryLock;
                        if (mastery < required && !string.IsNullOrEmpty(harvestTalent))
                            MainGame.Instance.GameSave.talentSystemData.AddTalentValue(harvestTalent, required - mastery);
                        return "WORK mastery=" + controller.GetMasteryLevelForTalentBranch(harvestTalent) + "/" + required;
                    case "stock":
                        return "WORK stocked=" + job.CraftInventory.AddItemToInventory(new Item(args[3], int.Parse(args[4])));
                    case "qualify":
                        var needed = craft.AvailableCrafts.First(r => r.id == args[3]);
                        string talent = job.Definition.talent;
                        int have = controller.GetMasteryLevelForTalentBranch(talent, needed);
                        if (have < needed.talentLock && !string.IsNullOrEmpty(talent))
                            MainGame.Instance.GameSave.talentSystemData.AddTalentValue(talent, needed.talentLock - have);
                        return "WORK mastery=" + controller.GetMasteryLevelForTalentBranch(talent, needed) + "/" + needed.talentLock;
                    case "swing":
                        var tool = controller.GetToolForWorkOnCraft(job, craft.CurrentCraftElement?.Def);
                        if (tool.IsEmpty) return "WORK no tool";
                        controller.SetCraftActivity(job);
                        try { controller.WorkerActivity.UseTool(tool, 1); }
                        finally { controller.ClearWorkActivity(); }
                        break;
                    case "harvest":
                        var gatherTool = controller.GetToolForWorkOnCraft(job, null);
                        if (gatherTool.IsEmpty) return "WORK no tool";
                        controller.SetHPActivity(job);
                        try { controller.WorkerActivity.UseTool(gatherTool, 1); }
                        finally { controller.ClearWorkActivity(); }
                        break;
                }
                var jobView = GameScene.GetWgoViewGlobal(job.UniqueId);
                var current = craft.CurrentCraftElement;
                return "WORK type=" + job.id + " recipe=" + (current?.CraftId ?? "none") +
                    " ticks=" + (current?.ProgressTicks ?? 0) + "/" + (current?.TotalProgressTicks ?? 0) +
                    " hp=" + job.HpComponent.Hp + "/" + job.HpComponent.MaxHpValue +
                    " widgets=" + (jobView == null ? "none" : string.Join(",", jobView.GetWidgetData().Select(widget => widget.GetType().Name))) +
                    (args[1] == "queue" ? " remaining=" + craft.CraftElementsQueue.Sum(element => element.Count) +
                        " status=" + craft.Status + " started=" + current?.IsStarted + " needsStart=" + craft.NeedsZombieOperatorToStartCraft : "");
            }
            case "gather-drops":
                return string.Join("\n", drops.OfType<DropData>().Where(d => args.Length < 2 || d.Id == args[1])
                    .Select(d => $"DROP {d.UniqueId.Id} {d.Id} count={d.Count} size={d.Size}").OrderBy(line => line));
            case "gather-near":
            {
                var drop = drops.OfType<DropData>().FirstOrDefault(d => d.UniqueId.Id == args[1]);
                if (drop == null) return "BIG missing";
                MainGame.PlayerController.SetPosition(drop.Position + new Vector3(0, 0, -1));
                return "BIG near=" + drop.UniqueId;
            }
            case "gather-big":
            {
                var gathered = drops.OfType<DropData>().FirstOrDefault(d => d.UniqueId.Id == args[1]);
                if (gathered == null || !MainGame.PlayerController.CurrentGameScene.TryGetDropView(gathered.Item, out var gatherView))
                    return "BIG missing";
                bool handled = gatherView.InteractionHandler.Interact();
                return "BIG handled=" + handled + " held=" + MainGame.PlayerData.HasOverheadItem;
            }
            case "gather-held":
            {
                var local = MainGame.PlayerController;
                int remote = UnityEngine.Object.FindObjectsByType<PlayerController>(FindObjectsSortMode.None).Count(c => c != local &&
                    G(c, "isOverheadActive") is bool active && active);
                return "HELD " + MainGame.PlayerData.HasOverheadItem + " item=" + MainGame.PlayerData.overheadItem?.id +
                    " remote=" + remote;
            }
            case "story-zombie-records":
                return string.Join("\n", drops.OfType<DropData>().Where(drop => drop.Id == "body_zombie")
                    .Select(drop => $"ZOMBIE-DROP {drop.UniqueId.Id} registered={MainGame.ZombieSystemData.GetZombie(drop.UniqueId) != null}")
                    .OrderBy(line => line));
            case "story-zombie-place":
            {
                var local = MainGame.PlayerData;
                if (!local.HasOverheadItem || local.overheadItem.id != "body_zombie") return "ZOMBIE-PLACE no carried zombie";
                var placed = MainGame.ZombieSystemData.PutZombieFromStoreToGameSceneFromPlayer(local,
                    local.currentGameSceneId, local.position.Value + Vector3.left * 0.75f);
                return "ZOMBIE-PLACE " + placed?.UniqueId.Id;
            }
            case "gather-set-down":
                MainGame.PlayerData.DropOverheadItem();
                return "SET DOWN";
            case "river-disposal":
            {
                var playerData = MainGame.PlayerData;
                if (args[1] == "state")
                {
                    var floating = MainGame.Instance.GameSave.riverDropSystemData.floatingDrops;
                    var carried = playerData.TryGetOverheadItem(item => item.id == "body_corpse", out var body) ? body.UniqueId.Id : "";
                    return $"RIVER count={playerData.GetResInt("cur_bodies_count")} carried={carried} floating=" +
                        string.Join(";", floating.Select(drop => $"{drop.wgoUniqueId.Id}:{drop.item.UniqueId.Id}"));
                }
                var surface = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                var receiverView = surface == null ? null : GameScene.GetWgoViewGlobal(surface.UniqueId);
                var receiver = receiverView?.GetComponentInChildren<RiverBodyReceiver>(true);
                var handler = receiverView?.InteractionHandler as RiverDumpInteractionHandler;
                bool ready = receiver != null && receiver.HasFlowSpline;
                bool available = ready && handler != null && handler.HasInteraction(MainGame.PlayerController);
                bool handled = args[1] == "use" && available && handler.Interact(MainGame.PlayerController);
                var lengths = ready ? string.Join(",", receiver.CopySplineWorldLengths()) : "";
                return $"RIVER receiver={args[2]} ready={ready} available={available} handled={handled} " +
                    $"flow={receiver?.FlowSpeed} fall={receiver?.FallSpeed} lengths={lengths}";
            }
            case "corpse-fixture":
            {
                var local = MainGame.PlayerData;
                var at = local.position.Value + new Vector3(0.25f, 0, 0);
                if (args[1] == "autopsy-zombie")
                {
                    var proposed = new Item(args[2]).Definition;
                    var zombieBody = GameBalance.Me.GetData<BodyDef>("body_zombie_test_5").GenerateItem();
                    zombieBody.Inventory.RemoveAll(item => item.Definition.type == proposed.type);
                    int white = zombieBody.Inventory.Sum(item => item.Definition.whiteSkulls * item.Count);
                    int red = zombieBody.Inventory.Sum(item => item.Definition.redSkulls * item.Count);
                    var collars = GameBalance.Me.itemDefs.Where(def => def.type == ItemType.Collar).ToArray();
                    var eligible = from organ in GameBalance.Me.itemDefs
                                   where organ.type == proposed.type && organ.id != proposed.id && !organ.isOrganMistake
                                   from collar in collars
                                   where collar.SkullsInBorders(white + organ.whiteSkulls, red + organ.redSkulls) &&
                                         collar.SkullsInBorders(white + proposed.whiteSkulls, red + proposed.redSkulls)
                                   select new { Organ = organ, Collar = collar };
                    var choice = eligible.FirstOrDefault();
                    if (choice == null) return "AUTOPSY no native collar permits a replacement on this body";
                    zombieBody.Inventory.Add(new Item(choice.Organ.id));
                    var zombie = MainGame.ZombieSystemData.CreateZombieDrop("zombie", at, local.currentGameSceneId, zombieBody, choice.Collar.id);
                    MainGame.Instance.dropSystem.DropItem(zombie.ZombieItem, local.currentGameSceneId, at);
                    return "AUTOPSY zombie=" + zombie.UniqueId.Id + " old=" + choice.Organ.id;
                }
                if (args[1] == "embalm-body" || args[1] == "autopsy-body")
                {
                    var organ = args.Length > 2 ? new Item(args[2]) : null;
                    var body = new Item("body_corpse", 1);
                    if (organ != null) body.Inventory.Add(organ);
                    local.AddOverheadItem(body);
                    return "EMBALM body=" + body.UniqueId.Id;
                }
                if (args[1] == "autopsy-use")
                {
                    var table = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    var recipe = (CraftDef)GameBalance.GetCraftDefBase(args[3]);
                    GiveToolFor(local, recipe, table);
                    string branch = table.Definition.talent;
                    int mastery = MainGame.PlayerController.GetMasteryLevelForTalentBranch(branch, recipe);
                    if (!string.IsNullOrEmpty(branch) && mastery < Math.Max(1, recipe.talentLock))
                        MainGame.Instance.GameSave.talentSystemData.AddTalentValue(branch, Math.Max(1, recipe.talentLock) - mastery);
                    var data = new UIAutopsyWindowData(table);
                    var body = table.Inventory.Data.Inventory.First(item => item.id == "body_corpse" || item.id == "body_zombie");
                    bool extract = recipe.autopsyTypeCraft == AutopsyTypeCraft.ExtractOrgan;
                    var organ = (extract ? body : local.inventory.Data).Inventory.First(item => item.id == recipe.autopsyItemId);
                    var template = FindAll(typeof(UIItemCell)).OfType<UIItemCell>().First(cell => cell.gameObject.scene.IsValid());
                    var selected = UnityEngine.Object.Instantiate(template);
                    try
                    {
                        typeof(UIItemCell).GetField("displayingItem", Flags).SetValue(selected, organ);
                        typeof(UIAutopsyWindowData).GetField("selectedItemType", Flags).SetValue(data, organ.Definition.type);
                        var method = extract ? "TryExtractMainOrgan" : recipe.autopsyTypeCraft == AutopsyTypeCraft.ChangeOrgan ? "TryChangeMainOrgan" : "TryInsertMainOrgan";
                        typeof(UIAutopsyWindowData).GetMethod(method, Flags).Invoke(data, new object[] { selected });
                        var picker = LazyBearTechnology.LazyUI.GetWindow<UICraftSelectionWindow>();
                        if (!picker.IsShown) return "AUTOPSY selection closed";
                        var craftData = (UICraftSelectionWindowData)G(picker, "data");
                        if (!craftData.CanStartCraft) return "AUTOPSY selection unavailable";
                        craftData.OnCraftStarted();
                        return "AUTOPSY submitted " + recipe.id;
                    }
                    finally { UnityEngine.Object.Destroy(selected.gameObject); }
                }
                if (args[1] == "embalm-use" || args[1] == "embalm-take" || args[1] == "embalm-state")
                {
                    var table = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    if (table == null) return "EMBALM missing";
                    var data = new UIEmbalmWindowData(table);
                    if (args[1] == "embalm-take") typeof(UIEmbalmWindowData).GetMethod("TakeBody", Flags).Invoke(data, null);
                    if (args[1] == "embalm-use")
                    {
                        var template = FindAll(typeof(UIItemCell)).OfType<UIItemCell>().First(c => c.gameObject.scene.IsValid());
                        var cell = UnityEngine.Object.Instantiate(template);
                        try
                        {
                            var treatment = local.inventory.Data.Inventory.First(item => item.id == args[3]);
                            typeof(UIItemCell).GetField("displayingItem", Flags).SetValue(cell, treatment);
                            typeof(UIEmbalmWindowData).GetMethod("TryEmbalm", Flags).Invoke(data, new object[] { cell });
                        }
                        finally { UnityEngine.Object.Destroy(cell.gameObject); }
                    }
                    var corpseOnTable = table.Inventory.Data.Inventory.FirstOrDefault(item => item.Definition.itemGroupIds.Contains("body"));
                    return "EMBALM body=" + (corpseOnTable?.UniqueId.Id ?? "none") +
                        " recipe=" + (table.CraftComponent.CurrentCraftElement?.CraftId ?? "none") +
                        " status=" + table.CraftComponent.Status +
                        " pockets=" + (corpseOnTable == null ? "" : string.Join(",", corpseOnTable.Inventory.Select(item => item.id).OrderBy(id => id)));
                }
                if (args[1] == "spawn-donkey")
                {
                    if (MainGame.WorldData.GetWgoDataByCustomTag("npc_donkey") == null)
                        MainGame.WorldData.AddWgoData("npc_donkey", at, local.currentGameSceneId, "npc_donkey", out _);
                    return "CORPSE donkey=" + (MainGame.WorldData.GetWgoDataByCustomTag("npc_donkey") != null);
                }
                if (args[1] == "deliver")
                {
                    var delivered = new Item("body_corpse", 1);
                    if (args.Length > 2 && args[2] == "pockets")
                        foreach (string id in new[] { "blood", "fat" })
                            if (!delivered.Inventory.Any(item => item.id == id)) delivered.Inventory.Add(new Item(id, 1));
                    MainGame.Instance.dropSystem.DropItem(delivered, local.currentGameSceneId, at);
                    MainGame.WorldData.GetWgoDataByCustomTag("npc_donkey").FireEvent("move_from_morgue");
                    return "CORPSE delivered";
                }
                if (args[1] == "disable-donkey")
                {
                    MainGame.WorldData.GetWgoDataByCustomTag("npc_donkey").FireEvent("Disable");
                    return "CORPSE donkey disabled";
                }
                if (args[1] == "drop")
                {
                    local.DropOverheadItem();
                    return "CORPSE put down";
                }
                if (args[1] == "table-state" || args[1] == "take-from-table")
                {
                    WgoData table = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    if (args[1] == "take-from-table")
                    {
                        var windowData = new UIAutopsyWindowData(table);
                        var take = typeof(UIAutopsyWindowData).GetMethod("TakeBody", Flags);
                        take.Invoke(windowData, null);
                        take.Invoke(windowData, null);
                    }
                    var tableBodies = table.Inventory.Data.Inventory.Where(i => i.id == "body_corpse").ToArray();
                    return "TABLE ids=" + string.Join(",", tableBodies.Select(i => i.UniqueId.Id)) +
                        " window=" + LazyBearTechnology.LazyUI.GetWindow<UIAutopsyWindow>().IsShown +
                        " pockets=" + string.Join(",", tableBodies.SelectMany(i => i.Inventory).Select(i => i.id));
                }
                if (args[1] == "extract-pocket")
                {
                    WgoData table = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                    Item body = table.Inventory.Data.Inventory.Single(i => i.id == "body_corpse");
                    Item organ = body.Inventory.First(i => i.id == args[3]);
                    var definition = GameBalance.GetAutopsyCraftDef(AutopsyTypeCraft.PocketExtract);
                    table.Inventory.RemoveItemsFromNestedItemById(definition.destinationItemEnd, new List<NeedItemData> { new NeedItemData(organ.id, 1) });
                    var element = new CraftElement(definition.id, 1, new List<NeedItemData>(), new CraftParamsData(definition.id, new LazyBearTechnology.GameRes()));
                    element.SetCustomItems(new List<Item> { organ });
                    table.CraftComponent.AddToQueue(element, addToQueueTop: true);
                    table.CraftComponent.TryContinueFromQueue();
                    LazyBearTechnology.LazyUI.GetWindow<UIAutopsyWindow>().Close();
                    return "TABLE craft=" + table.CraftComponent.CurrentCraftElement?.CraftId;
                }
                var corpse = drops.OfType<DropData>().Single(d => d.Id == "body_corpse");
                MainGame.PlayerController.SetPosition(corpse.Position + new Vector3(0, 0, -0.5f));
                var corpseView = MainGame.PlayerController.CurrentGameScene.GetDropView(corpse.Item);
                if (corpseView == null) throw new InvalidOperationException("The corpse has no loaded drop view.");
                return "CORPSE interact=" + new BigDropInteractionHandler().Init(corpseView).Interact();
            }
            case "corpse-state":
            {
                var ground = drops.OfType<DropData>().Where(d => d.Id == "body_corpse").ToArray();
                var local = MainGame.PlayerData;
                bool carrying = local.TryGetOverheadItem(item => item.id == "body_corpse", out var carried);
                var peers = FindAll(typeof(PlayerController)).OfType<PlayerController>()
                    .Where(c => c != null && c.gameObject.activeInHierarchy && c.PlayerData != null &&
                        !ReferenceEquals(c.PlayerData, local));
                return "CORPSE ground=" + ground.Length + " local=" +
                    carrying +
                    " remote=" + peers.Count(c => G(c, "isOverheadActive") is bool active && active) +
                    " ids=" + string.Join(",", ground.Select(d => d.UniqueId.Id)) +
                    " carried=" + (carrying ? carried.UniqueId.Id : "") +
                    " position=" + string.Join(",", ground.Select(d => d.Position.ToString("F2")));
            }
            case "control-help":
            {
                Type helper = T("GK2Coop.CoopControlHelp");
                PlayerController local = MainGame.PlayerController;
                switch (args[1])
                {
                    case "enable": helper.GetProperty("Enabled", Flags).SetValue(null, bool.Parse(args[2])); break;
                    case "open": helper.GetMethod("Open", Flags).Invoke(null, null); break;
                    case "reset": helper.GetMethod("Reset", Flags).Invoke(null, null); break;
                    case "lock": local.SetControlTakenType((TakenControlType)Enum.Parse(typeof(TakenControlType), args[2]), false); break;
                    case "unlock": local.SetControlTakenType((TakenControlType)Enum.Parse(typeof(TakenControlType), args[2]), true); break;
                    case "input":
                        var keys = (IList)G(T("GK2Coop.CoopInput"), "injected");
                        keys.Add(typeof(LazyBearTechnology.GameKey).GetField(args[2]).GetValue(null));
                        break;
                    case "click":
                        object helpPanel = G(helper, "panel");
                        var button = Call(helpPanel, "FindButton", args[2]);
                        if (button == null) throw new InvalidOperationException("Control help button is absent: " + args[2]);
                        T("GK2Coop.GameUi").GetMethod("ClickForTest", Flags).Invoke(null, new[] { button });
                        break;
                }
                return "CONTROL-HELP text=" + G(helper, "displayedText") + " action=" + G(helper, "displayedRecovery") +
                    " styled=" + G(helper, "styled") + " controls=" + local.IsControlsEnabled + " paused=" + local.PlayerInteractionComponent.IsPaused +
                    " enabled=" + G(helper, "Enabled");
            }
            case "scene-fall-test":
            {
                var actor = MainGame.PlayerController;
                actor.SetPosition(actor.transform.position - Vector3.up * 12f);
                actor.PhysicalBody.Rb.linearVelocity = Vector3.down * 6f;
                return "FALL position=" + actor.transform.position.ToString("F2");
            }
            case "body-count":
                return "BODIES "+string.Join(",",drops.Where(d=>Convert.ToString(G(G(d,"Item"),"id"))=="body_corpse").Select(d=>Id(d)).OrderBy(id=>id));
            case "prison-status":
            {
                var prisonReport = new StringBuilder("PRISON scene=" + MainGame.PlayerData.currentGameSceneId + " preset=" + EnvironmentEngine.Instance.TimesOfDay?.name + " control=" + MainGame.PlayerController.IsControlsEnabled + Environment.NewLine);
                prisonReport.AppendLine("BAG " + Items(G(player, "inventory")) + " BELT " + Items(G(player, "toolBeltInventory")));
                foreach (QuestData q in MainGame.Instance.GameSave.questSystemData.questCollection.quests.Where(q => q.id.StartsWith("1_intro_prison")))
                {
                    prisonReport.AppendLine("QUEST " + q.id + " " + q.status);
                    if (args.Length > 1)
                    {
                        foreach (var e in q.Definition.execExpressionsStart.Concat(q.Definition.execExpressionsFinish))
                            prisonReport.AppendLine("EXPR " + string.Join(";", e.GetType().GetFields(Flags).Where(f => f.FieldType == typeof(string)).Select(f => f.Name + "=" + f.GetValue(e))));
                    }
                }
                foreach (WgoData d in wgos.OfType<WgoData>().Where(d => d.id.StartsWith("intro_prison")))
                    prisonReport.AppendLine("OBJECT " + d.id + " world=" + d.WorldId + " events=" + d.Events.Count + " active=" + d.IsInteractable + " custom=" + d.Definition.customInteraction?.IsInteractable(d) + "/" + d.Definition.customInteraction2?.IsInteractable(d) + " view=" + FindAll(typeof(Wgo)).OfType<Wgo>().Any(w => w.Data == d && w.gameObject.activeInHierarchy));
                return prisonReport.ToString();
            }
            case "prison-event":
            {
                WgoData prisonData = wgos.OfType<WgoData>().First(d => d.id == args[1]);
                MainGame.PlayerController.SetPosition(prisonData.Position + new Vector3(0, 0, -0.8f));
                prisonData.FireEvent(args[2]);
                GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.CustomInteraction, args[1] + ":" + args[2]);
                return "PRISON-EVENT " + args[1] + ":" + args[2];
            }
            case "prison-work":
            {
                string targetId = args.Length > 1 ? args[1] : "intro_prison_sarcophagus_work";
                var coffin = FindAll(typeof(Wgo)).OfType<Wgo>().First(w => w.Data != null && w.Data.id == targetId && w.gameObject.activeInHierarchy);
                MainGame.PlayerController.SetPosition(coffin.transform.position + new Vector3(0, 0, -0.8f));
                var work = MainGame.PlayerController.PlayerWorkComponent;
                work.FindWgoToWork(new System.Collections.Generic.List<Wgo> { coffin });
                bool startedWork = work.TryStartInteraction();
                return "PRISON-WORK selected=" + (work.Wgo?.Id ?? "none") + " started=" + startedWork + " belt=" + Items(G(player, "toolBeltInventory")) +
                    " delay=" + G(work, "isMagnetismDelayed") + " canWork=" + work.CanWorkOn(coffin.Data) +
                    " hp=" + coffin.Data.HpComponent.Hp + "/" + coffin.Data.HpComponent.MaxHpValue + " deathDelayed=" + coffin.Data.HpComponent.isDeathDelayed;
            }
            case "use-native-item":
            {
                var bag = MainGame.PlayerData.Inventory;
                int before = bag.Data.GetTotalCountInInventory(args[1]);
                for (int use = 0; use < int.Parse(args[2]); use++)
                {
                    var food = bag.GetItemById(args[1]);
                    if (food == null || food.IsEmpty) break;
                    MainGame.PlayerData.UseItem(food);
                }
                return "ITEM-USE spent=" + (before - bag.Data.GetTotalCountInInventory(args[1]));
            }
            case "equip-native-item":
            {
                var keeper = MainGame.PlayerData;
                var equipment = keeper.Inventory.GetItemById(args[1]);
                if (equipment == null || equipment.IsEmpty || !equipment.Definition.CanItemBeEquipped())
                    return "ITEM-EQUIP unavailable " + args[1];

                var holder = new GameObject("ProbeEquipItem");
                try
                {
                    holder.SetActive(false);
                    var cell = holder.AddComponent<UIItemCell>();
                    typeof(UIItemCell).GetField("displayingItem", Flags).SetValue(cell, equipment);
                    new PlayerInventoryUIItemOpHandler(keeper).TryEquipItem(cell);
                    return "ITEM-EQUIP equipped=" + keeper.toolBeltInventory.GetItemByType(equipment.Definition.type).id;
                }
                finally
                {
                    UnityEngine.Object.Destroy(holder);
                }
            }
            case "prison-solo-work-prepare":
            {
                var coffin = FindAll(typeof(Wgo)).OfType<Wgo>().First(w => w.Data != null && w.Data.id == "intro_prison_sarcophagus_work" && w.gameObject.activeInHierarchy);
                soloWorkTarget = coffin.Data;
                MainGame.PlayerController.SetPosition(coffin.transform.position + new Vector3(0, 0, -0.8f));
                MainGame.PlayerController.PhysicalBody.SetFacingDirection(Vector2.up);
                var energyBar = PlayerEnergyGameResSystem.GetSystem(); energyBar.Set(energyBar.Max);
                return "SOLO-WORK hp=" + soloWorkTarget.HpComponent.Hp;
            }
            case "hold-action":
            {
                // Existing test input injection feeds LazyInput.AddHolded each frame,
                // so the native WorkPlayerState owns targeting, cooldown and animation.
                Type inputType = T("GK2Coop.CoopInput");
                var keys = (IList)G(inputType, "held"); keys.Clear(); keys.Add(LazyBearTechnology.GameKey.Action);
                inputType.GetField("heldUntil", Flags).SetValue(null, Time.unscaledTime + float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
                return "HOLD-ACTION " + args[1];
            }
            case "prison-solo-work-state":
            {
                var pc = MainGame.PlayerController;
                var wc = pc.PlayerWorkComponent;
                return "SOLO-WORK hp=" + soloWorkTarget?.HpComponent.Hp + " work=" + wc.WorkInProgress +
                    " action=" + LazyBearTechnology.LazyInput.GetKey(LazyBearTechnology.GameKey.Action) +
                    " state=" + pc.Ssm.CurState?.GetType().Name + " candidate=" + wc.FindWgoToWorkNoAssign(null)?.Id +
                    " nearby=" + pc.PlayerInteractionComponent.WgoUnderInteraction?.Id + " selected=" + wc.Wgo?.Id +
                    " control=" + pc.IsControlsEnabled + " paused=" + MainGame.IsGamePaused + " delay=" + G(wc,"isMagnetismDelayed") +
                    " facing=" + pc.PlayerData.Direction;
            }
            case "tutorial-markers":
            {
                var hud = FindAll(typeof(HUD)).OfType<HUD>().FirstOrDefault(view => view.isActiveAndEnabled);
                if (hud == null) return "TUTORIAL-MARKERS no HUD";
                var tracked = (IDictionary)G(hud, "trackedWorkEventTargets");
                var doors = (IDictionary)G(hud, "magnifyingGlassDoorOverride");
                var drawn = (IDictionary)G(hud, "drawingMagnifyingGlasses");
                return "TUTORIAL-MARKERS\n" + string.Join("\n", tracked.Keys.Cast<object>()
                    .Select(id =>
                    {
                        var source = (WgoData)tracked[id];
                        var door = doors[id] as WgoData;
                        return $"MARKER {source.id} tag={source.CustomTag} drawn={drawn.Contains(id)} via={door?.id} " +
                            "events=" + string.Join(",", source.Events.Select(action => action.str + ":" + action.isFake));
                    }).OrderBy(line => line));
            }
            case "prison-cue":
            {
                WgoData cueObject = MainGame.WorldData.GetWgoDataByCustomTag(args[1]);
                if (cueObject == null) return "PRISON-CUE " + args[1] + " object=absent";
                bool fakeCue = args[1] != "intro_scout_axe";
                string cueEvent = fakeCue ? "work" : "take_axe";
                if (args.Length > 2)
                {
                    switch (args[2])
                    {
                        case "show": cueObject.AddInteractionEvent(cueEvent, isFake: fakeCue); break;
                        case "consume": cueObject.FireInteractionEvent(); break;
                        case "remove": cueObject.RemoveInteractionEvent(args[3]); break;
                        case "axe-prepare":
                        {
                            QuestData axeQuest = MainGame.Instance.GameSave.questSystemData.questCollection.quests
                                .First(q => q.id == "2_intro_scout_axe");
                            axeQuest.status = QuestStatus.InProgress;
                            cueObject.AddInteractionEvent(cueEvent, isFake: false);
                            break;
                        }
                        case "axe-take":
                            cueObject.FireInteractionEvent();
                            if (MainGame.WorldData.GetWgoDataByCustomTag(args[1]) != null)
                                MainGame.WorldData.GetGameSceneDataById(cueObject.WorldId).RemoveWgoData(cueObject);
                            MainGame.Instance.GameSave.questSystemData.CompleteQuest("2_intro_scout_axe");
                            return "PRISON-CUE " + args[1] + " object=" +
                                (MainGame.WorldData.GetWgoDataByCustomTag(args[1]) == null ? "absent" : "present");
                        case "unrelated": cueObject.AddInteractionEvent("fixture_talk", isFake: true); break;
                    }
                }
                return "PRISON-CUE " + args[1] + " " + cueEvent + "=" + cueObject.Events.Count(e => e.isFake == fakeCue && e.str == cueEvent) +
                    " other=" + cueObject.Events.Count(e => e.str == "fixture_talk");
            }
            case "prison-interact":
            {
                var prisonObject = FindAll(typeof(Wgo)).OfType<Wgo>().First(w => w.Data != null && w.Data.id == args[1] && w.gameObject.activeInHierarchy);
                MainGame.PlayerController.SetPosition(prisonObject.transform.position + new Vector3(0, 0, -0.8f));
                return "PRISON-INTERACT " + prisonObject.Id + " has=" + prisonObject.InteractionHandler.HasInteraction(MainGame.PlayerController) + " handled=" + prisonObject.InteractionHandler.Interact(MainGame.PlayerController);
            }
            case "party-clear-intro":
            {
                foreach (GlobalFlowScript intro in FindAll(typeof(GlobalFlowScript)).Cast<GlobalFlowScript>().Where(f => f != null && (f.ScriptName == "Event_01_Intro-Prison" || (args.Length > 1 && f.ScriptName == args[1])))) intro.Terminate(false);
                T("GK2Coop.CoopSceneShare").GetMethod("ResetSession", Flags).Invoke(null, null);
                MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, true);
                LazyBearTechnology.LazyUI.Get<UICinematic>()?.DisableCinematic();
                MainGame.PlayerController.PlayerWorkComponent.StopInteraction();
                if (!MainGame.PlayerData.energySystem.IsSleeping)
                    LazyBearTechnology.LazyUI.Get<UISleepFade>()?.FadeOut(null, instant: true);
                LazyBearTechnology.LazyUI.Get<UIFade>()?.FadeOutInstant(FadeFlag.All);
                return "PARTY intro test fixture cleared";
            }
            case "party-talk":
            {
                object conversationTarget = wgos.First(w => Convert.ToString(G(w, "id")) == args[1]);
                ((WgoData)conversationTarget).FireEvent(args.Length > 2 ? args[2] : "interaction");
                return "TALK " + args[1];
            }
            case "party-quest-probe":
            {
                object q = args.Length > 1 ? List(G(quests, "questCollection"), "quests").Cast<object>().First(q => Convert.ToString(G(q, "id")) == args[1])
                    : List(G(quests, "questCollection"), "quests").Cast<object>().First(q => Convert.ToString(G(q, "status")) == "Available");
                string before = Convert.ToString(G(q, "status"));
                MainGame.Instance.GameSave.questSystemData.AwaitQuest(Convert.ToString(G(q, "id")));
                return "QUEST " + G(q, "id") + " before=" + before + " after=" + G(q, "status");
            }
            case "party-spawn-target":
            {
                MainGame.PlayerData.hpComponent.IsImmuneToDamage = true;
                Vector3 at = MainGame.PlayerController.transform.position + Vector3.right * 2f;
                var definition = GameBalance.Me.fighterWgoIdsCache.First(id => id.Contains("zmb") && !id.Contains("allie") && GameBalance.Me.GetData<WGODef>(id) != null);
                var targetData = new WgoData(definition, at, MainGame.PlayerData.currentGameSceneId, "", true);
                var targetView = MainGame.PlayerController.CurrentGameScene.AddWgoData(targetData);
                targetView.IsActiveCombatant = true;
                LazyBearTechnology.LazySingleton<ZombieGroupViewController>.Instance.Init(targetView);
                targetView.CombatEntityHpComponent.SetCustomHpValue(1000);
                LazyBearTechnology.LazySingleton<FightingGameController>.Instance.RegisterTargetNonPersistent(targetView);
                return "TARGET " + targetData.UniqueId;
            }
            case "party-targets":
            {
                bool isHost = Convert.ToBoolean(G(G(T("Unity.Netcode.NetworkManager"), "Singleton"), "IsHost"));
                var targets = G(T("GK2Coop.CoopPartyCombat"), isHost ? "hostUnits" : "replicas") as IDictionary;
                var report = new StringBuilder();
                foreach (DictionaryEntry entry in targets)
                {
                    var targetView = isHost ? (Wgo)entry.Value : (Wgo)G(entry.Value, "Wgo");
                    if (targetView != null) report.AppendLine("TARGET " + entry.Key + " hp=" + targetView.CombatEntityHpComponent.Hp);
                }
                return report.ToString();
            }
            case "party-near-target":
            {
                var copies = G(T("GK2Coop.CoopPartyCombat"), "replicas") as IDictionary;
                var targetView = (Wgo)G(copies[args[1]], "Wgo");
                Vector3 at = targetView.transform.position + Vector3.left;
                MainGame.PlayerController.SetPosition(at);
                MainGame.PlayerData.position.Value = at;
                return "NEAR " + at;
            }
            case "party-hit":
            {
                var copies = G(T("GK2Coop.CoopPartyCombat"), "replicas") as IDictionary;
                var targetView = (Wgo)G(copies[args[1]], "Wgo");
                var sword = GameBalance.Me.itemDefs.First(d => d.type == ItemType.Sword && d.damage != null && d.damage.EvaluateInt(MainGame.PlayerController.PhysicalBody) > 0);
                var context = new AttackContext(MainGame.PlayerController.PhysicalBody, LazyConsts.Fighting.TeamType.Player, null, sword, MainGame.PlayerController.transform.position, Vector3.right, targetView.transform.position);
                MainGame.PlayerController.AttackComponent.DoHit(targetView, context);
                return "HIT " + args[1];
            }
            case "combat-events-reset":
                ResetCombatEvents();
                return "COMBAT EVENTS RESET";
            case "combat-pause-waves":
                ((FightingLevelPresetProcessor)G(FightController(), "presetProcessor")).StopPreset();
                PatchTestPrefix(typeof(FightingAgent).GetMethod("CustomUpdate", Flags), nameof(PauseTestCombatAi));
                foreach (var enemy in FindAll(typeof(FightingAgent)).OfType<FightingAgent>())
                    if (enemy != null && enemy.gameObject.scene.IsValid()) enemy.ClearCommand();
                return "COMBAT WAVES PAUSED";
            case "combat-effect-count":
            case "combat-position":
            case "combat-incoming":
            case "combat-target-debug":
            case "combat-target-freeze":
            {
                var net = Unity.Netcode.NetworkManager.Singleton;
                var state = T("GK2Coop.CoopPartyCombat");
                var units = G(state, net.IsHost ? "hostUnits" : "replicas") as IDictionary;
                var combatTarget = (net.IsHost ? units[args[1]] : G(units[args[1]], "Wgo")) as Wgo;
                if (!combatTarget) return "MISSING TARGET " + args[1];
                var controller = MainGame.PlayerController;
                if (args[0] == "combat-effect-count")
                {
                    string targetId = combatTarget.CombatEntityUID.ToString();
                    combatEffects.TryGetValue(targetId, out int count);
                    combatBlinks.TryGetValue(targetId, out int blinks);
                    return $"EFFECTS {count} BLINKS {blinks}";
                }
                if (args[0] == "combat-target-debug")
                {
                    swordContacts.TryGetValue(combatTarget.CombatEntityUID.ToString(), out int contacts);
                    return $"TARGET {combatTarget.Id} pos={combatTarget.transform.position:F2} data={combatTarget.Data.Position:F2} " +
                        $"contacts={contacts} colliders=" + string.Join(";", combatTarget.GetComponentsInChildren<Collider>(true)
                        .Select(c => $"{c.name}:{c.enabled}/{c.gameObject.activeInHierarchy}/{c.gameObject.layer}/{c.GetComponent<HitZone>() != null}/{c.bounds.center:F2}"));
                }
                if (args[0] == "combat-target-freeze")
                {
                    var agent = combatTarget.GetComponentInChildren<FightingAgent>();
                    agent?.ClearCommand();
                    agent?.ParentController?.RemoveAgent(agent);
                    return "COMBAT TARGET FROZEN";
                }
                if (args[0] == "combat-incoming")
                {
                    var victim = args[2] == "local" ? controller.PhysicalBody : ((IDictionary)G(state, "remoteBodies")).Keys.Cast<PlayerPhysicalBody>().Single();
                    var origin = combatTarget.CombatEntityPosition;
                    var at = victim.CombatEntityPosition;
                    var attack = new AttackContext(combatTarget, LazyConsts.Fighting.TeamType.WildZombie, null, null, origin, at - origin, at, int.Parse(args[3]));
                    controller.AttackComponent.DoHit(victim, attack);
                    return "COMBAT INCOMING " + args[2];
                }
                float side = int.Parse(args[2]);
                float distance = args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 1.2f;
                var position = combatTarget.transform.position + Vector3.right * (distance * side);
                controller.SetPosition(position);
                MainGame.PlayerData.position.Value = position;
                controller.PhysicalBody.SetFacingDirection(Vector2.right * -side);
                return "COMBAT POSITION " + position;
            }
            case "combat-swing":
            case "combat-frame-at":
                MainGame.PlayerData.hpComponent.IsImmuneToDamage = false;
                MainGame.PlayerController.StartCoroutine(StartCombatSwing(long.Parse(args[1]), args[0] == "combat-swing", args.Length > 2 ? args[2] : null));
                return "COMBAT FRAME SCHEDULED";
            case "combat-knock-out":
                MainGame.PlayerData.hpComponent.IsImmuneToDamage = false;
                MainGame.PlayerData.hpComponent.ApplyDamage(MainGame.PlayerData.hpComponent.Hp);
                return "COMBAT KNOCKOUT hp=" + MainGame.PlayerData.hpComponent.Hp;
            case "combat-defend-point":
            {
                if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"))))
                    throw new InvalidOperationException("A separate test save folder is required.");
                var fight = (FightingGameController)FightController();
                if (fight.CurrentFightState != FightState.ActiveFight)
                    throw new InvalidOperationException("Start the native fight before defending the capture point.");
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                var capturePoint = new Vector2(float.Parse(args[1], culture), float.Parse(args[2], culture));
                MainGame.PlayerController.StartCoroutine(DefendCapturePoint(capturePoint, Mathf.Clamp(float.Parse(args[3], culture), 1f, 600f), ++captureDefenseRun));
                return "COMBAT DEFENDING " + capturePoint;
            }
            case "combat-movement-input":
                var movement = new Vector2(int.Parse(args[1]), int.Parse(args[2])).normalized;
                MainGame.PlayerController.StartCoroutine(DriveMovement(movement));
                return "COMBAT DIRECTION " + movement;
            case "party-sleep-save":
            {
                string isolated = Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"));
                if (string.IsNullOrEmpty(isolated)) throw new InvalidOperationException("A separate test save folder is required.");
                MainGame.PlayerData.energySystem.StartSleeping(sleepWithoutSavingGame: false, sleepWithMaxEnergy: true);
                return "SLEEP saving in " + isolated;
            }
            case "party-state":
            {
                object partyNet = G(T("Unity.Netcode.NetworkManager"), "Singleton");
                return "PARTY game=" + Application.version + " connected=" + G(partyNet, "IsConnectedClient") + " host=" + G(partyNet, "IsHost") + " id=" + G(partyNet, "LocalClientId") + " welcomed=" + G(T("GK2Coop.CoopSession"), "Welcomed") + " peers=" + G(G(partyNet, "ConnectedClientsIds"), "Count") + " leaderOnly=" + G(T("GK2Coop.CoopPartyRules"), "LeaderOnly") + " day=" + G(G(save, "environmentData"), "Day") + " time=" + G(G(save, "environmentData"), "TimeOfDay") + " asleep=" + G(G(player, "energySystem"), "IsSleeping") + " " + T("GK2Coop.CoopPartyCombat").GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "party-rule":
            {
                object rule = G(T("GK2Coop.CoopPartyRules"), "LeaderOnlySetting");
                rule.GetType().GetProperty("Value").SetValue(rule, bool.Parse(args[1]), null);
                return "PARTY leaderOnly=" + G(rule, "Value");
            }
            case "story-leader":
                var storyRules = T("GK2Coop.CoopPartyRules");
                return "LEADER id=" + G(storyRules, "StoryLeader") + " restricted=" + G(storyRules, "RestrictsGuestStory");
            case "party-night-rule":
            {
                object rule = G(T("GK2Coop.CoopSleepSync"), "HostNightRule");
                rule.GetType().GetProperty("Value").SetValue(rule, args[1], null);
                return "PARTY night=" + G(rule, "Value");
            }
            case "party-talent-value":
                return "TALENT accepted=" + G(save, "talentSystemData").GetType().GetMethod("AddTalentValue").Invoke(G(save, "talentSystemData"), new object[] { args[1], int.Parse(args[2]) });
            case "party-values":
                return string.Join(";", List(G(save, "talentSystemData"), "talentData").Cast<object>().Select(t => G(t, "id") + "=" + G(t, "curTalentValue")).ToArray());
            case "baseline":
                var baseline = new StringBuilder();
                foreach (object wgo in wgos.OrderBy(w => Id(w)))
                    baseline.AppendLine("WGO " + Id(wgo) + " " + G(wgo, "id") + " " + G(wgo, "currentGameSceneId"));
                foreach (object quest in List(G(quests, "questCollection"), "quests").Cast<object>().OrderBy(q => Convert.ToString(G(q, "id"))))
                    baseline.AppendLine("QUEST " + G(quest, "id") + " " + G(quest, "status") + " hidden=" + G(quest, "isHidden") + " unknown=" + G(quest, "isUnknown"));
                return baseline.ToString();
            case "progress":
                var summary = new StringBuilder();
                var allQuests = List(G(quests, "questCollection"), "quests").Cast<object>().ToArray();
                summary.AppendLine("SAVE version=" + G(save, "GameSaveVer") + " scene=" + G(player, "currentGameSceneId"));
                summary.AppendLine("WORLD scenes=" + scenes.Length + " objects=" + wgos.Length + " drops=" + drops.Length);
                summary.AppendLine("PLAYER items=" + Items(G(player, "inventory")));
                foreach (var group in allQuests.GroupBy(q => Convert.ToString(G(q, "status"))))
                    summary.AppendLine("QUESTS " + group.Key + "=" + group.Count());
                foreach (object quest in allQuests.Where(q =>
                    !string.Equals(Convert.ToString(G(q, "status")), "Available", StringComparison.Ordinal)).Take(40))
                    summary.AppendLine("ACTIVE " + G(quest, "id") + " " + G(quest, "status"));
                return summary.ToString();
            case "inspect":
                var output = new StringBuilder();
                output.AppendLine("PLAYER scene=" + G(player, "currentGameSceneId") + " items=" + Items(G(player, "inventory")));
                foreach (object drop in drops)
                    output.AppendLine("DROP " + Id(drop) + " " + G(drop, "Id") + " count=" + G(drop, "Count") + " scene=" + G(drop, "WorldId"));
                foreach (object wgo in wgos.Where(w => G(w, "Inventory") != null && Convert.ToInt32(G(G(G(w, "Inventory"), "Data"), "InventorySize")) > 0).Take(25))
                    output.AppendLine("CONTAINER " + Id(wgo) + " " + G(wgo, "id") + " size=" + G(G(G(wgo, "Inventory"), "Data"), "InventorySize") + " items=" + Items(G(wgo, "Inventory")));
                foreach (object quest in List(G(quests, "questCollection"), "quests").Cast<object>().Where(q => Convert.ToString(G(q, "id")).StartsWith("1_intro_prison")))
                    output.AppendLine("QUEST " + G(quest, "id") + " " + G(quest, "status"));
                return output.ToString();
            case "spawn":
                object item = Item(args[1], int.Parse(args[2]));
                var pos = (Vector3)G(G(player, "position"), "Value");
                float offsetX = args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : 8f;
                Call(dropSystem, "DropItemAsDropView", item, Convert.ToString(G(player, "currentGameSceneId")), pos + new Vector3(offsetX, 0f, 0f));
                return "SPAWN " + Id(item);
            case "nearby-harvest":
                return string.Join("\n", MainGame.WorldData.GetWgoDataList(args[1]).OrderBy(data =>
                    (data.Position - MainGame.PlayerController.transform.position).sqrMagnitude).Take(6).Select(data =>
                    $"HARVEST {data.UniqueId.Id} type={data.id} scene={data.WorldId} pos={data.Position:F2} hp={data.HpComponent.Hp}/{data.HpComponent.MaxHpValue} range={Vector3.Distance(data.Position, MainGame.PlayerController.transform.position):F2}"));
            case "notification-hud":
                return NotificationHud(args);
            case "pickup-hud":
            {
                var notificator = UINotificator.Instance;
                if (notificator == null) return "PICKUP-HUD unavailable";
                var lines = notificator.DisplayingItems.OfType<UIItemAddNotification>()
                    .Where(note => note.gameObject.activeInHierarchy && note.ItemId == args[1])
                    .Select(note =>
                    {
                        var name = (Behaviour)G(note, "nameLabel");
                        var count = (Behaviour)G(note, "countLabel");
                        var icon = ((UIItemCell)G(note, "itemCell")).Icon;
                        return $"PICKUP {note.ItemId} qty={note.DisplayingCount} name={G(name, "text")} count={G(count, "text")} visible={name.isActiveAndEnabled && count.isActiveAndEnabled} icon={icon?.sprite?.name ?? "none"}";
                    });
                return $"PICKUP-HUD silent={UINotificator.isSilent}\n" + string.Join("\n", lines);
            }
            case "collect":
            {
                object view = FindAll(T("DropView")).Cast<object>().SingleOrDefault(v => Id(G(v, "Data")) == args[1]);
                if (view == null && args.Length > 2 && args[2] == "if-visible") return "COLLECT drop already gone";
                if (view == null) return "ERROR no visible drop " + args[1];
                Call(player, "CollectDrop", view);
                return "COLLECT inventory=" + Items(G(player, "inventory"));
            }
            case "container-add":
            {
                object inv = G(wgos.Single(w => Id(w) == args[1]), "Inventory");
                // "auto": the first item the container takes, wood first (since game 1.007 some
                // containers, a conveyor source among them, refuse wood).
                string addId = args[2] == "auto" ? AcceptedItems(G(inv, "Data"), 1, "wood").FirstOrDefault() : args[2];
                if (addId == null) return "ADD False item=none items=" + Items(inv);
                object added = Call(inv, "AddItemToInventory", Item(addId, int.Parse(args[3])), null, false);
                return "ADD " + added + " item=" + addId + " items=" + Items(inv);
            }
            case "container-open-native":
            {
                var chestView = GameScene.GetWgoViewGlobal(SGuid.Parse(args[1]));
                if (!(chestView?.InteractionHandler is ChestInteractionHandler handler)) return "STORAGE no native chest view";
                handler.OnInteractionTargetEnter(MainGame.PlayerController);
                return "STORAGE opened=" + handler.Interact(MainGame.PlayerController);
            }
            case "container-accepts":
            {
                // What the game says the container takes (Item.CanAddItemToInventory), the first N of
                // the item catalogue, and whether it takes wood.
                object accWgo = wgos.Single(w => Id(w) == args[1]);
                object accData = G(G(accWgo, "Inventory"), "Data");
                var accepted = AcceptedItems(accData, args.Length > 2 ? int.Parse(args[2]) : 10, null);
                return "ACCEPTS " + args[1] + " " + G(accWgo, "id") + " size=" + G(accData, "inventorySize") +
                    " wood=" + AcceptedItems(accData, 1, "wood").Contains("wood") + " items=" + string.Join(",", accepted.ToArray());
            }
            case "container-remove":
                object removeInv = G(wgos.Single(w => Id(w) == args[1]), "Inventory");
                Call(removeInv, "RemoveItemById", args[2], int.Parse(args[3]), null, null, false);
                return "REMOVE items=" + Items(removeInv);
            // Phase 5: progress the host world before a client joins.
            case "world-ui":
            {
                var pause = T("GK2Coop.CoopPauseEntry");
                if (args[1] == "close")
                {
                    pause.GetField("open", Flags).SetValue(null, false);
                    return "WORLD-UI closed";
                }
                if (args[1] == "inspect")
                    return "WORLD-UI " + pause.GetMethod("Describe", Flags).Invoke(null, null);
                return "WORLD-UI " + pause.GetMethod("ClickForTest", Flags).Invoke(null,
                    new object[] { args[1], args.Length > 2 ? args[2] : "" });
            }
            case "world-option-reload":
                T("GK2Coop.CoopWorldSettings").GetMethod("Reset", Flags).Invoke(null, null);
                T("GK2Coop.CoopInventoryRules").GetMethod("Reset", Flags).Invoke(null, null);
                return "WORLD-OPTION reloaded";
            case "crew-settings-ui":
                return CrewSettingsUi(args);
            case "inventory-rules":
            {
                Type rules = T("GK2Coop.CoopInventoryRules");
                switch (args[1])
                {
                    case "audit-multiplier":
                    case "audit-amount":
                    {
                        var catalog = (Dictionary<string, (ItemDef definition, int native)>)G(rules, "catalog");
                        var canEdit = rules.GetMethod("CanEdit", Flags);
                        int value = int.Parse(args[2]);
                        bool fixedAmount = args[1] == "audit-amount";
                        int editable = 0, incorrect = 0, largest = 0;
                        foreach (var entry in catalog)
                        {
                            bool edit = (bool)canEdit.Invoke(null, new object[] { entry.Key });
                            int native = entry.Value.native;
                            int expected = !edit ? native : fixedAmount ? value : Math.Max(native, (int)Math.Min(9999L, (long)native * value));
                            if (args.Length >= 5 && entry.Key == args[3]) expected = int.Parse(args[4]);
                            if (edit) { editable++; largest = Math.Max(largest, entry.Value.definition.stackCount); }
                            if (entry.Value.definition.stackCount != expected) incorrect++;
                        }
                        return $"STACK-AUDIT editable={editable} largest={largest} incorrect={incorrect}";
                    }
                    case "multiplier-cap":
                    {
                        var catalog = (Dictionary<string, (ItemDef definition, int native)>)G(rules, "catalog");
                        const string id = "stick";
                        var entry = catalog[id];
                        try
                        {
                            catalog[id] = (entry.definition, 1200);
                            var updated = (Dictionary<string, int>)rules.GetMethod("MultiplyStackRules", Flags).Invoke(null,
                                new object[] { new Dictionary<string, int>(), 10, null });
                            return "STACK-CAP " + updated[id];
                        }
                        finally { catalog[id] = entry; }
                    }
                    case "filter":
                        T("GK2Coop.CoopWorldSettingsMenu").GetField("search", Flags).SetValue(null, args[2]);
                        return "FILTER " + args[2];
                    case "stack":
                        var definition = GameBalance.Me.GetData<ItemDef>(args[2]);
                        if (args.Length > 3)
                            return "STACK set=" + rules.GetMethod("SetStack", Flags).Invoke(null, new object[] { args[2], int.Parse(args[3]), false });
                        return "STACK " + definition.GetHeader() + " native=" + rules.GetMethod("NativeStack", Flags).Invoke(null, new object[] { args[2] }) +
                            " live=" + definition.stackCount;
                    case "backpack":
                        var bag = MainGame.PlayerData.Inventory.Data;
                        return "BACKPACK slots=" + bag.InventorySize + " occupied=" + bag.InventoryFillSize;
                    case "bag-add":
                        return "BAG added=" + MainGame.PlayerData.Inventory.AddItemToInventory(new Item(args[2], int.Parse(args[3])));
                    case "bag-remove":
                        MainGame.PlayerData.Inventory.Data.RemoveItemFromInventoryById(args[2], int.Parse(args[3]));
                        return "BAG removed " + args[2];
                    case "legacy":
                        var testBag = new Inventory("inventory", 10);
                        var oversized = new Item(args[2], 15);
                        testBag.Data.Inventory.Add(oversized);
                        var more = new Item(args[2], 3);
                        bool added = testBag.AddItemToInventory(more);
                        return "LEGACY added=" + added + " stacks=" + string.Join(",", testBag.Data.Inventory.Select(i => i.Count)) +
                            " unique=" + testBag.Data.Inventory.Select(i => i.UniqueId.Id).Distinct().Count();
                    case "sprint":
                        var body = MainGame.PlayerController.PhysicalBody;
                        float before = body.SpeedMultiplier;
                        object[] input = { body, bool.Parse(args[2]), null };
                        rules.GetMethod("ApplySprint", Flags).Invoke(null, input);
                        float during = body.SpeedMultiplier;
                        rules.GetMethod("AfterMove", Flags).Invoke(null, new object[] { body, input[2] });
                        return FormattableString.Invariant($"SPRINT before={before:F2} during={during:F2} after={body.SpeedMultiplier:F2}");
                }
                return "INVENTORY-RULES unknown";
            }
            case "world-option":
            {
                var type = T("GK2Coop.CoopWorldSettings");
                var option = Enum.Parse(type.GetNestedType("Option", Flags), args[1]);
                bool lobby = args.Length > 3 && args[3] == "lobby";
                if (args.Length > 2)
                    return "OPTION set=" + type.GetMethod("Set", Flags).Invoke(null, new object[] { option, int.Parse(args[2]), lobby });
                return "OPTION " + args[1] + "=" + type.GetMethod("Value", Flags).Invoke(null, new object[] { option, false });
            }
            case "world-day":
            {
                var environment = MainGame.Instance.GameSave.environmentData;
                if (args.Length > 1)
                    environment.GetType().GetField("day", Flags).SetValue(environment, environment.Day + int.Parse(args[1]));
                return "DAY " + environment.Day + " time=" + environment.TimeOfDay;
            }
            case "drop-cleanup":
            {
                if (args[1] == "create")
                {
                    var issuedItem = new Item(args[2], int.Parse(args[3]));
                    var keeper = MainGame.PlayerData;
                    float offset = float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture);
                    var position = keeper.position.Value + new Vector3(offset, 0, 0);
                    bool created = MainGame.Instance.dropSystem.DropItem(issuedItem, keeper.currentGameSceneId, position);
                    return $"CLEANUP-FIXTURE created={created} item={args[2]} id={issuedItem.UniqueId.Id} position={position:F2}";
                }
                if (args[1] == "markers")
                    return "CLEANUP-MARKERS " + string.Join(",", MainGame.WorldData.GetWgoDataList("body_drop_grave_object")?.Select(data => data.UniqueId.Id) ?? Enumerable.Empty<string>());
                if (args[1] == "nest")
                {
                    if (args.Length > 2 && args[2] == "spawn") CrowNest.TrySpawn(MainGame.WorldData);
                    var nest = MainGame.WorldData.GetWgoData("crow_nest");
                    return nest == null ? "CLEANUP-NEST absent" : $"CLEANUP-NEST id={nest.UniqueId.Id} position={nest.Position:F2}";
                }
                var drop = MainGame.WorldData.gameSceneDataList.SelectMany(scene => scene.droppedItems.Concat(scene.queuedDrops))
                    .FirstOrDefault(candidate => candidate?.UniqueId.Id == args[2]);
                if (drop == null) return "CLEANUP-DROP absent";
                if (args[1] == "timer")
                    drop.AutoDestroyTimer = float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture);
                if (args[1] == "age")
                    typeof(DropData).GetField("spawnedAtDay", Flags).SetValue(drop, MainGame.Instance.GameSave.environmentData.Day - int.Parse(args[3]));
                return FormattableString.Invariant($"CLEANUP-DROP {drop.Id} x{drop.Count} day={drop.SpawnedAtDay} timer={drop.AutoDestroyTimer:F2} protected={drop.CanNotBeAutoDestroyed.ResultFlag}");
            }
            case "world-fish-reload":
                T("GK2Coop.CoopFishingStock").GetMethod("Reset", Flags).Invoke(null, null);
                T("GK2Coop.CoopFishingStock").GetMethod("Tick", Flags).Invoke(null, null);
                return "FISH reservoirs reloaded";
            case "world-fish":
            {
                var spot = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                if (spot == null) return "FISH missing";
                var fishDefs = FishingDef.GetAllForReservoir(spot.id);
                var logic = MainGame.Instance.GameSave.gameLogicSystemData.gameLogics.Find(entry => entry.id == spot.id + "_restore");
                if (args[1] == "position")
                {
                    // These probe catches bypass the native walk to the dock. Keep the
                    // fixture standing above the reservoir while the host validates range.
                    var controller = MainGame.PlayerController;
                    controller.PhysicalBody.Rb.isKinematic = true;
                    controller.SetPosition(spot.Position + new Vector3(0, 0.5f, -1));
                    return "FISH near=" + controller.PlayerData.position.Value.ToString("F2");
                }
                if (args[1] == "set")
                    spot.SetGameRes(args[3], int.Parse(args[4]));
                if (args[1] == "catch")
                {
                    var minigame = new FishingMiniGame();
                    typeof(FishingMiniGame).GetField("reservoir", Flags).SetValue(minigame, spot);
                    var definition = fishDefs.First(fish => fish.fishId == args[3] && (args.Length < 5 || fish.id == args[4]));
                    typeof(FishingMiniGame).GetField("fishingDef", Flags).SetValue(minigame, definition);
                    typeof(FishingMiniGame).GetField("playerAnim", Flags).SetValue(minigame, MainGame.PlayerController.View.PlayerAnimation);
                    typeof(FishingMiniGame).GetMethod("HandleSuccess", Flags).Invoke(minigame, null);
                }
                if (args[1] == "refill")
                {
                    var clock = MainGame.Instance.GameSave.environmentData;
                    var due = spot.GetGameRes("gk2coop_fish_next");
                    clock.GetType().GetField("day", Flags).SetValue(clock, (int)due);
                    clock.SetTimeOfDay(due - (int)due + 0.005f);
                    T("GK2Coop.CoopFishingStock").GetMethod("Tick", Flags).Invoke(null, null);
                }
                return "FISH " + string.Join(",", fishDefs.Select(def => def.fishId).Distinct().Select(id => id + ":" + spot.GetGameResInt(id))) +
                                        " customHours=" + Math.Round(24 * spot.GetGameRes("gk2coop_fish_interval"), 2) +
                    " logic=" + logic?.GetType().Name + " next=" + logic?.execDay + "/" + logic?.execTime + " period=" + logic?.Definition.periodTime;
            }
            case "world-party-rules":
                return "RULES rest=" + T("GK2Coop.CoopSleepSync").GetProperty("HostSleepPassesNight", Flags).GetValue(null) +
                    " leaderOnly=" + T("GK2Coop.CoopPartyRules").GetProperty("LeaderOnly", Flags).GetValue(null) +
                    " shared=" + T("GK2Coop.CoopSharedGems").GetProperty("Shared", Flags).GetValue(null);
            case "world-pace-step":
            {
                var work = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2])).CraftComponent;
                if (!work.IsStarted || work.CurrentCraftElement == null) return "PACE no job";
                var element = work.CurrentCraftElement;
                if (args[1] == "manual")
                {
                    int before = element.ProgressTicks;
                    work.UpdateManual(1);
                    return "PACE manual=" + (element.ProgressTicks - before);
                }
                if (!work.IsAutoCraftable) return "PACE not timed";
                var elapsed = typeof(CraftComponent).GetField("currentAutoCraftTickTime", Flags);
                elapsed.SetValue(work, 0f);
                work.Update(0.125f);
                return "PACE timed=" + ((float)elapsed.GetValue(work)).ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            }
            case "world-regrowth-reload":
                T("GK2Coop.CoopRenewableResources").GetMethod("Reset", Flags).Invoke(null, null);
                return "WORLD-REGROWTH reloaded";
            case "world-energy":
            {
                var workTarget = MainGame.WorldData.GetWgoData(SGuid.Parse(args[1]));
                var tool = MainGame.PlayerController.GetToolForWorkOnCraft(workTarget, null);
                var activity = new PlayerHPActivity(MainGame.PlayerData, workTarget);
                return "ENERGY " + activity.GetEnergyCostPerTick(tool).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            case "world-resource-catalog":
                return string.Join("\n", MainGame.WorldData.gameSceneDataList.SelectMany(scene => scene.wgoDataList
                    .Where(node => System.Text.RegularExpressions.Regex.IsMatch(node.id, string.Join("|", args.Skip(1)), System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                    .GroupBy(node => node.id).Select(nodes => {
                        var node = nodes.First();
                        return $"RESOURCE {scene.id} {node.id} count={nodes.Count()} hp={node.Definition.hp} revive={node.Definition.reviveOnDie} kind={node.Definition.interactionType} replace={node.Definition.replaceToWgoOnDie.Evaluate(node)} at={node.Position:F2} zone={node.WorldZoneData?.id}";
                    })));
            case "garden":
            {
                var bed = MainGame.WorldData.GetWgoData(SGuid.Parse(args[2]));
                if (bed == null) return "GARDEN missing";
                var crafts = bed.CraftComponent;
                switch (args[1])
                {
                    case "position":
                        MainGame.PlayerController.PhysicalBody.Rb.isKinematic = true;
                        MainGame.PlayerController.SetPosition(bed.Position + Vector3.back);
                        return "GARDEN near=" + MainGame.PlayerData.position.Value.ToString("F2");
                    case "catalog":
                        return string.Join("\n", GameBalance.Me.itemDefs
                            .Where(d => d.isSeed || new Item(d.id, 1).IsFertilizer)
                            .Select(d => (d.id, Craft: GardenInteractionHandler.TryFindGardenCraft(new Item(d.id, 1), bed, false)))
                            .Where(pair => pair.Craft != null)
                            .Select(pair => "GARDEN ITEM " + pair.id + " craft=" + pair.Craft.id));
                    case "prepare":
                        var required = GardenInteractionHandler.TryFindGardenCraft(new Item(args[3], 1), bed, false);
                        return "GARDEN tool=" + GiveToolFor(player, required, bed) + " ready=" +
                            (required != null && MainGame.PlayerController.HasToolForWork(bed, required));
                    case "slots":
                        MainGame.PlayerData.SetRes("g_garden_fertilizer_slots", int.Parse(args[3]));
                        return "GARDEN slots=" + MainGame.PlayerData.GetResInt("g_garden_fertilizer_slots");
                    case "use":
                    case "slot":
                        var gardenItem = new Item(args[3], 1);
                        var recipe = GardenInteractionHandler.TryFindGardenCraft(gardenItem, bed, false);
                        if (recipe == null) return "GARDEN invalid item=" + gardenItem.id;
                        int supplied = 0;
                        if (args[1] == "slot" || args.Length > 4 && args[4] == "supply")
                        {
                            GiveToolFor(player, recipe, bed);
                            supplied = GardenInteractionHandler.FormNeedItems(recipe, gardenItem)[0].GetCount(bed);
                            MainGame.PlayerData.inventory.AddItemToInventory(new Item(gardenItem.id, supplied));
                        }
                        var inventory = MainGame.PlayerData.inventory.Data;
                        int before = inventory.GetTotalCountInInventory(gardenItem.id);
                        bool handled;
                        if (args[1] == "slot")
                        {
                            handled = (bool)T("GK2Coop.CoopGardenSync").GetMethod("Submit", Flags)
                                .Invoke(null, new object[] { gardenItem, bed, byte.Parse(args[4]), args.Length > 5 && args[5] == "empty" ? string.Empty : null });
                        }
                        else
                        {
                            var handler = GameScene.GetWgoViewGlobal(bed.UniqueId)?.InteractionHandler as GardenInteractionHandler;
                            if (handler == null) return "GARDEN no interaction";
                            MainGame.PlayerData.SetInteractingItem(gardenItem);
                            handled = handler.Interact(MainGame.PlayerController);
                            MainGame.PlayerData.RemoveInteractingItem();
                        }
                        return "GARDEN used=" + handled + " item=" + gardenItem.id + " recipe=" + recipe.id +
                            " supplied=" + supplied + " spent=" + (before - inventory.GetTotalCountInInventory(gardenItem.id));
                    case "swing":
                        var tool = MainGame.PlayerController.GetToolForWorkOnCraft(bed, crafts.CurrentCraftElement?.Def);
                        if (tool.IsEmpty || crafts.CurrentCraftElement == null) return "GARDEN no work";
                        var activity = new PlayerCraftActivity(MainGame.PlayerData, bed);
                        activity.UseTool(tool, 1);
                        break;
                    case "advance":
                        crafts.Update(float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
                        if (crafts.HasPreFinishUpdate) crafts.PreFinishUpdate(1f);
                        break;
                }
                var current = crafts.CurrentCraftElement;
                string perks = string.Join(",", bed.ActivePerks
                    .Where(p => p.Definition.IsFertilizerPerk)
                    .Select(p => p.Definition.id + "@" + bed.GetGameResInt("perk_fertilize_" + p.Definition.id)).OrderBy(x => x));
                return "GARDEN type=" + bed.id + " craft=" + (current?.CraftId ?? "none") +
                    " phase=" + current?.ParamsData.craftParamsType + " ticks=" + (current?.ProgressTicks ?? 0) +
                    "/" + (current?.TotalProgressTicks ?? 0) + " perks=" + perks + " bag=" + Items(bed.Inventory) +
                    " hp=" + bed.HpComponent.Hp + " pos=" + bed.Position.ToString("F2");
            }
            case "plant":
            {
                // What the garden window's Plant button does, with the seed given to the player first.
                object bed = wgos.First(w => Id(w) == args[1]);
                Type handler = T("GardenInteractionHandler");
                MethodInfo findCrop = handler.GetMethod("TryFindGardenCraft", Flags);
                object seed = null, crop = null;
                // "auto": the first seed in the catalogue that grows in this bed.
                foreach (string id in args[2] == "auto"
                    ? List(G(T("GameBalance"), "Me"), "itemDefs").Cast<object>().Select(d => Convert.ToString(G(d, "id")))
                    : new[] { args[2] })
                {
                    object candidate = Item(id, 1);
                    if (!Convert.ToBoolean(G(candidate, "IsSeed"))) continue;
                    object found = findCrop.Invoke(null, new[] { candidate, bed, (object)false });
                    if (found != null) { seed = candidate; crop = found; break; }
                }
                if (crop == null) return "PLANT nocrop " + args[2];
                // Supply what a player planting for real would carry: every seed the crop needs,
                // and a tool of the type the bed is worked with (as PlayerController.HasToolForWork asks).
                foreach (object need in (IEnumerable)handler.GetMethod("FormNeedItems", Flags).Invoke(null, new[] { crop, seed }))
                    Call(G(player, "inventory"), "AddItemToInventory", Item(Convert.ToString(G(need, "id")), Convert.ToInt32(Call(G(need, "count"), "EvaluateFloat"))), null, false);
                string gaveTool = GiveToolFor(player, crop, bed);
                // As the garden window does: the player works the bed while planting, which is what
                // puts the player's inventory (and the seed) within the craft's reach.
                object controller = G(T("MainGame"), "PlayerController");
                bed.GetType().GetMethod("TrySetWorker", Flags).Invoke(bed, new[] { controller, null });
                Call(G(bed, "CraftComponent"), "Clear");
                object ok = handler.GetMethod("TryApplySeed", Flags).Invoke(null, new[] { seed, crop, bed });
                string why = "";
                if (!Convert.ToBoolean(ok))
                {
                    // The game's own verdict, built the way TryApplySeed builds it.
                    object needs = handler.GetMethod("FormNeedItems", Flags).Invoke(null, new[] { crop, seed });
                    Type paramsType = T("CraftParamsData");
                    object parameters = Activator.CreateInstance(paramsType, G(crop, "id"), bed, Enum.Parse(paramsType.GetNestedType("CraftParamsType"), "GardenPlanting"), Convert.ToInt32(G(G(seed, "Definition"), "talentValue")));
                    object element = Activator.CreateInstance(T("CraftElement"), G(crop, "id"), 1, needs, parameters);
                    why = " status=" + Call(G(bed, "CraftComponent"), "GetStartCraftStatus", element, null) +
                          " needs=" + string.Join(",", ((IEnumerable)needs).Cast<object>().Select(n => G(n, "id") + ":" + Call(G(n, "count"), "EvaluateFloat")).ToArray()) +
                          " player=" + Items(G(player, "inventory"));
                }
                Call(bed, "ClearWorker");
                return "PLANT " + G(seed, "id") + " crop=" + G(crop, "id") + " tool=" + gaveTool + " ok=" + ok + why;
            }
            case "fertilize":
            {
                // As the garden interaction does on an empty bed: fertiliser in hand, player working
                // the bed, then the perk slot for the new fertiliser perk.
                object bed = wgos.First(w => Id(w) == args[1]);
                Type handler = T("GardenInteractionHandler");
                MethodInfo findCrop = handler.GetMethod("TryFindGardenCraft", Flags);
                object fertilizer = null, craft = null;
                foreach (string id in List(G(T("GameBalance"), "Me"), "itemDefs").Cast<object>().Select(d => Convert.ToString(G(d, "id"))))
                {
                    object candidate = Item(id, 1);
                    if (!Convert.ToBoolean(G(candidate, "IsFertilizer"))) continue;
                    object found = findCrop.Invoke(null, new[] { candidate, bed, (object)false });
                    if (found != null) { fertilizer = candidate; craft = found; break; }
                }
                if (craft == null) return "FERTILIZE nocraft";
                foreach (object need in (IEnumerable)handler.GetMethod("FormNeedItems", Flags).Invoke(null, new[] { craft, fertilizer }))
                    Call(G(player, "inventory"), "AddItemToInventory", Item(Convert.ToString(G(need, "id")), Convert.ToInt32(Call(G(need, "count"), "EvaluateFloat"))), null, false);
                GiveToolFor(player, craft, bed);
                object controller = G(T("MainGame"), "PlayerController");
                bed.GetType().GetMethod("TrySetWorker", Flags).Invoke(bed, new[] { controller, null });
                object ok = handler.GetMethod("TryApplyFertilizer", Flags).Invoke(null, new[] { fertilizer, craft, bed });
                Call(bed, "ClearWorker");
                if (Convert.ToBoolean(ok))
                {
                    // TryAssignPerkSlotForNewestAddedPerk, which the interaction runs next.
                    var free = new System.Collections.Generic.List<int> { 1, 2, 3 };
                    object newest = null;
                    foreach (object perk in List(bed, "ActivePerks"))
                    {
                        object def = G(perk, "Definition");
                        if (!Convert.ToBoolean(G(def, "IsFertilizerPerk"))) continue;
                        int slot = Convert.ToInt32(Call(bed, "GetGameResInt", "perk_fertilize_" + G(def, "id")));
                        if (slot > 0) free.Remove(slot); else newest = perk;
                    }
                    if (newest != null && free.Count > 0)
                        bed.GetType().GetMethod("SetGameRes", Flags, null, new[] { typeof(string), typeof(int) }, null).Invoke(bed, new object[] { "perk_fertilize_" + G(G(newest, "Definition"), "id"), free[0] });
                }
                string why = "";
                if (!Convert.ToBoolean(ok))
                {
                    object needs = handler.GetMethod("FormNeedItems", Flags).Invoke(null, new[] { craft, fertilizer });
                    object parameters = Activator.CreateInstance(T("CraftParamsData"), G(craft, "id"), bed, Enum.ToObject(T("CraftParamsData").GetNestedType("CraftParamsType"), 0), Convert.ToInt32(G(G(fertilizer, "Definition"), "talentValue")));
                    object element = Activator.CreateInstance(T("CraftElement"), G(craft, "id"), 1, needs, parameters);
                    why = " status=" + Call(G(bed, "CraftComponent"), "GetStartCraftStatus", element, null) + " bedStarted=" + G(G(bed, "CraftComponent"), "IsStarted");
                }
                return "FERTILIZE " + G(fertilizer, "id") + " craft=" + G(craft, "id") + " ok=" + ok + why;
            }
            case "bed-perks":
            {
                object bed = wgos.First(w => Id(w) == args[1]);
                return "PERKS " + string.Join(",", List(bed, "ActivePerks").Cast<object>().Select(p =>
                    G(G(p, "Definition"), "id") + "@" + Call(bed, "GetGameResInt", "perk_fertilize_" + G(G(p, "Definition"), "id"))).OrderBy(x => x).ToArray());
            }
            case "sleep":
            {
                // The game's own sleep, without saving at the end (a test must not write the slot).
                object energy = G(player, "energySystem");
                MethodInfo start = energy.GetType().GetMethod("StartSleeping", Flags);
                start.Invoke(energy, new object[] { null, null, true, true, Enum.ToObject(T("SleepAnimType"), 0), 40f });
                return "SLEEP started";
            }
            case "speed":
            {
                object manager = G(T("MainGame"), "UpdateManager");
                return "SPEED " + manager.GetType().GetField("timeMultiplier", Flags).GetValue(manager) +
                       " asleep=" + G(G(player, "energySystem"), "IsSleeping");
            }
            case "open-look":
            {
                // The F11 path: open the game's customization window, confirm it is open, close it.
                T("GK2Coop.CoopAppearanceSync").GetMethod("OpenCustomizationWindow", Flags).Invoke(null, null);
                object window = T("LazyBearTechnology.LazyUI").GetMethod("GetWindow", Flags, null, Type.EmptyTypes, null).MakeGenericMethod(T("UICustomizationWindow")).Invoke(null, null);
                object open = G(window, "IsOpened") ?? G(window, "IsOpen") ?? G(window, "isActiveAndEnabled");
                try { window.GetType().GetMethod("Close", Flags, null, Type.EmptyTypes, null)?.Invoke(window, null); } catch { }
                return "OPEN-LOOK open=" + open;
            }
            case "recolor":
            {
                // As if a colour were changed in the customization window and applied.
                Type customizationType = T("PlayerCustomizationData");
                object copy = customizationType.GetMethod("Copy", Flags).Invoke(null, new[] { G(player, "customization") });
                object pair = List(copy, "colorCustomizationPairData").Cast<object>().First();
                FieldInfo index = pair.GetType().GetField("index", Flags);
                index.SetValue(pair, Convert.ToInt32(index.GetValue(pair)) == 0 ? 1 : 0);
                Call(player, "ApplyCustomization", copy);
                return "RECOLOR index=" + index.GetValue(pair);
            }
            case "vendors":
            {
                // Each vendor: id, its money and its stock, one line each.
                var lines = new StringBuilder();
                foreach (object vendor in List(G(save, "vendorSystem"), "vendors"))
                    lines.AppendLine("VENDOR " + G(vendor, "id") + " money=" + G(vendor, "CurMoney") + " stock=" + Items(G(vendor, "Inventory")));
                return lines.ToString();
            }
            case "vendor-deal":
            case "vendor-sell":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIVendorWindow>();
                if (!window.IsShown || vendorWindow?.Vendor == null) return "DEAL shop closed";
                bool selling = args[0] == "vendor-sell";
                var widget = (Component)G(window, selling ? "playerInventoryWidget" : "vendorInventoryWidget");
                var cell = widget.GetComponentsInChildren<UIItemCell>()
                    .FirstOrDefault(item => item.DisplayingItem?.id == args[1]);
                if (cell == null) return "DEAL item unavailable";
                if (selling && args.Length > 3)
                    Call(vendorTrading, "TryMoveItem", cell, int.Parse(args[3]), MainGame.PlayerData.inventory, G(vendorTrading, "sellInventory"));
                else Call(vendorTrading, selling ? "OnPlayerItemPress2" : "OnVendorItemPress2", cell);
                bool canAccept = vendorWindow.ApplyButtonInteractableCondition();
                int amount = vendorWindow.DealMoneyWidgetData.Money();
                if (args.Length > 2 && args[2] == "apply") vendorWindow.OnApplyDealBtnClicked();
                return $"DEAL {args[1]} canAccept={canAccept} stillPending={vendorWindow.CancelButtonInteractableCondition()}" +
                    (selling ? $" amount={amount}" : "");
            }
            case "vendor-window":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIVendorWindow>();
                if (args[1] == "open")
                {
                    vendorWindow = new UIVendorWindowData();
                    vendorTrading = new Trading();
                    vendorTrading.FillVendorWindowData(vendorWindow, args[2], () => { });
                    window.Open(vendorWindow);
                }
                if (args[1] == "close") window.Close();
                return $"SHOP shown={window.IsShown} vendor={vendorWindow?.Vendor?.id} " +
                    T("GK2Coop.CoopVendorSync").GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "vendor-stock":
            {
                var vendor = MainGame.Instance.GameSave.vendorSystem.GetVendor(args[1]);
                var stock = vendor.Inventory;
                if (args.Length > 3)
                {
                    stock.RemoveItemById(args[2], stock.Data.GetTotalCountInInventory(args[2]), null, null, false);
                    stock.AddItemToInventory(new Item(args[2], int.Parse(args[3])));
                    T("GK2Coop.CoopVendorSync").GetMethod("Share", Flags).Invoke(null, new object[] { vendor });
                }
                return $"STOCK count={stock.Data.GetTotalCountInInventory(args[2])} owned={MainGame.PlayerData.inventory.Data.GetTotalCountInInventory(args[2])} vendorMoney={vendor.CurMoney} money={MainGame.PlayerData.GetResInt("money")}";
            }
            case "vendor-capacity":
            {
                var vendor = MainGame.Instance.GameSave.vendorSystem.GetVendor(args[1]);
                var stock = vendor.Inventory.Data;
                if (args.Length > 2 && args[2] == "strip") stock.RemoveProperty<AutoExpandSerializedItemProperty>();
                return $"VENDOR-CAPACITY expansion={stock.HasProperty<AutoExpandSerializedItemProperty>()} slots={stock.InventorySize} filled={stock.InventoryFillSize} cash={vendor.CurMoney}";
            }
            case "vendor-income":
            {
                var vendor = MainGame.Instance.GameSave.vendorSystem.GetVendor(args[1]);
                if (args.Length > 2 && args[2] == "empty")
                {
                    while (vendor.CurTier < 2 && vendor.CurTier < vendor.Definition.tierDataList.Count) vendor.ForceLevelUp();
                    vendor.Inventory.Data.RemoveAllItems();
                    vendor.CurMoney = 0;
                }
                else if (args.Length > 2 && args[2] == "restock") vendor.OnEndOfDay();
                if (args.Length > 2)
                    T("GK2Coop.CoopVendorSync").GetMethod("Share", Flags).Invoke(null, new object[] { vendor });
                return $"SHOP tier={vendor.CurTier} income={vendor.CurrentTierData.dailyMoneyIncome} cash={vendor.CurMoney} stock={vendor.Inventory.Data.Inventory.Sum(item => item.Count)}";
            }
            case "vendor-orders":
            {
                return string.Join("\n", MainGame.Instance.GameSave.vendorSystem.vendors.SelectMany(vendor => vendor.Orders
                    .Select(order => $"ORDER {vendor.id} {order.id} count={order.Definition?.count} finished={order.IsFinishedOnce}")));
            }
            case "vendor-order-pick":
            {
                var board = LazyBearTechnology.LazyUI.GetWindow<UIVendorOrdersWindow>();
                var picker = LazyBearTechnology.LazyUI.GetWindow<UIVendorOrdersSelectionWindow>();
                if (!board.IsShown || picker.IsShown) return "ORDER-PICK board unavailable";
                var emptySlot = board.GetComponentsInChildren<UIVendorOrderWidget>().FirstOrDefault(widget =>
                    widget.Data != null && widget.Data.IsEmpty && !widget.Data.IsPopulationLocked && widget.Data.OnPress != null);
                if (emptySlot == null) return "ORDER-PICK no open slot";
                emptySlot.Data.OnPress(emptySlot);
                if (!picker.IsShown) return "ORDER-PICK picker unavailable";
                var option = picker.GetComponentsInChildren<UIVendorOrderWidget>()
                    .FirstOrDefault(widget => widget.Data?.VendorOrderData?.id == args[1]);
                if (option == null) return "ORDER-PICK order unavailable";
                option.Data.OnPress?.Invoke(option);
                return "ORDER-PICK " + args[1] + " closed=" + !picker.IsShown;
            }
            case "looks":
            {
                // A hash of each player's customization: the local one, and each remote body's.
                Func<object, string> hash = c =>
                {
                    if (c == null) return "none";
                    MethodInfo serialize = T("LazyBearTechnology.LazySerializer").GetMethods(Flags).First(m => m.Name == "Serialize" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1);
                    byte[] raw = (byte[])serialize.MakeGenericMethod(c.GetType()).Invoke(null, new[] { c });
                    unchecked { int h = (int)2166136261; foreach (byte b in raw) h = (h ^ b) * 16777619; return h.ToString("x8"); }
                };
                var text = new StringBuilder("LOCAL " + hash(G(player, "customization")));
                foreach (Component body in FindAll(T("PlayerPhysicalBody")).Cast<Component>().Where(b => b.gameObject.activeInHierarchy))
                {
                    object data = G(body, "playerData");
                    if (data == null || ReferenceEquals(data, player)) continue;
                    text.Append(" REMOTE " + hash(G(data, "customization")));
                }
                return text.ToString();
            }
            case "objects":
                return string.Join("\n", wgos.Where(w => Convert.ToString(G(w, "id")).StartsWith(args[1], StringComparison.Ordinal))
                    .Select(w => "OBJ " + Id(w) + " " + G(w, "id")).OrderBy(x => x, StringComparer.Ordinal).ToArray());
            case "wgo-count":
            {
                // "npc_monk_*": every object whose id starts so.
                string wanted = args[1];
                var found = wgos.Where(w => wanted.EndsWith("*") ? Convert.ToString(G(w, "id")).StartsWith(wanted.TrimEnd('*')) : Convert.ToString(G(w, "id")) == wanted).ToList();
                return "WGO-COUNT " + args[1] + "=" + found.Count;
            }
            case "wgos":
                return "WGOS " + string.Join(";", wgos.Where(w => G(w, "hpComponent") != null)
                    .Select(w => Id(w) + "=" + G(w, "id")).Take(int.Parse(args[1])).ToArray());
            case "wgo-kill":
                object target = wgos.Single(w => Id(w) == args[1]);
                Call(G(target, "hpComponent"), "ApplyDamage", int.MaxValue / 2);
                return "KILL " + args[1] + " alive=" + (wgos.Any(w => Id(w) == args[1]));
            case "wgo-alive":
                return "ALIVE " + wgos.Any(w => Id(w) == args[1]);
            // Only this machine's copy of the container shrinks, which is the point: the peer
            // still believes there is room, so its change cannot be applied here.
            case "container-capacity":
                object capInv = G(wgos.Single(w => Id(w) == args[1]), "Inventory");
                object capData = G(capInv, "Data");
                capData.GetType().GetProperty("InventorySize", Flags).SetValue(capData, int.Parse(args[2]), null);
                return "CONTAINER-CAPACITY " + G(capData, "InventorySize") + " items=" + Items(capInv);
            case "container-clear":
                object clearInv = G(wgos.Single(w => Id(w) == args[1]), "Inventory");
                Call(clearInv, "Clear");
                return "CLEAR items=" + Items(clearInv);
            // Three-player checks: move this machine's player, and read every player's position
            // as this machine believes it to be.
            // The local body itself, so the camera follows and settles as after walking.
            case "move-body":
            {
                MonoBehaviour local = null;
                foreach (object body in FindAll(T("PlayerPhysicalBody")))
                {
                    var candidate = body as MonoBehaviour;
                    if (candidate != null && candidate.gameObject.activeInHierarchy && G(candidate, "playerController") != null && Convert.ToBoolean(G(G(candidate, "playerController"), "enabled")))
                        local = candidate;
                }
                if (local == null) local = (MainGameBody() as MonoBehaviour);
                if (local == null) return "MOVE-BODY no body";
                Vector3 start = local.transform.position;
                Vector3 end = start + new Vector3(float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), 0f, float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
                object rb = local.GetComponent(Type.GetType("UnityEngine.Rigidbody, UnityEngine.PhysicsModule"));
                if (rb != null) rb.GetType().GetProperty("position").SetValue(rb, end, null);
                local.transform.position = end;
                return "MOVE-BODY " + start.ToString("F2") + " -> " + end.ToString("F2");
            }
            case "move":
                object movePos = G(player, "position");
                var from = (Vector3)G(movePos, "Value");
                var to = from + new Vector3(float.Parse(args[1]), 0f, float.Parse(args[2]));
                movePos.GetType().GetProperty("Value", Flags).SetValue(movePos, to, null);
                return "MOVE " + from.ToString("R") + " -> " + to.ToString("R");
            case "players":
                var players = new StringBuilder();
                object hostPlayer = G(save, "hostPlayer");
                if (hostPlayer != null)
                    players.AppendLine("PLAYER id=" + G(hostPlayer, "clientId") + " host pos=" +
                        ((Vector3)G(G(G(hostPlayer, "playerData"), "position"), "Value")).ToString("R"));
                foreach (object client in List(save, "clientPlayers"))
                    players.AppendLine("PLAYER id=" + G(client, "clientId") + " client pos=" +
                        ((Vector3)G(G(G(client, "playerData"), "position"), "Value")).ToString("R"));
                return players.ToString();
            // A replicated move may move the body without writing playerData.position, so the
            // bodies are read directly rather than inferred from the peer record.
            case "bodies":
                var bodies = new StringBuilder();
                foreach (object body in FindAll(T("PlayerPhysicalBody")))
                {
                    var mb = body as MonoBehaviour;
                    if (mb == null || !mb.gameObject.activeInHierarchy) continue;
                    bodies.AppendLine("BODY " + mb.name + " pos=" + mb.transform.position.ToString("R"));
                }
                return bodies.ToString();
            case "body-players":
                var identifiedBodies = new StringBuilder();
                object hostData = G(G(save, "hostPlayer"), "playerData");
                var clientRecords = List(save, "clientPlayers").Cast<object>().ToArray();
                foreach (object body in FindAll(T("PlayerPhysicalBody")))
                {
                    var mb = body as MonoBehaviour;
                    if (mb == null || !mb.gameObject.activeInHierarchy) continue;
                    object bodyData = G(body, "playerData");
                    string owner = ReferenceEquals(bodyData, hostData) ? "0" :
                        Convert.ToString(G(clientRecords.FirstOrDefault(c => ReferenceEquals(bodyData, G(c, "playerData"))), "clientId"));
                    identifiedBodies.AppendLine("BODY id=" + owner + " pos=" + mb.transform.position.ToString("R"));
                }
                return identifiedBodies.ToString();
            case "quest-await":
                Call(quests, "AwaitQuest", args[1], 0f);
                return "AWAIT dispatched; inspect both peers for actual status";
            case "quest-start":
                MainGame.Instance.GameSave.questSystemData.StartQuest(args[1],
                    args.Length > 2 ? float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) : 0f);
                return "QUEST-START " + args[1];
            case "quest-reset":
                MainGame.Instance.GameSave.questSystemData.ResetQuestToAvailable(args[1]);
                return "QUEST-RESET " + args[1];
            case "quest-test-completion-fault":
            {
                var questSystem = MainGame.Instance.GameSave.questSystemData;
                string questId = args[1];
                const string fault = "Quest completion test callback failed";
                void ThrowAfterCommit(QuestData quest)
                {
                    if (quest.id == questId) throw new InvalidOperationException(fault);
                }
                questSystem.OnQuestCompleted += ThrowAfterCommit;
                try
                {
                    GlobalEventsSystem.FireTrigger(
                        (GlobalEventsSystem.Event.Type)Enum.Parse(typeof(GlobalEventsSystem.Event.Type), args[2]), args[3]);
                    return "QUEST-TEST-FAULT not reached";
                }
                catch (InvalidOperationException ex) when (ex.Message == fault)
                {
                    return "QUEST-TEST-FAULT original exception preserved";
                }
                finally
                {
                    questSystem.OnQuestCompleted -= ThrowAfterCommit;
                }
            }
            case "quest-sync":
                return (string)T("GK2Coop.CoopQuestSync").GetMethod("Describe", Flags).Invoke(null, null);
            case "story-quests":
                var questFilter = new System.Text.RegularExpressions.Regex(args[1]);
                return "QUESTS " + string.Join(", ", MainGame.Instance.GameSave.questSystemData.questCollection.quests
                    .Where(quest => questFilter.IsMatch(quest.id)).Select(quest => quest.id + "=" + quest.status));
            case "story-price":
                var questDefinition = GameBalance.Me.questDefs.First(quest => quest.id == args[1]);
                return string.Join("\n", questDefinition.finishCheck.phraseReqs
                    .Where(entry => entry.requirement == QuestPhraseRequirement.Requirement.Price && entry.entity == QuestPhraseRequirement.Entity.Item)
                    .Select(entry => "PRICE " + entry.itemCount.itemId + " " + entry.itemCount.count));
            case "story-craft-targets":
            {
                var ids = new HashSet<string>(GameBalance.Me.craftsInCache
                    .Where(entry => entry.Value.Any(recipe => recipe.id == args[1]))
                    .Select(entry => entry.Key));
                return "STORY-CRAFT " + args[1] + " targets=" + string.Join(",", ids) + "\n" +
                    string.Join("\n", wgos.OfType<WgoData>().Where(wgo => ids.Contains(wgo.id))
                        .Select(wgo => "TARGET " + wgo.id + " " + wgo.UniqueId.Id + " at=" + wgo.Position.ToString("F2")));
            }
            case "story-vendor-order":
            {
                var vendorSystem = MainGame.Instance.GameSave.vendorSystem;
                var order = vendorSystem.vendors.SelectMany(vendor => vendor.Orders).First(entry => entry.id == args[1]);
                if (args.Length > 2 && args[2] == "queue" && !vendorSystem.currentOrders.Contains(order.Guid))
                {
                    vendorSystem.GetCurrentOrders();
                    int slot = vendorSystem.currentOrders.FindIndex(id => id.IsEmpty);
                    if (slot < 0) throw new InvalidOperationException("The private checkpoint has no free order slot.");
                    vendorSystem.currentOrders[slot] = order.Guid;
                }
                if (args.Length > 2 && args[2] == "resolve") vendorSystem.TryResolveOrders();
                if (args.Length > 2 && args[2] == "claim")
                {
                    var window = LazyBearTechnology.LazyUI.GetWindow<UIVendorOrdersWindow>();
                    window.Open(new UIVendorOrdersWindowData());
                    var widget = window.GetComponentsInChildren<UIVendorOrderWidget>()
                        .FirstOrDefault(entry => entry.Data?.VendorOrderData == order);
                    if (widget == null) throw new InvalidOperationException("The native vendor order is not listed.");
                    Call(window, "OnGetOrderRewardPress", widget);
                    window.Close();
                }
                return "STORY-ORDER " + order.id + " item=" + order.Definition.itemId + " count=" + order.Definition.count +
                    " finished=" + vendorSystem.IsOrderFinished(order.id) + " queued=" + vendorSystem.currentOrders.Contains(order.Guid);
            }
            case "story-build-definition":
                return string.Join("\n", GameBalance.Me.buildingDefs
                    .Where(definition => definition.id == args[1] || definition.wgoId == args[1])
                    .Select(definition => "STORY-BUILD " + definition.id + " wgo=" + definition.wgoId +
                        " needs=" + string.Join(",", definition.needItems?.Select(need => need.id + ":" + need.GetCount()) ??
                            Enumerable.Empty<string>()) + (args.Length > 2 && args[2] == "builders"
                            ? " builders=" + string.Join(",", definition.buildsIn) : string.Empty)));
            case "story-building-effects":
                return string.Join("\n", GameBalance.Me.buildingDefs.SelectMany(definition =>
                        definition.expressionAfterBuilding.Select(expression => new
                        {
                            definition.id, definition.wgoId, definition.buildingMode,
                            Expression = expression.GetRawExpressionString()
                        }))
                    .Where(effect => effect.Expression?.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0 ||
                        effect.id.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(effect => $"BUILD-EFFECT {effect.id} {effect.wgoId} {effect.buildingMode} {effect.Expression}"));
            case "story-zone-layout":
            {
                var zone = MainGame.WorldData.GetWorldZoneDataById(args[1]);
                return $"ZONE-LAYOUT {zone.id} quality={zone.GetTotalQuality()} additional={zone.AdditionalQuality}" +
                    " rects=" + string.Join(";", zone.CustomQualityZonesRectList.Select(rect => rect.ToString("F2"))) +
                    " objects=" + string.Join(";", zone.customQualityWgoDataList.Select(id =>
                        MainGame.WorldData.GetWgoData(id)).Where(wgo => wgo != null)
                        .Select(wgo => $"{wgo.id}:{wgo.UniqueId}:{wgo.Quality}"));
            }
            case "story-world-par":
                return "WORLD-PAR " + args[1] + "=" + MainGame.WorldData.GetGameRes(args[1]);
            case "native-window-button":
            {
                var window = UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                    .SingleOrDefault(candidate => candidate.GetType().Name == args[1] && G(candidate, "IsShown") is true);
                if (window == null) return "NATIVE-WINDOW closed " + args[1];
                var button = window.GetComponentsInChildren<UnityEngine.UI.Button>()
                    .SingleOrDefault(candidate => candidate.IsInteractable() &&
                        candidate.GetComponentsInChildren<Component>().Any(label => label != null &&
                            G(label, "text") is string title && title == args[2]));
                if (button == null) return "NATIVE-WINDOW unavailable " + args[2];
                T("GK2Coop.GameUi").GetMethod("ClickForTest", Flags).Invoke(null, new object[] { button });
                return "NATIVE-WINDOW clicked " + args[2];
            }
            case "native-alchemy-mix":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIAlchemyWindow>();
                if (!window.IsShown) return "NATIVE-ALCHEMY closed";
                var ingredients = ((IEnumerable)G(window, "ingredients")).Cast<UIAlchemyIngredient>()
                    .Where(slot => slot.gameObject.activeSelf).ToArray();
                if (ingredients.Length < args.Length - 1) return "NATIVE-ALCHEMY insufficient slots";
                for (int index = 0; index < args.Length - 1; index++)
                {
                    string ingredientId = args[index + 1];
                    Call(window, "OnIngredientPressed", ingredients[index].cell);
                    var picker = LazyBearTechnology.LazyUI.GetWindow<UIMultiInventoryWindow>();
                    var cell = picker.GetComponentsInChildren<UIItemCell>()
                        .FirstOrDefault(candidate => candidate.DisplayingItem?.id == ingredientId &&
                            candidate.OnItemCellPress != null);
                    if (cell == null) return "NATIVE-ALCHEMY unavailable " + ingredientId;
                    cell.OnItemCellPress(cell);
                }
                string mix = Convert.ToString(G(window, "mixCraftId"));
                var create = (UnityEngine.UI.Button)G(window, "createBtn");
                if (!create.IsInteractable()) return "NATIVE-ALCHEMY blocked " + mix;
                Call(window, "OnStartAlchemyPressed");
                return "NATIVE-ALCHEMY submitted " + mix;
            }
            case "builder-offers":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIBuildingWindow>();
                if (!window.IsShown || G(window, "data") is not UIBuildingWindowData data)
                    return "BUILDER closed";
                return string.Join("\n", data.TabSortedBuilds.Values.SelectMany(entries => entries)
                    .Where(entry => entry.Definition != null)
                    .Select(entry => $"OFFER {entry.Definition.id} {entry.BuildingMode} " +
                        string.Join(",", entry.Definition.needItems.Select(item => item.id + ":" + item.GetCount()))));
            }
            case "story-build-menu":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UIBuildingWindow>();
                var data = G(window, "data") as UIBuildingWindowData;
                if (!window.IsShown || data == null) return "STORY-BUILD-MENU not shown";
                var build = data.TabSortedBuilds.Values.SelectMany(entries => entries)
                    .SingleOrDefault(entry => entry.Definition?.id == args[1]);
                if (build == null) return "STORY-BUILD-MENU missing " + args[1];
                bool useStock = args.Length > 2 && args[2] == "use-stock";
                var needs = build.Definition.needItems;
                if (!useStock)
                {
                    if (build.BuildingMode != BuildingDef.BuildingMode.Script)
                        throw new InvalidOperationException("The private fixture requires a scripted build.");
                    foreach (NeedItemData need in needs)
                        MainGame.PlayerData.inventory.AddItemToInventory(new Item(need.id, need.GetCount()));
                }
                if (!data.CanBuild(build, needs))
                    return "STORY-BUILD-MENU requirements not met";
                typeof(UIBuildingWindow).GetMethod("OnBuildPressed", Flags)
                    .Invoke(window, new object[] { build, needs });
                return "STORY-BUILD-MENU submitted " + args[1];
            }
            case "build-native-areas":
            {
                var builder = BuildController.Instance;
                var build = G(builder, "currentBuildData") as BuildData;
                if (build?.Definition == null || !(G(builder, "buildPointer") is BuildPointer pointer))
                    return "BUILD-AREAS no preview";
                var definition = build.Definition;
                var zone = (WorldZone)G(builder, "currentWorldZone");
                var areas = UnityEngine.Object.FindObjectsByType<BuildArea>(FindObjectsSortMode.None)
                    .Where(area => area.Id == definition.customBuildAreaId && area.Collider != null)
                    .Select(area => area.Collider.bounds);
                return $"BUILD-AREAS {definition.id} mode={definition.buildingMode} tag={definition.customBuildAreaId} rule={definition.chooseCustomBuildAreaType}" +
                    $" zone={zone?.Data?.id} shift={pointer.ShiftToVisualCenter} active={G(pointer.PointerObject, "shownAsActive")}" +
                    "\n" + string.Join("\n", areas.Select(bounds => $"AREA center={bounds.center.ToString("F3")} size={bounds.size.ToString("F3")}"));
            }
            case "build-preview-inspect":
            {
                var builder = BuildController.Instance;
                if (!(G(builder, "buildPointer") is BuildPointer pointer) ||
                    !(pointer.PointerObject is WgoBuildPointer preview))
                    return "BUILD-PREVIEW no world-object preview";
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                if (args.Length > 4 && args[4] == "rotate" && preview.HasRotation())
                    pointer.Rotate();
                var ground = new Vector3(float.Parse(args[1], culture), float.Parse(args[2], culture),
                    float.Parse(args[3], culture));
                var snapped = (Vector3)Call(builder, "SnapVisualCenterFromGroundHit", ground);
                Call(builder, "UpdatePointerObjectPosition", snapped);
                Physics.SyncTransforms();
                pointer.UpdateAvailability();
                var canPay = (Func<bool>)typeof(WgoBuildPointer).GetField("canTakeResources", Flags)
                    .GetValue(preview);
                var mask = (int)typeof(WgoBuildPointer).GetField("overlapMask", Flags).GetValue(preview);
                var cells = (IList)typeof(BuildPointerObject).GetField("cells", Flags).GetValue(preview);
                var results = new StringBuilder($"BUILD-PREVIEW {snapped.ToString("F3")} hasRotation={preview.HasRotation()}" +
                    $" rotation={preview.Target.MainWgoPart.WgoPartData.rotationIndex} cost={canPay()}" +
                    $" available={G(preview, "shownAsActive")} cells={cells.Count}");
                var overlaps = new Collider[20];
                foreach (var cell in cells.Cast<BuildSelectionCell>().Where(cell => !(cell is BuffCell)))
                {
                    int count = (int)Call(cell, "OverlapBoxNonAlloc", overlaps, mask);
                    results.AppendLine().Append("CELL ").Append(cell.transform.position.ToString("F3"));
                    for (int i = 0; i < count; i++)
                    {
                        var collider = overlaps[i];
                        var owner = collider.GetComponentInParent<Wgo>();
                        results.Append(" ").Append(collider.gameObject.layer).Append(':').Append(collider.name)
                            .Append(':').Append(owner?.Data?.id).Append(':').Append(owner?.Data?.isTempObject);
                    }
                }
                return results.ToString();
            }
            case "build-confirm-at":
            {
                var builder = BuildController.Instance;
                if (!(G(builder, "currentBuildData") is BuildData build) || build.Definition?.id != args[1] ||
                    !(G(builder, "buildPointer") is BuildPointer pointer))
                    return "BUILD-CONFIRM no matching preview";
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                bool searchNearPoint = args.Length > 5 && args[5] == "search";
                if (args.Length == 2 || (args.Length == 3 && args[2] == "search") || searchNearPoint)
                {
                    var zone = (WorldZone)G(builder, "currentWorldZone");
                    var centers = searchNearPoint
                        ? new[] { new Vector3(float.Parse(args[2], culture), float.Parse(args[3], culture), float.Parse(args[4], culture)) }
                        : UnityEngine.Object.FindObjectsByType<BuildArea>(FindObjectsSortMode.None)
                            .Where(area => area.Id == build.Definition.customBuildAreaId && area.Collider != null)
                            .Select(area => area.Collider.bounds.center)
                            .Where(center => args.Length == 2 || zone.Data.wholeZoneRect.Contains(new Vector2(center.x, center.z)))
                            .ToArray();
                    var offsets = args.Length == 2 ? new[] { 0f, 0.2f, -0.2f } :
                        Enumerable.Range(-10, 21).OrderBy(value => Math.Abs(value)).Select(value => 0.2f * value).ToArray();
                    foreach (Vector3 areaCenter in centers)
                    {
                        Vector3 center = areaCenter;
                        center.y = zone.GroundPlaneY;
                        foreach (float dx in offsets)
                        foreach (float dz in offsets)
                        {
                            Vector3 candidate = center + new Vector3(dx, 0f, dz);
                            var snapped = (Vector3)Call(builder, "SnapVisualCenterFromGroundHit", candidate);
                            Call(builder, "UpdatePointerObjectPosition", snapped);
                            if (args.Length != 2)
                            {
                                Physics.SyncTransforms();
                                pointer.UpdateAvailability();
                            }
                            if (pointer.TryBuildActionInput())
                                return "BUILD-CONFIRM placed=True " + snapped;
                        }
                    }
                    return "BUILD-CONFIRM placed=False";
                }
                var position = new Vector3(float.Parse(args[2], culture), float.Parse(args[3], culture), float.Parse(args[4], culture));
                if (args.Length > 5 && args[5] == "screen")
                    Call(builder, "UpdatePointerAtPos", position, true);
                else
                    Call(builder, "UpdatePointerObjectPosition", position);
                return "BUILD-CONFIRM placed=" + pointer.TryBuildActionInput();
            }
            case "story-stock-pallet":
            {
                var pallet = MainGame.WorldData.GetWgoData(SGuid.Parse(args[1]));
                if (pallet == null || (pallet.WorldZoneData?.id != "warehouse" && pallet.WorldZoneData?.id != "warehouse_cellar"))
                    throw new InvalidOperationException("The order fixture requires a pallet in the native warehouse.");
                bool stocked = pallet.Inventory.AddItemToInventory(new Item(args[2], int.Parse(args[3])));
                return "STORY-PALLET " + pallet.id + " stocked=" + stocked + " count=" + pallet.Inventory.Data.GetTotalCountInInventory(args[2]);
            }
            case "story-pallet-types":
                return string.Join("\n", GameBalance.Me.wgoDefs.Where(definition => definition.interactionType == WGODef.InteractionType.TownPalette)
                    .Select(definition => "STORY-PALLET-TYPE " + definition.id));
            case "story-requirements":
            {
                var definition = GameBalance.Me.questDefs.First(quest => quest.id == args[1]);
                var check = definition.finishCheck;
                var requirements = new StringBuilder("REQUIREMENTS " + definition.id + " trigger=" + check.triggerType + ":" + check.triggerId);
                if (args.Length > 2 && args[2] == "start")
                {
                    requirements.AppendLine().Append("START-TRIGGER ").Append(definition.startCheck?.triggerType)
                        .Append(':').Append(definition.startCheck?.triggerId);
                    if (definition.startCheck != null)
                        foreach (var condition in definition.startCheck.condExpressions)
                            requirements.AppendLine().Append("START-CONDITION ").Append(condition);
                }
                foreach (var condition in check.condExpressions)
                    requirements.AppendLine().Append("CONDITION ").Append(condition);
                foreach (var entry in check.phraseReqs)
                {
                    requirements.AppendLine().Append(entry.requirement).Append(' ').Append(entry.entity).Append(' ');
                    switch (entry.entity)
                    {
                        case QuestPhraseRequirement.Entity.Item:
                            requirements.Append(entry.itemCount.itemId).Append(' ').Append(entry.itemCount.count);
                            break;
                        case QuestPhraseRequirement.Entity.GameResAtom:
                            requirements.Append(entry.gameResAtom.type).Append(' ').Append(entry.gameResAtom.value);
                            break;
                        case QuestPhraseRequirement.Entity.Day:
                            requirements.Append(entry.dayNumber);
                            break;
                        case QuestPhraseRequirement.Entity.Order:
                            requirements.Append(entry.order);
                            break;
                    }
                }
                return requirements.ToString();
            }
            case "quest-cost-audit":
                return ExportQuestCosts(args.Length > 1 && args[1] == "graphs");
            case "quest-turn-in":
                return QuestTurnIn(args);
            case "crew-options":
                return CrewOptionProbe(args);
            case "story-trigger":
                GlobalEventsSystem.FireTrigger((GlobalEventsSystem.Event.Type)Enum.Parse(typeof(GlobalEventsSystem.Event.Type), args[1]), args.Length > 2 ? args[2] : string.Empty);
                return "STORY-TRIGGER " + args[1];
            case "demo-save-import":
                if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"))))
                    throw new InvalidOperationException("A separate test save folder is required.");
                SaveSystem.ApplyCustomActionsForDemoSaveLoadedInRelease(new SaveSlotData { isDemoSave = true }, MainGame.Instance.GameSave);
                return "DEMO-SAVE applied the game's release import actions";
            case "story-resource-fixture":
            {
                string requirement = args[1];
                int amount = int.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture);
                if (requirement.StartsWith("wz_", StringComparison.Ordinal))
                {
                    var zone = MainGame.WorldData.GetWorldZoneDataById(requirement.Substring(3));
                    zone.AdditionalQuality += amount - (int)zone.GetTotalQuality();
                }
                else
                {
                    MainGame.PlayerData.SetRes(requirement, amount);
                }
                return "STORY-RESOURCE " + requirement + "=" + MainGame.PlayerData.GetResInt(requirement);
            }
            case "story-conveyor-quality":
            {
                var zone = MainGame.Instance.conveyorSystem.ConveyorWorldZone;
                return "STORY-CONVEYOR power=" + zone.GetTotalQuality(WorldZoneWgoQualityType.ConveyorPowerSource) +
                    " cells=" + zone.GetTotalQuality(WorldZoneWgoQualityType.ConveyorCells) +
                    " rating=" + MainGame.PlayerData.GetResInt("wz_conveyor") +
                    " scene=" + zone.gameSceneId + " bounds=" + zone.wholeZoneRect;
            }
            case "story-conveyor-place":
            {
                var zone = MainGame.Instance.conveyorSystem.ConveyorWorldZone;
                var scene = MainGame.PlayerController.CurrentGameScene;
                if (scene.Id != zone.gameSceneId)
                    throw new InvalidOperationException("The conveyor fixture requires its native scene.");
                var position = zone.Center + new Vector3(float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture),
                    0, float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture));
                var part = new WgoData(args[1], position, scene.Id, string.Empty);
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags).Invoke(null, new object[] { scene, part });
                return "STORY-CONVEYOR-PLACED " + part.id + " quality=" + part.Quality + " zone=" + part.WorldZoneData?.id;
            }
            case "story-point":
                var point = MainGame.WorldData.gdPointsData.GetGDPointDataById(args[1]);
                return "STORY-POINT " + args[1] + " enabled=" + point?.Enabled + " position=" + point?.Position.ToString("F2");
            case "story-stage-actor":
            {
                var storyWorld = MainGame.WorldData;
                var destination = storyWorld.gdPointsData.GetGDPointDataById(args[3]);
                if (destination == null) throw new InvalidOperationException("Unknown story fixture point " + args[3]);
                if (storyWorld.GetWgoDataByCustomTag(args[2]) == null)
                    storyWorld.AddWgoData(args[1], destination.Position, destination.GameSceneDataId, args[2], out _, true);
                var actor = storyWorld.GetWgoDataByCustomTag(args[2]);
                return "STAGED-ACTOR " + args[2] + " id=" + actor?.UniqueId.Id + " scene=" + actor?.WorldId + " position=" + actor?.Position.ToString("F2");
            }
            case "story-zones":
                return string.Join("\n", FindAll(typeof(GDZone)).Cast<GDZone>()
                    .Where(zone => zone != null && zone.gameObject.scene.IsValid() &&
                        (zone.name.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) >= 0 ||
                         (zone.customTag?.IndexOf(args[1], StringComparison.OrdinalIgnoreCase) ?? -1) >= 0))
                    .Select(zone => "STORY-ZONE " + zone.name + " position=" + zone.transform.position.ToString("F2") +
                        " active=" + zone.gameObject.activeInHierarchy + " tag=" + zone.customTag));
            case "story-prop":
            {
                var prop = MainGame.WorldData.GetWgoDataByCustomTag(args[1]) ?? MainGame.WorldData.GetWgoDataList(args[1])?.FirstOrDefault();
                return prop == null ? "STORY-PROP missing" : "STORY-PROP " + prop.id + " id=" + prop.UniqueId.Id + " scene=" + prop.WorldId +
                    " variation=" + prop.MainWgoPartData?.variationId + " interactable=" + prop.IsInteractable + " hidden=" + prop.IsHidden +
                    " position=" + prop.Position.ToString("F2") + " loadedVariations=" + (prop.MainWgoPartData?.AvailableVariations?.Count ?? 0) +
                    " events=" + string.Join(",", prop.Events.Select(entry => entry.str + ":" + entry.isFake)) +
                    (args.Length > 2 ? " " + args[2] + "=" + prop.GetGameRes(args[2]) : string.Empty);
            }
            case "story-path":
            {
                var storyWorld = MainGame.WorldData;
                var actor = storyWorld.GetWgoDataByCustomTag(args[1]) ?? storyWorld.GetWgoDataList(args[1])?.FirstOrDefault();
                var path = actor?.MovementComponent;
                if (path == null) return "STORY-PATH missing " + args[1];
                var segments = ((IEnumerable)G(path, "movementData")).Cast<object>();
                return "STORY-PATH " + args[1] + " time=" + Time.unscaledTime.ToString("F1") +
                    " position=" + actor.Position.ToString("F2") + " status=" + G(path, "status") +
                    " completion=" + G(path, "completionState") + " type=" + G(path, "movementType") +
                    " speed=" + G(path, "speed") + " callback=" + (G(path, "onFinishPath") != null) +
                    " request=" + G(path, "pathRequestId") + " from=" + G(path, "startPos") +
                    " to=" + G(path, "endPos") + " target=" + G(path, "currentPathTarget") +
                    " segment=" + G(path, "currentMovementDataIndex") + " waypoint=" + G(path, "currentPathTargetIndex") +
                    " route=" + string.Join(" / ", segments.Select(segment =>
                        string.Join(",", ((IEnumerable)G(segment, "worldPath")).Cast<Vector3>().Select(point => point.ToString("F1")))));
            }
            case "town-repair-recipes":
            {
                var recipes = GameBalance.Me.townBuildingDefs
                    .Where(definition => definition.craftsIn?.Contains(args[1]) == true)
                    .Select(definition => definition.id);
                return "TOWN-REPAIR " + args[1] + " recipes=" + string.Join(",", recipes);
            }
            case "town-clusters":
            {
                var lots = wgos.OfType<WgoData>()
                    .Where(lot => lot.TownClusterRepairWgoComponent?.Configurations.Count > 0)
                    .Where(lot => args.Length == 1 || lot.id.StartsWith(args[1], StringComparison.Ordinal));
                return string.Join("\n", lots.OrderBy(lot => lot.id).Select(lot =>
                {
                    var configurations = lot.TownClusterRepairWgoComponent.Configurations;
                    return $"TOWN-CLUSTER {lot.id} id={lot.UniqueId.Id} hidden={lot.IsHidden} " +
                        $"interactable={lot.IsInteractable} oldWso={string.Join(",", configurations.SelectMany(config => config.destroyedWsoUniqueIds))} " +
                        $"newWso={string.Join(",", configurations.SelectMany(config => config.repairedWsoData).Select(data => data.wgoId))}";
                }));
            }
            case "town-structures":
            {
                return string.Join("\n", args.Skip(1).Select(id =>
                {
                    var structure = MainGame.WorldData.GetWsoData(SGuid.Parse(id));
                    var parts = structure?.GetComponentData<WsoRepairablePartData>();
                    if (structure == null) return $"TOWN-STRUCTURE {id} missing";
                    return $"TOWN-STRUCTURE {id} {structure.id} repaired={parts?.AreAllStagesRepaired()} " +
                        $"credited={parts?.isTownQualityAdded} quality={structure.Definition.townQuality}";
                }));
            }
            case "town-structure-by-definition":
                return string.Join("\n", (MainGame.WorldData.GetWsoDataByDefId(args[1]) ?? new List<WsoData>())
                    .Select(structure => $"TOWN-STRUCTURE {structure.UniqueId.Id} {structure.id} {structure.WorldId} {structure.Position:F2}"));
            case "town-repair-fixture":
            {
                var sign = MainGame.WorldData.GetWgoDataList(args[1])?.SingleOrDefault();
                if (sign == null) return "TOWN-REPAIR sign missing";
                sign.IsHidden = false;
                MainGame.Instance.GameSave.knowledgeSystem.UnlockTownBuilding(args[2]);
                return "TOWN-REPAIR sign=" + sign.UniqueId.Id + " position=" + sign.Position.ToString("F2") +
                    " config=" + (sign.TownBuildingWgoComponent.SceneConfiguration?.tierDataList.Count ?? 0) +
                    " choices=" + string.Join(",", sign.TownBuildingWgoComponent.GetAvailableBuildings(sign).Select(def => def.id));
            }
            case "town-repair-open":
            {
                var sign = MainGame.WorldData.GetWgoDataList(args[1])?.SingleOrDefault();
                var signView = sign == null ? null : GameScene.GetWgoViewGlobal(sign.UniqueId);
                if (signView?.InteractionHandler == null) return "TOWN-REPAIR no loaded sign";
                bool opened = signView.InteractionHandler.Interact(MainGame.PlayerController);
                return "TOWN-REPAIR interacted=" + opened;
            }
            case "town-repair-offers":
            {
                var lot = MainGame.WorldData.GetWgoDataList(args[1])?.SingleOrDefault();
                if (lot == null) return "TOWN-OFFERS lot missing";
                var actor = MainGame.PlayerData;
                return $"TOWN-OFFERS hidden={lot.IsHidden} interactable={lot.IsInteractable} started={lot.CraftComponent.IsStarted} " +
                    $"configured={lot.TownBuildingWgoComponent.SceneConfiguration != null}\n" +
                    string.Join("\n", lot.TownBuildingWgoComponent.GetAvailableBuildings(lot).Select(def =>
                    {
                        var resources = new LazyBearTechnology.GameRes();
                        var needs = def.upgradeRequirements.Select(req =>
                        {
                            float value = req.expression.EvaluateFloat();
                            resources.Add(req.name, value);
                            return req.name + "=" + value;
                        }).ToArray();
                        return $"OFFER {def.id} type={def.townBuildingType} eligible={actor.IsEnoughRes(resources)} " +
                            $"requirements={string.Join(",", needs)} items={string.Join(",", def.needItems.Select(need => need.id + "=" + need.GetCount()))}";
                    }));
            }
            case "town-repair-press":
            {
                var window = LazyBearTechnology.LazyUI.GetWindow<UITownBuildingWindow>();
                var widgets = (IEnumerable)G(window, "displayedBuildItemGUIs");
                foreach (var widget in widgets.Cast<UITownBuildingWidget>())
                {
                    var data = (UITownBuildingWidgetData)G(widget, "data");
                    if (data.TownBuildingDef.id != args[1]) continue;
                    if (args.Length < 3 || args[2] != "use-stock")
                        foreach (var ingredient in data.GetCurrentNeedItems())
                            MainGame.PlayerData.Inventory.AddItemToInventory(new Item(ingredient.id, ingredient.GetCount()));
                    Call(widget, "OnPress");
                    return "TOWN-REPAIR pressed " + args[1];
                }
                return "TOWN-REPAIR choice missing";
            }
            case "town-repair-built":
                return string.Join("\n", wgos.OfType<WgoData>()
                    .Where(wgo => wgo.TownBuildingWgoComponent?.TownBuildingId == args[1])
                    .Select(wgo => "TOWN-BUILT " + wgo.CustomTag + " " + wgo.UniqueId.Id + " linked=" + wgo.LinkedFromTownBuildingUniqueId.Id));
            case "party-presence":
                return "PARTY-PRESENCE " + T("GK2Coop.CoopPartyTools").GetMethod("HasPresence", Flags).Invoke(null, new object[] { ulong.Parse(args[1]) });
            case "capacity":
                object inventoryData = G(G(player, "inventory"), "Data");
                if (args.Length > 1) inventoryData.GetType().GetProperty("InventorySize", Flags).SetValue(inventoryData, int.Parse(args[1]), null);
                return "CAPACITY " + G(inventoryData, "InventorySize");
            // Item ids must come from the installed catalogue: a fabricated id is rejected by
            // the game before any mod code runs, which looks like a mod failure but is not one.
            // Ids for building a test yard: what build mode can place, and any definition list.
            case "buildables":
            {
                var keys = ((System.Collections.IDictionary)G(G(T("GameBalance"), "Me"), "buildableWgos")).Keys.Cast<object>().Select(Convert.ToString);
                string filter = args.Length > 1 ? args[1] : "";
                return "BUILDABLES " + string.Join(",", keys.Where(k => k.Contains(filter)).OrderBy(k => k).ToArray());
            }
            case "defs":
            {
                string filter = args.Length > 2 ? args[2] : "";
                var ids = List(G(T("GameBalance"), "Me"), args[1]).Cast<object>().Select(d => Convert.ToString(G(d, "id"))).Where(id => id.Contains(filter));
                return "DEFS " + args[1] + " " + string.Join(",", ids.Take(80).ToArray());
            }
            case "items":
                return "ITEMS " + string.Join(",", List(G(T("GameBalance"), "Me"), "itemDefs").Cast<object>()
                    .Select(d => Convert.ToString(G(d, "id")))
                    .Where(id => id.StartsWith(args[1], StringComparison.Ordinal)).Take(40).ToArray());
            case "stations":
            {
                var lines = new StringBuilder();
                foreach (object wgo in wgos)
                {
                    object craft = G(wgo, "CraftComponent");
                    if (craft == null) continue;
                    var available = List(craft, "AvailableCrafts").Cast<object>().ToArray();
                    if (available.Length == 0) continue;
                    object current = G(craft, "CurrentCraftElement");
                    string startable = "none";
                    foreach (object def in available.Take(40))
                    {
                        string craftId = Convert.ToString(G(def, "id"));
                        object element = NewCraftElement(craftId, wgo);
                        if (Convert.ToString(Call(craft, "GetStartCraftStatus", element, null)) == "OK") { startable = craftId; break; }
                    }
                    lines.AppendLine("STATION " + Id(wgo) + " " + G(wgo, "id") + " type=" + G(G(wgo, "Definition"), "interactionType") +
                        " shared=" + T("GK2Coop.CoopCraftSync").GetMethod("IsShared", Flags).Invoke(null, new[] { craft }) + " status=" + G(craft, "Status") +
                        " queue=" + List(craft, "CraftElementsQueue").Cast<object>().Count() +
                        " cur=" + (current == null ? "-" : G(current, "CraftId") + "@" + G(current, "ProgressTimeNormalized")) +
                        " startable=" + startable + " crafts=" + available.Length);
                }
                return lines.ToString();
            }
            case "station-recipes":
            {
                object station = wgos.First(w => Id(w) == args[1]);
                var recipes = List(G(station, "CraftComponent"), "AvailableCrafts").Cast<object>();
                return string.Join("\n", recipes.Select(def => "RECIPE " + G(def, "id") + " auto=" + G(def, "isAuto") +
                    " lock=" + G(def, "talentLock") + " tool=" + G(def, "customItemTypeAction") +
                    " needs=" + string.Join(",", List(def, "needItems").Cast<object>().Select(n => G(n, "id") + "x" + Call(n, "GetCount", station)))));
            }
            case "station-stock":
            {
                object station = wgos.First(w => Id(w) == args[1]);
                object inventory = G(station, "CraftableObjectCraftInventory");
                return "STATION-STOCK " + Id(station) + " " + Items(inventory);
            }
            case "pause-state":
            case "pause-call":
            {
                object pauseGame = G(T("MainGame"), "Instance");
                if (args[0] == "pause-call") Call(pauseGame, "PauseGame");
                object updates = G(pauseGame, "updateManager");
                return "PAUSE-STATE paused=" + G(T("MainGame"), "IsGamePaused") +
                    " updating=" + G(updates, "IsActive") +
                    " suppressed=" + T("GK2Coop.CoopPauseSync").GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "conveyors":
            {
                object conveyor = G(G(T("MainGame"), "Instance"), "conveyorSystem");
                object conveyorData = G(save, "conveyorSystemData");
                var components = List(conveyorData, "conveyorComponents").Cast<object>().ToArray();
                var report = new StringBuilder();
                report.AppendLine("CONVEYORS count=" + components.Length + " workers=" + List(conveyorData, "zombieCraftActivities").Cast<object>().Count() +
                    " paused=" + G(conveyor, "IsPaused") + " powered=" + G(conveyor, "HasEnoughPower") + " timer=" + G(conveyorData, "timer"));
                foreach (object component in components)
                {
                    object data = G(component, "WgoData");
                    if (data == null) continue;
                    object conveyorInventory = G(data, "Inventory");
                    object conveyorOwner = T("GK2Coop.CoopContainerSync").GetMethod("ResolveOwner", Flags).Invoke(null, new[] { conveyorInventory });
                    report.AppendLine("CONVEYOR " + Id(data) + " " + G(data, "id") + " type=" + component.GetType().Name +
                        " parents=" + List(component, "parentsUniqueIds").Cast<object>().Count() +
                        " connected=" + List(component, "connectedWgoDataUniqueId").Cast<object>().Count() +
                        " pos=" + G(data, "Position") +
                        " invId=" + G(G(G(conveyorInventory, "Data"), "UniqueId"), "Id") + " owner=" + conveyorOwner +
                        " items=" + Items(conveyorInventory) + " in=" + G(G(component, "InItem"), "itemId") +
                        " out=" + G(G(component, "OutItem"), "itemId"));
                }
                return report.ToString();
            }
            case "station-take":
            {
                object station = wgos.First(w => Id(w) == args[1]);
                object inventory = G(station, "CraftableObjectCraftInventory");
                object taken = Call(inventory, "RemoveItemById", args[2], int.Parse(args[3]), null, null, false);
                foreach (object itemTaken in (IEnumerable)taken)
                    Call(G(player, "inventory"), "AddItemToInventory", itemTaken, null, false);
                return "STATION-TAKE " + Id(station) + " stock=" + Items(inventory) + " player=" + Items(G(player, "inventory"));
            }
            case "craft-broadcast-pause":
            {
                Type sync = T("GK2Coop.CoopCraftSync");
                sync.GetField("nextBroadcast", Flags).SetValue(null, Time.unscaledTime + float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture));
                return "CRAFT-BROADCAST-PAUSE seconds=" + args[1];
            }
            case "porter-defs":
            {
                object balance = G(T("GameBalance"), "Me");
                var lines = new StringBuilder();
                foreach (object def in List(balance, "porterStationDefs"))
                    lines.AppendLine("PORTER-DEF " + G(def, "id") + " target=" + G(def, "targetWorldZone") +
                        " items=" + string.Join(",", List(def, "items").Cast<object>().Select(i => Convert.ToString(G(i, "id")))));
                foreach (object def in List(balance, "worldZoneDefs"))
                    if (!string.IsNullOrEmpty(Convert.ToString(G(def, "porterStartPoint"))))
                        lines.AppendLine("PORTER-ZONE " + G(def, "id") + " start=" + G(def, "porterStartPoint") + " end=" + G(def, "porterEndPoint"));
                return lines.ToString();
            }
            case "porter-setup":
            {
                object porterPoint = Call(G(world, "gdPointsData"), "GetGDPointDataById", "carrier_porter_point");
                if (porterPoint == null) return "PORTER-SETUP missing carrier route point";
                Vector3 porterAt = (Vector3)G(porterPoint, "Position");
                object porterZone = Call(world, "GetWorldZoneDataById", "carrier");
                if (porterZone == null) return "PORTER-SETUP missing carrier world zone";
                object porterController = T("MainGame").GetProperty("PlayerController", Flags).GetValue(null, null);
                object porterScene = G(porterController, "CurrentGameScene");
                string porterWorld = Convert.ToString(G(player, "currentGameSceneId"));
                object sourceChest = Activator.CreateInstance(T("WgoData"), "chest_rough", porterAt + new Vector3(1f, 0f, 1f), porterWorld);
                G(sourceChest, "WorldZoneData");
                sourceChest.GetType().GetProperty("WorldZoneData", Flags).SetValue(sourceChest, porterZone, null);
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags).Invoke(null, new[] { porterScene, sourceChest });
                bool hasStone = Convert.ToBoolean(Call(G(sourceChest, "Inventory"), "AddItemToInventory", Item("1h_stone", 1), null, false));
                object porterStation = Activator.CreateInstance(T("WgoData"), "porter_station_carrier", porterAt + new Vector3(-1f, 0f, 1f), porterWorld);
                porterStation.GetType().GetProperty("WorldZoneData", Flags).SetValue(porterStation, porterZone, null);
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags).Invoke(null, new[] { porterScene, porterStation });
                Call(porterStation, "SetGameRes", "1h_stone", 1f);
                return "PORTER-SETUP chest=" + Id(sourceChest) + " station=" + Id(porterStation) + " stone=" + hasStone +
                    " chestZone=" + G(G(sourceChest, "WorldZoneData"), "id") + " stationZone=" + G(G(porterStation, "WorldZoneData"), "id") +
                    " at=" + porterAt.ToString("F1");
            }
            case "porter-zombie":
            {
                object porterStation = wgos.First(w => Id(w) == args[1]);
                object balance = G(T("GameBalance"), "Me");
                MethodInfo getBody = balance.GetType().GetMethods(Flags).First(m => m.Name == "GetData" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string)).MakeGenericMethod(T("BodyDef"));
                object bodyDef = getBody.Invoke(balance, new object[] { "body_zombie_test_5" });
                object bodyItem = bodyDef.GetType().GetMethod("GenerateItem", Type.EmptyTypes).Invoke(bodyDef, null);
                object zombies = G(T("MainGame"), "ZombieSystemData");
                Vector3 at = (Vector3)G(porterStation, "Position");
                string sceneId = Convert.ToString(G(porterStation, "WorldId"));
                MethodInfo create = zombies.GetType().GetMethod("CreateZombieDrop");
                object[] createArgs = create.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
                createArgs[0] = "zombie"; createArgs[1] = at; createArgs[2] = sceneId; createArgs[3] = bodyItem;
                create.Invoke(zombies, createArgs);
                player.GetType().GetMethod("AddOverheadItem").Invoke(player, new[] { bodyItem });
                MethodInfo asCommon = zombies.GetType().GetMethods(Flags).First(m => m.Name == "PutZombieFromStoreToGameSceneAsCommon" && m.GetParameters().Length == 5);
                object direction = Enum.ToObject(asCommon.GetParameters()[4].ParameterType, 0);
                object zombie = asCommon.Invoke(zombies, new[] { player, bodyItem, sceneId, (object)at, direction });
                MethodInfo attach = zombie.GetType().GetMethod("AttachToPorterStation", Flags);
                attach.Invoke(zombie, new[] { G(porterStation, "UniqueId"), G(zombie, "ZombieItem"), null });
                return "PORTER-ZOMBIE " + Id(zombie) + " at=" + Id(porterStation) + " zone=" + G(G(zombie, "WorldZoneData"), "id") +
                    " pos=" + ((Vector3)G(zombie, "Position")).ToString("F1");
            }
            case "porter-state":
            {
                object porter = wgos.First(w => Id(w) == args[1]);
                object source = wgos.First(w => Id(w) == args[2]);
                Func<object, int> stone = inv => inv == null ? 0 : List(G(inv, "Data"), "Inventory").Cast<object>()
                    .Where(i => Convert.ToString(G(i, "id")) == "1h_stone").Sum(i => Convert.ToInt32(G(i, "Count")));
                object destination = Call(world, "GetWorldZoneDataById", "conveyor");
                int delivered = List(destination, "MultiInventoryWgoDatas").Cast<object>().Sum(w => stone(G(w, "Inventory")));
                object bag = G(porter, "porterInventory");
                return "PORTER-STATE " + Id(porter) + " pos=" + ((Vector3)G(porter, "Position")).ToString("F1") +
                    " source=" + stone(G(source, "Inventory")) + " bag=" + stone(bag) + " target=" + delivered +
                    " staying=" + Call(porter, "GetGameResInt", "is_staying_at_porter_station") +
                    " moving=" + Call(porter, "GetGameResInt", "is_moving_to_target_world_zone");
            }
            // Research: which kinds of world object this save has, and what the stateful ones hold.
            // Shared knowledge: learn a tech this world does not know yet (free), or report one.
            case "learn":
            {
                object knowledge = G(save, "knowledgeSystem");
                var unlocked = new System.Collections.Generic.HashSet<string>(List(knowledge, "unlockedTechs").Cast<object>().Select(Convert.ToString));
                object balance = G(T("GameBalance"), "Me");
                object tech = List(balance, "techDefs").Cast<object>().First(t =>
                    !unlocked.Contains(Convert.ToString(G(t, "id"))) && Convert.ToBoolean(G(t, "isAvailableInDemo")) &&
                    List(t, "craftsAfterUnlock").Cast<object>().Any() &&
                    (args.Length < 2 || Convert.ToString(G(t, "id")) != args[1]));
                tech.GetType().GetMethod("Unlock", new[] { typeof(bool) }).Invoke(tech, new object[] { true });
                return "LEARN " + G(tech, "id") + " crafts=" + string.Join(",", List(tech, "craftsAfterUnlock").Cast<object>().Select(Convert.ToString).ToArray());
            }
            case "knows":
            {
                object knowledge = G(save, "knowledgeSystem");
                object balance = G(T("GameBalance"), "Me");
                object tech = List(balance, "techDefs").Cast<object>().First(t => Convert.ToString(G(t, "id")) == args[1]);
                var crafts = new System.Collections.Generic.HashSet<string>(List(knowledge, "unlockedCrafts").Cast<object>().Select(Convert.ToString));
                bool allCrafts = List(tech, "craftsAfterUnlock").Cast<object>().All(c => crafts.Contains(Convert.ToString(c)));
                return "KNOWS " + args[1] + " tech=" + List(knowledge, "unlockedTechs").Cast<object>().Any(t => Convert.ToString(t) == args[1]) +
                       " crafts=" + allCrafts + " techs=" + List(knowledge, "unlockedTechs").Cast<object>().Count() + " recipes=" + crafts.Count;
            }
            case "native-tech":
            {
                var tech = GameBalance.Me.techDefs.Single(definition => definition.id == args[1]);
                if (args.Length > 2 && args[2] == "buy" &&
                    tech.TechState == TechState.Available && tech.EnoughResources)
                    tech.Unlock(free: false);

                return $"TECH {tech.id} state={tech.TechState} affordable={tech.EnoughResources} " +
                    $"red={G(tech, "redSpheresPrice")} green={G(tech, "greenSpheresPrice")} blue={G(tech, "blueSpheresPrice")} " +
                    "parents=" + string.Join(",", tech.parents) + " builds=" + string.Join(",", tech.buildingsAfterUnlock);
            }
            // Per-player talents: a fingerprint of every branch's progress, and a way to change one.
            case "talents":
            {
                var branches = List(G(save, "talentSystemData"), "talentData").Cast<object>().ToArray();
                return "TALENTS " + string.Join(";", branches.Select(b => G(b, "id") + ":" + G(b, "curExp") + "/" + G(b, "curTalentLevel") + "/" + G(b, "curTalentValue")).ToArray());
            }
            case "talent-exp":
            {
                object branch = List(G(save, "talentSystemData"), "talentData").Cast<object>().First();
                branch.GetType().GetField("curExp").SetValue(branch, int.Parse(args[1]));
                return "TALENT-EXP " + G(branch, "id") + "=" + G(branch, "curExp");
            }
            // Research: every value in the player's resource store (personal and world values share it).
            case "res-all":
            {
                object allRes = player.GetType().GetField("res", Flags).GetValue(player);
                var atoms = List(allRes, "List").Cast<object>().ToArray();
                return "RES-ALL " + string.Join(";", atoms.Select(a => string.Join(",", a.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Select(f => Convert.ToString(f.GetValue(a))).ToArray())).OrderBy(x => x).ToArray());
            }
            // Divergence audit: a line per scene for its objects, its drops, and every filled container.
            case "audit":
            {
                var lines = new StringBuilder();
                object env = G(save, "environmentData");
                lines.AppendLine("AUDIT-CLOCK day=" + G(env, "CurrentDayNumber"));
                foreach (object scene in scenes)
                {
                    var sceneWgos = List(scene, "wgoDataList").Cast<object>().ToArray();
                    var types = sceneWgos.GroupBy(w => Convert.ToString(G(w, "id"))).OrderBy(g => g.Key).Select(g => g.Key + "x" + g.Count());
                    lines.AppendLine("AUDIT-OBJECTS " + G(scene, "id") + " n=" + sceneWgos.Length + " " + string.Join(",", types.ToArray()));
                    var sceneDrops = List(scene, "droppedItems").Cast<object>().Select(d => { object item = G(d, "Item") ?? G(d, "item"); return item == null ? "?" : G(item, "id") + "x" + G(item, "Count"); }).OrderBy(x => x);
                    lines.AppendLine("AUDIT-DROPS " + G(scene, "id") + " " + string.Join(",", sceneDrops.ToArray()));
                    foreach (object w in sceneWgos)
                    {
                        object auditInv = G(w, "Inventory");
                        if (auditInv == null) continue;
                        var held = List(G(auditInv, "Data"), "Inventory").Cast<object>().ToArray();
                        if (held.Length > 0) lines.AppendLine("AUDIT-CONTAINER " + Id(w) + " " + G(w, "id") + " " + string.Join(";", held.Select(i => Describe(i, 1)).ToArray()));
                    }
                }
                return lines.ToString();
            }
            // Build sync: place a buildable object next to this player, or remove one, through the
            // mod's capture path around the game's own scene add and removal.
            case "build-place":
            {
                object balance = G(T("GameBalance"), "Me");
                var buildable = ((System.Collections.IDictionary)G(balance, "buildableWgos")).Keys.Cast<object>().Select(Convert.ToString).ToArray();
                string type = buildable.FirstOrDefault(k => k == args[1]) ?? buildable.First(k => k.Contains("chest"));
                object controller = T("MainGame").GetProperty("PlayerController", Flags).GetValue(null, null);
                object gameScene = G(controller, "CurrentGameScene");
                Vector3 at = (Vector3)G(G(player, "position"), "Value") + new Vector3(2f, 0f, 2f);
                object data = Activator.CreateInstance(T("WgoData"), type, at, Convert.ToString(G(player, "currentGameSceneId")));
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlace", Flags).Invoke(null, new[] { gameScene, data });
                return "BUILD-PLACE " + type + " " + Id(data);
            }
            case "build-place-native":
            {
                var definition = GameBalance.Me.buildingDefs.First(def => def.wgoId == args[1]);
                var build = BuildData.GetDataForBuild(definition);
                var manager = LazyBearTechnology.LazySingleton<BuildManager>.Instance;
                var input = (BuildPointer)G(manager.BuildController, "buildPointer");
                var field = typeof(BuildPointer).GetField("pointerObject", Flags);
                object previous = field.GetValue(input);
                var scene = MainGame.PlayerController.CurrentGameScene;
                var fixture = new GameObject("Private test placement");
                try
                {
                    var pointer = fixture.AddComponent<WgoBuildPointer>();
                    pointer.Init(build, "");
                    var position = MainGame.PlayerController.transform.position + new Vector3(2, 0, 2);
                    string previewId = string.IsNullOrEmpty(definition.customWgoPlacePreview) ? build.WgoId : definition.customWgoPlacePreview;
                    var previewData = new WgoData(previewId, position, scene.Id, string.Empty, isTempObject: true);
                    var preview = Wgo.Spawn(previewData, scene.transform, registerInChunkManagerIfStatic: true,
                        ignoreChunkRegistration: true, applyDefaultWgoPartState: true);
                    preview.UpdateChunkVisibility(isVisible: true);
                    pointer.SetTarget(preview, scene, definition, ignoreBuildCost: true);
                    typeof(BuildPointerObject).GetField("shownAsActive", Flags).SetValue(pointer, true);
                    field.SetValue(input, pointer);
                    return "BUILD-NATIVE " + build.WgoId + " placed=" + input.TryBuildActionInput();
                }
                finally
                {
                    field.SetValue(input, previous);
                    UnityEngine.Object.Destroy(fixture);
                }
            }
            case "build-place-fight":
            {
                // A fight building (e.g. barricade_1_fight) next to the player, as the pre-fight places it.
                object controller = T("MainGame").GetProperty("PlayerController", Flags).GetValue(null, null);
                object gameScene = G(controller, "CurrentGameScene");
                Vector3 at = (Vector3)G(G(player, "position"), "Value") + new Vector3(-2f, 0f, 2f);
                object data = Activator.CreateInstance(T("WgoData"), args[1], at, Convert.ToString(G(player, "currentGameSceneId")));
                T("GK2Coop.CoopBuildSync").GetMethod("TestPlaceFight", Flags).Invoke(null, new[] { gameScene, data });
                return "BUILD-PLACE-FIGHT " + args[1] + " " + Id(data);
            }
            case "military-base":
            {
                object militaryBase = G(save, "militaryBaseData");
                return "MILITARY-BASE base=" + List(militaryBase, "baseBuildings").Cast<object>().Count() + " fight=" + List(militaryBase, "fightBuildings").Cast<object>().Count();
            }
            case "mercenary-contract":
            {
                var militaryBase = MainGame.Instance.GameSave.militaryBaseData;
                return "MERCENARIES paid=" + militaryBase.IsMercenaryPayed + " contract=" + militaryBase.PaidPaymentId +
                    " moneyOffer=" + militaryBase.MercenariesPaymentId + " itemOffer=" + militaryBase.ItemPaymentId;
            }
            case "military-base-buildings":
                return "MILITARY-BUILDINGS " + string.Join(";", MainGame.Instance.GameSave.militaryBaseData.baseBuildings
                    .OrderBy(id => id.Id).Select(id => id.Id + ":" + (MainGame.WorldData.GetWgoData(id)?.id ?? "missing")));
            case "build-remove":
            {
                object data = wgos.First(w => Id(w) == args[1]);
                T("GK2Coop.CoopBuildSync").GetMethod("TestRemove", Flags).Invoke(null, new[] { data });
                return "BUILD-REMOVE " + args[1];
            }
            case "build-remove-native":
            {
                var pointer = G(BuildController.Instance, "buildPointer") as BuildPointer;
                var removal = pointer?.PointerObject as RemovePointer;
                var id = SGuid.Parse(args[1]);
                var selected = GameScene.GetWgoViewGlobal(id);
                if (removal == null || selected == null) return "BUILD-REMOVE unavailable";
                typeof(BuildObjectSelectionPointer).GetField("currentSelection", Flags).SetValue(removal, selected);
                Call(removal, "OnSelectionChanged", selected);
                return "BUILD-REMOVE removed=" + pointer.TryBuildActionInput() +
                    " exists=" + (MainGame.WorldData.GetWgoData(id) != null);
            }
            case "has":
                return "HAS " + args[1] + " " + wgos.Any(w => Id(w) == args[1]);
            // Zombies: raise one from a test body next to this player (the game's own creation and
            // placement), and list the zombies each machine has in its world.
            case "zombie-make":
            {
                object balance = G(T("GameBalance"), "Me");
                MethodInfo getData = balance.GetType().GetMethods(Flags).First(m => m.Name == "GetData" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string)).MakeGenericMethod(T("BodyDef"));
                object body = getData.Invoke(balance, new object[] { args.Length > 1 ? args[1] : "body_zombie_test_5" });
                var bodyItem = (Item)body.GetType().GetMethod("GenerateItem", Type.EmptyTypes).Invoke(body, null);
                if (args.Length > 2 && args[2] == "red-eight")
                {
                    var parts = GameBalance.Me.itemDefs.Where(definition => definition.redSkulls > 0 &&
                        new[] { ItemType.Brain, ItemType.Heart, ItemType.Guts, ItemType.Skin, ItemType.Bones, ItemType.Skull }
                            .Contains(definition.type));
                    foreach (var part in parts.GroupBy(definition => definition.type)
                        .Select(group => group.OrderByDescending(definition => definition.redSkulls).First()))
                    {
                        bodyItem.Inventory.RemoveAll(item => item.Definition.type == part.type);
                        bodyItem.Inventory.Add(new Item(part.id, 1));
                    }
                }
                object zombies = G(T("MainGame"), "ZombieSystemData");
                string zombieScene = Convert.ToString(G(player, "currentGameSceneId"));
                Vector3 near = (Vector3)G(G(player, "position"), "Value") + new Vector3(1.5f, 0f, 1.5f);
                MethodInfo create = zombies.GetType().GetMethod("CreateZombieDrop");
                object[] createArgs = create.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
                createArgs[0] = "zombie"; createArgs[1] = near; createArgs[2] = zombieScene; createArgs[3] = bodyItem;
                object zombie = create.Invoke(zombies, createArgs);
                if (args.Length > 4 && args[2] == "fighter" && zombie is ZombieWgoData fighter)
                {
                    var inventory = new Inventory(fighter.ZombieItem);
                    var weapon = new Item(args[3], 1);
                    var armor = new Item(args[4], 1);
                    if (!inventory.TryAddItemToInventory(weapon, out var addedWeapons, null, ignoreAllBags: true) ||
                        !inventory.TryAddItemToInventory(armor, out var addedArmor, null, ignoreAllBags: true) ||
                        addedWeapons.Count != 1 || addedArmor.Count != 1)
                        return "ZOMBIE-MAKE sample combat equipment unavailable";
                    fighter.EquipItemToMatchingSlot(addedWeapons[0]);
                    fighter.equippedArmor.SetGuid(addedArmor[0].UniqueId);
                }
                MethodInfo place = zombies.GetType().GetMethods(Flags).First(m => m.Name == "PutZombieFromStoreToGameScene" && m.GetParameters().Length == 4);
                place.Invoke(zombies, new object[] { G(zombie, "UniqueId"), zombieScene, near, Enum.ToObject(place.GetParameters()[3].ParameterType, 0) });
                return "ZOMBIE-MAKE " + Id(zombie) + " " + G(zombie, "Name") +
                    " redSkulls=" + bodyItem.Inventory.Sum(item => item.Definition.redSkulls * item.Count);
            }
            case "zombie-pickup":
            {
                object zombies = G(T("MainGame"), "ZombieSystemData");
                object zombie = wgos.First(w => Id(w) == args[1]);
                zombies.GetType().GetMethod("PutZombieFromGameSceneToStoreForPlayer").Invoke(zombies, new[] { player, zombie });
                return "ZOMBIE-PICKUP " + args[1];
            }
            case "zombie-motion":
            {
                var zombie = MainGame.ZombieSystemData.GetZombie(SGuid.Parse(args[1]));
                if (zombie == null) return "ZOMBIE-MOTION missing";
                if (args.Length > 2 && args[2] == "walk")
                {
                    var startPath = typeof(MovementComponent).GetMethods().Single(method => method.Name == "StartPath" &&
                        method.GetParameters().Length == 9 && method.GetParameters()[1].ParameterType == typeof(string));
                    var result = startPath.Invoke(zombie.MovementComponent, new object[] {
                        zombie.Position + new Vector3(-5f, 0f, -2f), zombie.WorldId, zombie.WorldId, MovementType.Direct,
                        0.9f, string.Empty, null, null, MovementComponent.DestinationType.Position });
                    return "ZOMBIE-PATH " + result;
                }
                if (args.Length > 2)
                    zombie.SetCustomAnimationState((AnimationState)Enum.Parse(typeof(AnimationState), args[2]));
                var zombieView = GameScene.GetWgoViewGlobal(zombie.UniqueId);
                var animation = zombieView?.MainWgoPart?.AnimationComponent;
                if (!animation || !animation.Animator) return "ZOMBIE-MOTION no visible animator";
                var animator = animation.Animator;
                var clip = string.Join("+", animator.GetCurrentAnimatorClipInfo(0).Select(state => state.clip.name));
                float pace = animator.GetFloat("walk_speed");
                return FormattableString.Invariant($"ZOMBIE-MOTION state={animation.GetState()} clip={clip} moving={zombie.MovementComponent.IsMoving} direction={animation.GetDirection():F2} pace={pace:F2} x={zombie.Position.x:F2} z={zombie.Position.z:F2}");
            }
            // What CraftInteractionHandler does when a player brings a zombie to a station: raise a
            // zombie, carry it, put it down at the station's worker dock point as a common worker,
            // attach it there.
            case "zombie-work":
            {
                object balance = G(T("GameBalance"), "Me");
                MethodInfo getBody = balance.GetType().GetMethods(Flags).First(m => m.Name == "GetData" && m.IsGenericMethodDefinition && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(string)).MakeGenericMethod(T("BodyDef"));
                object bodyItem = getBody.Invoke(balance, new object[] { "body_zombie_test_5" }).GetType().GetMethod("GenerateItem", Type.EmptyTypes).Invoke(getBody.Invoke(balance, new object[] { "body_zombie_test_5" }), null);
                object zombies = G(T("MainGame"), "ZombieSystemData");
                string zombieScene = Convert.ToString(G(player, "currentGameSceneId"));
                Vector3 here = (Vector3)G(G(player, "position"), "Value");
                MethodInfo create = zombies.GetType().GetMethod("CreateZombieDrop");
                object[] createArgs = create.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
                createArgs[0] = "zombie"; createArgs[1] = here; createArgs[2] = zombieScene; createArgs[3] = bodyItem;
                object storedZombie = create.Invoke(zombies, createArgs);
                object station = wgos.First(w => Id(w) == args[1]);
                object stationDef = G(station, "Definition");
                string talentId = Convert.ToString(G(stationDef, "talent"));
                object talent = storedZombie.GetType().GetMethod("GetTalentBranch").Invoke(storedZombie, new object[] { talentId });
                if (talent == null) throw new InvalidOperationException("Test zombie has no talent branch " + talentId);
                int testSkill = args.Length > 3 ? int.Parse(args[3]) : 20;
                talent.GetType().GetField("curTalentValue", Flags).SetValue(talent, testSkill);
                object craftDef = args.Length > 2 ? T("GameBalance").GetMethod("GetCraftDefBase", Flags, null, new[] { typeof(string) }, null).Invoke(null, new object[] { args[2] }) : null;
                object toolType = craftDef == null ? null : G(craftDef, "customItemTypeAction");
                if (toolType == null || Convert.ToString(toolType) == "None") toolType = G(G(stationDef, "toolAction"), "actionableTool");
                string equipped = "none";
                if (Convert.ToString(toolType) != "None" && Convert.ToString(toolType) != "Hand")
                {
                    object toolDef = List(balance, "itemDefs").Cast<object>().First(d => Equals(G(d, "type"), toolType));
                    equipped = Convert.ToString(G(toolDef, "id"));
                    object toolItem = Item(equipped, 1);
                    ((IList)G(bodyItem, "Inventory")).Add(toolItem);
                    Call(G(storedZombie, "equippedHand"), "SetGuid", G(toolItem, "UniqueId"));
                }
                player.GetType().GetMethod("AddOverheadItem").Invoke(player, new[] { bodyItem });
                object stationView = T("GameScene").GetMethod("GetWgoViewGlobal", BindingFlags.Public | BindingFlags.Static).Invoke(null, new[] { G(station, "UniqueId") });
                if (stationView == null) return "ZOMBIE-WORK no view for " + args[1];
                if (G(stationView, "DockPoints") == null) return "ZOMBIE-WORK station view has no loaded dock points for " + args[1];
                object dock = stationView.GetType().GetMethod("TryGetDockPointForWorker").Invoke(stationView, new object[] { true, here });
                if (dock == null) return "ZOMBIE-WORK no dock point on " + args[1];
                Vector3 dockAt = ((Component)dock).transform.position;
                object dockDirection = G(dock, "Direction");
                MethodInfo asCommon = zombies.GetType().GetMethods(Flags).First(m => m.Name == "PutZombieFromStoreToGameSceneAsCommon" && m.GetParameters().Length == 5);
                object zombie = asCommon.Invoke(zombies, new[] { player, bodyItem, zombieScene, dockAt, dockDirection });
                object dockData = stationView.GetType().GetMethod("GetDockPointData").Invoke(stationView, new[] { dock });
                MethodInfo attach = zombie.GetType().GetMethods(Flags).First(m => m.Name == "AttachToCraftWgoData" && m.GetParameters().Length == 3);
                attach.Invoke(zombie, new[] { G(station, "UniqueId"), G(zombie, "ZombieItem"), dockData });
                return "ZOMBIE-WORK " + Id(zombie) + " at " + G(station, "id") + " dock=" + dockAt.ToString("F1") + " type=" + G(zombie, "ZombieType") + " skill=" + testSkill + " tool=" + equipped;
            }
            case "zombie-assign":
            {
                object zombie = wgos.First(w => Id(w) == args[1]);
                object station = wgos.First(w => Id(w) == args[2]);
                MethodInfo attach = zombie.GetType().GetMethods(Flags).First(m => m.Name == "AttachToCraftWgoData" && m.GetParameters().Length == 3);
                attach.Invoke(zombie, new[] { G(station, "UniqueId"), G(zombie, "ZombieItem"), null });
                return "ZOMBIE-ASSIGN " + args[1] + " to " + G(station, "id") + " type=" + G(zombie, "ZombieType");
            }
            case "zombie-porter":
            {
                var station = (WgoData)wgos.First(w => Convert.ToString(G(w, "id")) == args[1]);
                var zombie = MainGame.ZombieSystemData.GetZombie(SGuid.Parse(args[2]));
                zombie.AttachToPorterStation(station.UniqueId, zombie.ZombieItem);
                return $"ZOMBIE-PORTER {station.id} worker={ReferenceEquals(station.Worker, zombie)} id={zombie.UniqueId.Id}";
            }
            case "zombie-diagnostics":
            {
                object zombie = wgos.First(w => Id(w) == args[1]);
                object station = wgos.First(w => Id(w) == args[2]);
                object craft = G(station, "CraftComponent");
                object current = G(craft, "CurrentCraftElement");
                object def = G(current, "Def");
                return "ZOMBIE-DIAG worker=" + (G(station, "Worker") == null ? "none" : G(G(station, "Worker"), "UniqueId")) +
                    " current=" + (current == null ? "none" : G(current, "CraftId")) +
                    " skill=" + (current == null ? "n/a" : Convert.ToString(Call(zombie, "CrafterIsEnoughMastery", station))) +
                    " tool=" + (def == null ? "n/a" : Convert.ToString(Call(zombie, "CrafterCanUseTool", station, def))) +
                    " order=" + (G(zombie, "CrafterCurrentOrder") == null ? "none" : G(zombie, "CrafterCurrentOrder").GetType().Name) +
                    " activity=" + (G(zombie, "ZombieCraftActivity") == null ? "none" : "yes") +
                    " wood=" + List(G(G(zombie, "WorkerInventory"), "Data"), "Inventory").Cast<object>().Where(i => Convert.ToString(G(i, "id")) == "wood").Sum(i => Convert.ToInt32(G(i, "Count"))) +
                    " wood1=" + List(G(G(zombie, "WorkerInventory"), "Data"), "Inventory").Cast<object>().Where(i => Convert.ToString(G(i, "id")) == "wood1").Sum(i => Convert.ToInt32(G(i, "Count"))) +
                    " status=" + G(craft, "Status");
            }
            case "zombie-stock":
            {
                object station = wgos.First(w => Id(w) == args[1]);
                object inventory = G(station, "CraftableObjectCraftInventory");
                bool stocked = Convert.ToBoolean(Call(inventory, "AddItemToInventory", Item(args[2], int.Parse(args[3])), null, false));
                return "ZOMBIE-STOCK " + args[2] + "x" + args[3] + " added=" + stocked;
            }
            case "zombies":
            {
                object zombies = G(T("MainGame"), "ZombieSystemData");
                var lines = new StringBuilder("ZOMBIES onScene=" + List(zombies, "zombieOnSceneWgoIds").Cast<object>().Count() + " stored=" + List(zombies, "zombieDrops").Cast<object>().Count() + Environment.NewLine);
                foreach (object w in wgos.Where(w => w.GetType().Name == "ZombieWgoData"))
                    lines.AppendLine("ZOMBIE " + Id(w) + " pos=" + ((Vector3)G(w, "Position")).ToString("F1") + " type=" + G(w, "ZombieType") + " name=" + G(w, "Name") + " at=" + (G(w, "AttachedWgoData") is object attachedTo ? Id(attachedTo) : "-"));
                return lines.ToString();
            }
            // Save hygiene: save the (disposable test) slot the way the game does after sleeping,
            // then read the written file back and count the network player records in it.
            case "save-now":
            {
                object slotData = G(game, "SaveSlotData");
                string slotName = Convert.ToString(G(slotData, "slotName"));
                string isolatedFolder = Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"));
                if (string.IsNullOrEmpty(isolatedFolder)) return "SAVE-NOW refused: isolated save folder required";
                MethodInfo saveMethod = T("SaveSystem").GetMethods(BindingFlags.Public | BindingFlags.Static).First(m => m.Name == "Save" && m.GetParameters().Length >= 2);
                object[] saveArgs = saveMethod.GetParameters().Select(pi => pi.HasDefaultValue ? pi.DefaultValue : null).ToArray();
                saveArgs[0] = slotData; saveArgs[1] = save;
                saveMethod.Invoke(null, saveArgs);
                return "SAVE-NOW " + slotName + " live host=" + (G(save, "hostPlayer") != null) + " liveClients=" + List(save, "clientPlayers").Cast<object>().Count();
            }
            case "save-host-menu-action":
            {
                var bootstrap = T("GK2Coop.CoopSaveBootstrap");
                if (string.IsNullOrEmpty(Convert.ToString(G(bootstrap, "TestSaveFolder"))))
                    return "HOST-SAVE refused: isolated save folder required";
                bool quit = args.Length > 1 && args[1] == "quit";
                var result = bootstrap.GetMethod("SaveHostWorld", Flags).Invoke(null, new object[] { quit });
                return $"HOST-SAVE saved={result} quit={quit}";
            }
            case "save-inspect":
            {
                object slotData = G(game, "SaveSlotData");
                string slotName = Convert.ToString(G(slotData, "slotName"));
                string folder = Convert.ToString(T("SaveSystem").GetProperty("SaveFolder", BindingFlags.Public | BindingFlags.Static).GetValue(null, null));
                byte[] bytes = File.ReadAllBytes(Path.Combine(folder, slotName + ".dat"));
                object serializer = T("SaveSystem").GetProperty("OdinBinaryFileSerializer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null, null);
                MethodInfo deserialize = serializer.GetType().GetMethods(BindingFlags.Public | BindingFlags.Instance).First(m => m.Name == "Deserialize" && m.IsGenericMethodDefinition).MakeGenericMethod(T("GameSave"));
                object saved = deserialize.Invoke(serializer, new object[] { bytes });
                return "SAVE-INSPECT " + slotName + " bytes=" + bytes.Length + " host=" + (G(saved, "hostPlayer") != null) + " clients=" + List(saved, "clientPlayers").Cast<object>().Count();
            }
            // Fighting levels: list their stages, or set one the way a fight's progress does.
            case "fight-levels":
            {
                var lines = new StringBuilder();
                foreach (object scene in scenes)
                    foreach (object level in List(scene, "fightingLevels"))
                        lines.AppendLine("FIGHT-LEVEL " + G(level, "id") + " stage=" + G(level, "CurStageId") + " scene=" + G(scene, "id"));
                return lines.ToString();
            }
            // A fight, for watching it: where the levels are, start one, what is fighting, stop it.
            case "fight-where":
            {
                var lines = new StringBuilder();
                foreach (Component level in FindAll(T("FightingLevel")).Cast<Component>().Where(c => c.gameObject.scene.IsValid()))
                    lines.AppendLine("FIGHT-WHERE " + G(level, "id") + " at=" + level.transform.position.ToString("F1") + " active=" + level.gameObject.activeInHierarchy);
                return lines.Length == 0 ? "FIGHT-WHERE none" : lines.ToString();
            }
            case "wgo-positions":
            {
                // Where each object of one kind is shown (its view), by id: "uid@x,z;...".
                MethodInfo viewOf = T("GameScene").GetMethod("GetWgoViewGlobal", new[] { T("SGuid") });
                var found = wgos.Where(w => Convert.ToString(G(w, "id")) == args[1]).Select(w =>
                {
                    var view = viewOf.Invoke(null, new[] { G(w, "UniqueId") }) as Component;
                    Vector3 at = view != null ? view.transform.position : (Vector3)G(w, "Position");
                    return Id(w) + "@" + at.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "," + at.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                }).ToArray();
                return "WGO-POSITIONS " + args[1] + " n=" + found.Length + " " + string.Join(";", found);
            }
            case "wgo-anims":
            {
                // How the objects of one kind are animated and which way they face: "states=Walk:12,Idle:3 facings=E:10,W:5".
                MethodInfo viewOf = T("GameScene").GetMethod("GetWgoViewGlobal", new[] { T("SGuid") });
                var states = new System.Collections.Generic.Dictionary<string, int>();
                var facings = new System.Collections.Generic.Dictionary<string, int>();
                foreach (object w in wgos.Where(w => Convert.ToString(G(w, "id")) == args[1]))
                {
                    var animView = viewOf.Invoke(null, new[] { G(w, "UniqueId") }) as Component;
                    object animation = G(G(animView, "MainWgoPart"), "AnimationComponent");
                    string state = animView == null ? "noview" : animation == null ? (G(animView, "MainWgoPart") == null ? "nopart" : "noanim") : Convert.ToString(animation.GetType().GetMethod("GetState", Type.EmptyTypes).Invoke(animation, null));
                    states[state] = (states.TryGetValue(state, out int n) ? n : 0) + 1;
                    Vector2 d = G(G(w, "direction"), "Value") is Vector2 v ? v : Vector2.zero;
                    string facing = d.sqrMagnitude < 0.0001f ? "none" : (Mathf.Abs(d.x) >= Mathf.Abs(d.y) ? (d.x > 0 ? "E" : "W") : (d.y > 0 ? "N" : "S"));
                    facings[facing] = (facings.TryGetValue(facing, out int m) ? m : 0) + 1;
                }
                return "WGO-ANIMS " + args[1] + " states=" + string.Join(",", states.Select(k => k.Key + ":" + k.Value)) + " facings=" + string.Join(",", facings.Select(k => k.Key + ":" + k.Value));
            }
            case "fight-start":
            {
                object controller = FightController();
                controller.GetType().GetMethod("Play", new[] { typeof(string) }).Invoke(controller, new object[] { args[1] });
                return "FIGHT-START " + args[1] + " state=" + G(controller, "CurrentFightState");
            }
            case "fight-stop":
            {
                object controller = FightController();
                if (args.Length > 1 && args[1] == "hard") controller.GetType().GetMethod("Stop").Invoke(controller, new object[] { false, false });
                else controller.GetType().GetMethod("FinishAsLost").Invoke(controller, null);
                return "FIGHT-STOP state=" + G(controller, "CurrentFightState");
            }
            case "fight-result":
            {
                var controller = (FightingGameController)FightController();
                if (controller.CurrentFightState != FightState.ActiveFight)
                    throw new InvalidOperationException("A battle must be active before recording a result.");
                if (args[1] == "won")
                    controller.FinishAsWon();
                else if (args[1] == "lost")
                    controller.FinishAsLost();
                else
                    throw new InvalidOperationException("Use won or lost for the requested battle result.");
                return "FIGHT-RESULT " + args[1] + " level=" + controller.CurrentLevelId;
            }
            case "fight-state":
            {
                object controller = FightController();
                var agents = FindAll(T("FightingAgent")).Cast<Component>().Where(c => c.gameObject.scene.IsValid() && c.gameObject.activeInHierarchy).ToArray();
                var named = agents.Select(c => Convert.ToString(G(G(G(c, "Wgo"), "Data"), "id")) + "@" + c.transform.position.ToString("F1")).Take(8).ToArray();
                object data = null;
                try { data = G(controller, "CurrentLevelId"); } catch { }
                return "FIGHT-STATE state=" + G(controller, "CurrentFightState") + " level=" + data + " agents=" + agents.Length + " " + string.Join(" ", named);
            }
            case "fight-rewards":
            {
                var fight = GameBalance.Me.GetData<FightDef>(args[1]);
                return "FIGHT REWARDS " + string.Join(";", fight.rewards.Select(reward => reward.id + "=" + reward.GetCount()));
            }
            case "combat-wave-state":
            {
                var waves = (FightingLevelPresetProcessor)G(FightController(), "presetProcessor");
                return $"WAVES running={waves.IsPlaying} progress={waves.CurrentProgress:F2}/{waves.TotalDuration:F2}" +
                    $" spawned={waves.SpawnedEnemiesCountByLine.Values.Sum()}";
            }
            case "body-to":
            {
                object body = MainGameBody();
                var local = body as MonoBehaviour;
                float bodyY = args.Length > 3 ? float.Parse(args[3], System.Globalization.CultureInfo.InvariantCulture) : local.transform.position.y;
                Vector3 bodyTarget = new Vector3(float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), bodyY, float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture));
                object rb = local.GetComponent(Type.GetType("UnityEngine.Rigidbody, UnityEngine.PhysicsModule"));
                if (rb != null) rb.GetType().GetProperty("position").SetValue(rb, bodyTarget, null);
                local.transform.position = bodyTarget;
                return "BODY-TO " + bodyTarget.ToString("F1");
            }
            case "fight-stage":
            {
                object level = scenes.SelectMany(sc => List(sc, "fightingLevels").Cast<object>()).First(l => Convert.ToString(G(l, "id")) == args[1]);
                level.GetType().GetProperty("CurStageId").SetValue(level, int.Parse(args[2]), null);
                return "FIGHT-STAGE " + args[1] + " stage=" + G(level, "CurStageId");
            }
            // The host's copy of a player's bag (the record the host decides pickups with): its size
            // and items, to set beside that player's own "pinv".
            case "record-bag":
            {
                object record = args[1] == "0" ? G(save, "hostPlayer") : List(save, "clientPlayers").Cast<object>().FirstOrDefault(c => Convert.ToString(G(c, "clientId")) == args[1]);
                if (record == null) return "RECORD-BAG none for " + args[1];
                object bag = G(G(G(record, "playerData"), "inventory"), "Data");
                var stacks = List(bag, "Inventory").Cast<object>().Select(i => G(i, "id") + "x" + G(i, "Count")).OrderBy(x => x).ToArray();
                return "RECORD-BAG " + args[1] + " size=" + G(bag, "InventorySize") + " stacks=" + stacks.Length + " " + string.Join(",", stacks);
            }
            case "pinv":
            {
                var lines = new StringBuilder();
                foreach (string field in new[] { "inventory", "toolBeltInventory" })
                    foreach (object held in List(G(G(player, field), "Data"), "Inventory"))
                        lines.AppendLine("PINV " + field + " " + Describe(held, 1));
                return lines.ToString();
            }
            // Scene checks: go somewhere through the game's own teleport, and count how much of
            // each remote body is drawn.
            case "teleport-wgo":
            {
                object destination = args[1].StartsWith("scene:")
                    ? List(scenes.First(sc => Convert.ToString(G(sc, "id")) == args[1].Substring(6)), "wgoDataList").Cast<object>().First()
                    : wgos.First(w => Id(w) == args[1] || Convert.ToString(G(w, "id")) == args[1] || Convert.ToString(G(w, "customTag")) == args[1]);
                object data = Activator.CreateInstance(T("WgoTeleportData"), Convert.ToString(G(destination, "id")), "outdoor", "", false, null, true, 0.3f);
                object ok = T("PlayerController").GetMethod("Teleport", BindingFlags.Public | BindingFlags.Static).Invoke(null, new[] { data });
                return "TELEPORT to " + G(destination, "id") + " " + Id(destination) + " started=" + ok + " from=" + G(player, "currentGameSceneId");
            }
            case "teleport-milestone":
            {
                var milestone = MainGame.WorldData.GetWgoData(args[1]);
                var destination = milestone?.GetGDPointData("milestone_teleport_point");
                if (destination == null) throw new InvalidOperationException("Missing map milestone destination for " + args[1]);
                bool started = PlayerController.Teleport(new GDPointTeleportData(destination));
                return "MILESTONE " + args[1] + " started=" + started;
            }
            case "remote-drawn":
            {
                var lines = new StringBuilder("REMOTE-DRAWN scene=" + G(player, "currentGameSceneId"));
                foreach (Component body in FindAll(T("PlayerPhysicalBody")).Cast<Component>().Where(b => b.gameObject.scene.IsValid()))
                {
                    if (ReferenceEquals(G(body, "playerData"), player)) continue;
                    var renderers = body.GetComponentsInChildren<Renderer>(true);
                    object[] resolveArgs = { G(body, "playerData"), 0UL };
                    bool resolved = (bool)T("GK2Coop.CoopHud").GetMethod("TryResolveClientId", Flags).Invoke(null, resolveArgs);
                    lines.Append(" body=" + renderers.Count(r => r.enabled && !r.forceRenderingOff) + "/" + renderers.Length +
                                 "[client=" + (resolved ? Convert.ToString(resolveArgs[1]) : "?") + "]");
                }
                return lines.ToString();
            }
            case "scenes":
            {
                var lines = new StringBuilder("SCENES player=" + G(player, "currentGameSceneId") + Environment.NewLine);
                foreach (object scene in scenes)
                    lines.AppendLine("SCENE " + G(scene, "id") + " offset=" + G(scene, "offset") + " wgos=" + List(scene, "wgoDataList").Cast<object>().Count());
                return lines.ToString();
            }
            case "kinds":
            {
                var lines = new StringBuilder();
                foreach (var group in wgos.GroupBy(w => Convert.ToString(G(G(w, "Definition"), "interactionType"))).OrderBy(g => g.Key))
                {
                    var filled = group.Where(w => G(w, "Inventory") != null && List(G(G(w, "Inventory"), "Data"), "Inventory").Cast<object>().Any()).ToArray();
                    lines.AppendLine("KIND " + group.Key + " count=" + group.Count() + " withItems=" + filled.Length +
                        " examples=" + string.Join(",", group.Select(w => Convert.ToString(G(w, "id"))).Distinct().Take(6).ToArray()) +
                        (filled.Length == 0 ? "" : " filled=" + string.Join(",", filled.Take(3).Select(w => Id(w) + ":" + G(w, "id")).ToArray())));
                }
                return lines.ToString();
            }
            case "inv":
            {
                object wgo = wgos.First(w => Id(w) == args[1]);
                var lines = new StringBuilder("INV " + args[1] + " " + G(wgo, "id") + Environment.NewLine);
                foreach (object invItem in List(G(G(wgo, "Inventory"), "Data"), "Inventory"))
                    lines.AppendLine("  " + Describe(invItem, 1));
                return lines.ToString();
            }
            // Rich containers: take one item (with whatever it carries) out of a container into the
            // player's inventory, or take one item out of an item nested in it (an organ from a body).
            case "inv-take":
            {
                object wgo = wgos.First(w => Id(w) == args[1]);
                object container = G(wgo, "Inventory");
                object taken = List(G(container, "Data"), "Inventory").Cast<object>().First(i => Convert.ToString(G(i, "id")) == args[2]);
                string takenText = Describe(taken, 1);
                RemoveById(container, args[2], 1);
                Call(G(player, "inventory"), "AddItemToInventory", taken, null, false);
                return "INV-TAKE " + takenText;
            }
            case "inv-nested-take":
            {
                object wgo = wgos.First(w => Id(w) == args[1]);
                object container = G(wgo, "Inventory");
                object holder = List(G(container, "Data"), "Inventory").Cast<object>()
                    .First(i => G(i, "inventory") is System.Collections.ICollection c && c.Count > 0);
                object inner = Activator.CreateInstance(T("Inventory"), holder);
                object child = List(G(inner, "Data"), "Inventory").Cast<object>().First();
                string childId = Convert.ToString(G(child, "id"));
                RemoveById(inner, childId, 1);
                return "INV-NESTED-TAKE " + childId + " from " + G(holder, "id") + " now " + Describe(holder, 1);
            }
            case "craft-needs":
            {
                // Recipes a station offers, with their ingredients, so a test can pick one it can supply.
                object wgo = wgos.First(w => Id(w) == args[1]);
                var lines = new StringBuilder();
                foreach (object def in List(G(wgo, "CraftComponent"), "AvailableCrafts").Cast<object>().Take(60))
                {
                    var needs = List(def, "needItems").Cast<object>().Select(n =>
                        G(n, "id") + ":" + Convert.ToInt32(Call(G(n, "count"), "EvaluateFloat")) + ":" + G(n, "groupType"));
                    lines.AppendLine("RECIPE " + G(def, "id") + " auto=" + G(def, "isAuto") + " replace=" + (G(def, "replaceWgoId") ?? "") + " needs=" + string.Join(",", needs.ToArray()));
                }
                return lines.ToString();
            }
            case "craft-tools":
            {
                // As craft-needs, with the tool each recipe is worked with (PlayerController.HasToolForWork).
                object wgo = wgos.First(w => Id(w) == args[1]);
                object stationTool = G(G(G(wgo, "Definition"), "toolAction"), "actionableTool");
                var lines = new StringBuilder();
                foreach (object def in List(G(wgo, "CraftComponent"), "AvailableCrafts").Cast<object>().Take(60))
                {
                    object tool = G(def, "customItemTypeAction");
                    if (tool == null || Convert.ToString(tool) == "None" || Equals(G(def, "isAuto"), true)) tool = stationTool;
                    var needs = List(def, "needItems").Cast<object>().Select(n =>
                        G(n, "id") + ":" + Convert.ToInt32(Call(G(n, "count"), "EvaluateFloat")) + ":" + G(n, "groupType"));
                    lines.AppendLine("RECIPE " + G(def, "id") + " auto=" + G(def, "isAuto") + " tool=" + (tool ?? "None") + " needs=" + string.Join(",", needs.ToArray()));
                }
                return lines.ToString();
            }
            case "belt-drop":
            {
                // Takes every tool of a type off the player's tool belt.
                var belt = ((PlayerData)player).toolBeltInventory;
                var gone = belt.Data.Inventory.Where(tool => tool.Definition.type.ToString() == args[1]).ToArray();
                foreach (var tool in gone) belt.RemoveItemFromInventoryByUID(tool);
                return "BELT-DROP removed=" + gone.Length + " left=" + string.Join(",", belt.Data.Inventory.Select(tool => tool.id));
            }
            case "belt-give":
            {
                object toolDef = List(G(T("GameBalance"), "Me"), "itemDefs").Cast<object>().FirstOrDefault(d => Convert.ToString(G(d, "type")) == args[1]);
                if (toolDef == null) return "BELT-GIVE none for " + args[1];
                Call(G(player, "toolBeltInventory"), "AddItemToInventory", Item(Convert.ToString(G(toolDef, "id")), 1), null, false);
                return "BELT-GIVE " + G(toolDef, "id");
            }
            // Moving, as a player does (nothing made or destroyed): up to n of an item from the bag
            // into a chest, or from a chest into the bag; what the other side does not take goes back.
            case "move-to-chest":
            case "move-from-chest":
            {
                object chestInv = G(wgos.Single(w => Id(w) == args[1]), "Inventory");
                object bag = G(player, "inventory");
                bool toChest = args[0] == "move-to-chest";
                object moveFrom = toChest ? bag : chestInv, moveTo = toChest ? chestInv : bag;
                Func<object, int> have = inv => List(G(inv, "Data"), "Inventory").Cast<object>().Where(i => Convert.ToString(G(i, "id")) == args[2]).Sum(i => Convert.ToInt32(G(i, "Count")));
                int wanted = Math.Min(int.Parse(args[3]), have(moveFrom));
                if (wanted <= 0) return "MOVED 0";
                RemoveById(moveFrom, args[2], wanted);
                int before = have(moveTo);
                Call(moveTo, "AddItemToInventory", Item(args[2], wanted), null, false);
                int moved = Math.Max(0, have(moveTo) - before);
                if (moved < wanted) Call(moveFrom, "AddItemToInventory", Item(args[2], wanted - moved), null, false);
                return "MOVED " + moved;
            }
            case "give":
                Call(G(player, "inventory"), "AddItemToInventory", Item(args[1], int.Parse(args[2])), null, false);
                return "GIVE " + args[1] + "x" + args[2] + " player=" + Items(G(player, "inventory"));
            case "count":
            {
                // One item across the player's inventory and every container in the world.
                Func<object, int> inInventory = inv => inv == null ? 0 : List(G(inv, "Data"), "Inventory").Cast<object>()
                    .Where(i => Convert.ToString(G(i, "id")) == args[1]).Sum(i => Convert.ToInt32(G(i, "Count")));
                int own = inInventory(G(player, "inventory"));
                int containers = wgos.Sum(w => inInventory(G(w, "Inventory")));
                // Station input/output inventories are separate from a container's own inventory.
                int stations = wgos.Sum(w => inInventory(G(w, "CraftInventory")));
                return "COUNT " + args[1] + " player=" + own + " containers=" + (containers + stations) + " stations=" + stations;
            }
            case "work":
            {
                // One or more tool ticks at a station through the player's own ToolComponent, the
                // path a real button press takes (so tool sync forwards it to the host).
                object wgo = wgos.First(w => Id(w) == args[1]);
                var controller = (Component)G(T("MainGame"), "PlayerController");
                object workComponent = controller.GetComponentInChildren(T("PlayerWorkComponent"), true);
                object tool = G(workComponent, "ToolComponent");
                object activity = Activator.CreateInstance(T("PlayerCraftActivity"), player, wgo);
                object hand = List(G(G(player, "toolBeltInventory"), "Data"), "Inventory").Cast<object>().First();
                tool.GetType().GetField("toolActor", Flags).SetValue(tool, activity);
                tool.GetType().GetField("toolInUse", Flags).SetValue(tool, hand);
                MethodInfo apply = tool.GetType().GetMethod("ApplyAction", Flags);
                for (int i = 0; i < int.Parse(args[2]); i++) apply.Invoke(tool, null);
                object craft = G(wgo, "CraftComponent");
                object current = G(craft, "CurrentCraftElement");
                return "WORK x" + args[2] + " status=" + G(craft, "Status") + " cur=" + (current == null ? "-" : G(current, "CraftId") + "@" + G(current, "ProgressTimeNormalized"));
            }
            case "finish":
            {
                // Completes a recipe on an object the way the game ends a craft (WgoData.OnCraftEnd),
                // as if this player had just finished working it.
                object wgo = wgos.First(w => Id(w) == args[1]);
                object parameters = Activator.CreateInstance(T("CraftParamsData"), args[2], wgo, Enum.ToObject(T("CraftParamsData").GetNestedType("CraftParamsType"), 0), -1);
                object none = Activator.CreateInstance(typeof(System.Collections.Generic.List<>).MakeGenericType(T("NeedItemData")));
                object element = Activator.CreateInstance(T("CraftElement"), args[2], 1, none, parameters);
                Call(element, "BindCraftable", wgo);
                Call(element, "UpdateActualOutputBeforeFinish");
                Call(G(wgo, "CraftComponent"), "Clear");
                wgo.GetType().GetMethod("OnCraftEnd", Flags, null, new[] { T("CraftElementBase") }, null).Invoke(wgo, new[] { element });
                return "FINISH " + args[2] + " on " + args[1] + " now=" + (wgos.FirstOrDefault(w => Id(w) == args[1]) == null ? "gone" : "same list entry");
            }
            case "start-craft":
            {
                // What the grave window does when a part is chosen: TryStartCraft, ingredients from the player.
                object wgo = wgos.First(w => Id(w) == args[1]);
                object craft = G(wgo, "CraftComponent");
                object element = NewCraftElement(args[2], wgo);
                string startStatus = Convert.ToString(Call(craft, "GetStartCraftStatus", element, null));
                object started = craft.GetType().GetMethods(Flags).First(m => m.Name == "TryStartCraft" && m.GetParameters().Length >= 1)
                    .Invoke(craft, new[] { element }.Concat(Enumerable.Repeat(Type.Missing, craft.GetType().GetMethods(Flags).First(m => m.Name == "TryStartCraft" && m.GetParameters().Length >= 1).GetParameters().Length - 1)).ToArray());
                return "START-CRAFT " + args[2] + " check=" + startStatus + " started=" + started + " status=" + G(craft, "Status") + " player=" + Items(G(player, "inventory"));
            }
            case "craft":
            {
                object wgo = wgos.First(w => Id(w) == args[1]);
                object craft = G(wgo, "CraftComponent");
                object element = NewCraftElement(args[2], wgo);
                string status = Convert.ToString(Call(craft, "GetStartCraftStatus", element, null));
                Call(craft, "AddToQueue", element, false, -1);
                return "CRAFT " + args[2] + " startStatus=" + status + " queue=" + List(craft, "CraftElementsQueue").Cast<object>().Count() +
                       " status=" + G(craft, "Status") + " player=" + Items(G(player, "inventory"));
            }
            // Rejoin checks: move the local body the way the game does, and read where it is.
            case "nudge":
                object nudgeController = T("MainGame").GetProperty("PlayerController", Flags).GetValue(null, null);
                var nudgeFrom = ((Component)nudgeController).transform.position;
                nudgeController.GetType().GetMethod("SetPosition", new[] { typeof(Vector3), typeof(bool), typeof(bool) })
                    .Invoke(nudgeController, new object[] { nudgeFrom + new Vector3(float.Parse(args[1]), 0f, float.Parse(args[2])), true, true });
                return "NUDGE " + nudgeFrom.ToString("F2") + " -> " + ((Component)nudgeController).transform.position.ToString("F2");
            case "where":
                object whereController = T("MainGame").GetProperty("PlayerController", Flags).GetValue(null, null);
                Vector3 whereBody = ((Component)whereController).transform.position;
                return "WHERE " + whereBody.x.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " " +
                       whereBody.z.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " scene=" + G(player, "currentGameSceneId");
            case "profile":
                return "PROFILE " + T("GK2Coop.CoopPlayerProfiles").GetMethod("Summary", Flags).Invoke(null, new[] { player }) +
                       " outcome=" + T("GK2Coop.CoopPlayerProfiles").GetProperty("LastOutcome", Flags).GetValue(null, null);
            case "setres":
                object res = player.GetType().GetField("res", Flags).GetValue(player);
                res.GetType().GetMethod("Set", new[] { typeof(string), typeof(float) }).Invoke(res, new object[] { args[1], float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) });
                return "SETRES " + args[1] + "=" + res.GetType().GetMethod("Get", new[] { typeof(string), typeof(float) }).Invoke(res, new object[] { args[1], 0f });
            case "resource":
                return "RESOURCE " + args[1] + "=" + Call(player, "GetResInt", args[1]);
            case "zombie-progress":
                return ZombieProgress(args);
            case "morgue-delivery":
            {
                if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"))))
                    throw new InvalidOperationException("An isolated test save is required.");
                var gameSave = MainGame.Instance.GameSave;
                var delivery = gameSave.gameLogicSystemData.gameLogics.Single(entry => entry.id == "donkey");
                if (args[1] == "run" && Unity.Netcode.NetworkManager.Singleton?.IsHost == true) delivery.TryExecute();
                var morgue = gameSave.worldData.GetWorldZoneDataById("morgue");
                var palletBodies = gameSave.worldData.GetWgoDataListByGroup("morgue_pallets")
                    .SelectMany(pallet => pallet.Inventory.Data.Inventory).Where(item => item.id == "body_corpse")
                    .Select(item => item.UniqueId.Id).Distinct().OrderBy(id => id);
                return $"MORGUE count={MainGame.PlayerData.GetResInt("cur_bodies_count")} capacity={(int)morgue.GetTotalQuality()} bodies=" +
                    string.Join(",", palletBodies);
            }
            case "world-values-poll":
            {
                if (string.IsNullOrEmpty(Convert.ToString(G(T("GK2Coop.CoopSaveBootstrap"), "TestSaveFolder"))))
                    throw new InvalidOperationException("A separate test save folder is required.");
                var sync = T("GK2Coop.CoopWorldResSync");
                var next = sync.GetField("nextCheck", Flags);
                switch (args[1])
                {
                    case "hold": next.SetValue(null, Time.unscaledTime + 45f); break;
                    case "release": next.SetValue(null, 0f); break;
                    case "flush": sync.GetMethod("SendChanges", Flags).Invoke(null, new object[] { Unity.Netcode.NetworkManager.Singleton }); break;
                    default: throw new InvalidOperationException("Use hold, release or flush.");
                }
                return "WORLD-VALUES " + sync.GetMethod("Describe", Flags).Invoke(null, null);
            }
            case "addres":
            {
                object addTo = player.GetType().GetField("res", Flags).GetValue(player);
                float before = Convert.ToSingle(addTo.GetType().GetMethod("Get", new[] { typeof(string), typeof(float) }).Invoke(addTo, new object[] { args[1], 0f }));
                addTo.GetType().GetMethod("Set", new[] { typeof(string), typeof(float) }).Invoke(addTo, new object[] { args[1], before + float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture) });
                return "ADDRES " + args[1] + " " + before + "->" + addTo.GetType().GetMethod("Get", new[] { typeof(string), typeof(float) }).Invoke(addTo, new object[] { args[1], 0f });
            }
            // Shared action gems, weather and chat (0.46).
            case "gems":
                return "GEMS " + T("GK2Coop.CoopSharedGems").GetMethod("Describe", Flags).Invoke(null, null);
            case "tech-drop-spawn":
                float techOffset = args.Length > 4 ? float.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture) : 18f;
                MainGame.Instance.dropSystem.DropTechPoints(MainGame.PlayerData.position.Value + new Vector3(techOffset, 0f, 0f),
                    int.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3]));
                return "TECH-DROPS spawned through native DropTechPoints";
            case "tech-drop-state":
            {
                var sceneView = MainGame.PlayerController.CurrentGameScene;
                var result = new StringBuilder("NATIVE-ORBS " + MainGame.WorldData.gameSceneDataList.Sum(scene => scene.techPointDrops.Count));
                foreach (var drop in MainGame.WorldData.gameSceneDataList.SelectMany(scene => scene.droppedItems)
                    .Where(drop => drop.Id.StartsWith("game_res_tech_", StringComparison.Ordinal)))
                {
                    bool visible = sceneView.TryGetDropView(drop.Item, out var techView) && techView != null &&
                        techView.GetComponentsInChildren<SpriteRenderer>(true).Any(renderer => renderer.sprite != null);
                    result.AppendLine().Append($"TECH-DROP {drop.Id} {drop.Count} {drop.UniqueId.Id} visible={visible} icon={drop.IconId}");
                }
                return result.ToString();
            }
            case "tech-drop-cap":
            {
                var system = (GK2GameResSystem)MainGame.PlayerData.GetResSystem(args[1]);
                return "TECH-DROP CAP " + Mathf.FloorToInt(system.Max);
            }
            case "drop-sync-state":
                return (string)T("GK2Coop.CoopDropSync").GetMethod("Describe", Flags).Invoke(null, null);
            case "tech-drop-physics":
            {
                var drop = MainGame.PlayerController.CurrentGameScene.GameSceneData.droppedItems
                    .FirstOrDefault(candidate => candidate.UniqueId.Id == args[1]);
                if (drop == null || !MainGame.PlayerController.CurrentGameScene.TryGetDropView(drop.Item, out var techView))
                    return "TECH-DROP view unavailable";
                var collider = (CapsuleCollider)G(techView, "smallItemCollider");
                bool blocksPlayer = collider.enabled && !collider.isTrigger &&
                    ((int)collider.excludeLayers & LazyConsts.Layers.PLAYER_MASK) == 0;
                return $"TECH-DROP eligible={DropCollector.CanCollectDrop(techView)} solidForPlayer={blocksPlayer}";
            }
            case "tech-drop-collect":
            {
                var drop = MainGame.WorldData.gameSceneDataList.SelectMany(scene => scene.droppedItems)
                    .FirstOrDefault(candidate => candidate.UniqueId.Id == args[1]);
                if (drop != null)
                {
                    if (MainGame.PlayerController.CurrentGameScene.TryGetDropView(drop.Item, out var techView))
                        MainGame.PlayerData.CollectDrop(techView);
                    else
                        MainGame.PlayerData.CollectResDrop(drop);
                }
                return "TECH-DROPS collection requested=" + (drop != null);
            }
            case "weather":
                return "WEATHER state=" + T("GK2Coop.CoopWeatherSync").GetMethod("CurrentState", Flags).Invoke(null, null) +
                       " force=" + G(G(save, "weatherData"), "hasForceState") + " " + T("GK2Coop.CoopWeatherSync").GetMethod("Describe", Flags).Invoke(null, null);
            case "weather-roll":
            {
                object weather = T("WeatherSystem").GetProperty("Instance", Flags).GetValue(null, null);
                string rollBefore = Convert.ToString(G(G(save, "weatherData"), "stateName"));
                weather.GetType().GetMethod("RollNextWeatherState", Flags).Invoke(weather, null);
                return "WEATHER-ROLL from=" + rollBefore;
            }
            case "weather-set":
            {
                object weather = T("WeatherSystem").GetProperty("Instance", Flags).GetValue(null, null);
                weather.GetType().GetMethod("SetWeatherState", new[] { typeof(string), typeof(bool) }).Invoke(weather, new object[] { args[1], false });
                return "WEATHER-SET " + G(G(save, "weatherData"), "stateName");
            }
            // UI restyle spike (0.47): what the game's own windows are made of.
            case "ui-kit":
                return UiKitReport();
            case "screenshot":
                T("UnityEngine.ScreenCapture").GetMethod("CaptureScreenshot", new[] { typeof(string) }).Invoke(null, new object[] { args[1] });
                return "SCREENSHOT " + args[1];
            case "chat-send":
                T("GK2Coop.CoopChat").GetMethod("SendForTest", Flags).Invoke(null, new object[] { args[1] });
                return "CHAT-SEND " + args[1];
            case "chat-last":
                return "CHAT-LAST " + T("GK2Coop.CoopChat").GetMethod("LastLine", Flags).Invoke(null, null);
            default: throw new Exception("Unknown probe command");
        }
    }
}

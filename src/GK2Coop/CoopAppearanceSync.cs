using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Each player looks like themselves on everyone's screen.
    ///
    /// The game draws a player from <c>PlayerData.customization</c> through static helpers that
    /// only know the local player (<c>PlayerSkinHelper.ApplySkin</c>, <c>CurrentPreset</c>), and a
    /// remote body is initialised from the local player's current preset — so every remote player
    /// looked like whoever was watching.
    ///
    /// Each machine sends its own player's customization, serialized with the game's
    /// <c>LazySerializer</c>, when it changes and whenever the set of players changes; the host
    /// forwards joiners' looks to the other joiners. Every machine then draws each remote body
    /// with that player's preset and colour palette — the same pair the game builds for the local
    /// player — and redraws a body that respawns.
    /// </summary>
    internal static class CoopAppearanceSync
    {
        internal const string AppearanceMessage = "GK2Coop.Appearance.v1";

        private static ManualLogSource log;
        private static readonly Dictionary<ulong, byte[]> looks = new Dictionary<ulong, byte[]>();
        private static readonly AnimationComponent.Layers[] ArmorLayers =
        {
            AnimationComponent.Layers.Armor, AnimationComponent.Layers.ArmorWithSword,
            AnimationComponent.Layers.ArmorWithPike, AnimationComponent.Layers.ArmorWithBow,
            AnimationComponent.Layers.ArmorNoHelmet
        };
        private static readonly List<CustomizablePartType> ArmorBodyParts =
            new List<CustomizablePartType> { CustomizablePartType.Body, CustomizablePartType.Arms };

        internal struct ArmorVisual : IEquatable<ArmorVisual>
        {
            internal byte Layer, Color;
            internal bool Valid => Layer <= ArmorLayers.Length && (Layer != 0 || Color == 0);
            public bool Equals(ArmorVisual other) => Layer == other.Layer && Color == other.Color;
        }

        internal static ArmorVisual ReadLocalArmor(PlayerController player)
        {
            if (!player || !(CoopDiagnostics.GetMember(player, "isArmorViewActive") is bool active) || !active ||
                !player.View || !player.View.PlayerAnimation || !player.View.PlayerAnimation.Animator) return default;

            var animator = player.View.PlayerAnimation.Animator;
            byte layer = 1;
            for (int i = 0; i < ArmorLayers.Length; i++)
            {
                int layerIndex = (int)ArmorLayers[i];
                if (animator.layerCount <= layerIndex || animator.GetLayerWeight(layerIndex) < 0.5f) continue;
                layer = (byte)(i + 1);
                break;
            }
            string id = player.PlayerData?.toolBeltInventory?.GetItemByType(ItemType.BodyArmor)?.id;
            int suffix = id?.LastIndexOf('_') ?? -1;
            byte color = 0;
            if (suffix >= 0) byte.TryParse(id.Substring(suffix + 1), out color);
            return new ArmorVisual { Layer = layer, Color = color };
        }

        private sealed class DrawState
        {
            internal Component Body;
            internal PlayerAnimation Animation;
            internal PlayerData Data;
            internal byte[] Look;
            internal object Preset;
            internal object SkinChanger;
            internal SkinPresetGK2 OwnedArmor;
            internal string Scene;
            internal string RemoteScene;
            internal ArmorVisual Armor;
            internal int Attempts;
            internal float RetryAt;
            internal bool Complete;
        }

        private static readonly Dictionary<ulong, DrawState> drawn = new Dictionary<ulong, DrawState>();
        private static float nextDraw;
        private static byte[] lastSentLocal;
        private static float nextTick;
        private static int applied;
        private static UICustomizationWindow editingWindow;
        private static Action<PlayerCustomizationData> applyEdit;

        internal static bool Enabled { get; set; } = true;

        internal static string Describe()
        {
            return $"appearance sync: looks known={looks.Count}, bodies drawn={applied}";
        }

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(PlayerData), nameof(PlayerData.ApplyCustomization)),
                    postfix: new HarmonyMethod(typeof(CoopAppearanceSync), nameof(CustomizationApplied)));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(UICustomizationWindow), nameof(UICustomizationWindow.Close)),
                    postfix: new HarmonyMethod(typeof(CoopAppearanceSync), nameof(CustomizationClosed)));
            }
            catch (Exception ex)
            {
                log.LogWarning("Live customization hook: " + Plugin.Unwrap(ex).Message);
            }
            try
            {
                harmony.Patch(AccessTools.Method(typeof(SkinChangerGK2), "GetSkinnedSpriteFromName"),
                    prefix: new HarmonyMethod(typeof(CoopAppearanceSync), nameof(NormalizeKeeperSpriteName)));
            }
            catch (Exception ex)
            {
                log.LogWarning("Keeper sprite redraw hook: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void NormalizeKeeperSpriteName(GameObject ___gameObject, ref string originalSpriteName)
        {
            const string cloneSuffix = "(Clone)";
            // A second redraw can start from SpriteAtlas's already-skinned sprite. The
            // lookup table uses the authored name, so the clone suffix would hide the part.
            if (originalSpriteName.EndsWith(cloneSuffix, StringComparison.Ordinal) && ___gameObject &&
                ___gameObject.TryGetComponent<PlayerAnimation>(out _))
                originalSpriteName = originalSpriteName.Substring(0, originalSpriteName.Length - cloneSuffix.Length);
        }

        private static void CustomizationApplied(PlayerData __instance)
        {
            if (MainGame.Instance?.gameState != MainGame.GameState.InGame || !ReferenceEquals(__instance, MainGame.PlayerData))
                return;
            nextTick = 0f;
            Tick();
            CoopPlayerProfiles.UploadNow("customization applied");
        }

        private static void CustomizationClosed(UICustomizationWindow __instance)
        {
            if (ReferenceEquals(__instance, editingWindow)) ForgetEditor();
        }

        private static void ForgetEditor()
        {
            if (editingWindow && applyEdit != null) editingWindow.OnCustomizationApplied -= applyEdit;
            editingWindow = null;
            applyEdit = null;
        }

        internal static void ResetSession()
        {
            ForgetEditor();
            looks.Clear();
            foreach (DrawState draw in drawn.Values)
                if (draw.OwnedArmor) UnityEngine.Object.Destroy(draw.OwnedArmor);
            drawn.Clear();
            lastSentLocal = null;
            nextTick = nextDraw = 0f;
            applied = 0;
        }

        internal static void Forget(ulong clientId)
        {
            looks.Remove(clientId);
            if (drawn.TryGetValue(clientId, out DrawState draw) && draw.OwnedArmor)
                UnityEngine.Object.Destroy(draw.OwnedArmor);
            drawn.Remove(clientId);
        }

        internal static void Tick()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || Time.unscaledTime < nextTick ||
                !netcode.IsHost && !(netcode.IsConnectedClient && CoopSession.Welcomed))
                return;

            nextTick = Time.unscaledTime + 2f;
            try
            {
                object local = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerData");
                object customization = local == null ? null : CoopDiagnostics.GetMember(local, "customization");
                if (customization == null)
                {
                    return;
                }
                byte[] mine = Serialize(customization);
                if (lastSentLocal == null || !Same(lastSentLocal, mine))
                {
                    Send(netcode, netcode.LocalClientId, mine, null);
                    lastSentLocal = mine;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Appearance sync: " + Plugin.Unwrap(ex).Message);
                nextTick = Time.unscaledTime + 10f;
            }
        }

        internal static void SendToNewPeer(ulong peer)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (!Enabled || net?.IsHost != true) return;
            try
            {
                var local = MainGame.Instance == null ? null : MainGame.PlayerData?.customization;
                if (local != null) Send(net, net.LocalClientId, Serialize(local), peer);
                foreach (var known in looks)
                    if (known.Key != peer) Send(net, known.Key, known.Value, peer);
            }
            catch (Exception ex)
            {
                log.LogWarning("Appearance sync: could not prime the joining player: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void Send(NetworkManager netcode, ulong origin, byte[] look, ulong? recipient)
        {
            using (var writer = new FastBufferWriter(32 + look.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(origin);
                writer.WriteValueSafe(look.Length);
                writer.WriteBytesSafe(look, look.Length);
                // Small and large looks share an ordered stream, including the initial look.
                const NetworkDelivery delivery = NetworkDelivery.ReliableFragmentedSequenced;
                if (netcode.IsHost)
                {
                    foreach (ulong clientId in netcode.ConnectedClientsIds)
                    {
                        if (clientId != netcode.LocalClientId && clientId != origin && (!recipient.HasValue || clientId == recipient.Value) && CoopSession.KnowsName(clientId))
                        {
                            netcode.CustomMessagingManager.SendNamedMessage(AppearanceMessage, clientId, writer, delivery);
                        }
                    }
                }
                else
                {
                    netcode.CustomMessagingManager.SendNamedMessage(AppearanceMessage, NetworkManager.ServerClientId, writer, delivery);
                }
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null ||
                (netcode.IsHost ? !CoopSession.KnowsName(sender) : sender != NetworkManager.ServerClientId))
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out ulong origin);
                reader.ReadValueSafe(out int length);
                if (length <= 0 || length > 256 * 1024)
                {
                    return;
                }
                byte[] look = new byte[length];
                reader.ReadBytesSafe(ref look, length);
                // A joiner speaks for itself only.
                if (netcode.IsHost) origin = sender;
                if (origin == netcode.LocalClientId ||
                    looks.TryGetValue(origin, out byte[] previous) && Same(previous, look)) return;
                looks[origin] = look;
                nextDraw = 0f;
                if (netcode.IsHost) Send(netcode, origin, look, null);
            }
            catch (Exception ex)
            {
                log.LogWarning("Appearance sync: could not read a look from " + sender + ": " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void Update()
        {
            if (!Enabled || looks.Count == 0 || Time.unscaledTime < nextDraw ||
                NetworkManager.Singleton?.IsListening != true ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame) return;

            float now = Time.unscaledTime;
            nextDraw = now + 0.25f;
            PlayerData local = MainGame.PlayerData;
            if (local == null) return;
            foreach (PlayerPhysicalBody body in CoopBodies.All())
            {
                if (body == null || !body.gameObject.activeInHierarchy ||
                    !(CoopDiagnostics.GetMember(body, "playerData") is PlayerData data) || ReferenceEquals(data, local) ||
                    !CoopHud.TryResolveClientId(data, out ulong clientId) ||
                    !looks.TryGetValue(clientId, out byte[] look)) continue;

                PlayerAnimation animation = body.PlayerView?.PlayerAnimation;
                object preset = CoopDiagnostics.GetMember(animation, "skinPreset");
                object skinChanger = CoopDiagnostics.GetMember(animation, "skinChanger");
                string remoteScene = CoopSceneSync.SceneOf(clientId);
                var armor = CoopSceneSync.ArmorOf(clientId);
                if (!drawn.TryGetValue(clientId, out DrawState draw) ||
                    draw.Body != body || draw.Animation != animation || !ReferenceEquals(draw.Data, data) ||
                    !ReferenceEquals(draw.Look, look) || !ReferenceEquals(draw.Preset, preset) ||
                    !ReferenceEquals(draw.SkinChanger, skinChanger) || draw.Scene != local.currentGameSceneId ||
                    draw.RemoteScene != remoteScene || !draw.Armor.Equals(armor))
                {
                    draw = new DrawState
                    {
                        Body = body, Animation = animation, Data = data, Look = look, Preset = preset,
                        SkinChanger = skinChanger, Scene = local.currentGameSceneId, RemoteScene = remoteScene,
                        Armor = armor, OwnedArmor = draw?.OwnedArmor
                    };
                    drawn[clientId] = draw;
                }
                if (draw.Complete || now < draw.RetryAt) continue;
                TryDraw(body, clientId, draw, now);
            }
        }

        private static void TryDraw(PlayerPhysicalBody body, ulong clientId, DrawState draw, float now)
        {
            // Rebuilt views get a fresh attempt. A view that remains broken retries slowly
            // instead of allocating palettes or logging every frame.
            draw.Attempts++;
            draw.RetryAt = now + Mathf.Min(8f, 0.25f * (1 << Math.Min(draw.Attempts, 5)));
            try
            {
                if (draw.Animation == null) return;
                var customization = (PlayerCustomizationData)Deserialize(draw.Look, typeof(PlayerCustomizationData));
                SkinPresetGK2 owned;
                if (customization == null || customization.customizationPartsData == null ||
                    customization.customizationPartsData.Count == 0)
                {
                    draw.Complete = DrawArmor(draw.Animation,
                        CoopDiagnostics.GetStatic(typeof(PlayerSkinHelper), "DefaultPreset") as SkinPresetGK2, draw.Armor, out owned);
                }
                else
                {
                    draw.Data.customization = customization;
                    draw.Complete = Draw(body, customization, draw.Armor, out owned);
                }
                if (draw.Complete)
                {
                    if (draw.OwnedArmor) UnityEngine.Object.Destroy(draw.OwnedArmor);
                    draw.OwnedArmor = owned;
                    applied++;
                    if (CoopDiagnostics.Detailed)
                        log.LogInfo($"Appearance sync: drew {CoopSession.NameFor(clientId)} with their own look.");
                }
            }
            catch (Exception ex)
            {
                if (draw.Attempts == 1 && CoopDiagnostics.Detailed)
                    log.LogWarning($"Appearance sync: could not draw {CoopSession.NameFor(clientId)} yet: {Plugin.Unwrap(ex).Message}");
            }
            finally
            {
                // A failure halfway through drawing can already replace the preset.
                draw.Preset = CoopDiagnostics.GetMember(draw.Animation, "skinPreset");
                draw.SkinChanger = CoopDiagnostics.GetMember(draw.Animation, "skinChanger");
            }
        }

        /// <summary>
        /// Opens the game's own customization window for the local player, as the game's
        /// <c>OpenCustomizationWindow</c> script function does, and applies the chosen look the same
        /// way. A joiner can change their look without finding the object in the host's world that
        /// normally opens it; the new look reaches the others through the usual appearance sync.
        /// </summary>
        internal static void OpenCustomizationWindow()
        {
            try
            {
                var local = MainGame.PlayerData;
                if (local?.customization == null) return;
                var window = LazyUI.GetWindow<UICustomizationWindow>();
                if (window.IsShown) return;
                var data = new UICustomizationWindowData { CurrentData = PlayerCustomizationData.Copy(local.customization) };
                ForgetEditor();
                window.Open(data);
                editingWindow = window;
                applyEdit = chosen =>
                {
                    ForgetEditor();
                    if (!ReferenceEquals(local, MainGame.PlayerData)) return;
                    local.ApplyCustomization(chosen);
                    log.LogInfo("Appearance sync: the local player chose a new look.");
                };
                window.OnCustomizationApplied += applyEdit;
            }
            catch (Exception ex)
            {
                log.LogWarning("Appearance sync: could not open the customization window: " + Plugin.Unwrap(ex).Message);
            }
        }

        /// <summary>
        /// What <c>PlayerData.ApplyCustomization</c> does for the local player, on a remote view.
        ///
        /// Two things in the game's helpers only work for the local player and are done here for
        /// the remote preset instead: <c>PlayerAnimation.ApplyPlayerColors</c> writes the palette
        /// into <c>PlayerSkinHelper.CurrentPreset</c> (the local player's) unless given a preset, so
        /// a remote body kept a preset without palette and was drawn in the raw source colours
        /// (blue hair, pink clothes); and <c>GetColorReplacementPalette</c> picks each part's
        /// palette by the local preset's part ids.
        /// </summary>
        private static bool Draw(Component body, object customization, ArmorVisual armor, out SkinPresetGK2 owned)
        {
            owned = null;
            object view = CoopDiagnostics.GetMember(body, "playerView");
            object animation = view == null ? null : CoopDiagnostics.GetMember(view, "PlayerAnimation");
            Type helper = Plugin.FindGameType("PlayerSkinHelper");
            MethodInfo build = AccessTools.Method(helper, "GetPresetForCustomizationData", new[] { customization.GetType() });
            object preset = build?.Invoke(null, new[] { customization });
            object controller = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "PlayerController");
            object characterData = controller == null ? null : CoopDiagnostics.GetMember(controller, "CharacterCustomizationData");
            object parts = characterData == null ? null : CoopDiagnostics.GetMember(characterData, "affectedPartTypes");
            if (view == null || animation == null || preset == null || parts == null)
            {
                return false;
            }
            // The builder shares DefaultPreset.head between presets: colouring it would recolour the local player's head too.
            OwnPart(preset, "head");
            Texture2D palette = PaletteFor(customization, preset, characterData, helper);
            MethodInfo setPreset = AccessTools.Method(view.GetType(), "SetPlayerPreset");
            MethodInfo applyColors = AccessTools.Method(animation.GetType(), "ApplyPlayerColors", new[] { typeof(Texture2D), parts.GetType(), preset.GetType() });
            if (palette == null || setPreset == null || applyColors == null)
            {
                return false;
            }
            setPreset.Invoke(view, new[] { preset, (object)false });
            applyColors.Invoke(animation, new[] { palette, parts, preset });
            return DrawArmor((PlayerAnimation)animation, (SkinPresetGK2)preset, armor, out owned);
        }

        private static bool DrawArmor(PlayerAnimation animation, SkinPresetGK2 normal, ArmorVisual visual, out SkinPresetGK2 owned)
        {
            owned = null;
            if (!animation || !normal) return false;
            if (visual.Layer == 0)
            {
                if (!ReferenceEquals(CoopDiagnostics.GetMember(animation, "skinPreset"), normal))
                    animation.ChangeSkinPreset(normal);
                animation.ResetArmorLayers();
                animation.EyesBlinkingMultiflag.UpdateFlag(PlayerAnimation.EyesBlinkingReason.ArmorEquippedEquippedState, true);
                return true;
            }

            var armor = PlayerSkinHelper.ArmorPreset;
            var colors = MainGame.PlayerController?.CharacterCustomizationData?.armorPresetData;
            if (!armor || colors?.colorPalettes == null || colors.colorPalettes.Count == 0) return false;
            var palette = colors.GetColorReplacePalette(visual.Color < colors.colorPalettes.Count ? visual.Color : 0)?.palette;
            if (!palette) return false;

            var layer = ArmorLayers[visual.Layer - 1];
            bool helmet = layer != AnimationComponent.Layers.ArmorNoHelmet;
            var preset = ScriptableObject.Instantiate(helmet ? armor : normal);
            preset.body = (SkinPresetPartGK2)CloneMethod.Invoke(armor.body, null);
            preset.arms = (SkinPresetPartGK2)CloneMethod.Invoke(armor.arms, null);
            if (helmet)
            {
                OwnPart(preset, "head");
                OwnPart(preset, "hairstyle");
                OwnPart(preset, "beard");
            }
            // Set the palette on this player's private rig. The native armor helper uses
            // the viewer's controller and would otherwise put armor on the wrong keeper.
            animation.ChangeSkinPreset(preset);
            animation.ApplyPlayerColors(palette, helmet ? colors.affectedPartTypes : ArmorBodyParts, preset);
            animation.ResetArmorLayers();
            animation.SetLayerWeight(layer, 1f);
            animation.EyesBlinkingMultiflag.UpdateFlag(PlayerAnimation.EyesBlinkingReason.ArmorEquippedEquippedState, !helmet);
            owned = preset;
            return true;
        }

        /// <summary><c>PlayerSkinHelper.GetColorReplacementPalette</c>, with the part ids of the remote preset.</summary>
        private static Texture2D PaletteFor(object customization, object preset, object characterData, Type helper)
        {
            MethodInfo savedIndex = AccessTools.Method(helper, "GetSavedColorPaletteIndex");
            MethodInfo combine = AccessTools.Method(Plugin.FindGameType("PaletteReplaceHelper"), "CombinePalettes");
            object source = CoopDiagnostics.GetMember(characterData, "sourcePalette");
            if (savedIndex != null && combine != null && CoopDiagnostics.GetMember(characterData, "customizationElements") is System.Collections.IList elements)
            {
                try
                {
                    var palettes = new List<Texture2D>();
                    var paletteNames = new List<string>();
                    foreach (object element in elements)
                    {
                        object type = CoopDiagnostics.GetMember(element, "playerColorCustomizationType");
                        object partId = AccessTools.Method(preset.GetType(), "GetSkinPresetPartId").Invoke(preset, new[] { type });
                        object index = savedIndex.Invoke(null, new[] { type, customization });
                        palettes.Add((Texture2D)AccessTools.Method(element.GetType(), "GetPaletteByIndex").Invoke(element, new[] { index, partId }));
                        paletteNames.Add(Convert.ToString(AccessTools.Method(element.GetType(), "GetPaletteName").Invoke(element, new[] { index, partId })));
                    }
                    object[] combineArgs = combine.GetParameters().Length == 5
                        ? new object[] { CoopDiagnostics.GetMember(characterData, "paletteAtlas"), paletteNames, CoopDiagnostics.GetMember(characterData, "ResolvedSourcePaletteName"), palettes, source }
                        : new object[] { palettes, source };
                    object combined = combine.Invoke(null, combineArgs);
                    if (combined != null && CoopDiagnostics.GetMember(combined, "palette") is Texture2D own)
                    {
                        return own;
                    }
                }
                catch (Exception ex)
                {
                    log.LogWarning("Appearance sync: own palette failed, using the game's: " + Plugin.Unwrap(ex).Message);
                }
            }
            object replacePalette = AccessTools.Method(helper, "GetColorReplacementPalette", new[] { customization.GetType() })?.Invoke(null, new[] { customization });
            return replacePalette == null ? null : CoopDiagnostics.GetMember(replacePalette, "palette") as Texture2D;
        }

        private static readonly MethodInfo CloneMethod = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);

        private static void OwnPart(object preset, string name)
        {
            FieldInfo field = AccessTools.Field(preset.GetType(), name);
            object part = field?.GetValue(preset);
            if (part != null)
            {
                field.SetValue(preset, CloneMethod.Invoke(part, null));
            }
        }

        private static byte[] Serialize(object customization)
        {
            return (byte[])CoopGameSerializer.LazySerializerMethod("Serialize").MakeGenericMethod(customization.GetType()).Invoke(null, new[] { customization });
        }

        private static object Deserialize(byte[] raw, Type type)
        {
            return CoopGameSerializer.LazySerializerMethod("Deserialize").MakeGenericMethod(type).Invoke(null, new object[] { raw });
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}

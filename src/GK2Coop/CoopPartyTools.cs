using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopPartyTools
    {
        internal const string Message = "GK2Coop.PartyTools.v1";
        private const byte Presence = 0, Travel = 1, Land = 2, Denied = 3, Regroup = 4;
        private const float RegroupWaitSeconds = 60f;
        private sealed class Spot { internal string Scene, Preset, Zone; internal Vector3 Position; internal bool Busy; internal float At; }
        private static ManualLogSource log;
        private static float nextPresence;
        private static Spot pendingRegroup;
        private static readonly Dictionary<ulong, Spot> spots = new Dictionary<ulong, Spot>();
        private static readonly Dictionary<MapPageWidget, Dictionary<ulong, RectTransform>> maps = new Dictionary<MapPageWidget, Dictionary<ulong, RectTransform>>();
        internal static bool AllowPlayerTeleport = true;
        internal static bool HasPresence(ulong id) => spots.TryGetValue(id, out Spot spot) && Time.unscaledTime - spot.At < 5f;
        internal static bool TryRecoveryLocation(ulong id, out string scene, out Vector3 position, out string preset)
        {
            if (id == NetworkManager.Singleton?.LocalClientId)
            {
                Spot here = Here();
                scene = here?.Scene;
                position = here?.Position ?? default;
                preset = here?.Preset;
                return here != null && !here.Busy && position.sqrMagnitude <= 1e12f;
            }
            preset = null;
            if (!CoopSceneSync.TryGetLocation(id, out scene, out position) ||
                !spots.TryGetValue(id, out var spot) || spot.Scene != scene || spot.Busy ||
                Time.unscaledTime - spot.At >= 5f || !(position.sqrMagnitude <= 1e12f)) return false;
            preset = spot.Preset;
            return true;
        }
        internal static void Init(ManualLogSource source) { log = source; }
        internal static void Install(Harmony harmony)
        {
            try { harmony.Patch(AccessTools.Method(typeof(MapPageWidget), "UpdatePlayerPos"), postfix: new HarmonyMethod(typeof(CoopPartyTools), nameof(MapPostfix))); }
            catch (Exception ex) { log.LogWarning("Party map markers disabled: " + Plugin.Unwrap(ex).Message); }
        }
        internal static void Reset()
        {
            spots.Clear(); nextPresence = 0; pendingRegroup = null;
            foreach (var group in maps.Values) foreach (var icon in group.Values) if (icon != null) UnityEngine.Object.Destroy(icon.gameObject);
            maps.Clear();
        }
        private static Spot Here()
        {
            var player = MainGame.PlayerData;
            var controller = MainGame.PlayerController;
            if (player?.energySystem == null || controller == null || string.IsNullOrEmpty(player.currentGameSceneId))
                return null;
            return new Spot
            {
                Scene = player.currentGameSceneId,
                Position = controller.transform.position,
                Preset = EnvironmentEngine.Instance?.TimesOfDay?.name ?? "indoor",
                Zone = player.CurrentWorldZoneData?.id ?? "",
                Busy = CoopSceneShare.StoryOwnsScreen || CoopPartyCombat.Participating || player.energySystem.IsSleeping,
                At = Time.unscaledTime
            };
        }
        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || (!net.IsHost && !net.IsConnectedClient)) return;
            if (pendingRegroup != null) TryRegroup();
            if (Time.unscaledTime < nextPresence) return;
            Spot here = Here();
            if (here == null) return;
            nextPresence = Time.unscaledTime + 1f;
            spots[net.LocalClientId] = here;
            using (var writer = new FastBufferWriter(512, Allocator.Temp))
            {
                WriteSpot(writer, Presence, net.LocalClientId, here);
                Route(writer, null);
            }
            foreach (var map in maps.Keys.ToArray()) { if (map == null) maps.Remove(map); else if (map.gameObject.activeInHierarchy) MapPostfix(map); }
        }
        private static void WriteSpot(FastBufferWriter writer, byte kind, ulong id, Spot spot)
        {
            writer.WriteValueSafe(kind); writer.WriteValueSafe(id); writer.WriteValueSafe(new FixedString64Bytes(spot.Scene));
            writer.WriteValueSafe(new FixedString64Bytes(spot.Preset)); writer.WriteValueSafe(new FixedString64Bytes(spot.Zone));
            writer.WriteValueSafe(spot.Position); writer.WriteValueSafe(spot.Busy);
        }
        private static void Route(FastBufferWriter writer, ulong? except)
        {
            var net = NetworkManager.Singleton;
            if (!net.IsHost) net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            else foreach (ulong id in CoopSession.MemberIds) if (id != net.LocalClientId && id != except) net.CustomMessagingManager.SendNamedMessage(Message, id, writer, NetworkDelivery.ReliableSequenced);
        }
        internal static void TeleportTo(ulong target) => RequestTravel(NetworkManager.Singleton.LocalClientId, target);
        internal static void Bring(ulong player) => RequestTravel(player, NetworkManager.Singleton.LocalClientId);
        private static void RequestTravel(ulong mover, ulong target)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true) return;
            if (net.IsHost) ApproveTravel(net.LocalClientId, mover, target);
            else using (var writer = new FastBufferWriter(32, Allocator.Temp))
            { writer.WriteValueSafe(Travel); writer.WriteValueSafe(mover); writer.WriteValueSafe(target); net.CustomMessagingManager.SendNamedMessage(Message, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced); }
        }
        private static void ApproveTravel(ulong sender, ulong mover, ulong target)
        {
            var net = NetworkManager.Singleton;
            if ((sender != net.LocalClientId && (mover != sender || !CoopWorldSettings.Rule(CoopWorldSettings.Option.Teleport, AllowPlayerTeleport))) || !CoopSession.PlayingIds.Contains(mover) || !CoopSession.PlayingIds.Contains(target)) { RejectTravel(sender); return; }
            Spot destination = target == net.LocalClientId ? Here() : spots.TryGetValue(target, out Spot found) ? found : null;
            Spot origin = mover == net.LocalClientId ? Here() : spots.TryGetValue(mover, out Spot current) ? current : null;
            if (origin == null || destination == null || origin.Busy || destination.Busy || Time.unscaledTime - destination.At > 5f) { RejectTravel(sender); return; }
            if (mover == net.LocalClientId) LandAt(destination);
            else using (var writer = new FastBufferWriter(512, Allocator.Temp))
            { WriteSpot(writer, Land, mover, destination); net.CustomMessagingManager.SendNamedMessage(Message, mover, writer, NetworkDelivery.ReliableSequenced); }
        }
        private static void RejectTravel(ulong sender)
        {
            if (sender == NetworkManager.Singleton.LocalClientId) { CoopStatus.Announce(L.T("Travel unavailable. A player is busy or teleporting is disabled."), false, 5f); return; }
            using (var writer = new FastBufferWriter(16, Allocator.Temp))
            { writer.WriteValueSafe(Denied); writer.WriteValueSafe(sender); NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(Message, sender, writer, NetworkDelivery.ReliableSequenced); }
        }
        private static void LandAt(Spot spot)
        {
            Spot here = Here();
            if (here == null || here.Busy) return;
            GameSceneData scene = MainGame.Instance.GameSave.worldData.GetGameSceneDataById(spot.Scene);
            if (scene != null) PlayerController.Teleport(new CoopSceneShare.PositionTeleport(scene, spot.Position + new Vector3(0.5f, 0, 0), spot.Preset, null));
        }
        internal static bool RegroupAt(string scene, string preset, Vector3 position)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true || !net.IsListening) return false;
            ulong[] guests = CoopSession.PlayingIds.Where(id => id != net.LocalClientId && net.ConnectedClientsIds.Contains(id)).ToArray();
            var destination = new Spot { Scene = scene, Preset = preset ?? "indoor", Zone = string.Empty, Position = position };
            foreach (ulong guest in guests)
            {
                using (var writer = new FastBufferWriter(512, Allocator.Temp))
                {
                    WriteSpot(writer, Regroup, guest, destination);
                    net.CustomMessagingManager.SendNamedMessage(Message, guest, writer, NetworkDelivery.ReliableSequenced);
                }
            }
            if (!CoopDedicatedHost.Enabled && guests.Length > 0)
            {
                destination.At = Time.unscaledTime;
                pendingRegroup = destination;
            }
            return guests.Length > 0;
        }

        private static void TryRegroup()
        {
            Spot destination = pendingRegroup;
            if (Time.unscaledTime - destination.At > RegroupWaitSeconds)
            {
                pendingRegroup = null;
                CoopStatus.Announce(L.T("Regroup expired while you were busy."));
                return;
            }
            Spot here = Here();
            var player = MainGame.PlayerController;
            if (here == null || here.Busy || CoopSleepSync.InPartyBed || CoopSceneShare.ReplayTransitionPending ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame ||
                !player.IsControlEnabledByType(TakenControlType.ByFlow) ||
                !player.IsControlEnabledByType(TakenControlType.ByTeleport)) return;

            var scene = MainGame.Instance.GameSave.worldData.GetGameSceneDataById(destination.Scene);
            if (scene == null || here.Scene == destination.Scene && (here.Position - destination.Position).sqrMagnitude < 0.25f)
            {
                pendingRegroup = null;
                return;
            }
            if (PlayerController.Teleport(new CoopSceneShare.PositionTeleport(scene, destination.Position, destination.Preset, null)))
            {
                pendingRegroup = null;
                CoopStatus.Announce(L.T("Regrouping at the end of the scene."));
            }
        }
        internal static void Unstuck()
        {
            Spot here = Here();
            if (here == null || here.Busy) { CoopStatus.Announce(L.T("Finish the scene, fight or sleep before travelling."), false, 5f); return; }
            PlayerController.Teleport(new WgoTeleportData("teleport_milestone_6_home", "outdoor", string.Empty, false, null, true, 0.3f));
        }
        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || (!net.IsHost && sender != NetworkManager.ServerClientId) || (net.IsHost && !CoopSession.MemberIds.Contains(sender))) return;
            try
            {
                reader.ReadValueSafe(out byte kind); reader.ReadValueSafe(out ulong id);
                if (kind == Denied) { if (!net.IsHost) CoopStatus.Announce(L.T("Travel unavailable. A player is busy or teleporting is disabled."), false, 5f); return; }
                if (kind == Travel) { reader.ReadValueSafe(out ulong target); if (net.IsHost) ApproveTravel(sender, id, target); return; }
                reader.ReadValueSafe(out FixedString64Bytes scene); reader.ReadValueSafe(out FixedString64Bytes preset); reader.ReadValueSafe(out FixedString64Bytes zone);
                reader.ReadValueSafe(out Vector3 position); reader.ReadValueSafe(out bool busy);
                if (float.IsNaN(position.sqrMagnitude) || float.IsInfinity(position.sqrMagnitude) || position.sqrMagnitude > 1e12f) return;
                var spot = new Spot { Scene = scene.ToString(), Preset = preset.ToString(), Zone = zone.ToString(), Position = position, Busy = busy, At = Time.unscaledTime };
                if (kind == Land) { if (!net.IsHost && id == net.LocalClientId) LandAt(spot); return; }
                if (kind == Regroup)
                {
                    if (!net.IsHost && id == net.LocalClientId)
                    {
                        pendingRegroup = spot;
                        TryRegroup();
                        if (pendingRegroup != null) CoopStatus.Announce(L.T("You’ll regroup when your current scene, fight or rest ends."));
                    }
                    return;
                }
                if (kind != Presence) return;
                if (net.IsHost) id = sender;
                if (!CoopSession.MemberIds.Contains(id)) return;
                spots[id] = spot;
                if (net.IsHost) using (var writer = new FastBufferWriter(512, Allocator.Temp)) { WriteSpot(writer, Presence, id, spot); Route(writer, sender); }
            }
            catch (Exception ex) { log.LogWarning("Party tools: " + Plugin.Unwrap(ex).Message); }
        }
        private static void MapPostfix(MapPageWidget __instance)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true) return;
            var template = CoopDiagnostics.GetMember(__instance, "playerIcon") as RectTransform;
            var map = CoopDiagnostics.GetMember(__instance, "mapRect") as RectTransform;
            if (template == null || map == null) return;
            if (!maps.TryGetValue(__instance, out var icons)) maps[__instance] = icons = new Dictionary<ulong, RectTransform>();
            var players = CoopSession.PlayingIds;
            foreach (ulong id in icons.Keys.Where(id => !players.Contains(id)).ToArray()) { if (icons[id] != null) UnityEngine.Object.Destroy(icons[id].gameObject); icons.Remove(id); }
            var nameBounds = new List<Rect>();
            foreach (ulong id in players.Where(id => id != net.LocalClientId))
            {
                if (!spots.TryGetValue(id, out Spot spot)) continue;
                if (!icons.TryGetValue(id, out RectTransform icon) || icon == null)
                {
                    icon = UnityEngine.Object.Instantiate(template, map, false); icon.name = "GK2CoopMap_" + id;
                    icon.localScale *= 0.65f; icons[id] = icon;
                    TextMeshProUGUI label;
                    if (GameUi.Ready) label = GameUi.NewText(icon, GameUi.TextKind.Hint, CoopSession.NameFor(id));
                    else
                    {
                        var text = new GameObject("Name", typeof(RectTransform), typeof(TextMeshProUGUI)); text.transform.SetParent(icon, false);
                        label = text.GetComponent<TextMeshProUGUI>(); label.font = __instance.GetComponentInChildren<TextMeshProUGUI>(true)?.font ?? TMP_Settings.defaultFontAsset;
                    }
                    label.name = "Name";
                    label.richText = false;
                    label.fontSize = 22; label.alignment = TextAlignmentOptions.Center; label.raycastTarget = false;
                    label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                    label.rectTransform.sizeDelta = new Vector2(160, 25); label.rectTransform.anchoredPosition = new Vector2(0, 22);
                }
                icon.GetComponentInChildren<TextMeshProUGUI>().text = CoopSession.NameFor(id);
                bool visible = Time.unscaledTime - spot.At < 10f;
                var min = GUIElements.Instance.WorldMin; var max = GUIElements.Instance.WorldMax;
                float z = spot.Position.z + spot.Position.y * Mathf.Tan(Mathf.Deg2Rad * min.rotation.x);
                if (spot.Position.x >= Mathf.Min(min.position.x, max.position.x) && spot.Position.x <= Mathf.Max(min.position.x, max.position.x) && z >= Mathf.Min(min.position.z, max.position.z) && z <= Mathf.Max(min.position.z, max.position.z))
                    icon.anchoredPosition = new Vector2((Mathf.InverseLerp(min.position.x, max.position.x, spot.Position.x) - 0.5f) * map.sizeDelta.x, (Mathf.InverseLerp(min.position.z, max.position.z, z) - 0.5f) * map.sizeDelta.y);
                else
                {
                    visible = false;
                    if (CoopDiagnostics.GetMember(__instance, "worldZonePoints") is IEnumerable zones)
                        foreach (object point in zones) if (Convert.ToString(CoopDiagnostics.GetMember(point, "worldZoneId")) == spot.Zone) { icon.anchoredPosition = (Vector2)CoopDiagnostics.GetMember(point, "mapPosition"); visible = true; break; }
                }
                icon.gameObject.SetActive(visible);
                if (visible)
                {
                    var label = icon.GetComponentInChildren<TextMeshProUGUI>();
                    label.textWrappingMode = TextWrappingModes.NoWrap;
                    Vector2 preferred = label.GetPreferredValues(label.text);
                    label.rectTransform.sizeDelta = new Vector2(Mathf.Max(160f, preferred.x + 12f), Mathf.Max(22f, preferred.y));
                    float scaleX = Mathf.Max(0.01f, Mathf.Abs(icon.localScale.x)), scaleY = Mathf.Max(0.01f, Mathf.Abs(icon.localScale.y));
                    float width = label.rectTransform.sizeDelta.x * scaleX, height = label.rectTransform.sizeDelta.y * scaleY;
                    var bounds = new Rect(icon.anchoredPosition.x - width * 0.5f, icon.anchoredPosition.y + 60f * scaleY, width, height);
                    // Keep labels readable when the party gathers at one point. The pins retain
                    // their actual coordinates; only colliding names stack above them.
                    while (nameBounds.Any(other => other.Overlaps(bounds))) bounds.y += height + 5f;
                    nameBounds.Add(bounds);
                    label.rectTransform.anchoredPosition = new Vector2(0f, (bounds.y + height * 0.5f - icon.anchoredPosition.y) / scaleY);
                }
            }
        }
    }
}

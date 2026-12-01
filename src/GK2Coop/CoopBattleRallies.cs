using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopBattleRallies
    {
        private const int MaxRallies = 6;
        private const ulong NoCarrier = ulong.MaxValue;
        private const string StandFlag = FlagStandInteractionHandler.GAME_RES_STR_KEY;
        private static readonly System.Reflection.FieldInfo FlagField = AccessTools.Field(typeof(AlliesSpawn), "flag");
        private static readonly System.Reflection.FieldInfo StandField = AccessTools.Field(typeof(AlliesSpawn), "flagStand");
        private static readonly System.Reflection.FieldInfo IdField = AccessTools.Field(typeof(WgoData), "uniqueId");
        private static readonly System.Reflection.FieldInfo AssignedWgo = AccessTools.Field(typeof(WGOInteractionHandlerBase), "assignedWgo");
        private static readonly Dictionary<ulong, (Wgo Flag, string Style)> guestCarriers = new Dictionary<ulong, (Wgo, string)>();
        private static readonly Dictionary<string, Wgo> created = new Dictionary<string, Wgo>();
        private static readonly HashSet<Wgo> linkedStands = new HashSet<Wgo>();
        private static readonly HashSet<PlayerView> shownBanners = new HashSet<PlayerView>();
        private static float nextSend;

        private static FightingGameController Controller => LazySingleton<FightingGameController>.Instance;

        internal static void Install(Harmony harmony)
        {
            foreach (var type in new[] { typeof(FlagStandInteractionHandler), typeof(BarricadeInteractionHandler) })
                harmony.Patch(AccessTools.DeclaredMethod(type, nameof(FlagStandInteractionHandler.Interact)),
                    prefix: new HarmonyMethod(typeof(CoopBattleRallies), nameof(InteractPrefix)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(FlagPlacementPoint), "TrySpawnPlacementPointAndAttachFlag"),
                prefix: new HarmonyMethod(typeof(CoopBattleRallies), nameof(SpawnDisplacedStand)));
        }

        private static bool SpawnDisplacedStand(FlagPlacementPoint __instance) =>
            !CoopPartyCombat.Guest || !IsReplica(__instance.FlagWgo);

        private static bool IsReplica(Wgo flag) => flag != null && created.ContainsKey(flag.Data.UniqueId.Id);

        private static string FlagAt(Wgo view) => view.InteractionHandler is BarricadeInteractionHandler
            ? view.GetComponentInChildren<FlagPlacementPoint>()?.FlagWgo?.Data.UniqueId.Id ?? ""
            : view.Data.GameResStr.Get(StandFlag) ?? "";

        private static bool InteractPrefix(WGOInteractionHandlerBase __instance, ref bool __result)
        {
            if (!CoopPartyCombat.Guest || !(AssignedWgo.GetValue(__instance) is Wgo stand)) return true;
            if (__instance is BarricadeInteractionHandler && stand.GetComponentInChildren<FlagPlacementPoint>() == null) return true;
            if (!IsReplica(MainGame.PlayerController.attachedWgo) && !created.ContainsKey(FlagAt(stand))) return true;
            if (!CoopPartyRules.LeaderOnly) CoopPartyCombat.RequestRallyInteraction(stand.Data.UniqueId.Id);
            __result = true;
            return false;
        }

        private static IEnumerable<(Wgo Stand, Wgo Flag)> Squads() => Controller.CurrentLevel.AlliesSpawns
            .Select(spawn => (Stand: StandField.GetValue(spawn) as Wgo, Flag: FlagField.GetValue(spawn) as Wgo))
            .Where(squad => squad.Flag != null).Take(MaxRallies);

        private static IEnumerable<Wgo> Stands() => Controller.FlagStandComponents
            .Where(component => component != null).Select(component => component.StandWgo)
            .Concat(Squads().Select(squad => squad.Stand)).Where(stand => stand != null).Distinct();

        internal static void Interact(ulong peer, string id)
        {
            var body = FindPlayerBody(peer);
            if (body == null || !Guid.TryParse(id, out _)) return;
            var stand = GameScene.GetWgoViewGlobal(SGuid.Parse(id));
            if (stand == null || !stand.gameObject.activeInHierarchy || CoopSceneSync.SceneOf(peer) != stand.Data.WorldId ||
                Vector3.Distance(body.transform.position, stand.transform.position) > 2.6f) return;
            var interaction = stand.InteractionHandler;
            if (interaction is BarricadeInteractionHandler)
            {
                if (stand.GetComponentInChildren<FlagPlacementPoint>() == null) return;
            }
            else if (!(interaction is FlagStandInteractionHandler) || !Stands().Contains(stand)) return;
            guestCarriers.TryGetValue(peer, out var carrying);
            string currentFlag = FlagAt(stand);
            if (!string.IsNullOrEmpty(currentFlag) && !Squads().Any(squad => squad.Flag.Data.UniqueId.Id == currentFlag)) return;
            if (carrying.Flag == null && string.IsNullOrEmpty(currentFlag)) return;
            ApplyStandInteraction(peer, interaction, carrying);
        }

        private static void ApplyStandInteraction(ulong peer, IWGOInteractionHandler interaction, (Wgo Flag, string Style) carrying)
        {
            // The native stand handles its links, variation, and capture binding using the
            // controller passed to it. Preserve the local keeper's flag around that operation.
            var local = MainGame.PlayerController;
            var before = local.attachedWgo;
            string beforeStyle = before != null ? local.View.Banner.GetCurVariationId() : "";
            local.attachedWgo = carrying.Flag;
            try
            {
                local.View.Banner.Show(carrying.Flag != null, carrying.Style);
                if (!interaction.Interact(local)) return;
                if (local.attachedWgo != null)
                    guestCarriers[peer] = (local.attachedWgo, local.View.Banner.GetCurVariationId());
                else guestCarriers.Remove(peer);
                nextSend = 0;
            }
            finally
            {
                local.attachedWgo = before;
                local.View.Banner.Show(before != null, beforeStyle);
            }
        }

        private static Wgo DestinationFor(Wgo flag, Wgo[] stands)
        {
            var attached = flag.GetComponentInChildren<AgentsGroupFlagController>()?.AttachedSGuid;
            if (!SGuid.IsNullOrEmpty(attached))
            {
                var barricade = GameScene.GetWgoViewGlobal(attached);
                if (barricade != null && barricade.InteractionHandler is BarricadeInteractionHandler &&
                    barricade.GetComponentInChildren<FlagPlacementPoint>()?.FlagWgo == flag) return barricade;
            }
            return stands.FirstOrDefault(stand => FlagAt(stand) == flag.Data.UniqueId.Id);
        }

        internal static void ReturnFlag(ulong peer)
        {
            if (Controller.CurrentLevel == null) return;
            bool localCarrier = NetworkManager.Singleton?.LocalClientId == peer;
            var player = MainGame.PlayerController;
            guestCarriers.TryGetValue(peer, out var carrying);
            var flag = localCarrier ? player?.attachedWgo : carrying.Flag;
            if (flag == null) { guestCarriers.Remove(peer); return; }
            var squad = Squads().FirstOrDefault(candidate => candidate.Flag == flag);
            if (localCarrier && squad.Flag == null) return;
            var home = squad.Stand;
            var stand = home != null && string.IsNullOrEmpty(home.Data.GameResStr.Get(StandFlag)) ? home : Stands()
                .Where(candidate => string.IsNullOrEmpty(candidate.Data.GameResStr.Get(StandFlag)))
                .OrderBy(candidate => (candidate.Data.Position - flag.Data.Position).sqrMagnitude).FirstOrDefault();
            if (!(stand?.InteractionHandler is FlagStandInteractionHandler interaction)) return;
            if (localCarrier)
            {
                if (interaction.Interact(player)) nextSend = 0;
            }
            else ApplyStandInteraction(peer, interaction, carrying);
        }

        internal static void Broadcast(NetworkManager net, byte kind, int generation)
        {
            var nextBanners = new HashSet<PlayerView>();
            foreach (var entry in guestCarriers.ToArray())
            {
                if (!CoopSession.MemberIds.Contains(entry.Key)) { ReturnFlag(entry.Key); continue; }
                var body = FindPlayerBody(entry.Key);
                if (entry.Value.Flag == null || body == null) continue;
                entry.Value.Flag.Data.Position = body.transform.position;
                ShowBanner(body, entry.Value.Style, nextBanners);
            }
            UpdateBanners(nextBanners);
            if (Time.unscaledTime < nextSend || Controller.CurrentLevel == null) return;
            nextSend = Time.unscaledTime + 0.35f;
            var squads = Squads().ToArray();
            var stands = Stands().ToArray();
            var local = MainGame.PlayerController;
            using (var writer = new FastBufferWriter(4096, Allocator.Temp))
            {
                writer.WriteValueSafe(kind); writer.WriteValueSafe(generation);
                writer.WriteValueSafe((byte)squads.Length);
                foreach (var squad in squads)
                {
                    var flag = squad.Flag;
                    ulong carrier = NoCarrier;
                    string style = flag.Data.MainWgoPartData.variationId;
                    if (flag == local.attachedWgo)
                    {
                        carrier = net.LocalClientId;
                        style = local.View.Banner.GetCurVariationId();
                    }
                    else
                    {
                        var peer = guestCarriers.FirstOrDefault(entry => entry.Value.Flag == flag);
                        if (peer.Value.Flag != null) { carrier = peer.Key; style = peer.Value.Style; }
                    }
                    WriteObject(writer, flag);
                    WriteObject(writer, squad.Stand);
                    // A destroyed barricade can create a stand that did not exist on the guest.
                    WriteObject(writer, carrier == NoCarrier ? DestinationFor(flag, stands) : null);
                    writer.WriteValueSafe(carrier);
                    writer.WriteValueSafe(new FixedString64Bytes(style ?? ""));
                }
                foreach (ulong member in CoopSession.MemberIds)
                    if (member != net.LocalClientId)
                        net.CustomMessagingManager.SendNamedMessage(CoopPartyCombat.CombatMessage, member, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static void WriteObject(FastBufferWriter writer, Wgo view)
        {
            writer.WriteValueSafe(new FixedString64Bytes(view == null ? "" : view.Data.UniqueId.Id));
            writer.WriteValueSafe(new FixedString64Bytes(view == null ? "" : view.Id));
            writer.WriteValueSafe(view == null ? Vector3.zero : view.Data.Position);
        }

        private static Wgo ReadObject(ref FastBufferReader reader, WGODef.InteractionType interaction, out Vector3 position,
            bool allowBarricade = false)
        {
            reader.ReadValueSafe(out FixedString64Bytes id);
            reader.ReadValueSafe(out FixedString64Bytes definition);
            reader.ReadValueSafe(out position);
            string key = id.ToString();
            string type = definition.ToString();
            if (!Guid.TryParse(key, out _)) return null;
            // Squad spawns use test_flag for their movable banner, whose stand owns the prompt.
            bool squadBanner = interaction == WGODef.InteractionType.Flag && type == "test_flag";
            var actual = GameBalance.Me.GetDataOrNull<WGODef>(type)?.interactionType;
            if (!squadBanner && actual != interaction && !(allowBarricade && actual == WGODef.InteractionType.Barricade)) return null;
            var scene = MainGame.PlayerController.CurrentGameScene;
            var existing = GameScene.GetWgoViewGlobal(SGuid.Parse(key));
            if (existing != null && existing.Id == type && existing.Data.WorldId == scene.Id) return existing;
            // Barricades are created by the shared build path. The rally only links to them.
            if (actual == WGODef.InteractionType.Barricade || MainGame.WorldData.GetWgoData(SGuid.Parse(key)) != null ||
                created.Count >= 3 * MaxRallies) return null;
            var data = new WgoData(type, position, MainGame.PlayerData.currentGameSceneId, "", isTempObject: true);
            IdField.SetValue(data, SGuid.Parse(key));
            var view = scene.AddWgoData(data);
            if (view != null)
            {
                view.UpdateFlag(ChunkingIgnoreType.Fighting, newValue: true);
                created[key] = view;
            }
            return view;
        }

        internal static void Receive(ref FastBufferReader reader)
        {
            reader.ReadValueSafe(out byte count);
            if (count > MaxRallies) return;
            var used = new HashSet<Wgo>();
            var nextLinks = new HashSet<Wgo>();
            var nextBanners = new HashSet<PlayerView>();
            var local = MainGame.PlayerController;
            Wgo localFlag = null;
            string styleForLocal = null;
            for (int i = 0; i < count; i++)
            {
                var flag = ReadObject(ref reader, WGODef.InteractionType.Flag, out var flagPosition);
                var startingStand = ReadObject(ref reader, WGODef.InteractionType.FlagStand, out _);
                var destination = ReadObject(ref reader, WGODef.InteractionType.FlagStand, out _, allowBarricade: true);
                reader.ReadValueSafe(out ulong carrier);
                reader.ReadValueSafe(out FixedString64Bytes variation);
                if (startingStand != null) used.Add(startingStand);
                if (destination != null) used.Add(destination);
                if (flag == null) continue;
                used.Add(flag);
                string style = variation.ToString();
                bool heldLocally = carrier == NetworkManager.Singleton.LocalClientId;
                if (heldLocally) { localFlag = flag; styleForLocal = style; }
                else
                {
                    flag.Data.Position = flagPosition;
                    if (carrier != NoCarrier) ShowBanner(FindPlayerBody(carrier), style, nextBanners);
                }
                if (!heldLocally && flag.Data.MainWgoPartData.variationId != (carrier == NoCarrier ? style : "empty"))
                {
                    flag.Data.ApplyWgoPartState(carrier == NoCarrier ? style : "empty", 0);
                    flag.SetInteractableCollidersState(carrier == NoCarrier);
                    if (carrier != NoCarrier) flag.SetLayerToAllColliders(26);
                }
                if (destination == null) continue;
                if (destination.InteractionHandler is BarricadeInteractionHandler &&
                    destination.GetComponentInChildren<FlagPlacementPoint>() is FlagPlacementPoint point)
                {
                    nextLinks.Add(destination);
                    if (point.FlagWgo == flag) continue;
                    point.FlagWgo = flag;
                    destination.DrawWidgets();
                }
                else if (destination.InteractionHandler is FlagStandInteractionHandler)
                {
                    nextLinks.Add(destination);
                    if (destination.Data.GameResStr.Get(StandFlag) == flag.Data.UniqueId.Id) continue;
                    destination.Data.GameResStr.Set(StandFlag, flag.Data.UniqueId.Id);
                    var stand = destination.GetComponentInChildren<FlagStandComponent>();
                    if (stand != null) { stand.AttachFlag(flag, bindCapturePoint: false); stand.TryToSyncFlagPosition(); }
                    destination.DrawWidgets();
                }
            }
            if (localFlag != local.attachedWgo && (localFlag != null || local.attachedWgo != null && created.ContainsValue(local.attachedWgo)))
            {
                if (local.attachedWgo != null) local.RemoveTheFlag();
                if (localFlag != null)
                {
                    localFlag.Data.ApplyWgoPartState(styleForLocal, 0);
                    local.AttachTheFlag(localFlag);
                }
            }
            foreach (var stand in linkedStands.Except(nextLinks)) ClearLink(stand);
            linkedStands.Clear(); linkedStands.UnionWith(nextLinks);
            UpdateBanners(nextBanners);
            foreach (var pair in created.Where(entry => entry.Value == null || !used.Contains(entry.Value)).ToArray())
            {
                if (pair.Value != null) pair.Value.RemoveWithData();
                created.Remove(pair.Key);
            }
        }

        private static PlayerPhysicalBody FindPlayerBody(ulong id)
        {
            foreach (var body in CoopBodies.All().OfType<PlayerPhysicalBody>())
                if (body != null && CoopHud.TryResolveClientId(CoopDiagnostics.GetMember(body, "playerData"), out ulong owner) && owner == id)
                    return body;
            return null;
        }

        private static void ShowBanner(PlayerPhysicalBody body, string style, HashSet<PlayerView> banners)
        {
            if (body == null || string.IsNullOrEmpty(style)) return;
            var view = body.GetComponentInChildren<PlayerView>(true);
            if (view?.Banner == null) return;
            if (!shownBanners.Contains(view) || !view.Banner.IsVisible || view.Banner.GetCurVariationId() != style) view.Banner.Show(true, style);
            banners.Add(view);
        }

        private static void UpdateBanners(HashSet<PlayerView> banners)
        {
            foreach (var view in shownBanners.Except(banners)) if (view != null) view.Banner.Show(false);
            shownBanners.Clear(); shownBanners.UnionWith(banners);
        }

        private static void ClearLink(Wgo stand)
        {
            if (stand == null) return;
            if (stand.InteractionHandler is BarricadeInteractionHandler &&
                stand.GetComponentInChildren<FlagPlacementPoint>() is FlagPlacementPoint point) point.FlagWgo = null;
            else
            {
                stand.GetComponentInChildren<FlagStandComponent>()?.DetachFlag();
                stand.Data.GameResStr.Set(StandFlag, string.Empty);
            }
            stand.DrawWidgets();
        }

        internal static void DetachReplicatedBanner()
        {
            var local = MainGame.PlayerController;
            if (local == null || local.attachedWgo == null || !created.ContainsValue(local.attachedWgo)) return;
            local.attachedWgo = null;
            local.View.Banner.Show(false);
        }

        internal static void Reset()
        {
            DetachReplicatedBanner();
            foreach (var stand in linkedStands) ClearLink(stand);
            foreach (var view in shownBanners) if (view != null) view.Banner.Show(false);
            foreach (var view in created.Values) if (view != null) view.RemoveWithData();
            nextSend = 0;
            created.Clear(); linkedStands.Clear(); shownBanners.Clear(); guestCarriers.Clear();
        }
    }
}

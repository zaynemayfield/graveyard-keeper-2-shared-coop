using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Processes a body move once without reserving the table or grave.</summary>
    internal static class CoopBodySync
    {
        internal const string Message = "GK2Coop.BodyMove.v2";
        private const byte Insert = 0, Take = 1, Exhume = 2, Reward = 3, PrepareResurrection = 4, ResurrectionState = 5,
            Discard = 6, RiverState = 7;
        private const int Limit = 65536;
        private static readonly Dictionary<string, float> pending = new Dictionary<string, float>();
        private static readonly HashSet<string> discarded = new HashSet<string>();
        private static readonly Dictionary<string, (ulong sender, SGuid receiver)> guestDisposals =
            new Dictionary<string, (ulong sender, SGuid receiver)>();
        private static readonly Dictionary<CraftElementBase, ulong> remoteWorkers = new Dictionary<CraftElementBase, ulong>();
        private static ManualLogSource log;
        private static AccessTools.FieldRef<WGOInteractionHandlerBase, Wgo> assignedWgo;
        private static MethodInfo canEmbalm;
        private static AccessTools.FieldRef<UIResurrectionWindowData, MultiInventory> resurrectionInventory;
        private static WgoData extractingAt;
        private static ulong? extractingFor;
        private static bool installed;

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            assignedWgo = AccessTools.FieldRefAccess<WGOInteractionHandlerBase, Wgo>("assignedWgo");
            canEmbalm = AccessTools.Method(typeof(UIEmbalmWindowData), "CanEmbalm");
            resurrectionInventory = AccessTools.FieldRefAccess<UIResurrectionWindowData, MultiInventory>("currentMultiInventory");
            harmony.Patch(AccessTools.Method(typeof(AutopsyInteractionHandler), nameof(AutopsyInteractionHandler.Interact)),
                prefix: Patch(nameof(InsertAtTable)));
            harmony.Patch(AccessTools.Method(typeof(EmbalmInteractionHandler), nameof(EmbalmInteractionHandler.Interact)),
                prefix: Patch(nameof(InsertAtTable)));
            harmony.Patch(AccessTools.Method(typeof(CrematoriumInteractionHandler), nameof(CrematoriumInteractionHandler.Interact)),
                prefix: Patch(nameof(InsertAtCrematorium)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ChoirPlaceInteractionHandler), nameof(ChoirPlaceInteractionHandler.Interact)),
                prefix: Patch(nameof(InsertAtChoir)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ChoirPlaceInteractionHandler), nameof(ChoirPlaceInteractionHandler.Interact2)),
                prefix: Patch(nameof(TakeFromChoir)), postfix: Patch(nameof(ShareChoir)));
            harmony.Patch(AccessTools.Method(typeof(RiverDumpInteractionHandler), nameof(RiverDumpInteractionHandler.Interact)),
                prefix: Patch(nameof(RequestRiverDisposal)));
            harmony.Patch(AccessTools.Method(typeof(RiverDropSystem), nameof(RiverDropSystem.BeginDump)),
                postfix: Patch(nameof(ShareNativeRiverDisposal)));
            harmony.Patch(AccessTools.Method(typeof(ResurrectionInteractionHandler), nameof(ResurrectionInteractionHandler.Interact)),
                prefix: Patch(nameof(InteractAtResurrection)), postfix: Patch(nameof(ShareResurrectionTable)));
            harmony.Patch(AccessTools.Method(typeof(UIResurrectionWindowData), "PrepareResurrection"),
                prefix: Patch(nameof(RequestResurrection)), postfix: Patch(nameof(ResurrectionPrepared)));
            harmony.Patch(AccessTools.Method(typeof(UIResurrectionWindowData), "TakeBody"),
                prefix: Patch(nameof(TakeFromResurrection)), postfix: Patch(nameof(ResurrectionBodyTaken)));
            harmony.Patch(AccessTools.Method(typeof(CustomInteractionHandler), nameof(CustomInteractionHandler.Interact), new[] { typeof(PlayerController) }),
                prefix: Patch(nameof(InsertAtGrave)));
            harmony.Patch(AccessTools.Method(typeof(UIAutopsyWindowData), "TakeBody"),
                prefix: Patch(nameof(TakeFromTable)), postfix: Patch(nameof(TableTakeFinished)));
            harmony.Patch(AccessTools.Method(typeof(UIAutopsyWindowData), "TryInsertMainOrgan"), prefix: Patch(nameof(InsertOrgan)));
            harmony.Patch(AccessTools.Method(typeof(UIAutopsyWindowData), "TryChangeMainOrgan"), prefix: Patch(nameof(ChangeOrgan)));
            harmony.Patch(AccessTools.Method(typeof(UIEmbalmWindowData), "TakeBody"),
                prefix: Patch(nameof(TakeFromEmbalmTable)), postfix: Patch(nameof(EmbalmTableTakeFinished)));
            harmony.Patch(AccessTools.Method(typeof(UIEmbalmWindowData), "TryEmbalm"), prefix: Patch(nameof(TryEmbalm)));
            harmony.Patch(AccessTools.Method(typeof(UIGraveWindowData), "ExhumeBody"), prefix: Patch(nameof(ExhumeBody)));
            harmony.Patch(AccessTools.Method(typeof(PlayerData), nameof(PlayerData.DropOverheadItem), new[] { typeof(Item) }),
                prefix: Patch(nameof(CanSetDown)));
            harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.OnCraftEnd)),
                prefix: Patch(nameof(BeginAutopsyFinish)), postfix: Patch(nameof(AutopsyFinished)), finalizer: Patch(nameof(EndAutopsyFinish)));
            harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.MakeDrop), new[] { typeof(Item) }),
                prefix: Patch(nameof(CollectAutopsyResult)));
            installed = true;
        }

        private static HarmonyMethod Patch(string name) => new HarmonyMethod(typeof(CoopBodySync), name);
        internal static void ResetSession()
        {
            pending.Clear();
            discarded.Clear();
            guestDisposals.Clear();
            remoteWorkers.Clear();
            extractingAt = null;
            extractingFor = null;
        }
        internal static void NoteWork(CraftElementBase craft, ulong? worker)
        {
            if (craft == null) return;
            if (worker.HasValue) remoteWorkers[craft] = worker.Value;
            else remoteWorkers.Remove(craft);
        }
        internal static bool IsAutopsy(WgoData surface) => surface?.Definition?.interactionType == WGODef.InteractionType.Autopsy;
        internal static bool IsEmbalm(WgoData surface) => surface?.Definition?.interactionType == WGODef.InteractionType.Embalm;
        internal static bool IsCrematorium(WgoData surface) => surface?.Definition?.interactionType == WGODef.InteractionType.Crematorium;
        internal static bool IsResurrection(WgoData surface) => surface?.Definition?.interactionType == WGODef.InteractionType.ResurrectionTable;
        internal const string ResurrectionCraft = "corpse_zombie_transition";
        internal static bool IsBodyTable(WgoData surface) => IsAutopsy(surface) || IsEmbalm(surface) || IsResurrection(surface);
        private static bool IsChoir(WgoData surface) => surface?.Definition?.interactionType == WGODef.InteractionType.ChoirPlace;
        internal static bool IsSurface(WgoData surface) => IsBodyTable(surface) || IsCrematorium(surface) || CoopGraveSync.IsGrave(surface) || IsChoir(surface);
        internal static Item BodyIn(WgoData surface) => surface?.Inventory?.Data?.Inventory.FirstOrDefault(IsChoir(surface) ? (Func<Item, bool>)IsChoirWorker : IsBody);
        private static bool IsBody(Item item) => item != null && !item.IsEmpty && item.Definition.itemGroupIds.Contains("body");
        private static bool IsChoirWorker(Item item) => IsBody(item) && item.Definition.itemGroupIds.Contains("zombie");
        private static bool IsRiver(WgoData surface) => surface?.Definition?.interactionType == WGODef.InteractionType.RiverDump;
        private static bool CanDiscard(Item item) => IsBody(item) && item.Count == 1 &&
            item.Definition.itemGroupIds.Contains("corpse") && !item.HasItemsByItemType(ItemType.Demon);

        private static bool Live(out NetworkManager net)
        {
            net = NetworkManager.Singleton;
            return installed && net?.IsListening == true && net.IsConnectedClient && CoopContainerSync.Enabled;
        }

        private static bool RequestRiverDisposal(RiverDumpInteractionHandler __instance, PlayerController interactor, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost || !CoopSession.Welcomed) return true;
            var receiver = assignedWgo(__instance)?.RiverBodyReceiver;
            var surface = receiver?.Wgo?.Data;
            if (!IsRiver(surface) || !receiver.HasFlowSpline ||
                !MainGame.PlayerData.TryGetOverheadItem(CanDiscard, out var body)) return true;
            if (!receiver.GetNearestFlowPoint(interactor.View.PlayerAnimation.OverheadItemWorldPosition, out _, out float t))
                return true;

            var drop = new RiverFloatingDropData
            {
                item = body,
                wgoUniqueId = surface.UniqueId,
                worldId = surface.WorldId,
                // Nearest-point queries can overshoot the spline endpoints slightly.
                t = Mathf.Clamp01(t),
                splineWorldLengths = receiver.CopySplineWorldLengths(),
                flowSpeed = receiver.FlowSpeed,
                fallSpeed = receiver.FallSpeed
            };
            try { __result = Request(net, Discard, surface, body, PackRiverDrop(drop)); }
            catch (Exception ex) { log.LogWarning("Could not request river disposal: " + Plugin.Unwrap(ex).Message); }
            return false;
        }

        private static byte[] PackRiverDrop(RiverFloatingDropData drop) => Gzip.Compress(CoopGameSerializer.Serialize(drop));

        private static void ShareNativeRiverDisposal(Item item, RiverBodyReceiver receiver, bool __result)
        {
            if (!__result || !Live(out var net) || !net.IsHost || !IsRiver(receiver?.Wgo?.Data)) return;
            var drop = MainGame.Instance.GameSave.riverDropSystemData.floatingDrops.LastOrDefault(value => value.item == item);
            if (drop == null) return;
            discarded.Add(drop.UniqueId.Id);
            ShareRiverDrop(net, drop);
        }

        private static void ShareRiverDrop(NetworkManager net, RiverFloatingDropData drop)
        {
            try
            {
                var packed = PackRiverDrop(drop);
                if (packed.Length > Limit) return;
                foreach (ulong peer in CoopSession.MemberIds.ToArray())
                    if (peer != net.LocalClientId)
                        Send(net, peer, RiverState, true, drop.wgoUniqueId.Id, drop.UniqueId.Id, packed);
            }
            catch (Exception ex) { log.LogWarning("Could not share a river disposal: " + Plugin.Unwrap(ex).Message); }
        }

        private static void AddRiverDrop(RiverFloatingDropData drop, WgoData surface)
        {
            MainGame.Instance.GameSave.riverDropSystemData.floatingDrops.Add(drop);
            // The native scene-ready hook can display the body when the receiver is loaded.
            try
            {
                var receiver = GameScene.GetWgoViewGlobal(surface.UniqueId)?.RiverBodyReceiver;
                if (receiver != null) MainGame.Instance.riverDropSystem.HandleReceiverReady(receiver);
            }
            catch (Exception ex) { log.LogWarning("Could not display a floating body: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool DisposeOnHost(NetworkManager net, ulong sender, WgoData surface, string id, byte[] packed)
        {
            if (!IsRiver(surface)) return false;
            if (discarded.Contains(id))
                return guestDisposals.TryGetValue(id, out var previous) && previous.sender == sender && previous.receiver == surface.UniqueId;
            if (surface.IsHidden || packed.Length == 0) return false;
            if (!CoopCraftSync.CanReach(sender, surface))
            {
                var actor = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
                log.LogInfo($"River disposal at {surface.id} declined: player position {actor?.position.Value} in {CoopSceneSync.SceneOf(sender)}.");
                return false;
            }
            var drop = CoopGameSerializer.Deserialize(typeof(RiverFloatingDropData), Gzip.Decompress(packed, 512 * 1024)) as RiverFloatingDropData;
            if (drop == null || !CanDiscard(drop.item) || drop.UniqueId.Id != id || drop.splineIndex != 0 ||
                drop.wgoUniqueId != surface.UniqueId || drop.worldId != surface.WorldId || !(drop.t >= 0 && drop.t <= 1) ||
                !(drop.flowSpeed > 0 && drop.flowSpeed <= 100) || !(drop.fallSpeed >= 0 && drop.fallSpeed <= 100) ||
                drop.splineWorldLengths == null || drop.splineWorldLengths.Length < 1 || drop.splineWorldLengths.Length > 32 ||
                // The native system uses a 1 m fallback for an empty downstream spline.
                drop.splineWorldLengths.Any(length => !(length >= 0 && length <= 10000)))
            {
                log.LogInfo($"River disposal at {surface.id} declined: invalid body or flow position {drop?.t}.");
                return false;
            }
            if (MainGame.Instance.GameSave.riverDropSystemData.floatingDrops.Any(value => value.UniqueId.Id == id) ||
                MainGame.WorldData.gameSceneDataList.Any(scene =>
                    scene.droppedItems.Any(value => value.UniqueId.Id == id) ||
                    scene.wgoDataList.Any(wgo => IsSurface(wgo) && BodyIn(wgo)?.UniqueId.Id == id)) ||
                MainGame.PlayerData.TryGetOverheadItem(item => item.UniqueId.Id == id, out _))
            {
                log.LogInfo($"River disposal at {surface.id} declined: the body was already moved.");
                return false;
            }

            discarded.Add(id);
            guestDisposals[id] = (sender, surface.UniqueId);
            AddRiverDrop(drop, surface);
            MainGame.PlayerData.SubRes("cur_bodies_count", 1f);
            if (MainGame.PlayerData.CurrentWorldZoneData?.Definition?.id == "morgue")
                GUIElements.Instance.WorldZoneWidget.Draw(new WorldZoneWidgetData());
            ShareRiverDrop(net, drop);
            return true;
        }

        private static bool InsertAtTable(WGOInteractionHandlerBase __instance, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost) return true;
            var table = assignedWgo(__instance)?.Data;
            if (table == null || table.CraftComponent.IsStarted || BodyIn(table) != null ||
                !MainGame.PlayerData.TryGetOverheadItem(item => IsBody(item) && !item.HasItemsByItemType(ItemType.Demon), out var body)) return true;
            __result = Request(net, Insert, table, body);
            return false;
        }

        private static bool InsertAtGrave(CustomInteractionHandler __instance, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost) return true;
            var grave = assignedWgo(__instance)?.Data;
            if (!CoopGraveSync.CanInsertBody(grave) ||
                !grave.Definition.customInteraction.TryGetInteractable(grave, out var body) || !IsBody(body)) return true;
            __result = Request(net, Insert, grave, body);
            return false;
        }

        private static bool InsertAtCrematorium(CrematoriumInteractionHandler __instance, PlayerController interactor, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost || !CoopCraftSync.Enabled) return true;
            var table = assignedWgo(__instance)?.Data;
            __result = table != null && __instance.HasInteraction(interactor) &&
                MainGame.PlayerData.TryGetOverheadItem(CrematoriumCremation.IsCrematableOverhead, out var body) &&
                Request(net, Insert, table, body);
            return false;
        }

        private static bool InsertAtChoir(ChoirPlaceInteractionHandler __instance, PlayerController interactor, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost || interactor != MainGame.PlayerController) return true;
            var choir = assignedWgo(__instance)?.Data;
            if (choir == null || !interactor.PlayerData.TryGetOverheadItem(IsChoirWorker, out var worker) ||
                !choir.Inventory.CanAddItemToInventory(worker)) return true;
            __result = Request(net, Insert, choir, worker);
            return false;
        }

        private static bool TakeFromChoir(ChoirPlaceInteractionHandler __instance, PlayerController interactor, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost || interactor != MainGame.PlayerController) return true;
            var choir = assignedWgo(__instance)?.Data;
            var worker = BodyIn(choir);
            if (worker == null || !interactor.PlayerData.HasFreeOverheadSlot) return true;
            __result = Request(net, Take, choir, worker);
            return false;
        }

        private static void ShareChoir(ChoirPlaceInteractionHandler __instance, bool __result)
        {
            if (__result) TableTakeFinished(assignedWgo(__instance)?.Data);
        }

        private static bool InteractAtResurrection(ResurrectionInteractionHandler __instance, PlayerController interactor, ref bool __result)
        {
            if (!Live(out var net) || net.IsHost || interactor != MainGame.PlayerController) return true;
            var table = assignedWgo(__instance)?.Data;
            if (!IsResurrection(table) || table.CraftComponent.IsDestroyingCraftActive || table.GetGameResInt("resurrection_prepared") != 0) return true;
            var player = interactor.PlayerData;
            var current = BodyIn(table);
            if (current == null && player.TryGetOverheadItem(item => IsBody(item) && item.Definition.itemGroupIds.Contains("corpse"), out var corpse))
                __result = Request(net, Insert, table, corpse);
            else if (current?.id == "body_zombie" && player.HasFreeOverheadSlot)
                __result = Request(net, Take, table, current);
            else return true;
            return false;
        }

        private static void ShareResurrectionTable(ResurrectionInteractionHandler __instance, bool __result)
        {
            if (__result) TableTakeFinished(assignedWgo(__instance)?.Data);
        }

        private static bool TakeFromResurrection(UIResurrectionWindowData __instance, ref Item ___bodyItem) =>
            __instance.Wgo.GetGameResInt("resurrection_prepared") == 0 && TakeTableBody(__instance.Wgo, ref ___bodyItem);

        private static void ResurrectionBodyTaken(UIResurrectionWindowData __instance) => TableTakeFinished(__instance.Wgo);

        private static bool RequestResurrection(UIResurrectionWindowData __instance)
        {
            if (!Live(out var net) || net.IsHost) return true;
            var table = __instance.Wgo;
            var body = BodyIn(table);
            if (body?.id != "body_corpse" || __instance.CanStartResurrection?.Invoke() != true) return false;
            var payload = Encoding.UTF8.GetBytes(__instance.Collar.UniqueId.Id + "\n" +
                (__instance.ZombieNameRandomed ? "1" : "0") + "\n" + (__instance.ZombieName ?? ""));
            if (payload.Length > 512) return false;
            CoopPlayerProfiles.UploadNow("resurrection preparation");
            Request(net, PrepareResurrection, table, body, payload);
            return false;
        }

        private static void ResurrectionPrepared(UIResurrectionWindowData __instance)
        {
            if (!Live(out var net) || !net.IsHost || __instance.Wgo.GetGameResInt("resurrection_prepared") == 0) return;
            var table = __instance.Wgo;
            CoopContainerSync.ShareWorkSurface(net, table);
            PublishResurrection(net, table);
        }

        private static void PublishResurrection(NetworkManager net, WgoData table, ulong? target = null)
        {
            var body = BodyIn(table);
            var zombie = body?.id == "body_zombie" ? MainGame.ZombieSystemData.GetZombie(body.UniqueId) : null;
            if (zombie == null) return;
            try
            {
                var packed = Gzip.Compress(CoopGameSerializer.Serialize(zombie));
                if (packed.Length > Limit) return;
                bool prepared = table.GetGameResInt("resurrection_prepared") != 0;
                foreach (ulong peer in CoopSession.MemberIds)
                    if (peer != net.LocalClientId && (!target.HasValue || target.Value == peer))
                        Send(net, peer, ResurrectionState, prepared, table.UniqueId.Id, body.UniqueId.Id, packed);
            }
            catch (Exception ex) { log.LogWarning("Could not share resurrection state: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void SendResurrectionSnapshot(ulong target)
        {
            if (!Live(out var net) || !net.IsHost) return;
            foreach (var table in MainGame.WorldData?.GetWgoDataList("resurrection_table_1") ?? Enumerable.Empty<WgoData>())
                PublishResurrection(net, table, target);
        }

        internal static bool StartPreparedResurrection(WgoData table)
        {
            var body = BodyIn(table);
            if (table.GetGameResInt("resurrection_prepared") != 1 || body?.id != "body_zombie" ||
                MainGame.ZombieSystemData.GetZombie(body.UniqueId) == null) return false;
            // Preparation has already paid the supplies. The native power event starts a job with no requirements.
            var craft = new CraftElement(ResurrectionCraft, 1, new List<NeedItemData>(), new CraftParamsData(ResurrectionCraft, new GameRes()));
            if (!table.CraftComponent.TryStartCraft(craft)) return false;
            MainGame.PlayerData.AddRes("cur_zombies_count", 1f);
            MainGame.PlayerData.SetRes("resurrection_has_power", 0f);
            return true;
        }

        private static bool TakeFromTable(WgoData ___autopsyTable, ref Item ___bodyItem) => TakeTableBody(___autopsyTable, ref ___bodyItem);
        private static bool TakeFromEmbalmTable(WgoData ___table, ref Item ___bodyItem) => TakeTableBody(___table, ref ___bodyItem);

        private static bool TakeTableBody(WgoData table, ref Item bodyItem)
        {
            if (!Live(out var net)) return true;
            var current = BodyIn(table);
            if (bodyItem == null || current == null || current.UniqueId.Id != bodyItem.UniqueId.Id ||
                table.CraftComponent.IsStarted) return false;
            if (!net.IsHost)
            {
                Request(net, Take, table, current);
                return false;
            }
            bodyItem = current;
            return !MainGame.PlayerData.TryGetOverheadItem(item => item.UniqueId.Id == current.UniqueId.Id, out _);
        }

        private static void TableTakeFinished(WgoData ___autopsyTable)
        {
            if (Live(out var net) && net.IsHost && ___autopsyTable != null)
                CoopContainerSync.ShareWorkSurface(net, ___autopsyTable);
        }

        private static void EmbalmTableTakeFinished(WgoData ___table) => TableTakeFinished(___table);

        private static bool InsertOrgan(UIItemCell itemCell, WgoData ___autopsyTable) =>
            OpenOrganCraft(itemCell.DisplayingItem, ___autopsyTable, AutopsyTypeCraft.InsertOrgan);

        private static bool ChangeOrgan(UIItemCell itemCell, WgoData ___autopsyTable) =>
            OpenOrganCraft(itemCell.DisplayingItem, ___autopsyTable, AutopsyTypeCraft.ChangeOrgan);

        private static bool OpenOrganCraft(Item reagent, WgoData table, AutopsyTypeCraft type)
        {
            if (!Live(out _) || !CoopCraftSync.Enabled || reagent == null || reagent.IsEmpty) return true;
            var recipe = GameBalance.GetAutopsyCraftDef(type, reagent.id);
            var body = BodyIn(table);
            if (recipe == null || body == null || !CanReplaceOrgan(body, reagent, type, out _)) return true;
            string bodyId = body.UniqueId.Id;
            LazyUI.GetWindow<UIMultiInventoryWindow>().Close();
            var data = new UICraftSelectionWindowData(table, recipe, null, (definition, needs, parameters, count) =>
            {
                var current = BodyIn(table);
                if (count != 1 || current?.UniqueId.Id != bodyId || !CanReplaceOrgan(current, reagent, type, out var previous)) return;
                var requirements = new List<NeedItemData>(needs) { new NeedItemData(reagent.id, 1) };
                var job = new CraftElement(recipe.id, 1, requirements, parameters);
                if (previous != null)
                {
                    job.ParamsData.selectedOrganTypeForChange = reagent.Definition.type;
                    job.SetCustomItems(new List<Item> { previous });
                }
                // Let the station debit the organ only when the shared craft starts.
                if (table.CraftComponent.TryStartCraft(job)) LazyUI.GetWindow<UIAutopsyWindow>().Close();
            });
            LazyUI.GetWindow<UICraftSelectionWindow>().Open(data);
            return false;
        }

        internal static bool CanReplaceOrgan(Item body, Item reagent, AutopsyTypeCraft type, out Item previous)
        {
            previous = null;
            if (body == null || reagent.Definition.isOrganMistake) return false;
            var zombie = MainGame.ZombieSystemData.GetZombie(body.UniqueId);
            var existing = body.GetItemByType(reagent.Definition.type);
            if (type == AutopsyTypeCraft.InsertOrgan) return existing.IsEmpty && (zombie == null || zombie.CanAddItemToBody(reagent));
            if (zombie == null || existing.IsEmpty || !zombie.CanChangeItemInBody(existing, reagent)) return false;
            previous = existing;
            return true;
        }

        private static bool TryEmbalm(UIItemCell itemCell, WgoData ___table)
        {
            if (!Live(out _) || !CoopCraftSync.Enabled) return true;
            var reagent = itemCell.DisplayingItem;
            if (reagent == null || reagent.IsEmpty || reagent.Definition.type != ItemType.Embalm) return false;
            var recipe = GameBalance.GetAutopsyCraftDef(AutopsyTypeCraft.Embalm, reagent.id);
            var craft = EmbalmElement(___table, recipe, reagent.id);
            // The reagent is part of the craft payment. Native UI would also debit it when a
            // stale click fails, or before a guest's request has been accepted by the host.
            if (craft != null && ___table.CraftComponent.TryStartCraft(craft))
            {
                LazyUI.GetWindow<UIMultiInventoryWindow>().Close();
                LazyUI.GetWindow<UIEmbalmWindow>().Close();
            }
            return false;
        }

        internal static CraftElement EmbalmElement(WgoData table, CraftDef recipe, string reagentId)
        {
            if (recipe == null || !IsEmbalm(table) || string.IsNullOrEmpty(reagentId) || table.CraftComponent.IsStarted ||
                BodyIn(table) == null || GameBalance.GetAutopsyCraftDef(AutopsyTypeCraft.Embalm, reagentId)?.id != recipe.id)
                return null;
            var reagent = new Item(reagentId);
            if (!(bool)canEmbalm.Invoke(new UIEmbalmWindowData(table), new object[] { reagent })) return null;
            var job = new CraftElement(recipe.id, 1, new List<NeedItemData> { new NeedItemData(reagentId, 1) }, new CraftParamsData(recipe.id, new GameRes()));
            job.SetCustomItems(new List<Item> { reagent });
            return job;
        }

        private static bool ExhumeBody(UIGraveWindowData __instance)
        {
            if (!Live(out var net)) return true;
            var grave = __instance.WgoData;
            var body = BodyIn(grave);
            if (!CanExhume(grave) || body == null) return false;
            if (net.IsHost) return true;
            Request(net, Exhume, grave, body);
            return false;
        }

        private static bool CanExhume(WgoData grave) => grave?.id == "grave_ground" &&
            !grave.AdditionalWgoPartsData.Any(part =>
            {
                var def = GameBalance.Me.GetDataOrNull<ItemDef>(part.id);
                return def != null && (def.itemGroupIds.Contains("gravetop") || def.itemGroupIds.Contains("gravebot"));
            });

        private static bool CanSetDown(Item item) => item == null ||
            !pending.TryGetValue(item.UniqueId.Id, out float until) || until < Time.unscaledTime;

        private static bool Request(NetworkManager net, byte kind, WgoData surface, Item body, byte[] metadata = null)
        {
            if (pending.TryGetValue(body.UniqueId.Id, out float until) && until >= Time.unscaledTime) return true;
            try
            {
                byte[] packed = kind == Insert ? Gzip.Compress(CoopGameSerializer.Serialize(body)) : metadata ?? Array.Empty<byte>();
                if (packed.Length > Limit) return false;
                pending[body.UniqueId.Id] = Time.unscaledTime + 8f;
                Send(net, NetworkManager.ServerClientId, kind, false, surface.UniqueId.Id, body.UniqueId.Id, packed);
                return true;
            }
            catch (Exception ex)
            {
                pending.Remove(body.UniqueId.Id);
                log.LogWarning("Could not request a body move: " + Plugin.Unwrap(ex).Message);
                return false;
            }
        }

        private static void Send(NetworkManager net, ulong target, byte kind, bool accepted, string surface, string body, byte[] packed)
        {
            using (var writer = new FastBufferWriter(256 + packed.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(kind);
                writer.WriteValueSafe(accepted);
                writer.WriteValueSafe(new FixedString64Bytes(surface));
                writer.WriteValueSafe(new FixedString64Bytes(body));
                writer.WriteValueSafe(packed.Length);
                if (packed.Length > 0) writer.WriteBytesSafe(packed, packed.Length);
                net.CustomMessagingManager.SendNamedMessage(Message, target, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Live(out var net) || (net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId)) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                reader.ReadValueSafe(out bool accepted);
                reader.ReadValueSafe(out FixedString64Bytes surfaceText);
                reader.ReadValueSafe(out FixedString64Bytes bodyText);
                reader.ReadValueSafe(out int length);
                if (kind > RiverState || net.IsHost && (kind == Reward || kind == ResurrectionState || kind == RiverState) ||
                    length < 0 || length > Limit) return;
                var packed = new byte[length];
                if (length > 0) reader.ReadBytesSafe(ref packed, length);
                string id = bodyText.ToString();
                string surfaceId = surfaceText.ToString();
                if (net.IsHost)
                {
                    var surface = CoopContainerSync.WorldObject(surfaceId) as WgoData;
                    if (kind == Discard)
                    {
                        bool disposed = DisposeOnHost(net, sender, surface, id, packed);
                        Send(net, sender, kind, disposed, surfaceId, id, Array.Empty<byte>());
                        return;
                    }
                    byte[] output = Array.Empty<byte>();
                    bool applied = IsSurface(surface) && CoopCraftSync.CanReach(sender, surface) &&
                        ApplyHost(sender, kind, surface, id, packed, out output);
                    Send(net, sender, kind, applied, surfaceId, id, output);
                    if (!applied && IsSurface(surface)) CoopContainerSync.SendWorkSurface(sender, surfaceId);
                    return;
                }
                if (kind == RiverState)
                {
                    var surface = CoopContainerSync.WorldObject(surfaceId) as WgoData;
                    if (!accepted || !IsRiver(surface) || length == 0 || discarded.Contains(id)) return;
                    var drop = CoopGameSerializer.Deserialize(typeof(RiverFloatingDropData), Gzip.Decompress(packed)) as RiverFloatingDropData;
                    if (drop?.UniqueId.Id != id || drop.wgoUniqueId != surface.UniqueId || drop.worldId != surface.WorldId) return;
                    discarded.Add(id);
                    if (!MainGame.Instance.GameSave.riverDropSystemData.floatingDrops.Any(value => value.UniqueId.Id == id))
                        AddRiverDrop(drop, surface);
                    return;
                }
                if (kind == ResurrectionState)
                {
                    var table = CoopContainerSync.WorldObject(surfaceId) as WgoData;
                    if (!IsResurrection(table) || length == 0) return;
                    var zombie = CoopGameSerializer.Deserialize(typeof(ZombieWgoData), Gzip.Decompress(packed)) as ZombieWgoData;
                    if (zombie?.UniqueId.Id != id) return;
                    CoopZombieSync.StoreDrop(zombie, table.WorldId, table.Position);
                    table.SetGameRes("resurrection_prepared", accepted ? 1 : 0);
                    GameScene.GetWgoViewGlobal(table.UniqueId)?.DrawWidgets();
                    return;
                }
                if (!accepted || MainGame.PlayerData == null) { pending.Remove(id); return; }
                var player = MainGame.PlayerData;
                if (kind == Reward)
                {
                    var item = CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(packed)) as Item;
                    if (item == null || item.IsEmpty || item.UniqueId.Id != id || item.Definition.itemSize != ItemSize.Small) return;
                    if (!player.inventory.AddItemToInventory(item) && !item.IsEmpty)
                        MainGame.Instance.dropSystem.DropItem(item, player.currentGameSceneId, player.position.Value);
                }
                else if (!pending.Remove(id)) return;
                else if (kind == Insert || kind == Discard)
                {
                    if (player.TryGetOverheadItem(item => item.UniqueId.Id == id, out var carried)) player.RemoveOverheadItem(carried);
                }
                else if (kind == Take)
                {
                    var taken = CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(packed)) as Item;
                    if (!IsBody(taken) || taken.UniqueId.Id != id || player.TryGetOverheadItem(item => item.UniqueId.Id == id, out _)) return;
                    if (player.HasFreeOverheadSlot) player.AddOverheadItem(taken);
                    else MainGame.Instance.dropSystem.DropItem(taken, player.currentGameSceneId, player.position.Value);
                    var surface = CoopContainerSync.WorldObject(surfaceId) as WgoData;
                    if (IsResurrection(surface)) LazyUI.GetWindow<UIResurrectionWindow>().Close();
                    else if (IsEmbalm(surface)) LazyUI.GetWindow<UIEmbalmWindow>().Close();
                    else if (IsAutopsy(surface)) LazyUI.GetWindow<UIAutopsyWindow>().Close();
                }
                else if (kind == PrepareResurrection) LazyUI.GetWindow<UIResurrectionWindow>().Close();
                else
                {
                    player.inventory.RemoveItemById("exhume_certificate", 1);
                    LazyUI.GetWindow<UIDialogWindow>().Close();
                    LazyUI.GetWindow<UIGraveWindow>().Close();
                }
                CoopPlayerProfiles.UploadNow("body moved");
            }
            catch (Exception ex) { log.LogWarning("Could not share a body move: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool ApplyHost(ulong sender, byte kind, WgoData surface, string id, byte[] packed, out byte[] output)
        {
            output = Array.Empty<byte>();
            if (IsChoir(surface)) return MoveChoirWorker(kind, surface, id, packed, out output);
            if (surface.CraftComponent.IsStarted) return false;
            bool resurrection = IsResurrection(surface);
            if (resurrection && surface.GetGameResInt("resurrection_prepared") != 0) return false;
            var body = BodyIn(surface);
            if (kind == PrepareResurrection)
                return resurrection && body?.id == "body_corpse" && body.UniqueId.Id == id && PrepareOnHost(sender, surface, packed);
            if (kind == Insert)
            {
                bool cremation = IsCrematorium(surface);
                if (body != null || packed.Length == 0 || !IsBodyTable(surface) && !cremation && !CoopGraveSync.CanInsertBody(surface)) return false;
                var received = CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(packed)) as Item;
                if (!IsBody(received) || received.Count != 1 || received.UniqueId.Id != id ||
                    resurrection && !received.Definition.itemGroupIds.Contains("corpse") ||
                    IsBodyTable(surface) && received.HasItemsByItemType(ItemType.Demon) ||
                    cremation && (!CoopCraftSync.Enabled || !CrematoriumCremation.IsCrematableOverhead(received) ||
                        surface.CraftComponent.Status == CraftComponentStatus.ReadyToFinishAutoCraft)) return false;
                if (MainGame.WorldData.gameSceneDataList.Any(scene =>
                    scene.droppedItems.Any(drop => drop.UniqueId.Id == id) ||
                    scene.wgoDataList.Any(wgo => IsSurface(wgo) && BodyIn(wgo)?.UniqueId.Id == id)) ||
                    MainGame.PlayerData.TryGetOverheadItem(item => item.UniqueId.Id == id, out _)) return false;
                if (!surface.Inventory.AddItemToInventory(received) || BodyIn(surface)?.UniqueId.Id != id) return false;
                if (cremation)
                {
                    var recipe = surface.CraftComponent.AvailableCrafts.FirstOrDefault();
                    if (recipe == null || !surface.CraftComponent.TryStartCraft(new CraftElement(recipe.id, 1, new CraftParamsData(recipe.id, surface))))
                    {
                        surface.Inventory.RemoveItemFromInventoryByUID(received);
                        return false;
                    }
                    CrematoriumCremation.ReleaseBodyLimit(received);
                }
                CoopGraveSync.ReceivedContainer(surface);
            }
            else
            {
                if (body == null || body.UniqueId.Id != id) return false;
                if (kind == Take)
                {
                    if (!IsBodyTable(surface)) return false;
                    output = Gzip.Compress(CoopGameSerializer.Serialize(body));
                    if (output.Length > Limit || !surface.Inventory.RemoveItemFromInventoryByUID(body)) return false;
                }
                else
                {
                    var actor = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
                    if (!CanExhume(surface) || actor == null || actor.inventory.Data.GetTotalCountInInventory("exhume_certificate") < 1) return false;
                    MainGame.WorldData.ChangeWgoData(surface, "grave_exhume");
                }
            }
            GameScene.GetWgoViewGlobal(surface.UniqueId)?.DrawWidgets();
            CoopContainerSync.ShareWorkSurface(NetworkManager.Singleton, surface);
            return true;
        }

        private static bool MoveChoirWorker(byte kind, WgoData choir, string id, byte[] packed, out byte[] output)
        {
            output = Array.Empty<byte>();
            if (kind == Insert)
            {
                if (packed.Length == 0) return false;
                var incoming = CoopGameSerializer.Deserialize(typeof(Item), Gzip.Decompress(packed)) as Item;
                if (!IsChoirWorker(incoming) || incoming.Count != 1 || incoming.UniqueId.Id != id ||
                    !choir.Inventory.CanAddItemToInventory(incoming) || MainGame.PlayerData.TryGetOverheadItem(item => item.UniqueId.Id == id, out _) ||
                    MainGame.WorldData.gameSceneDataList.Any(scene => scene.droppedItems.Any(drop => drop.UniqueId.Id == id) ||
                        scene.wgoDataList.Any(surface => IsSurface(surface) && !surface.Inventory.GetItemByUniqueId(id).IsEmpty))) return false;
                if (!choir.Inventory.AddItemToInventory(incoming)) return false;
                var stored = choir.Inventory.GetItemByUniqueId(id);
                if (stored.IsEmpty) return false;
                MainGame.ZombieSystemData.GetZombie(stored.UniqueId)?.SetZombieItem(stored);
            }
            else if (kind == Take)
            {
                var current = choir.Inventory.GetItemByUniqueId(id);
                if (!IsChoirWorker(current)) return false;
                output = Gzip.Compress(CoopGameSerializer.Serialize(current));
                if (output.Length > Limit || !choir.Inventory.RemoveItemFromInventoryByUID(current, 1)) return false;
            }
            else return false;

            choir.WorldZoneData?.NotifyWgoDataChanged();
            GameScene.GetWgoViewGlobal(choir.UniqueId)?.DrawWidgets();
            CoopContainerSync.ShareWorkSurface(NetworkManager.Singleton, choir);
            return true;
        }

        private static bool PrepareOnHost(ulong sender, WgoData table, byte[] packed)
        {
            if (packed.Length == 0 || packed.Length > 512) return false;
            var fields = Encoding.UTF8.GetString(packed).Split(new[] { '\n' }, 3);
            if (fields.Length != 3 || !Guid.TryParse(fields[0], out _) || fields[1] != "0" && fields[1] != "1") return false;

            bool prepared = false;
            CoopCraftSync.RunAsClient(sender, table, "prepare resurrection", true, () =>
            {
                var supplies = new MultiInventory(MainGame.PlayerData);
                var collar = supplies.inventoryList.SelectMany(inventory => inventory.Data.Inventory)
                    .FirstOrDefault(item => item.UniqueId.Id == fields[0] && item.Definition.type == ItemType.Collar);
                if (collar == null) return;
                var previousWorker = table.Worker;
                table.ClearWorker();
                try
                {
                    var data = new UIResurrectionWindowData(table) { Collar = collar, ZombieNameRandomed = fields[1] == "1", ZombieName = fields[2] };
                    resurrectionInventory(data) = supplies;
                    if (data.CanStartResurrection?.Invoke() != true) return;
                    data.onPrepareResurrectionButtonPressed();
                    prepared = table.GetGameResInt("resurrection_prepared") != 0;
                }
                finally
                {
                    table.ClearWorker();
                    if (!prepared && previousWorker != null) table.TrySetWorker(previousWorker);
                }
            });
            return prepared;
        }

        private static void BeginAutopsyFinish(WgoData __instance, CraftElementBase ce, out (WgoData surface, ulong? worker) __state)
        {
            __state = (extractingAt, extractingFor);
            if (ce?.Def is CraftDef recipe && Live(out var net) && net.IsHost &&
                (recipe.autopsyTypeCraft == AutopsyTypeCraft.ExtractOrgan || recipe.autopsyTypeCraft == AutopsyTypeCraft.PocketExtract))
            {
                extractingAt = __instance;
                extractingFor = remoteWorkers.TryGetValue(ce, out ulong worker) ? worker : (ulong?)null;
            }
        }

        private static void EndAutopsyFinish((WgoData surface, ulong? worker) __state)
        {
            extractingAt = __state.surface;
            extractingFor = __state.worker;
        }

        private static bool CollectAutopsyResult(WgoData __instance, Item item)
        {
            if (!ReferenceEquals(extractingAt, __instance) || item == null || item.IsEmpty || item.Definition.itemSize != ItemSize.Small)
                return true;
            var player = extractingFor.HasValue ? CoopDropSync.ResolvePlayerDataFor(extractingFor.Value) as PlayerData : MainGame.PlayerData;
            var bag = player?.inventory;
            if (bag == null || bag.Data.CanAddItemCountToInventory(item) < item.Count) return true;
            if (!extractingFor.HasValue) return !bag.AddItemToInventory(item);
            byte[] packed = Gzip.Compress(CoopGameSerializer.Serialize(item));
            if (packed.Length > Limit) return true;
            Send(NetworkManager.Singleton, extractingFor.Value, Reward, true, __instance.UniqueId.Id, item.UniqueId.Id, packed);
            return false;
        }

        private static void AutopsyFinished(WgoData __instance, CraftElementBase ce)
        {
            if (ce?.Def is CraftDef recipe && (recipe.autopsyTypeCraft != AutopsyTypeCraft.None || IsCrematorium(__instance) || IsResurrection(__instance)) &&
                Live(out var net) && net.IsHost)
            {
                remoteWorkers.Remove(ce);
                CoopContainerSync.ShareWorkSurface(net, __instance);
                if (IsResurrection(__instance)) PublishResurrection(net, __instance);
            }
        }

        internal static void RefreshWindow(WgoData surface)
        {
            if (IsEmbalm(surface))
            {
                var embalm = LazyUI.GetWindow<UIEmbalmWindow>();
                var data = AccessTools.Field(typeof(UIEmbalmWindow), "data");
                if (embalm?.IsShown == true && data != null && ReferenceEquals(CoopDiagnostics.GetMember(data.GetValue(embalm), "table"), surface))
                {
                    data.SetValue(embalm, new UIEmbalmWindowData(surface));
                    embalm.Redraw();
                }
                return;
            }
            if (!IsAutopsy(surface)) return;
            var window = LazyUI.GetWindow<UIAutopsyWindow>();
            if (window?.IsShown != true) return;
            var field = AccessTools.Field(typeof(UIAutopsyWindow), "data");
            if (field == null || !ReferenceEquals(CoopDiagnostics.GetMember(field.GetValue(window), "autopsyTable"), surface)) return;
            field.SetValue(window, new UIAutopsyWindowData(surface));
            window.Redraw();
        }

        internal static void RefreshGraveWindow(WgoData grave)
        {
            var window = LazyUI.GetWindow<UIGraveWindow>();
            if (window?.IsShown != true) return;
            var field = AccessTools.Field(typeof(UIGraveWindow), "data");
            if (!(field?.GetValue(window) is UIGraveWindowData data) || data.WgoData.UniqueId.Id != grave.UniqueId.Id) return;
            var view = GameScene.GetWgoViewGlobal(grave.UniqueId);
            if (view == null) return;
            field.SetValue(window, new UIGraveWindowData(view));
            window.Redraw();
        }

        internal static string FindForTest(string kind)
        {
            Vector3 position = MainGame.PlayerController.transform.position;
            return string.Join(",", UnityEngine.Object.FindObjectsByType<Wgo>(FindObjectsSortMode.None).Select(view => view.Data)
                .Where(surface => kind == "autopsy" ? IsAutopsy(surface) : CoopGraveSync.IsGrave(surface))
                .OrderBy(surface => (surface.Position - position).sqrMagnitude).Take(15)
                .Select(surface => surface.UniqueId.Id + "=" + surface.id + "@" + Vector3.Distance(surface.Position, position).ToString("F1")));
        }

        internal static string Describe() => "body moves awaiting a result=" + pending.Count;

        internal static string InteractForTest(string uniqueId)
        {
            var surface = CoopContainerSync.WorldObject(uniqueId) as WgoData;
            var view = surface == null ? null : GameScene.GetWgoViewGlobal(surface.UniqueId);
            if (view == null) return "no object " + uniqueId;
            var handler = IsEmbalm(surface) ? new EmbalmInteractionHandler().Init(view) :
                IsAutopsy(surface) ? new AutopsyInteractionHandler().Init(view) :
                surface.id == "grave_empty" ? new CustomInteractionHandler().Init(view) : new GraveInteractionHandler().Init(view);
            return "interacted " + handler.GetType().Name + " -> " + handler.Interact(MainGame.PlayerController);
        }

        internal static string CloseForTest()
        {
            if (LazyUI.GetWindow<UIAutopsyWindow>().IsShown) LazyUI.GetWindow<UIAutopsyWindow>().Close();
            if (LazyUI.GetWindow<UIGraveWindow>().IsShown) LazyUI.GetWindow<UIGraveWindow>().Close();
            return "closed";
        }
    }
}

using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Zombies are the host's: one set of workers, run in one place.
    ///
    /// A zombie placed into the world (<c>ZombieSystemData.PutZombieFromStoreToGameScene</c>)
    /// existed only on the machine where it was placed, and each machine ran its own zombies'
    /// work. Zombie work moves things — porters carry items between chests, gardeners tend beds,
    /// crafters run stations — so two copies of the same zombie working would do everything twice.
    ///
    /// Placing and picking up are shared: a placement sends the zombie whole (game serializer)
    /// and the others place it through the same game call; a pickup takes it off everyone's
    /// scene. The zombies' own update (<c>ZombieSystem</c>, <c>ZombiePorterSystem</c>) runs only on
    /// the host. Joiners show the host's zombies: the host sends each zombie's position, facing
    /// and animation a few times a second, and joiners apply them to their copies.
    /// </summary>
    internal static class CoopZombieSync
    {
        internal const string PresenceMessage = "GK2Coop.Zombie.Presence.v1";
        internal const string MotionMessage = "GK2Coop.Zombie.Motion.v2";

        private const byte KindPlace = 0;
        private const byte KindPickUp = 1;
        private const byte KindAttach = 2;
        private const float MotionInterval = 0.25f;
        private const int MotionBatchSize = 48;
        private static readonly FieldInfo AnimationField = AccessTools.Field(typeof(ZombieWgoData), "curAnimState");
        private static readonly FieldInfo MovementSpeedField = AccessTools.Field(typeof(MovementComponent), "speed");

        private sealed class Motion
        {
            internal Vector3 Position;
            internal Vector2 Direction;
            internal AnimationState Animation;
            internal float WalkSpeed;
        }

        private static ManualLogSource log;
        private static readonly Dictionary<string, Motion> lastSent = new Dictionary<string, Motion>();
        private static bool applying;
        private static int placeDepth;
        private static float nextMotion;
        private static int placements;
        private static int pickups;
        private static int motionsApplied;

        internal static bool Enabled { get; set; } = true;

        internal static string Describe()
        {
            return "zombie sync: placements=" + placements + ", pickups=" + pickups + ", motions applied=" + motionsApplied;
        }

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static void Install(Harmony harmony)
        {
            if (!Enabled)
            {
                return;
            }
            try
            {
                Type systemData = Plugin.FindGameType("ZombieSystemData");
                MethodInfo place = null;
                foreach (MethodInfo method in systemData.GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (method.Name == "PutZombieFromStoreToGameScene" && method.GetParameters().Length == 4)
                    {
                        place = method;
                    }
                }
                MethodInfo pickUp = AccessTools.Method(systemData, "PutZombieFromGameSceneToStore", new[] { Plugin.FindGameType("ZombieWgoData") });
                MethodInfo zombieUpdate = AccessTools.Method(Plugin.FindGameType("ZombieSystem"), "CustomUpdate");
                MethodInfo porterUpdate = AccessTools.Method(Plugin.FindGameType("ZombiePorterSystem"), "CustomUpdate");
                if (place == null || pickUp == null || zombieUpdate == null || porterUpdate == null)
                {
                    log.LogWarning("Zombie sync: zombie system methods not found; zombies stay local.");
                    Enabled = false;
                    return;
                }
                BindingFlags own = BindingFlags.Static | BindingFlags.NonPublic;
                // Every way a zombie goes from the store into the world: as itself, and converted
                // into a common worker, gardener, assistant and so on. Only the outermost call of a
                // nested chain announces.
                var enter = new HarmonyMethod(typeof(CoopZombieSync).GetMethod(nameof(PlacingPrefix), own));
                var placed = new HarmonyMethod(typeof(CoopZombieSync).GetMethod(nameof(PlacedPostfix), own));
                var leave = new HarmonyMethod(typeof(CoopZombieSync).GetMethod(nameof(PlacingFinalizer), own));
                foreach (Type handler in new[] { typeof(FightersContainerInteractionHandler), typeof(PowerSourceInteractionHandler) })
                    harmony.Patch(AccessTools.DeclaredMethod(handler, nameof(PowerSourceInteractionHandler.Interact)),
                        prefix: new HarmonyMethod(typeof(CoopZombieSync), nameof(BeginDockPlacement)),
                        postfix: new HarmonyMethod(typeof(CoopZombieSync), nameof(ShareDockPlacement)),
                        finalizer: new HarmonyMethod(typeof(CoopZombieSync), nameof(EndDockPlacement)));
                Type zombieType = Plugin.FindGameType("ZombieWgoData");
                foreach (MethodInfo method in systemData.GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (method.Name.StartsWith("PutZombieFromStoreToGameScene", StringComparison.Ordinal) && method.ReturnType == zombieType)
                    {
                        harmony.Patch(method, prefix: enter, postfix: placed, finalizer: leave);
                    }
                }
                // Putting a zombie to work, or taking it off: replayed on the other machines.
                var attached = new HarmonyMethod(typeof(CoopZombieSync).GetMethod(nameof(AttachPostfix), own));
                foreach (MethodInfo method in zombieType.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
                {
                    ParameterInfo[] parameters = method.GetParameters();
                    bool attach = method.Name.StartsWith("AttachTo", StringComparison.Ordinal) && parameters.Length == 3 && parameters[0].ParameterType == Plugin.FindGameType("SGuid");
                    bool detach = method.Name == "UnAttachFromWgoData" && parameters.Length == 1;
                    if (attach || detach)
                    {
                        harmony.Patch(method, postfix: attached);
                    }
                }
                harmony.Patch(pickUp, prefix: new HarmonyMethod(typeof(CoopZombieSync).GetMethod(nameof(PickUpPrefix), own)));
                var hostOnly = new HarmonyMethod(typeof(CoopZombieSync).GetMethod(nameof(HostOnlyPrefix), own));
                harmony.Patch(zombieUpdate, prefix: hostOnly);
                harmony.Patch(porterUpdate, prefix: hostOnly);
                try
                {
                    harmony.Patch(AccessTools.DeclaredMethod(typeof(ZombieInteractionHandler), nameof(ZombieInteractionHandler.Interact)),
                        transpiler: new HarmonyMethod(typeof(CoopZombieSync), nameof(GuardPickupZone)));
                }
                catch (Exception ex) { log.LogWarning("Zombie pickup zone hook unavailable: " + Plugin.Unwrap(ex).Message); }
                try
                {
                    harmony.Patch(AccessTools.DeclaredMethod(typeof(UICraftHintWidget), "TryUpdateZombieNotEnoughMasteryStatusIcon"),
                        transpiler: new HarmonyMethod(typeof(CoopZombieSync), nameof(UseDisplayedCraftForMastery)));
                }
                catch (Exception ex) { log.LogWarning("Zombie craft indicator hook unavailable: " + Plugin.Unwrap(ex).Message); }
                log.LogInfo("Zombie sync: zombies are placed for everyone and run by the host.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Zombie sync disabled: " + ex.Message);
            }
        }

        private static IEnumerable<CodeInstruction> UseDisplayedCraftForMastery(IEnumerable<CodeInstruction> instructions)
        {
            var native = AccessTools.DeclaredMethod(typeof(ZombieWgoData), nameof(ZombieWgoData.CrafterIsEnoughMastery));
            var displayed = AccessTools.DeclaredMethod(typeof(CoopZombieSync), nameof(HasMasteryForDisplayedCraft));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(native))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = displayed;
                }
                yield return instruction;
            }
        }

        private static bool HasMasteryForDisplayedCraft(ZombieWgoData zombie, WgoData station)
        {
            // The station and the zombie arrive independently. The station widget already has the recipe it displays.
            var recipe = station?.CraftComponent?.CurrentCraftElement?.Def;
            return recipe == null || zombie.HasEnoughMasteryForCraft(station, recipe);
        }

        private static IEnumerable<CodeInstruction> GuardPickupZone(IEnumerable<CodeInstruction> instructions)
        {
            var notify = AccessTools.DeclaredMethod(typeof(WorldZoneData), nameof(WorldZoneData.NotifyWgoDataChanged));
            var guarded = AccessTools.DeclaredMethod(typeof(CoopZombieSync), nameof(NotifyPickupZone));
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(notify))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = guarded;
                }
                yield return instruction;
            }
        }

        // Free zombies can be picked up along roads between construction zones.
        private static void NotifyPickupZone(WorldZoneData zone) => zone?.NotifyWgoDataChanged();

        private static bool IsJoiner()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            return netcode != null && netcode.IsListening && !netcode.IsHost && CoopSession.Welcomed;
        }

        /// <summary>Joiners do not run zombies; they show the host's.</summary>
        private static bool HostOnlyPrefix()
        {
            return !Enabled || !IsJoiner();
        }

        // ------------------------------------------------------------------ presence

        private static string WorkArrivalFlag(WgoData station)
        {
            switch (station?.Definition.interactionType)
            {
                case WGODef.InteractionType.ZombieClay: return "wait_for_zombie_at_clay";
                case WGODef.InteractionType.ZombieSand: return "wait_for_zombie_at_sand";
                case WGODef.InteractionType.ZombieMine: return "wait_for_zombie_at_mine";
                case WGODef.InteractionType.ZombieSawmill: return "wait_for_zombie_at_sawmill";
                default: return null;
            }
        }

        internal static bool IsDedicatedWorkStation(WgoData station) => Enabled && WorkArrivalFlag(station) != null;

        private static void StartDedicatedWork(ZombieWgoData zombie)
        {
            var station = zombie.AttachedWgoData;
            if (!IsDedicatedWorkStation(station) || !ReferenceEquals(station.Worker, zombie) ||
                station.CraftComponent.CurrentCraftElement != null) return;
            var recipe = station.CraftComponent.AvailableCrafts.FirstOrDefault();
            if (recipe == null) return;
            // The interaction schedules this job after attachment. A remote attachment enters here
            // without running the local player's interaction handler on the host.
            var parameters = new CraftParamsData(recipe.id, station);
            parameters.customRes.Set(WorkArrivalFlag(station), 1f);
            parameters.customRes.Set("ignore_handle_output", 1f);
            station.CraftComponent.AddToQueue(new CraftElement(recipe.id, 1, parameters));
        }

        internal static bool StoreDrop(ZombieWgoData zombie, string scene, Vector3 position)
        {
            var system = MainGame.ZombieSystemData;
            if (system == null) return false;
            var existing = system.GetZombie(zombie.UniqueId);
            int index = existing == null ? -1 : system.zombieDrops.IndexOf(existing);
            if (existing != null && index < 0) return false;

            zombie.WorldId = scene;
            zombie.Position = position;
            zombie.PrepareForGame();
            system.Cache[zombie.UniqueId.Guid] = zombie;
            if (index < 0) system.zombieDrops.Add(zombie);
            else system.zombieDrops[index] = zombie;
            return true;
        }

        private static void PlacingPrefix()
        {
            placeDepth++;
        }

        private static Exception PlacingFinalizer(Exception __exception)
        {
            placeDepth = Math.Max(0, placeDepth - 1);
            return __exception;
        }

        private static void AttachPostfix(object __instance, MethodBase __originalMethod, object[] __args)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || applying || netcode == null || !netcode.IsListening)
            {
                return;
            }
            try
            {
                string target = __originalMethod.Name == "UnAttachFromWgoData"
                    ? string.Empty
                    : Convert.ToString(CoopDiagnostics.GetMember(__args[0], "Id"));
                byte[] detail = System.Text.Encoding.UTF8.GetBytes(__originalMethod.Name + "|" + target);
                SendPresence(netcode, null, KindAttach, IdOf(__instance), detail);
                log.LogInfo("Zombie sync: shared " + __originalMethod.Name + " for " + Short(IdOf(__instance)) + (target.Length > 0 ? " to " + Short(target) : "") + ".");
            }
            catch (Exception ex)
            {
                log.LogWarning("Zombie sync: could not share a zombie assignment: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void PlacedPostfix(object __result)
        {
            if (placeDepth <= 1 && __result is ZombieWgoData zombie) PublishPlacement(zombie);
        }

        private static void BeginDockPlacement(WGOInteractionHandlerBase __instance, Wgo ___assignedWgo,
            PlayerController interactor, out DockPointData __state)
        {
            __state = null;
            if (!Enabled || applying || NetworkManager.Singleton?.IsListening != true ||
                !interactor.PlayerData.TryGetOverheadItem(item => item.Definition.itemGroupIds.Contains("zombie"), out _))
                return;
            var station = ___assignedWgo.Data;
            __state = __instance is PowerSourceInteractionHandler ? FirstPowerDock(station) :
                station.GetNearestDockPointData(interactor.PlayerData.position.Value);
            if (__state != null) placeDepth++;
        }

        private static void ShareDockPlacement(DockPointData __state)
        {
            // The native handler fills the dock after the inner placement returns. Publish
            // the complete assignment so the receiver can register it before counting power.
            if (__state?.IsOccupied == true &&
                MainGame.ZombieSystemData.GetZombie(__state.OccupiedBy) is ZombieWgoData zombie &&
                DockStation(zombie) != null)
                PublishPlacement(zombie);
        }

        private static Exception EndDockPlacement(Exception __exception, DockPointData __state)
        {
            return __state == null ? __exception : PlacingFinalizer(__exception);
        }

        private static void PublishPlacement(ZombieWgoData zombie)
        {
            var netcode = NetworkManager.Singleton;
            if (!Enabled || applying || netcode?.IsListening != true) return;
            try
            {
                SendPresence(netcode, null, KindPlace, zombie.UniqueId.Id, Gzip.Compress(CoopGameSerializer.Serialize(zombie)));
                log.LogInfo("Zombie sync: shared the placement of " + zombie.Name + " " + Short(zombie.UniqueId.Id) + ".");
            }
            catch (Exception ex)
            {
                log.LogWarning("Zombie sync: could not share a placed zombie: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void PickUpPrefix(object zombieWgoData)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || applying || zombieWgoData == null || netcode == null || !netcode.IsListening)
            {
                return;
            }
            try
            {
                SendPresence(netcode, null, KindPickUp, IdOf(zombieWgoData), new byte[0]);
            }
            catch (Exception ex)
            {
                log.LogWarning("Zombie sync: could not share a picked-up zombie: " + Plugin.Unwrap(ex).Message);
            }
        }

        // ------------------------------------------------------------------ join gap
        // As for buildings (CoopBuildSync): a zombie made, assigned or picked up while a friend was
        // joining reached them in the main menu and was missing for good (found by the `mix` run).
        // The host keeps this session's zombie changes and plays them to every joiner when they are
        // let in. Playing one again changes nothing: a zombie already on the scene is not placed
        // twice, one already picked up is not there to pick up.
        private sealed class Change
        {
            internal byte Kind;
            internal string Id;
            internal byte[] Payload;
        }

        private static readonly List<Change> journal = new List<Change>();
        private const int JournalLimit = 1000;

        private static void Journal(byte kind, string id, byte[] payload)
        {
            if (journal.Count >= JournalLimit)
            {
                journal.RemoveAt(0);
            }
            journal.Add(new Change { Kind = kind, Id = id, Payload = payload });
        }

        /// <summary>At the end of a hosted session.</summary>
        internal static void ResetJournal()
        {
            journal.Clear();
            lastSent.Clear();
            nextMotion = 0f;
        }

        /// <summary>The join snapshot: this session's zombie changes, to one joiner, in order.</summary>
        internal static int SendSnapshotTo(ulong clientId)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsHost)
            {
                return 0;
            }
            foreach (Change change in journal)
            {
                using (var writer = new FastBufferWriter(128 + change.Payload.Length, Allocator.Temp))
                {
                    writer.WriteValueSafe(change.Kind);
                    writer.WriteValueSafe(new FixedString64Bytes(change.Id));
                    writer.WriteValueSafe(change.Payload.Length);
                    writer.WriteBytesSafe(change.Payload, change.Payload.Length);
                    netcode.CustomMessagingManager.SendNamedMessage(PresenceMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                }
            }
            SendMotion(netcode, CollectMotion(includeUnchanged: true), clientId);
            return journal.Count;
        }

        private static void SendPresence(NetworkManager netcode, ulong? except, byte kind, string id, byte[] payload)
        {
            using (var writer = new FastBufferWriter(128 + payload.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(kind);
                writer.WriteValueSafe(new FixedString64Bytes(id));
                writer.WriteValueSafe(payload.Length);
                writer.WriteBytesSafe(payload, payload.Length);
                const NetworkDelivery delivery = NetworkDelivery.ReliableFragmentedSequenced;
                if (netcode.IsHost)
                {
                    Journal(kind, id, payload);
                    foreach (ulong clientId in netcode.ConnectedClientsIds)
                    {
                        if (clientId != netcode.LocalClientId && clientId != except)
                        {
                            netcode.CustomMessagingManager.SendNamedMessage(PresenceMessage, clientId, writer, delivery);
                        }
                    }
                }
                else
                {
                    netcode.CustomMessagingManager.SendNamedMessage(PresenceMessage, NetworkManager.ServerClientId, writer, delivery);
                }
            }
        }

        internal static void ReceivePresence(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening)
            {
                return;
            }
            if (netcode.IsHost ? Array.IndexOf(CoopSession.MemberIds, sender) < 0 : sender != NetworkManager.ServerClientId) return;
            byte kind = 255;
            string id = "?";
            try
            {
                reader.ReadValueSafe(out kind);
                reader.ReadValueSafe(out FixedString64Bytes idText);
                reader.ReadValueSafe(out int length);
                if (length < 0 || length > 1024 * 1024)
                {
                    return;
                }
                byte[] payload = new byte[length];
                if (length > 0)
                {
                    reader.ReadBytesSafe(ref payload, length);
                }
                id = idText.ToString();
                applying = true;
                try
                {
                    if (kind == KindPlace)
                    {
                        var placed = Place(id, Gzip.Decompress(payload), out bool adjusted);
                        if (netcode.IsHost && placed != null)
                        {
                            if (adjusted) payload = Gzip.Compress(CoopGameSerializer.Serialize(placed));
                            SendPresence(netcode, adjusted ? (ulong?)null : sender, kind, id, payload);
                        }
                    }
                    else if (kind == KindAttach)
                    {
                        Attach(id, System.Text.Encoding.UTF8.GetString(payload));
                        if (netcode.IsHost) SendPresence(netcode, sender, kind, id, payload);
                    }
                    else if (kind == KindPickUp)
                    {
                        PickUp(id);
                        if (netcode.IsHost) SendPresence(netcode, sender, kind, id, payload);
                    }
                }
                finally
                {
                    applying = false;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Zombie sync: could not apply a zombie change from " + sender + " (kind " + kind + ", " + id + "): " + Plugin.Unwrap(ex).Message + " at " + CoopDiagnostics.FirstFrames(Plugin.Unwrap(ex)));
            }
        }

        /// <summary>
        /// Puts the zombie into this machine's store (or refreshes the stored one from the sender's),
        /// then places it through the game's own call, exactly as on the sender.
        /// </summary>
        private static ZombieWgoData Place(string id, byte[] raw, out bool adjusted)
        {
            adjusted = false;
            var system = MainGame.ZombieSystemData;
            var received = (ZombieWgoData)CoopGameSerializer.Deserialize(typeof(ZombieWgoData), raw);
            if (received?.UniqueId.Id != id) return null;
            if (OnScene(system, id))
            {
                var current = system.GetZombie(received.UniqueId);
                if (NetworkManager.Singleton.IsHost || current == null || DockStation(current) == null)
                    return null;
                // A host correction can move a concurrent assignment to another dock.
                var oldSlot = ReleaseDock(current);
                current.Position = received.Position;
                current.direction.Value = received.direction.Value;
                current.takenDockPointsParentSGuid = received.takenDockPointsParentSGuid;
                if (received.ZombieType == ZombieType.Fighter) current.AttachToFightersContainer();
                RegisterDock(current);
                RefreshDockStation(oldSlot);
                return current;
            }
            var requestedStation = DockStation(received);
            if ((received.ZombieType == ZombieType.Fighter || requestedStation != null) && NetworkManager.Singleton.IsHost)
            {
                var dock = FindDock(received, requestedStation);
                if (dock == null || (dock.IsOccupied && dock.OccupiedBy != received.UniqueId))
                {
                    // The host assigns the next free dock if two keepers used the same one.
                    dock = IsPowerSource(requestedStation) ? FirstPowerDock(requestedStation) :
                        requestedStation?.GetNearestDockPointData(received.Position);
                    if (dock == null)
                    {
                        if (received.ZombieType == ZombieType.Fighter) received.ReleaseFighterRole();
                        received.takenDockPointsParentSGuid = SGuid.Empty;
                        received.IsInteractable = true;
                        if (requestedStation != null) received.Position = requestedStation.Position + Vector3.back;
                    }
                    else
                    {
                        received.Position = DockPosition(requestedStation, dock);
                        received.direction.Value = dock.Direction.ConvertToVector2XZ();
                    }
                    adjusted = true;
                }
            }
            // The placement may have been sent before the host granted or spent points.
            CoopZombieProgress.PreserveOnPlacement(received, system.GetZombie(received.UniqueId), NetworkManager.Singleton.IsHost);
            // As every stored zombie is set up when a save loads (see CoopBuildSync.Place).
            received.GetType().GetMethod("PrepareForGame", Type.EmptyTypes)?.Invoke(received, null);
            object guid = CoopDiagnostics.GetMember(received, "UniqueId");
            IDictionary cache = CoopDiagnostics.GetMember(system, "Cache") as IDictionary;
            IList store = CoopDiagnostics.GetMember(system, "zombieDrops") as IList;
            object key = CoopDiagnostics.GetMember(guid, "Guid");
            if (cache != null && cache.Contains(key))
            {
                store?.Remove(cache[key]);
                cache.Remove(key);
            }
            cache?.Add(key, received);
            store?.Add(received);
            MethodInfo place = null;
            foreach (MethodInfo method in system.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public))
            {
                if (method.Name == "PutZombieFromStoreToGameScene" && method.GetParameters().Length == 4)
                {
                    place = method;
                }
            }
            Vector2 facing = CoopDiagnostics.GetMember(CoopDiagnostics.GetMember(received, "direction"), "Value") is Vector2 d ? d : Vector2.down;
            object direction = Enum.ToObject(place.GetParameters()[3].ParameterType, DirectionIndex(facing));
            place.Invoke(system, new[] { guid, CoopDiagnostics.GetMember(received, "WorldId"), CoopDiagnostics.GetMember(received, "Position"), direction });
            RegisterDock(received);
            placements++;
            log.LogInfo("Zombie sync: placed " + CoopDiagnostics.GetMember(received, "Name") + " " + Short(id) + " as another player did.");
            return received;
        }

        private static WgoData DockStation(ZombieWgoData zombie)
        {
            if (SGuid.IsNullOrEmpty(zombie.takenDockPointsParentSGuid)) return null;
            var slot = MainGame.WorldData.GetWgoData(zombie.takenDockPointsParentSGuid);
            if (slot == null || slot.WorldId != zombie.WorldId) return null;
            if (zombie.ZombieType == ZombieType.Fighter)
                return slot.id == "fighter_container" && MainGame.Instance.GameSave.militaryBaseData.fighterContainers.Contains(slot.UniqueId) ? slot : null;
            return zombie.ZombieType == ZombieType.Free && IsPowerSource(slot) ? slot : null;
        }

        private static bool IsPowerSource(WgoData station) => station?.Definition?.conveyorType == ConveyorElementType.PowerSource;

        private static DockPointData FirstPowerDock(WgoData station) =>
            station.MainWgoPartData.GetDockPoints(DockPointData.Availability.OnlyNotOccupied, DockPointData.Filter.OnlyZombie).FirstOrDefault();

        private static Vector3 DockPosition(WgoData station, DockPointData dock) =>
            IsPowerSource(station) ? dock.GetPosFrom(station.Position) : station.GetDockPointDataWorldPosition(dock);

        private static DockPointData FindDock(ZombieWgoData zombie, WgoData slot) =>
            slot?.MainWgoPartData?.DockPointDataList.Find(dock =>
                (!IsPowerSource(slot) || dock.BakedData.IsForZombie) && (DockPosition(slot, dock) - zombie.Position).sqrMagnitude < 0.01f);

        private static void RegisterDock(ZombieWgoData zombie)
        {
            var slot = DockStation(zombie);
            var dock = FindDock(zombie, slot);
            if (dock == null) return;
            zombie.OccupyDockPoint(dock, slot.UniqueId);
            if (zombie.ZombieType == ZombieType.Fighter)
            {
                zombie.AttachToFightersContainer();
                zombie.GameResStr.Set("fighters_flag", slot.GameResStr.Get("fighters_flag"));
                GameScene.GetWgoViewGlobal(zombie.UniqueId)?.InitZombieFighter();
            }
            else zombie.IsInteractable = false;
            RefreshDockStation(slot);
        }

        private static WgoData ReleaseDock(ZombieWgoData zombie)
        {
            var slot = DockStation(zombie);
            if (slot?.MainWgoPartData.GetOccupiedDockPointBy(zombie.UniqueId) is DockPointData dock)
                zombie.UnOccupyDockPoint(dock);
            if (zombie.ZombieType == ZombieType.Fighter)
            {
                zombie.ReleaseFighterRole();
                zombie.takenDockPointsParentSGuid = SGuid.Empty;
            }
            else if (slot != null)
            {
                zombie.IsInteractable = true;
                zombie.takenDockPointsParentSGuid = SGuid.Empty;
            }
            return slot;
        }

        private static void RefreshDockStation(WgoData station)
        {
            if (station == null) return;
            GameScene.GetWgoViewGlobal(station.UniqueId)?.DrawWidgets();
            station.WorldZoneData?.NotifyWgoDataChanged();
        }

        /// <summary>The same assignment the sender made, to the same object, on this machine's copy.</summary>
        private static void Attach(string id, string detail)
        {
            object zombie = FindZombie(SystemData(), id);
            int bar = detail.IndexOf('|');
            if (zombie == null || bar <= 0)
            {
                return;
            }
            string method = detail.Substring(0, bar);
            string target = detail.Substring(bar + 1);
            if (method == "UnAttachFromWgoData")
            {
                var station = (zombie as ZombieWgoData)?.AttachedWgoData;
                zombie.GetType().GetMethod(method, new[] { typeof(bool) })?.Invoke(zombie, new object[] { false });
                if (NetworkManager.Singleton.IsHost && IsDedicatedWorkStation(station) && station.Worker == null)
                {
                    station.SetGameRes("stuff_disabled", 0);
                    station.CraftComponent.Clear();
                }
            }
            else
            {
                MethodInfo attach = null;
                foreach (MethodInfo candidate in zombie.GetType().GetMethods(BindingFlags.Instance | BindingFlags.Public))
                {
                    if (candidate.Name == method && candidate.GetParameters().Length == 3)
                    {
                        attach = candidate;
                    }
                }
                object guid = AccessTools.Method(Plugin.FindGameType("SGuid"), "Parse").Invoke(null, new object[] { target });
                attach?.Invoke(zombie, new[] { guid, CoopDiagnostics.GetMember(zombie, "ZombieItem"), null });
                if (attach != null && method == nameof(ZombieWgoData.AttachToCraftWgoData) && NetworkManager.Singleton.IsHost && zombie is ZombieWgoData worker)
                    StartDedicatedWork(worker);
            }
            log.LogInfo("Zombie sync: " + method + " for " + Short(id) + " as another player did.");
        }

        private static void PickUp(string id)
        {
            object system = SystemData();
            object zombie = FindZombie(system, id);
            if (zombie == null || !OnScene(system, id))
            {
                return;
            }
            var slot = zombie is ZombieWgoData worker ? ReleaseDock(worker) : null;
            system.GetType().GetMethod("PutZombieFromGameSceneToStore", new[] { zombie.GetType() })?.Invoke(system, new[] { zombie });
            RefreshDockStation(slot);
            lastSent.Remove(id);
            pickups++;
            log.LogInfo("Zombie sync: " + Short(id) + " was picked up by another player.");
        }

        // ------------------------------------------------------------------ motion

        /// <summary>Driven from the plugin's frame update: the host streams its zombies' motion.</summary>
        internal static void Tick()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || !netcode.IsHost || netcode.ConnectedClientsIds.Count < 2)
            {
                return;
            }
            if (Time.unscaledTime < nextMotion)
            {
                return;
            }
            nextMotion = Time.unscaledTime + MotionInterval;
            try
            {
                SendMotion(netcode, CollectMotion(includeUnchanged: false));
            }
            catch (Exception ex)
            {
                log.LogWarning("Zombie sync: " + Plugin.Unwrap(ex).Message);
                nextMotion = Time.unscaledTime + 10f;
            }
        }

        private static List<KeyValuePair<string, Motion>> CollectMotion(bool includeUnchanged)
        {
            var changes = new List<KeyValuePair<string, Motion>>();
            var system = MainGame.Instance?.GameSave?.zombieSystemData;
            if (system == null) return changes;
            foreach (SGuid guid in system.zombieOnSceneWgoIds)
            {
                var zombie = system.GetZombie(guid);
                if (zombie == null) continue;
                var movement = zombie.MovementComponent;
                bool walking = movement.IsMoving && !movement.IsPaused;
                // Native path callbacks start the walk clip without changing the zombie's work pose.
                var now = new Motion
                {
                    Position = zombie.Position,
                    Direction = zombie.MovableDirection,
                    Animation = walking ? AnimationState.Walk : ReadAnimation(zombie),
                    WalkSpeed = walking && MovementSpeedField?.GetValue(movement) is float speed ? speed : 1.5f
                };
                string id = guid.Id;
                if (!includeUnchanged && lastSent.TryGetValue(id, out Motion before) &&
                    (before.Position - now.Position).sqrMagnitude < 0.0001f && before.Direction == now.Direction &&
                    before.Animation == now.Animation && before.WalkSpeed == now.WalkSpeed) continue;

                if (!includeUnchanged) lastSent[id] = now;
                changes.Add(new KeyValuePair<string, Motion>(id, now));
            }
            return changes;
        }

        private static AnimationState ReadAnimation(ZombieWgoData zombie) =>
            AnimationField?.GetValue(zombie) is AnimationState animation ? animation : AnimationState.Idle;

        private static void SendMotion(NetworkManager netcode, List<KeyValuePair<string, Motion>> motions, ulong? peer = null)
        {
            for (int offset = 0; offset < motions.Count; offset += MotionBatchSize)
            {
                int count = Math.Min(MotionBatchSize, motions.Count - offset);
                using (var writer = new FastBufferWriter(8 + count * 96, Allocator.Temp))
                {
                    writer.WriteValueSafe(count);
                    for (int index = offset; index < offset + count; index++)
                    {
                        var entry = motions[index];
                        writer.WriteValueSafe(new FixedString64Bytes(entry.Key));
                        writer.WriteValueSafe(entry.Value.Position);
                        writer.WriteValueSafe(entry.Value.Direction);
                        writer.WriteValueSafe((int)entry.Value.Animation);
                        writer.WriteValueSafe(entry.Value.WalkSpeed);
                    }
                    // Keep presence, walk and stop messages in order, including for a new guest.
                    const NetworkDelivery delivery = NetworkDelivery.ReliableFragmentedSequenced;
                    foreach (ulong clientId in netcode.ConnectedClientsIds)
                        if (clientId != netcode.LocalClientId && (!peer.HasValue || peer.Value == clientId))
                            netcode.CustomMessagingManager.SendNamedMessage(MotionMessage, clientId, writer, delivery);
                }
            }
        }

        internal static void ReceiveMotion(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || netcode.IsHost || sender != NetworkManager.ServerClientId)
            {
                return;
            }
            try
            {
                reader.ReadValueSafe(out int count);
                var system = MainGame.Instance?.GameSave?.zombieSystemData;
                if (system == null || count <= 0 || count > MotionBatchSize) return;
                for (int i = 0; i < count; i++)
                {
                    reader.ReadValueSafe(out FixedString64Bytes idText);
                    reader.ReadValueSafe(out Vector3 position);
                    reader.ReadValueSafe(out Vector2 direction);
                    reader.ReadValueSafe(out int anim);
                    reader.ReadValueSafe(out float speed);
                    if (!Guid.TryParse(idText.ToString(), out Guid id) || !(position.sqrMagnitude <= 3e10f) ||
                        !(direction.sqrMagnitude <= 2.01f) || !system.Cache.TryGetValue(id, out var zombie) ||
                        system.zombieDrops.Contains(zombie)) continue;

                    // Native crafting derives pose IDs from tool types, including values absent from the enum.
                    var state = anim >= 0 && anim <= 1024 ? (AnimationState)anim : AnimationState.Idle;
                    zombie.Position = position;
                    zombie.MovableDirection = direction;
                    if (ReadAnimation(zombie) != state) zombie.SetCustomAnimationState(state);
                    var view = GameScene.GetWgoViewGlobal(zombie.UniqueId);
                    var animation = view?.MainWgoPart?.AnimationComponent;
                    if (animation?.Animator != null && animation.Animator.isActiveAndEnabled)
                    {
                        animation.SetDirection(direction);
                        if (state == AnimationState.Walk)
                            animation.SetWalkAnimationSpeedMultiplier(speed > 0f && speed <= 100f ? speed : 1.5f);
                        if (animation.GetState() != state) animation.SetState(state);
                    }
                    motionsApplied++;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Zombie sync: could not apply zombie motion: " + Plugin.Unwrap(ex).Message);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static object SystemData()
        {
            return CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "ZombieSystemData");
        }

        private static object FindZombie(object system, string id)
        {
            if (system == null)
            {
                return null;
            }
            Type sguid = Plugin.FindGameType("SGuid");
            object guid = AccessTools.Method(sguid, "Parse").Invoke(null, new object[] { id });
            return system.GetType().GetMethod("GetZombie").Invoke(system, new[] { guid });
        }

        private static bool OnScene(object system, string id)
        {
            if (system == null || !(CoopDiagnostics.GetMember(system, "zombieOnSceneWgoIds") is IList onScene))
            {
                return false;
            }
            foreach (object guid in onScene)
            {
                if (Convert.ToString(CoopDiagnostics.GetMember(guid, "Id")) == id)
                {
                    return true;
                }
            }
            return false;
        }

        /// <summary>The game's <c>Direction</c> from a facing vector (None 0, Right 1, Up 2, Left 3, Down 4).</summary>
        private static int DirectionIndex(Vector2 facing)
        {
            if (Mathf.Abs(facing.x) > Mathf.Abs(facing.y))
            {
                return facing.x < 0 ? 3 : 1;
            }
            return facing.y > 0 ? 2 : 4;
        }

        private static string IdOf(object wgoData)
        {
            return Convert.ToString(CoopDiagnostics.GetMember(CoopDiagnostics.GetMember(wgoData, "UniqueId"), "Id"));
        }

        private static string Short(string id)
        {
            return string.IsNullOrEmpty(id) ? "?" : (id.Length > 8 ? id.Substring(0, 8) : id);
        }
    }
}

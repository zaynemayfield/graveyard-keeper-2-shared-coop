using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// What one player builds or tears down in build mode, every player sees.
    ///
    /// Placing a building (<c>WgoBuildPointer.TryDoBuildAction</c>) creates a new world object on
    /// the builder's machine only; removing one in build mode (<c>RemovePointer.ConfirmSelection</c>
    /// → <c>Wgo.DoBuildRemove</c>) can delete it there with <c>RemoveWgoDataFromGameScene</c>,
    /// which is not a death, so world sync never saw either.
    ///
    /// A placement sends the new object whole — serialized with the game's save serializer after
    /// the building's own after-build expressions ran, including any workbench it extends. The
    /// receiver adds it through <c>WorldData.AddWgoData</c>, which spawns its view when the scene is
    /// loaded; the object keeps its id on every machine, so later crafts, repairs and deaths on it
    /// line up. A removal sends the object's id. Building materials and dropped contents are
    /// handled where they happen (the builder's inventory, drop sync). The host passes both on.
    /// </summary>
    internal static class CoopBuildSync
    {
        internal const string BuildMessage = "GK2Coop.Build.v8";

        private const byte KindPlace = 0;
        private const byte KindRemove = 1;
        // A fight building (barricade, flag stand) placed in a fighting level's pre-fight: the
        // receiver also lists it with the military base, as the builder's game did.
        private const byte KindPlaceFight = 2;
        private const byte KindUpgrade = 3;
        private const byte KindUpgradeSpawn = 4;
        private const byte KindGrave = 5;
        private const byte KindStoryObject = 6;
        private const byte KindStoryPart = 7;
        private const byte KindStoryHintAdd = 8;
        private const byte KindStoryHintRemove = 9;
        private const byte KindStoryInteractionConsumed = 10;
        private const byte KindConveyorPlace = 11;
        private const byte KindTownStructure = 12;
        private const byte KindTownStructureRemove = 13;
        private const string TownConstruction = "town-construction";
        private static readonly Regex ZoneRectangle = new Regex(
            @"^(AddCustomRectToWZ|RemoveCustomRectFromWZ)\(\s*""([^""]+)""\s*,\s*([0-9]+)\s*,\s*([0-9]+)\s*\)$");
        private static readonly Regex PlacementCount = new Regex(
            @"^(AddWorldPar|DecWorldPar)\(\s*""([^""]+)""\s*,\s*([0-9]+)\s*\)$");

        private static readonly MethodInfo loadPartPrefab = AccessTools.Method(typeof(WgoPartPool), "LoadPrefabSync");
        private static readonly MethodInfo notifyInteraction = AccessTools.Method(typeof(WgoData), "NotifyInteractionEventChanged");
        private static ManualLogSource log;
        private static int sent;
        private static int applied;
        private static bool applying;
        private static string removing;
        private static bool placing;
        private static object placed;
        private sealed class TownChanges
        {
            internal readonly List<WgoData> Added = new List<WgoData>();
            internal readonly List<WgoData> Removed = new List<WgoData>();
            internal readonly HashSet<WsoData> Structures = new HashSet<WsoData>();
        }
        private static TownChanges capturingTown;

        internal static bool Enabled { get; set; } = true;

        internal static string Describe()
        {
            return "build sync: sent=" + sent + ", applied=" + applied;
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
                MethodInfo place = AccessTools.Method(Plugin.FindGameType("WgoBuildPointer"), "TryDoBuildAction");
                MethodInfo remove = AccessTools.DeclaredMethod(typeof(RemovePointer), "ConfirmSelection");
                if (place == null || remove == null)
                {
                    log.LogWarning("Build sync: build-mode actions not found; building stays local.");
                    Enabled = false;
                    return;
                }
                MethodInfo sceneAdd = AccessTools.Method(Plugin.FindGameType("GameScene"), "AddWgoData", new[] { Plugin.FindGameType("WgoData"), typeof(bool) });
                if (sceneAdd == null)
                {
                    log.LogWarning("Build sync: GameScene.AddWgoData not found; building stays local.");
                    Enabled = false;
                    return;
                }
                harmony.Patch(place,
                    prefix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(PlacePrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(PlacePostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                // The pointer adds the new object through its scene; that is where it is caught.
                harmony.Patch(sceneAdd, postfix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(SceneAddPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.AddWgoData), new[] { typeof(WgoData), typeof(bool) }),
                    postfix: new HarmonyMethod(typeof(CoopBuildSync), nameof(TownAddPostfix)));
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.RemoveWgoData), new[] { typeof(WgoData), typeof(bool) }),
                    postfix: new HarmonyMethod(typeof(CoopBuildSync), nameof(TownRemovePostfix)));
                // Fight buildings have their own pointer, which overrides the placement entirely.
                MethodInfo placeFight = AccessTools.DeclaredMethod(Plugin.FindGameType("FightingBuildPointer"), "TryDoBuildAction");
                if (placeFight != null)
                {
                    harmony.Patch(placeFight,
                        prefix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(PlacePrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                        postfix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(PlaceFightPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                }
                var placeAtBase = AccessTools.DeclaredMethod(typeof(MilitaryBaseBuildPointer), nameof(MilitaryBaseBuildPointer.TryDoBuildAction));
                if (placeAtBase != null)
                    harmony.Patch(placeAtBase, prefix: new HarmonyMethod(typeof(CoopBuildSync), nameof(PlacePrefix)),
                        postfix: new HarmonyMethod(typeof(CoopBuildSync), nameof(PlacePostfix)));
                harmony.Patch(remove,
                    prefix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(RemovePrefix), BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(CoopBuildSync).GetMethod(nameof(RemovePostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.FireInteractionEvent)),
                    prefix: new HarmonyMethod(typeof(CoopBuildSync), nameof(TrackStoryInteraction)),
                    postfix: new HarmonyMethod(typeof(CoopBuildSync), nameof(ShareStoryInteraction)));
                log.LogInfo("Build sync: buildings placed or removed in build mode are shared.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Build sync disabled: " + ex.Message);
            }
            if (!Enabled) return;
            try { CoopConveyorPlacement.Install(harmony, log); }
            catch (Exception ex) { log.LogWarning("Conveyor placement hooks unavailable: " + Plugin.Unwrap(ex).Message); }
            try
            {
                harmony.Patch(AccessTools.Method(typeof(BuildingDef), nameof(BuildingDef.GetBuildingsInBuilder)),
                    prefix: new HarmonyMethod(typeof(CoopBuildSync), nameof(UseEmptyUnregisteredBuilder)));
            }
            catch (Exception ex) { log.LogWarning("Unregistered builder hook unavailable: " + Plugin.Unwrap(ex).Message); }
            try
            {
                var structureChanged = new HarmonyMethod(typeof(CoopBuildSync), nameof(TownStructurePostfix));
                harmony.Patch(AccessTools.Method(typeof(TownUtils), nameof(TownUtils.RepairHouse)), postfix: structureChanged);
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.AddWsoData), new[] { typeof(WsoData) }),
                    postfix: structureChanged);
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.RemoveWsoData), new[] { typeof(WsoData) }),
                    postfix: structureChanged);
                harmony.Patch(AccessTools.Method(typeof(GameSceneData), nameof(GameSceneData.AddWsoData), new[] { typeof(string), typeof(Vector3) }),
                    postfix: new HarmonyMethod(typeof(CoopBuildSync), nameof(TownStructureCreatedPostfix)));
            }
            catch (Exception ex) { log.LogWarning("Town structure hooks unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        // ------------------------------------------------------------------ capture

        private static bool UseEmptyUnregisteredBuilder(Wgo builder, ref List<BuildData> __result)
        {
            if (NetworkManager.Singleton?.IsListening != true || builder == null ||
                GameBalance.Me.buildDefsInBuilder.ContainsKey(builder.Id)) return true;

            // A saved or custom building desk can use a definition with no registered offers.
            __result = new List<BuildData>();
            return false;
        }

        private static void PlacePrefix()
        {
            placing = true;
            placed = null;
        }

        private static void SceneAddPostfix(object data)
        {
            if (data is ConveyorWgoData part) CoopConveyorPlacement.CapturePart(part);
            if (placing && placed == null)
            {
                placed = data;
            }
        }

        private static void TownAddPostfix(WgoData wgoData) => capturingTown?.Added.Add(wgoData);

        private static void TownRemovePostfix(WgoData wgoData) => capturingTown?.Removed.Add(wgoData);

        private static void TownStructurePostfix(WsoData __0) => capturingTown?.Structures.Add(__0);

        private static void TownStructureCreatedPostfix(WsoData __result) => capturingTown?.Structures.Add(__result);

        internal static void ConstructTownBuilding(WgoData source, CraftElement craft)
        {
            var changes = new TownChanges();
            capturingTown = changes;
            try
            {
                source.CraftComponent.LastStartedCraftWithRequirements = craft;
                source.CraftComponent.ProcessInstantCraft(source, craft);
            }
            finally
            {
                capturingTown = null;
                var world = MainGame.WorldData;
                var net = NetworkManager.Singleton;
                foreach (var data in changes.Removed.Distinct())
                    if (world.GetWgoData(data.UniqueId) == null)
                        Send(net, null, KindRemove, data.UniqueId.Id, TownConstruction, Array.Empty<byte>());
                foreach (var data in changes.Added.Distinct())
                    if (world.GetWgoData(data.UniqueId) == data)
                        Send(net, null, KindPlace, data.UniqueId.Id, TownConstruction,
                            Gzip.Compress(CoopGameSerializer.Serialize(data)));

                // Town repair changes buildings and scenery through separate game APIs.
                // Keep the final scenery state from the same host-run purchase.
                foreach (var changed in changes.Structures)
                {
                    if (changed?.UniqueId == null || changed.UniqueId.IsEmpty) continue;
                    var current = world.GetWsoData(changed.UniqueId);
                    Send(net, null, current == null ? KindTownStructureRemove : KindTownStructure, changed.UniqueId.Id,
                        TownConstruction, current == null ? Array.Empty<byte>() : Gzip.Compress(CoopGameSerializer.Serialize(current)));
                }
            }
        }

        private static void ApplyTownStructure(byte kind, string id, byte[] payload)
        {
            var world = MainGame.WorldData;
            if (world == null || !Guid.TryParseExact(id, "D", out _)) return;
            var existing = world.GetWsoData(SGuid.Parse(id));
            if (kind == KindTownStructureRemove)
            {
                if (existing != null && payload.Length == 0)
                {
                    world.RemoveWsoDataFromGameScene(existing);
                    applied++;
                }
                return;
            }

            var incoming = CoopGameSerializer.Deserialize(typeof(WsoData), Gzip.Decompress(payload)) as WsoData;
            if (incoming?.UniqueId?.Id != id || incoming.Definition == null || !(incoming.Position.sqrMagnitude < 1e12f) ||
                world.GetGameSceneDataById(incoming.WorldId) == null) return;

            var parts = incoming.GetComponentData<WsoRepairablePartData>();
            if (existing == null)
            {
                world.AddWsoData(incoming);
                if (!CoopWorldResSync.SharesTownQuality && parts?.isTownQualityAdded == true)
                    MainGame.Instance.GameSave.townSystem.Quality += incoming.Definition.townQuality;
                applied++;
                return;
            }

            if (parts == null || existing.id != incoming.id || existing.WorldId != incoming.WorldId) return;
            var previous = existing.GetComponentData<WsoRepairablePartData>();
            if (previous != null) existing.RemoveComponentData(previous);
            existing.AddComponentData(parts);
            if (!CoopWorldResSync.SharesTownQuality && parts.isTownQualityAdded && previous?.isTownQualityAdded != true)
                MainGame.Instance.GameSave.townSystem.Quality += existing.Definition.townQuality;
            existing.NotifyRepairStateChanged();
            applied++;
        }

        private static void PlacePostfix(WgoBuildPointer __instance, bool __result)
        {
            SharePlaced(__result, KindPlace, __instance.BuildData?.Definition);
        }

        private static void PlaceFightPostfix(bool __result)
        {
            SharePlaced(__result, KindPlaceFight);
        }

        private static void SharePlaced(bool __result, byte kind, BuildingDef definition = null)
        {
            placing = false;
            object built = placed;
            placed = null;
            NetworkManager netcode = NetworkManager.Singleton;
            if (!__result || built == null || applying || netcode == null || !netcode.IsListening)
            {
                return;
            }
            try
            {
                if (netcode.IsHost) CoopContributionStats.Record(netcode.LocalClientId, CoopContributionStats.Stat.Buildings);
                string effects = definition?.buildingMode == BuildingDef.BuildingMode.Place &&
                    definition.expressionAfterBuilding.Any(expression => MatchZoneRectangle(expression).Success)
                    ? definition.id : null;
                Send(netcode, null, kind, IdOf(built), effects, Gzip.Compress(CoopGameSerializer.Serialize(built)));
                log.LogInfo("Build sync: shared a new " + CoopDiagnostics.GetMember(built, "id") + " " + Short(IdOf(built)) + ".");
            }
            catch (Exception ex)
            {
                log.LogWarning("Build sync: could not share a placed building: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void RemovePrefix(RemovePointer __instance)
        {
            removing = applying ? null : (CoopDiagnostics.GetMember(__instance, "CurrentSelection") as Wgo)?.Data?.UniqueId.Id;
        }

        private static void RemovePostfix(bool __result)
        {
            string id = removing;
            removing = null;
            NetworkManager netcode = NetworkManager.Singleton;
            if (!__result || id == null || applying || netcode == null || !netcode.IsListening)
            {
                return;
            }
            // A removal that starts a deconstruction craft returns true without removing yet; only
            // an object that is actually gone is announced (the craft's end is craft-end sync's).
            if (FindWgo(id) != null)
            {
                return;
            }
            try
            {
                Send(netcode, null, KindRemove, id, null, new byte[0]);
                log.LogInfo("Build sync: shared the removal of " + Short(id) + ".");
            }
            catch (Exception ex)
            {
                log.LogWarning("Build sync: could not share a removal: " + Plugin.Unwrap(ex).Message);
            }
        }

        /// <summary>
        /// Tests: the capture path around the game's own scene add and removal, without the
        /// build-mode UI that drives it in play.
        /// </summary>
        internal static void TestPlace(object gameScene, object wgoData)
        {
            PlacePrefix();
            gameScene.GetType().GetMethod("AddWgoData", new[] { Plugin.FindGameType("WgoData"), typeof(bool) }).Invoke(gameScene, new[] { wgoData, (object)false });
            SharePlaced(true, KindPlace);
        }

        /// <summary>Tests: a fight building placed as the pre-fight's pointer places it.</summary>
        internal static void TestPlaceFight(object gameScene, object wgoData)
        {
            PlacePrefix();
            gameScene.GetType().GetMethod("AddWgoData", new[] { Plugin.FindGameType("WgoData"), typeof(bool) }).Invoke(gameScene, new[] { wgoData, (object)false });
            PlaceFightPostfix(true);
        }

        internal static void TestRemove(object wgoData)
        {
            removing = IdOf(wgoData);
            object world = WorldData();
            world.GetType().GetMethod("RemoveWgoDataFromGameScene", new[] { Plugin.FindGameType("WgoData"), typeof(bool) }).Invoke(world, new[] { wgoData, (object)true });
            RemovePostfix(true);
        }

        // ------------------------------------------------------------------ wire

        // ------------------------------------------------------------------ join gap
        // A friend joining copies the host's world at the request and connects in it some seconds
        // later; a building placed or removed in between reached them in the main menu, where it
        // went nowhere, and was missing for good (found by the `mix` run). The host keeps this
        // session's building changes and plays them to every joiner when they are let in, with the
        // rest of the join snapshot. Playing one again changes nothing: a placed building that is
        // already there is skipped, a removed one that is gone is gone.
        private sealed class Change
        {
            internal byte Kind;
            internal string Id;
            internal string Parent;
            internal byte[] Payload;
        }

        private static readonly List<Change> journal = new List<Change>();
        private static readonly HashSet<string> pendingStoryActorRemovals = new HashSet<string>();
        private const int JournalLimit = 1000;

        private static void Journal(byte kind, string id, string parent, byte[] payload)
        {
            if (journal.Count >= JournalLimit)
            {
                journal.RemoveAt(0);
            }
            journal.Add(new Change { Kind = kind, Id = id, Parent = parent, Payload = payload });
        }

        internal static void PublishUpgrade(WgoData result, string definition, bool spawned)
        {
            var netcode = NetworkManager.Singleton;
            if (Enabled && netcode?.IsHost == true)
                Send(netcode, null, spawned ? KindUpgradeSpawn : KindUpgrade, result.UniqueId.Id, definition,
                    spawned ? Gzip.Compress(CoopGameSerializer.Serialize(result)) : Array.Empty<byte>());
        }

        internal static void PublishScriptUpgrade(string originalId, string definition)
        {
            var net = NetworkManager.Singleton;
            if (Enabled && net?.IsHost == true)
                Send(net, null, KindUpgrade, originalId, definition, Array.Empty<byte>());
        }

        internal static void PublishGrave(WgoData grave)
        {
            var net = NetworkManager.Singleton;
            if (Enabled && net?.IsHost == true)
                Send(net, null, KindGrave, grave.UniqueId.Id, null, Gzip.Compress(CoopGameSerializer.Serialize(grave)));
        }

        internal static void PublishConveyor(string root, byte[] payload)
        {
            var netcode = NetworkManager.Singleton;
            if (Enabled && netcode?.IsListening == true)
                Send(netcode, null, KindConveyorPlace, root, null, payload);
        }

        internal static void PlaceConveyorPart(ConveyorWgoData part) => Place(part, string.Empty);

        internal static WgoData FindStoryObject(string definition, string tag, string scene, Vector3 position,
            bool matchMovingNpc = false)
        {
            var objects = MainGame.WorldData?.GetWgoDataList(definition);
            if (objects == null) return null;
            if (matchMovingNpc && definition?.StartsWith("npc_", StringComparison.Ordinal) == true)
            {
                // The scene may already have moved the shared actor before another player
                // replays its entrance. Keep one world identity for a uniquely tagged NPC.
                var actors = objects.Where(data => data.CustomTag == tag).Take(2).ToArray();
                if (actors.Length == 1) return actors[0];
            }
            return objects.FirstOrDefault(data =>
                data.CustomTag == tag && data.WorldId == scene && (data.Position - position).sqrMagnitude < 0.0625f);
        }

        internal static void PublishStoryObject(WgoData data)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true || data == null) return;
            try
            {
                Send(net, null, KindStoryObject, data.UniqueId.Id, null, Gzip.Compress(CoopGameSerializer.Serialize(data)));
            }
            catch (Exception ex) { log.LogWarning("Could not share a story object: " + Plugin.Unwrap(ex).Message); }
        }

        internal static bool IsStoryActor(WgoData data) => data?.id?.StartsWith("npc_", StringComparison.Ordinal) == true;

        private static void TrackStoryInteraction(WgoData __instance, out string __state)
        {
            __state = null;
            if (!Enabled || NetworkManager.Singleton?.IsListening != true || CoopSceneShare.Replaying || !IsStoryActor(__instance)) return;
            var cue = __instance.PeekFirstAddedEvent();
            if (cue != null && !cue.isFake) __state = cue.str;
        }

        private static void ShareStoryInteraction(WgoData __instance, bool __result, string __state)
        {
            if (!__result || string.IsNullOrEmpty(__state) || Encoding.UTF8.GetByteCount(__state) > default(FixedString64Bytes).Capacity) return;
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true) return;
            try { Send(net, null, KindStoryInteractionConsumed, __instance.UniqueId.Id, __state, Array.Empty<byte>()); }
            catch (Exception ex) { log.LogWarning("Could not share a consumed story interaction: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void PublishStoryActorRemoval(WgoData actor)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true || !net.IsHost || MainGame.WorldData.GetWgoData(actor.UniqueId) != null) return;
            Send(net, null, KindRemove, actor.UniqueId.Id, null, Array.Empty<byte>());
        }

        internal static void ClearStoryActorRemovals() => pendingStoryActorRemovals.Clear();

        internal static void FlushStoryActorRemovals()
        {
            if (pendingStoryActorRemovals.Count == 0 || CoopSceneShare.ViewingStory || MainGame.WorldData == null) return;
            foreach (string id in pendingStoryActorRemovals.ToArray())
            {
                pendingStoryActorRemovals.Remove(id);
                Remove(id);
            }
        }

        internal static void PublishStoryPart(WgoData data, string variation)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true || data == null || string.IsNullOrEmpty(variation) ||
                Encoding.UTF8.GetByteCount(variation) > default(FixedString64Bytes).Capacity) return;
            if (data.MainWgoPartData?.variationId != variation && !data.AdditionalWgoPartsData.Any(part => part.variationId == variation)) return;
            Send(net, null, KindStoryPart, data.UniqueId.Id, variation, Array.Empty<byte>());
            if (CoopDiagnostics.Detailed) log.LogInfo($"Story object state sent: {data.id} -> {variation}.");
        }

        private static bool ApplyStoryPart(string id, string variation)
        {
            var data = MainGame.WorldData?.GetWgoData(SGuid.Parse(id));
            if (data == null || string.IsNullOrEmpty(variation)) return false;

            bool found = false;
            foreach (var part in data.AdditionalWgoPartsData.Prepend(data.MainWgoPartData))
            {
                if (part == null) continue;
                if (part.AvailableVariations == null && loadPartPrefab != null && WgoPartPool.Instance is WgoPartPool pool)
                {
                    // The game populates these definitions when it creates the view. A player
                    // who declined can still be far away, so read the same local prefab early.
                    var prefab = loadPartPrefab.Invoke(pool, new object[] { WgoPartPool.GetAddressableKey(part.id) }) as GameObject;
                    part.AvailableVariations = prefab?.GetComponent<WgoPart>()?.Variations
                        .Select(state => new WgoPartStateData(state.variationId, state.rotationIndex, state.mirror)).ToList();
                }
                var state = part.AvailableVariations?.Find(candidate => candidate.id == variation);
                if (state == null) continue;
                if (part.variationId != variation || part.rotationIndex != state.rotationIndex)
                    part.TryApplyState(data.UniqueId, variation, state.rotationIndex);
                found = true;
            }
            if (CoopDiagnostics.Detailed) log.LogInfo($"Story object state received: {data.id} -> {variation} (applied={found}).");
            return found;
        }

        internal static bool HasStoryHint(WgoData data, string name) =>
            data?.Events?.Exists(entry => entry != null && entry.isFake && entry.str == name) == true;

        internal static void PublishStoryHint(WgoData data, string name)
        {
            var net = NetworkManager.Singleton;
            if (!Enabled || net?.IsListening != true || string.IsNullOrEmpty(name) ||
                Encoding.UTF8.GetByteCount(name) > default(FixedString64Bytes).Capacity) return;
            byte kind = HasStoryHint(data, name) ? KindStoryHintAdd : KindStoryHintRemove;
            Send(net, null, kind, data.UniqueId.Id, name, Array.Empty<byte>());
        }

        private static bool ApplyStoryHint(string id, string name, bool active)
        {
            if (string.IsNullOrEmpty(name) || !Guid.TryParse(id, out _)) return false;
            var data = MainGame.WorldData?.GetWgoData(SGuid.Parse(id));
            if (data?.Events == null) return false;
            if (active)
            {
                if (!HasStoryHint(data, name)) data.AddInteractionEvent(name, isFake: true);
            }
            else if (notifyInteraction != null && data.Events.RemoveAll(entry => entry != null && entry.isFake && entry.str == name) > 0)
            {
                notifyInteraction.Invoke(data, null);
            }
            return true;
        }

        /// <summary>At the end of a hosted session.</summary>
        internal static void ResetJournal()
        {
            journal.Clear();
        }

        /// <summary>The join snapshot: this session's building changes, to one joiner, in order.</summary>
        internal static int SendSnapshotTo(ulong clientId)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsHost || journal.Count == 0)
            {
                return 0;
            }
            int sentChanges = 0;
            foreach (Change change in journal)
            {
                // The game's interaction may have consumed this marker since it was added.
                if (change.Kind == KindStoryHintAdd && !HasStoryHint(MainGame.WorldData?.GetWgoData(SGuid.Parse(change.Id)), change.Parent)) continue;
                // The live world copy already contains the result of native replacements and
                // teardown. Replaying an obsolete placement can consume the returned barracks
                // stock or recreate a building that the host has removed.
                if ((change.Kind == KindPlace || change.Kind == KindPlaceFight) &&
                    MainGame.WorldData?.GetWgoData(SGuid.Parse(change.Id)) == null) continue;
                byte[] payload = change.Payload;
                if (change.Kind == KindStoryObject)
                {
                    // Rejoining during a scene can miss the original spawn. Send the live
                    // object, with its current position and cues, only if it still exists.
                    var data = MainGame.WorldData?.GetWgoData(SGuid.Parse(change.Id));
                    if (data == null) continue;
                    payload = Gzip.Compress(CoopGameSerializer.Serialize(data));
                }
                if (change.Kind == KindTownStructure)
                {
                    var structure = MainGame.WorldData?.GetWsoData(SGuid.Parse(change.Id));
                    if (structure == null) continue;
                    payload = Gzip.Compress(CoopGameSerializer.Serialize(structure));
                }
                using (var writer = new FastBufferWriter(256 + payload.Length, Allocator.Temp))
                {
                    writer.WriteValueSafe(change.Kind);
                    writer.WriteValueSafe(new FixedString64Bytes(change.Id));
                    writer.WriteValueSafe(new FixedString64Bytes(change.Parent ?? string.Empty));
                    writer.WriteValueSafe(payload.Length);
                    writer.WriteBytesSafe(payload, payload.Length);
                    NetworkDelivery delivery = BuildDelivery(change.Kind, payload);
                    netcode.CustomMessagingManager.SendNamedMessage(BuildMessage, clientId, writer, delivery);
                }
                sentChanges++;
            }
            return sentChanges;
        }

        private static NetworkDelivery BuildDelivery(byte kind, byte[] payload) =>
            kind == KindGrave || kind >= KindConveyorPlace || payload.Length > 1000
                ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.ReliableSequenced;

        private static void Send(NetworkManager netcode, ulong? except, byte kind, string id, string parent, byte[] payload)
        {
            using (var writer = new FastBufferWriter(256 + payload.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(kind);
                writer.WriteValueSafe(new FixedString64Bytes(id));
                writer.WriteValueSafe(new FixedString64Bytes(parent ?? string.Empty));
                writer.WriteValueSafe(payload.Length);
                writer.WriteBytesSafe(payload, payload.Length);
                NetworkDelivery delivery = BuildDelivery(kind, payload);
                if (netcode.IsHost)
                {
                    Journal(kind, id, parent, payload);
                    foreach (ulong clientId in netcode.ConnectedClientsIds)
                    {
                        if (clientId != netcode.LocalClientId && clientId != except)
                        {
                            netcode.CustomMessagingManager.SendNamedMessage(BuildMessage, clientId, writer, delivery);
                        }
                    }
                }
                else
                {
                    netcode.CustomMessagingManager.SendNamedMessage(BuildMessage, NetworkManager.ServerClientId, writer, delivery);
                }
            }
            sent++;
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening ||
                (!netcode.IsHost && sender != NetworkManager.ServerClientId) ||
                (netcode.IsHost && (sender == netcode.LocalClientId || !System.Linq.Enumerable.Contains(CoopSession.MemberIds, sender))))
            {
                return;
            }
            byte kind = 255;
            string id = "?";
            try
            {
                reader.ReadValueSafe(out kind);
                if (kind > KindTownStructureRemove) return;
                if (netcode.IsHost && kind >= KindTownStructure) return;
                if (netcode.IsHost && kind >= KindUpgrade && kind != KindConveyorPlace &&
                    (kind < KindStoryObject || !CoopSceneShare.HasRemoteStory(sender))) return;
                reader.ReadValueSafe(out FixedString64Bytes idText);
                reader.ReadValueSafe(out FixedString64Bytes parentText);
                reader.ReadValueSafe(out int length);
                if (length < 0 || length > 1024 * 1024 ||
                    (kind >= KindStoryPart && kind <= KindStoryInteractionConsumed && length != 0))
                {
                    return;
                }
                byte[] payload = new byte[length];
                if (length > 0)
                {
                    reader.ReadBytesSafe(ref payload, length);
                }
                id = idText.ToString();
                if (netcode.IsHost && parentText.ToString() == TownConstruction) return;
                if (kind >= KindTownStructure)
                {
                    if (parentText.ToString() == TownConstruction) ApplyTownStructure(kind, id, payload);
                    return;
                }
                if (kind == KindConveyorPlace)
                {
                    applying = true;
                    try
                    {
                        if (CoopConveyorPlacement.Apply(id, payload) && netcode.IsHost)
                            Send(netcode, sender, kind, id, null, payload);
                    }
                    finally { applying = false; }
                    return;
                }
                if (kind == KindStoryInteractionConsumed)
                {
                    string cue = parentText.ToString();
                    if (string.IsNullOrEmpty(cue)) return;
                    var actor = netcode.IsHost ? CoopSceneShare.FindConsumedStoryActor(sender, id, cue) :
                        FindWgo(id) as WgoData ?? CoopSceneShare.FindConsumedStoryActor(null, id, cue);
                    if (!IsStoryActor(actor)) return;
                    int index = actor.Events.FindIndex(entry => entry != null && !entry.isFake && entry.str == cue);
                    if (index < 0) return;
                    actor.Events.RemoveAt(index);
                    notifyInteraction?.Invoke(actor, null);
                    if (netcode.IsHost) Send(netcode, sender, kind, id, cue, payload);
                    applied++;
                    return;
                }
                if (kind == KindStoryHintAdd || kind == KindStoryHintRemove)
                {
                    string name = parentText.ToString();
                    if (!ApplyStoryHint(id, name, kind == KindStoryHintAdd)) return;
                    if (netcode.IsHost) Send(netcode, sender, kind, id, name, payload);
                    applied++;
                    return;
                }
                if (kind == KindStoryPart)
                {
                    string variation = parentText.ToString();
                    if (!ApplyStoryPart(id, variation)) return;
                    if (netcode.IsHost) Send(netcode, sender, kind, id, variation, payload);
                    applied++;
                    return;
                }
                if (kind == KindStoryObject)
                {
                    var data = CoopGameSerializer.Deserialize(typeof(WgoData), Gzip.Decompress(payload)) as WgoData;
                    // Native corpse expiry creates an untagged marker. Only the host can
                    // publish one, and markers on the same tile can have different identities.
                    bool expiryMarker = !netcode.IsHost && data?.id == "body_drop_grave_object";
                    bool harvest = CoopStableIds.IsStoryHarvest(data);
                    if (data?.UniqueId.Id != id || (!expiryMarker && string.IsNullOrEmpty(data.CustomTag) && !harvest) ||
                        (harvest && CoopWorldSync.WasDestroyed(id)) ||
                        data.Definition == null || !(data.Position.sqrMagnitude < 1e12f) ||
                        MainGame.WorldData?.GetGameSceneDataById(data.WorldId) == null) return;
                    if (FindWgo(id) == null && (expiryMarker ||
                        FindStoryObject(data.id, data.CustomTag, data.WorldId, data.Position, matchMovingNpc: true) == null))
                        Place(data, string.Empty);
                    if (netcode.IsHost) Send(netcode, sender, kind, id, null, payload);
                    return;
                }
                if (kind == KindRemove && IsStoryActor(FindWgo(id) as WgoData))
                {
                    if (!netcode.IsHost)
                    {
                        // Let a viewer finish the actor's lines before applying the host's removal.
                        if (CoopSceneShare.ViewingStory) pendingStoryActorRemovals.Add(id);
                        else Remove(id);
                    }
                    return;
                }
                if (netcode.IsHost)
                {
                    Send(netcode, sender, kind, id, parentText.ToString(), payload);
                }
                applying = true;
                try
                {
                    if (kind == KindGrave)
                    {
                        CoopGraveSync.Apply(id, payload);
                        applied++;
                    }
                    else if (kind == KindUpgrade || kind == KindUpgradeSpawn)
                    {
                        if (kind == KindUpgradeSpawn) Place(id, string.Empty, payload);
                        CoopStationUpgrades.ApplyResult(id, parentText.ToString(), kind == KindUpgradeSpawn);
                    }
                    else if (kind == KindPlace || kind == KindPlaceFight)
                    {
                        object built = Place(id, parentText.ToString(), payload);
                        if (netcode.IsHost && built != null) CoopContributionStats.Record(sender, CoopContributionStats.Stat.Buildings);
                        if (parentText.ToString() == TownConstruction && (built ?? FindWgo(id)) is WgoData town &&
                            !town.LinkedFromTownBuildingUniqueId.IsEmpty &&
                            MainGame.WorldData.GetWgoData(town.LinkedFromTownBuildingUniqueId) is WgoData worker)
                            worker.LinkedToTownBuildingUniqueId = town.UniqueId;
                        if (netcode.IsHost && built is WgoData grave && grave.id == "grave_empty_place")
                            CoopTutorialProgress.RecognizeGrave(grave);
                        if (built != null && kind == KindPlaceFight)
                        {
                            ListWithMilitaryBase(built);
                        }
                        else if (built is WgoData fortification && IsBaseBuilding(fortification))
                        {
                            MainGame.Instance.GameSave.militaryBaseData.AddBaseBuilding(fortification);
                        }
                    }
                    else if (kind == KindRemove)
                    {
                        if (parentText.ToString() == TownConstruction && FindWgo(id) is WgoData oldTownObject)
                            MainGame.WorldData.GetGameSceneDataById(oldTownObject.WorldId)?.RemoveWgoData(oldTownObject);
                        else
                            Remove(id, applyBuildingEffects: true);
                    }
                }
                finally
                {
                    applying = false;
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Build sync: could not apply a building change from " + sender + " (kind " + kind + ", " + id + "): " + Plugin.Unwrap(ex).Message + " at " + CoopDiagnostics.FirstFrames(Plugin.Unwrap(ex)));
            }
        }

        private static object Place(string id, string parent, byte[] payload)
        {
            if (FindWgo(id) != null)
            {
                return null;
            }
            object data = CoopGameSerializer.Deserialize(Plugin.FindGameType("WgoData"), Gzip.Decompress(payload));
            if (data == null)
            {
                return null;
            }
            if (data is WgoData grave && CoopGraveSync.IsGrave(grave) &&
                CoopGraveSync.At(MainGame.WorldData?.GetGameSceneDataById(grave.WorldId), grave.Position) != null)
                return null;
            return Place(data, parent);
        }

        private static object Place(object data, string parent)
        {
            // A deserialized object is set up as the game sets up every object when a save loads:
            // its parts' dock points, craft, movement and health components. Without it a building
            // mirrored from another player was half made here until the next load — the garden
            // bed's navigation and a zombie assigned to the station threw on the missing dock points.
            data.GetType().GetMethod("PrepareForGame", Type.EmptyTypes)?.Invoke(data, null);
            object world = WorldData();
            world.GetType().GetMethod("AddWgoData", new[] { Plugin.FindGameType("WgoData"), typeof(bool) }).Invoke(world, new[] { data, (object)false });
            if (data is WgoData building && !string.IsNullOrEmpty(parent) && parent != TownConstruction)
            {
                var authored = GameBalance.Me.GetData<BuildingDef>(parent);
                if (authored?.buildingMode == BuildingDef.BuildingMode.Place && authored.wgoId == building.id)
                    ApplyPlacementEffects(building, authored, add: true);
            }
            // A workbench extension: the placed object names its workbench; the workbench's side of
            // the link is made here, as the builder's machine made it.
            if (CoopDiagnostics.GetMember(data, "workbenchParents") is System.Collections.IEnumerable parents)
            {
                foreach (object parentGuid in parents)
                {
                    if (FindWgo(Convert.ToString(CoopDiagnostics.GetMember(parentGuid, "Id"))) is object parentData)
                    {
                        parentData.GetType().GetMethod("AddWorkbenchExtension")?.Invoke(parentData, new[] { CoopDiagnostics.GetMember(data, "UniqueId") });
                    }
                }
            }
            applied++;
            log.LogInfo("Build sync: placed " + CoopDiagnostics.GetMember(data, "id") + " " + Short(IdOf(data)) + " as another player did.");
            return data;
        }

        /// <summary>
        /// As <c>FightingBuildPointer</c> does after placing: the base lists the building, and makes
        /// it a defender. That needs its view, which exists only where its scene is shown here;
        /// elsewhere the building is placed and listed later by the game's own teardown.
        /// </summary>
        private static void ListWithMilitaryBase(object built)
        {
            Type gameScene = Plugin.FindGameType("GameScene");
            object uniqueId = CoopDiagnostics.GetMember(built, "UniqueId");
            MethodInfo view = gameScene == null || uniqueId == null ? null : gameScene.GetMethod("GetWgoViewGlobal", new[] { uniqueId.GetType() });
            if (view == null || view.Invoke(null, new[] { uniqueId }) == null)
            {
                log.LogInfo("Build sync: fight building " + Short(IdOf(built)) + " placed; not listed with the base here (not in view).");
                return;
            }
            object save = CoopDiagnostics.GetMember(CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance"), "GameSave");
            object militaryBase = CoopDiagnostics.GetMember(save, "militaryBaseData");
            militaryBase?.GetType().GetMethod("AddFightBuilding")?.Invoke(militaryBase, new[] { built });
        }

        private static void Remove(string id, bool applyBuildingEffects = false)
        {
            object data = FindWgo(id);
            if (data == null)
            {
                return;
            }
            object world = WorldData();
            if (applyBuildingEffects && data is WgoData fortification && IsBaseBuilding(fortification))
                MainGame.Instance.GameSave.militaryBaseData.RemoveBaseBuilding(fortification);
            world.GetType().GetMethod("RemoveWgoDataFromGameScene", new[] { Plugin.FindGameType("WgoData"), typeof(bool) }).Invoke(world, new[] { data, (object)true });
            if (applyBuildingEffects && data is WgoData building &&
                GameBalance.Me.removableWgos.TryGetValue(building.id, out var definition))
                ApplyPlacementEffects(building, definition, add: false);
            applied++;
            log.LogInfo("Build sync: removed " + Short(id) + " as another player did.");
        }

        private static bool IsBaseBuilding(WgoData building) =>
            GameBalance.Me.buildableWgos.TryGetValue(building.id, out var definition) &&
            definition.buildingMode == BuildingDef.BuildingMode.FightBuilding;

        private static Match MatchZoneRectangle(LazyExpression expression) =>
            ZoneRectangle.Match((expression.GetRawExpressionString() ?? string.Empty).Trim().TrimEnd(';'));

        private static void ApplyPlacementEffects(WgoData building, BuildingDef definition, bool add)
        {
            bool changedLayout = false;
            foreach (var expression in definition.expressionAfterBuilding)
            {
                var match = MatchZoneRectangle(expression);
                if (!match.Success || (match.Groups[1].Value == "AddCustomRectToWZ") != add) continue;
                var zone = MainGame.WorldData.GetWorldZoneDataById(match.Groups[2].Value);
                if (zone?.Definition?.hasCustomQualityZones != true || zone.gameSceneId != building.WorldId ||
                    !int.TryParse(match.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int columns) ||
                    !int.TryParse(match.Groups[4].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int rows)) continue;

                var position = building.Position;
                var rect = new Rect(new Vector2(position.x, position.z),
                    Vector2.Scale(BuildConsts.BUILD_GRID_SIZE_WORLD_UNIT, new Vector2(columns, rows)));
                bool exists = zone.CustomQualityZonesRectList.Contains(rect);
                if (add && !exists)
                {
                    zone.AddCustomQualityRect(rect);
                    changedLayout = true;
                }
                if (!add && exists) changedLayout |= zone.RemoveCustomQualityRect(rect);
            }

            // A module's placement limit comes from a separate world counter. Advance it
            // only when the same authored change adds or removes a real scoring area.
            if (!changedLayout) return;
            foreach (var expression in definition.expressionAfterBuilding)
            {
                var counter = PlacementCount.Match((expression.GetRawExpressionString() ?? string.Empty).Trim().TrimEnd(';'));
                if (!counter.Success || (counter.Groups[1].Value == "AddWorldPar") != add ||
                    counter.Groups[2].Value != building.id ||
                    !int.TryParse(counter.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int count)) continue;
                MainGame.WorldData.AddGameRes(building.id, add ? count : -count);
            }
        }

        // ------------------------------------------------------------------ helpers

        private static object FindWgo(string id)
        {
            object world = WorldData();
            Type sguid = Plugin.FindGameType("SGuid");
            MethodInfo parse = AccessTools.Method(sguid, "Parse");
            MethodInfo get = world == null ? null : AccessTools.Method(world.GetType(), "GetWgoData", new[] { sguid });
            return parse == null || get == null ? null : get.Invoke(world, new[] { parse.Invoke(null, new object[] { id }) });
        }

        private static object WorldData()
        {
            object mainGame = CoopDiagnostics.GetStatic(Plugin.FindGameType("MainGame"), "Instance");
            object save = mainGame == null ? null : CoopDiagnostics.GetMember(mainGame, "GameSave");
            return save == null ? null : CoopDiagnostics.GetMember(save, "worldData");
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

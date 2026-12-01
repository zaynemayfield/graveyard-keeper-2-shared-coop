using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Share the host's grave after a native stage or decoration change.</summary>
    internal static class CoopGraveSync
    {
        private static readonly HashSet<WgoData> dirty = new HashSet<WgoData>();
        private static ManualLogSource log;
        private static bool installed;
        private static WorldData checkedWorld;

        internal static bool IsGrave(WgoData data) => IsGraveKind(data?.id);

        private static bool IsGraveKind(string kind) => kind == "grave_empty_place" || kind == "grave_empty" ||
            kind == "grave_body" || kind == "grave_ground" || kind == "grave_exhume";

        internal static bool QueueNativeReplacement(WgoData previous, string previousKind)
        {
            if (!installed || !CoopBuildSync.Enabled || NetworkManager.Singleton is not { IsHost: true, IsListening: true } ||
                previous == null || !IsGraveKind(previousKind)) return false;

            var scene = MainGame.WorldData?.GetGameSceneDataById(previous.WorldId);
            var replacement = At(scene, previous.Position);
            if (replacement == null || replacement.id == previousKind) return false;

            // Digging and covering run through native death logic. Snapshot the new grave
            // instead of also queuing a lethal hit against the guest's outgoing stage.
            Changed(replacement);
            return true;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.Method(typeof(WorldData), nameof(WorldData.ChangeWgoData)),
                    postfix: new HarmonyMethod(typeof(CoopGraveSync), nameof(Changed)));
                harmony.Patch(AccessTools.Method(typeof(WorldData), nameof(WorldData.ReplaceWgoData)),
                    postfix: new HarmonyMethod(typeof(CoopGraveSync), nameof(Replaced)));
                harmony.Patch(AccessTools.Method(typeof(PlayerData), nameof(PlayerData.InsertOverheadItemTo), new[] { typeof(WgoData), typeof(Item) }),
                    postfix: new HarmonyMethod(typeof(CoopGraveSync), nameof(Changed)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.OnCraftEnd)),
                    postfix: new HarmonyMethod(typeof(CoopGraveSync), nameof(DecorationFinished)));
                installed = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Grave sync unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void Changed(WgoData wgoData)
        {
            if (installed && CoopBuildSync.Enabled && NetworkManager.Singleton?.IsHost == true && IsGrave(wgoData))
                dirty.Add(wgoData);
        }

        private static void Replaced(WgoData __result) => Changed(__result);
        private static void DecorationFinished(WgoData __instance) => Changed(__instance);

        internal static void ReceivedContainer(WgoData grave)
        {
            if (grave?.id == "grave_empty") Changed(grave);
        }

        internal static void Reset()
        {
            dirty.Clear();
            checkedWorld = null;
        }

        internal static void Tick()
        {
            if (!installed || !CoopBuildSync.Enabled || NetworkManager.Singleton?.IsHost != true ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            var world = MainGame.WorldData;
            if (world == null) return;
            if (checkedWorld != world)
            {
                checkedWorld = world;
                // Older hosts could save the corpse inside an object still marked as an empty hole.
                foreach (var grave in world.GetWgoDataList("grave_empty"))
                    if (HasOneBody(grave)) dirty.Add(grave);
            }
            if (dirty.Count == 0) return;
            // Native scripts can change the stage and insert the body in the same
            // interaction. Send the completed state after those steps have run.
            var pending = new List<WgoData>(dirty);
            dirty.Clear();
            foreach (WgoData grave in pending)
            {
                try
                {
                    if (world.GetWgoData(grave.UniqueId) != grave) continue;
                    if (grave.id == "grave_empty" && HasOneBody(grave))
                    {
                        // The guest's insertion already transferred the existing item. Advance
                        // only the object's stage, leaving the normal shovel work to the players.
                        world.ChangeWgoData(grave, "grave_body");
                        dirty.Remove(grave);
                        log.LogInfo("Grave sync: recognised the corpse already in the dug grave.");
                    }
                    if (grave.id == "grave_ground" && HasOneBody(grave))
                        CoopTutorialProgress.RecognizeGrave(grave);
                    CoopBuildSync.PublishGrave(grave);
                    CoopBodySync.RefreshGraveWindow(grave);
                }
                catch (Exception ex)
                {
                    log.LogWarning("Grave sync: " + Plugin.Unwrap(ex).Message);
                }
            }
        }

        internal static bool CanInsertBody(WgoData grave) => grave?.id == "grave_empty" && CountBodies(grave) == 0;

        private static bool HasOneBody(WgoData grave) => CountBodies(grave) == 1;

        private static int CountBodies(WgoData grave)
        {
            int bodies = 0;
            foreach (Item item in grave.Inventory.Data.Inventory)
            {
                if (item == null || item.IsEmpty || !item.Definition.itemGroupIds.Contains("body")) continue;
                bodies += item.Count;
            }
            return bodies;
        }

        internal static WgoData At(GameSceneData scene, Vector3 position)
        {
            // Replacements may have different IDs. Match the same grave tile using
            // the position the game preserved, with a margin for save rounding.
            return scene?.wgoDataList.Find(data => IsGrave(data) &&
                (data.Position - position).sqrMagnitude < 0.0025f);
        }

        internal static void Apply(string id, byte[] payload)
        {
            var grave = CoopGameSerializer.Deserialize(typeof(WgoData), Gzip.Decompress(payload)) as WgoData;
            if (!IsGrave(grave) || grave.UniqueId.Id != id) return;
            var world = MainGame.WorldData;
            var scene = world?.GetGameSceneDataById(grave.WorldId);
            if (scene == null) return;
            WgoData existing = world.GetWgoData(grave.UniqueId);
            if (existing != null && (!IsGrave(existing) || existing.WorldId != grave.WorldId)) return;
            WgoData at = At(scene, grave.Position);
            grave.PrepareForGame();
            if (existing != null) scene.RemoveWgoData(existing);
            if (at != null && !ReferenceEquals(at, existing)) scene.RemoveWgoData(at);
            // The native add/remove path rebuilds the view, inventory-based quality
            // and zone membership without repeating a burial or awarding its rewards.
            world.AddWgoData(grave);
            CoopBodySync.RefreshGraveWindow(grave);
        }
    }
}

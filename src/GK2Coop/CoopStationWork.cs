using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopStationWork
    {
        private static readonly List<WgoData> temporaryWorkers = new List<WgoData>();
        private static AccessTools.FieldRef<WgoData, SGuid> workerId;
        private static ManualLogSource log;

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                workerId = AccessTools.FieldRefAccess<WgoData, SGuid>("workerId");
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.TrySetWorker)),
                    postfix: new HarmonyMethod(typeof(CoopStationWork), nameof(TrackGuestWorker)));
                harmony.Patch(AccessTools.Method(typeof(UIResourceBasedCraftWindow), nameof(UIResourceBasedCraftWindow.Hide)),
                    prefix: new HarmonyMethod(typeof(CoopStationWork), nameof(ReleaseStudyWindow)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.OnCraftEnd)),
                    postfix: new HarmonyMethod(typeof(CoopStationWork), nameof(StudyFinished)));
            }
            catch (Exception ex)
            {
                log.LogWarning("Station work: could not install hooks: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool IsStation(WgoData wgo)
        {
            switch (wgo?.Definition?.interactionType)
            {
                case WGODef.InteractionType.Craft:
                case WGODef.InteractionType.Garden:
                case WGODef.InteractionType.GardenStation:
                case WGODef.InteractionType.Survey:
                    return true;
                default:
                    return false;
            }
        }

        private static void TrackGuestWorker(WgoData __instance, IWorker worker, bool __result)
        {
            if (__result && CoopPlayerContext.IsActive && worker is PlayerController && IsStation(__instance))
                temporaryWorkers.Add(__instance);
        }

        // Called before restoring the player statics: the native worker lookup still resolves
        // to the guest during this call. Never leave that transient assignment in world data.
        internal static void ReleaseGuestWorkers()
        {
            foreach (WgoData station in temporaryWorkers)
            {
                try
                {
                    if (station.Worker is PlayerController worker && ReferenceEquals(worker.PlayerData, MainGame.PlayerData))
                        station.ClearWorker();
                }
                catch (Exception ex) { log.LogWarning("Station work: could not release guest worker: " + Plugin.Unwrap(ex).Message); }
            }
            temporaryWorkers.Clear();
        }

        internal static void RecoverSavedWorkers(GameSave save)
        {
            if (save == null || workerId == null) return;
            foreach (GameSceneData scene in save.worldData.gameSceneDataList)
            foreach (WgoData station in scene.wgoDataList)
            {
                if (!IsStation(station)) continue;
                try
                {
                    SGuid id = workerId(station);
                    if (!SGuid.IsNullOrEmpty(id) && save.zombieSystemData.GetZombie(id) == null &&
                        (MainGame.PlayerController?.WorkerActivity as PlayerActivity)?.WgoData != station)
                        station.ClearWorker();
                }
                catch (Exception ex) { log.LogWarning("Station work: could not recover worker at " + station.id + ": " + Plugin.Unwrap(ex).Message); }
            }
        }

        private static void ReleaseStudyWindow(UIResourceBasedCraftWindow __instance)
        {
            if (NetworkManager.Singleton?.IsListening != true) return;
            var data = CoopDiagnostics.GetMember(__instance, "data") as UIResourceBasedCraftWindowData;
            WgoData station = data?.WgoData;
            var controller = MainGame.PlayerController;
            if (station != null && controller != null && ReferenceEquals(station.Worker, controller) &&
                (controller.WorkerActivity as PlayerActivity)?.WgoData != station)
                station.ClearWorker();
        }

        private static void StudyFinished(CraftElementBase ce)
        {
            if (!CoopPlayerContext.IsActive && ce is CraftElementSurvey survey && !survey.Definition.isScienceFuelCraft)
                CoopKnowledgeSync.PublishStudy(survey.Definition);
        }
    }
}

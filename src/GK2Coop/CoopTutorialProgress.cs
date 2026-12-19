using System;
using System.Linq;
using BepInEx.Logging;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopTutorialProgress
    {
        internal static bool Enabled { get; set; } = true;
        private static ManualLogSource log;
        internal static void Init(ManualLogSource source) { log = source; }

        internal static void RecognizeGrave(WgoData grave)
        {
            if (!Enabled || MainGame.Instance?.GameSave == null) return;
            if (grave.id == "grave_empty_place")
            {
                CompleteFromWorld("5_intro_graveyard_build_grave", GlobalEventsSystem.Event.Type.BuildBuilding, grave.id);
                return;
            }
            if (grave.id != "grave_ground") return;
            // Mirrored object deaths omit native quest triggers. The occupied, covered grave
            // is sufficient evidence for the host to run its own tutorial checks.
            CompleteFromWorld("5_intro_graveyard_bury_body", GlobalEventsSystem.Event.Type.WgoDead, "grave_body");
            if (grave.AdditionalWgoPartsData.Any(part => part.id == "grave_top_wd_0"))
                CompleteFromWorld("5_intro_graveyard_put_sign", GlobalEventsSystem.Event.Type.CraftFinish, "set_grave_top_wd_0");
        }

        private static void CompleteFromWorld(string id, GlobalEventsSystem.Event.Type trigger, string value)
        {
            var quest = MainGame.Instance.GameSave.questSystemData.questCollection.quests.FirstOrDefault(q => q.id == id);
            if (quest?.status == QuestStatus.InProgress && quest.Definition.finishCheck.triggerType == trigger &&
                quest.Definition.finishCheck.triggerId == value)
                GlobalEventsSystem.FireTrigger(trigger, value);
        }

        internal static void Tick()
        {
            if (!Enabled || NetworkManager.Singleton?.IsHost != true || MainGame.Instance?.GameSave == null) return;
            var keeper = MainGame.PlayerController;
            if (keeper == null || CoopSceneShare.ViewingStory || GameUi.InCinematic) return;
            // A tutorial popup on the headless avatar cannot stop the real players
            // using the table. Wait until the server has resumed and the keeper is
            // clear of story control and travel before firing the follow-up scene.
            if (CoopDedicatedHost.Enabled
                ? CoopDedicatedHost.Idle || CoopSession.PlayingIds.Length == 0 ||
                  !keeper.IsControlEnabledByType(TakenControlType.ByFlow) || !keeper.IsControlEnabledByType(TakenControlType.ByTeleport)
                : !keeper.IsControlsEnabled) return;
            try
            {
                var save = MainGame.Instance.GameSave;
                var quest = save.questSystemData.questCollection.quests.FirstOrDefault(q => q.id == "5_intro_graveyard_place_body");
                if (quest?.status != QuestStatus.InProgress) return;
                var finish = quest.Definition.finishCheck;
                if (finish.triggerType != GlobalEventsSystem.Event.Type.PlayerInsertBodyToAutopsy) return;
                var parts = finish.triggerId.Split(':');
                if (parts.Length != 2) return;
                foreach (var scene in save.worldData.gameSceneDataList)
                    foreach (var table in scene.wgoDataList)
                    {
                        if (table?.Inventory == null || table.Inventory.Data.GetTotalCountInInventory(parts[1]) == 0) continue;
                        var view = GameScene.GetWgoViewGlobal(table.UniqueId);
                        if (table.id != parts[0] && table.Definition.id != parts[0] && view?.Id != parts[0]) continue;
                        // Container sync carries the body, but the native insertion event
                        // occurred on the other PC, possibly before this quest was listening.
                        log.LogInfo("Tutorial recovery: recognising the corpse already on the autopsy table.");
                        GlobalEventsSystem.FireTrigger(finish.triggerType, finish.triggerId);
                        return;
                    }
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("Tutorial progress recovery disabled: " + Plugin.Unwrap(ex).Message); }
        }
    }
}

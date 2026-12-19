using System;
using System.Linq;
using UnityEngine;

namespace GK2Coop
{
    // These journal entries in game 1.012.7 have missing or disabled ends. Credit
    // the corresponding playable milestone without rerunning the retired scripts.
    internal static class CoopLegacyQuests
    {
        internal const string PalaceEntry = "127_palace_battle_start";
        internal const string PalaceRetreat = "127_palace_battle_retreat";
        internal const string PalaceDefeat = "127_palace_battle_lose";
        private const string GuardTutorial = "15_guards_battle_1_tutorial";

        internal static bool IsSupported(string id) => id switch
        {
            "new_game" or GuardTutorial or "27_port_astrologer_wait" or "58_port_supplies_bigger_order" or
            PalaceEntry or PalaceRetreat or PalaceDefeat or
            "201_factory_storage_visit" or "201_factory_storage_clean" or "201_factory_storage_porter" or
            "201_factory_storage_bigger_order" or "202_factory_conveyor_enter" or "202_factory_conveyor_gear" or
            "202_factory_conveyor_work" or "202_factory_conveyor_gear_work" or "202_factory_conveyor_porter" or
            "203_factory_mine_pass" or "203_factory_mine_porter" or "203_factory_mine_forest" or
            "203_factory_mine_enter" or "203_factory_mine_miner" or "204_crossroad_resurrection_graveyard_1" or
            "204_crossroad_resurrection_graveyard_2" or "204_crossroad_resurrection_third_larry" => true,
            _ => false
        };

        internal static void Reconcile(GameSave save)
        {
            var quests = save.questSystemData;
            var world = save.worldData;
            bool Done(string id) => quests.IsQuestInStatus(id, QuestStatus.Completed);
            bool Started(string id) => quests.IsQuestInStatus(id, QuestStatus.InProgress) || Done(id);
            void Credit(string id, bool earned)
            {
                if (earned) CoopQuestSync.CompleteLegacy(id);
            }

            Credit("new_game", Started("1_intro_prison_start"));
            Credit(GuardTutorial, Done("15_guards_fightback_win") || Done("15_guards_fightback_win_demo"));
            Credit("27_port_astrologer_wait", Started("27_port_astrologer_meet"));
            Credit(PalaceEntry, Done("127_palace_battle_win"));

            var warehouse = world?.GetWorldZoneDataById("warehouse_cellar");
            bool factoryFound = Done("123_basement_factory_find");
            bool originalOrder = Done("58_port_supplies_order");
            bool storageOpened = (Started("201_factory_storage_visit") || Done("58_port_supplies_leaving_again") ||
                Done("58_port_supplies_leaving_again_side")) &&
                (factoryFound || CoopBodies.All().Any(body => body != null && warehouse != null &&
                    warehouse.wholeZoneRect.Contains(new Vector2(body.transform.position.x, body.transform.position.z))));
            bool storageVisited = storageOpened || Done("201_factory_storage_visit");
            bool storageCleared = storageVisited && MainGame.PlayerData.GetResInt("zombie_conveyor_transporter_ready") >= 4;
            var storagePorter = world?.GetWgoDataList("conveyor_storage_porter_station_1")?.FirstOrDefault();
            var minePorter = world?.GetWgoDataList("porter_station_mine")?.FirstOrDefault();
            bool storageBuilt = storageCleared && (storagePorter != null ||
                save.knowledgeSystem.lockedBuildings.Contains("conveyor_storage_porter_station_1_s"));
            Credit("201_factory_storage_visit", storageOpened);
            Credit("201_factory_storage_clean", storageCleared);
            Credit("201_factory_storage_porter", storageBuilt);

            if (originalOrder && (!Done("58_port_supplies_bigger_order") || !Done("201_factory_storage_bigger_order")))
            {
                // The shipped repeat warehouse requisitions are fulfilled through the normal
                // pallet and payment flow. Count distinct orders of more than one crate.
                int largeOrders = save.vendorSystem.GetVendor("npc_workshop_foreman")?.Orders
                    .Where(order => order.Definition?.count > 1 && order.id != "quest_order_iron" &&
                        (order.IsFinishedOnce || order.State == VendorOrderState.Finished))
                    .Select(order => order.id).Distinct().Take(2).Count() ?? 0;
                Credit("58_port_supplies_bigger_order", largeOrders >= 1);
                Credit("201_factory_storage_bigger_order", storageBuilt && largeOrders >= 2);
            }

            var conveyor = MainGame.Instance.conveyorSystem;
            bool power = factoryFound && Done("123_basement_factory_finish") && conveyor?.HasEnoughPower == true;
            bool belts = power && !conveyor.IsPaused &&
                conveyor.ConveyorWorldZone?.GetTotalQuality(WorldZoneWgoQualityType.ConveyorCells) > 0;
            Credit("202_factory_conveyor_enter", factoryFound);
            Credit("202_factory_conveyor_gear", power);
            Credit("202_factory_conveyor_work", belts);
            Credit("202_factory_conveyor_gear_work", belts);
            bool storageWorker = storagePorter?.Worker != null ||
                world?.GetWgoDataList("porter_station_conveyor_storage")?.Any(porter => porter.Worker != null) == true;
            Credit("202_factory_conveyor_porter", belts && storageBuilt && storageWorker);

            bool mineVisited = Done("123_basement_factory_mine");
            RecoverMineBlockages(save, factoryFound && mineVisited);
            Credit("203_factory_mine_pass", factoryFound && Started("123_basement_factory_mine"));
            Credit("203_factory_mine_enter", mineVisited);
            Credit("203_factory_mine_porter", mineVisited && minePorter != null);
            Credit("203_factory_mine_forest", mineVisited && Done("unlock_quarry_cave"));
            Credit("203_factory_mine_miner", mineVisited && minePorter?.Worker != null);

            if (!Done("137_base_resurrection_lab_chest")) return;
            var graveyard = world?.GetWorldZoneDataById("graveyard");
            float quality = graveyard?.GetTotalQuality() ?? 0;
            Credit("204_crossroad_resurrection_graveyard_1", quality >= 40);
            Credit("204_crossroad_resurrection_graveyard_2", quality >= 80);
            Credit("204_crossroad_resurrection_third_larry", Done("73_crossroad_better_upgraded"));
        }

        private static void RecoverMineBlockages(GameSave save, bool mineVisited)
        {
            const string unlock = "unlock_zombie_porters";
            const string quarry = "unlock_quarry_cave";
            const string basement = "unlock_basement_blockage_mine";
            var quests = save.questSystemData;
            var world = save.worldData;
            if (!mineVisited || world == null ||
                !quests.questCollection.questsCache.TryGetValue(unlock, out var chain) ||
                chain.status is QuestStatus.Completed or QuestStatus.Canceled ||
                !quests.IsQuestInStatus("123_basement_factory_clean", QuestStatus.Completed)) return;

            // Older saves can have removed both work sites without the hidden unlock quests running.
            // Check the open quarry portal and the cleared Factory passage before replaying the story.
            if (world.gdPointsData.GetGDPointDataById("gd_quarry_cave")?.Enabled != true ||
                world.gdPointsData.GetGDPointDataById("gd_quarry_cave_broken")?.Enabled != false ||
                world.GetWgoDataList("quarry_cave_blocked_work")?.Count > 0 ||
                world.GetWgoDataList("basement_blockage_mine")?.Count > 0 ||
                world.GetWgoDataList("tp_RT_mine_exit")?.Count != 1) return;

            if (chain.status is QuestStatus.Available or QuestStatus.Awaiting) quests.StartQuest(unlock);
            if (!quests.IsQuestInStatus(unlock, QuestStatus.InProgress)) return;
            if (quests.IsQuestInStatus(quarry, QuestStatus.InProgress)) quests.CompleteQuest(quarry);
            if (quests.IsQuestInStatus(basement, QuestStatus.InProgress)) quests.CompleteQuest(basement);
        }

        internal static bool Apply(QuestSystemData system, QuestData quest, bool grantReward = false)
        {
            if (quest?.Definition == null || quest.status == QuestStatus.Completed || !IsSupported(quest.id)) return false;

            // Use the journal's normal trigger cleanup. Retired quest chains would rerun
            // old bootstrap and follow-up actions. The two graveyard payouts still apply.
            var effects = quest.Definition.execExpressionsFinish;
            bool graveyardReward = quest.id == "204_crossroad_resurrection_graveyard_1" ||
                quest.id == "204_crossroad_resurrection_graveyard_2";
            try
            {
                quest.Definition.execExpressionsFinish = grantReward && graveyardReward
                    ? effects.Where(effect => effect.GetRawExpressionString().StartsWith("DropItem(", StringComparison.Ordinal)).ToList()
                    : new();
                if (quest.status == QuestStatus.Canceled) quest.status = QuestStatus.Available;
                system.CompleteQuest(quest.id);
                return quest.status == QuestStatus.Completed;
            }
            finally { quest.Definition.execExpressionsFinish = effects; }
        }
    }
}

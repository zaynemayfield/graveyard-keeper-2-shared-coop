using System;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>The host alone advances conveyor transfers and their crafting workers.</summary>
    internal static class CoopConveyorSync
    {
        private const string WorkshopRecipe = "conveyor_armor_0";
        private static ManualLogSource log;
        private static int clientTicksSkipped;

        internal static bool Enabled { get; set; } = true;

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static string Describe()
        {
            return "joiner conveyor ticks skipped=" + clientTicksSkipped;
        }

        private static bool WorkshopArmourActive =>
            MainGame.Instance?.GameSave?.questSystemData.IsQuestInStatus("3_intro_defence_armour", QuestStatus.InProgress) == true;

        internal static bool IsWorkshopArmour(WgoData workbench, string recipe) =>
            recipe == WorkshopRecipe && workbench != null && WorkshopArmourActive && workbench == WorkshopBench();

        private static WgoData WorkshopBench()
        {
            var world = MainGame.WorldData;
            var output = world?.GetWgoDataByCustomTag("conveyor_chest_workshop_output");
            if (output == null) return null;
            // The shipped workbench is identified by its definition and sits in front of this chest.
            return world.GetWgoDataList("conveyor_woodworkbench")
                .Where(bench => bench.WorldId == output.WorldId && (bench.Position - output.Position).sqrMagnitude < 16f)
                .OrderBy(bench => (bench.Position - output.Position).sqrMagnitude).FirstOrDefault();
        }

        internal static void Tick()
        {
            if (!Enabled || NetworkManager.Singleton is not { IsHost: true, IsListening: true } ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            var conveyor = MainGame.Instance.conveyorSystem;
            if (conveyor == null) return;
            if (!WorkshopArmourActive)
            {
                // The opening workshop ends by pausing the shared conveyor system.
                // Once the basement factory has working belts, that pause has served its purpose.
                if (conveyor.IsPaused && MainGame.Instance.GameSave?.questSystemData
                        .IsQuestInStatus("123_basement_factory_finish", QuestStatus.Completed) == true &&
                    conveyor.ConveyorWorldZone?.GetTotalQuality(WorldZoneWgoQualityType.ConveyorCells) > 0 &&
                    conveyor.HasEnoughPower)
                    conveyor.IsPaused = false;
                return;
            }
            var workbench = WorkshopBench();
            if (workbench == null || (workbench.Worker != null && !conveyor.IsPaused)) return;
            var craft = workbench.CraftComponent;
            if (craft?.CurrentCraftElement?.CraftId == WorkshopRecipe ||
                craft?.CraftElementsQueue.Exists(item => item.CraftId == WorkshopRecipe) == true)
                StartWorkshopArmourWorker(workbench);
        }

        internal static void StartWorkshopArmourWorker(WgoData workbench)
        {
            if (!Enabled || MainGame.Instance?.conveyorSystem == null) return;
            // The Foreman creates this worker on the speaker's machine. When a guest
            // queues the job, its worker and unpause must follow the job to the host.
            if (workbench.Worker == null)
            {
                var body = GameBalance.Me.GetData<BodyDef>("body_zombie_test_2")?.GenerateItem();
                if (body == null) return;
                var worker = MainGame.ZombieSystemData.CreateZombieDrop("zombie", workbench.Position,
                    workbench.WorldId, body, "collar_bronze", null, true);
                if (worker == null) return;
                worker.AttachToConveyorCraftWgoData(workbench.UniqueId, worker.ZombieItem, null);
            }
            MainGame.Instance.conveyorSystem.IsPaused = false;
        }

        internal static void Install(Harmony harmony)
        {
            if (!Enabled) return;
            try
            {
                MethodInfo update = AccessTools.Method(Plugin.FindGameType("ConveyorSystem"), "CustomUpdate", new[] { typeof(float) });
                if (update == null) throw new MissingMethodException("ConveyorSystem", "CustomUpdate");
                harmony.Patch(update, prefix: new HarmonyMethod(typeof(CoopConveyorSync).GetMethod(nameof(UpdatePrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                log.LogInfo("Conveyor sync: host alone advances conveyor items and workers.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Conveyor sync disabled: " + ex.Message);
            }
        }

        private static bool UpdatePrefix()
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || netcode.IsHost ||
                !netcode.IsConnectedClient || !CoopSession.Welcomed) return true;
            clientTicksSkipped++;
            return false;
        }
    }
}

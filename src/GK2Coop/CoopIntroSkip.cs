using System;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    // A new-world checkpoint matched to the host's 2026-11-26 F9 snapshot.
    internal static class CoopIntroSkip
    {
        internal const string WorldMarker = "gk2coop_intro_crossroads_v1";
        internal const string KitMarker = "gk2coop_intro_starter_kit_v1";
        private const string PromptsCleanedMarker = "gk2coop_intro_prompts_cleaned_v1";
        internal static readonly Vector3 Position = new Vector3(70.56f, 3.60f, 15.60f);
        internal static ConfigEntry<bool> NewGamesSetting;
        internal static bool Enabled { get; set; } = true;
        private static ManualLogSource log;
        private static bool armed, applying, positioned;
        private static bool installed;
        private static GameSave pending;
        private static readonly string[] Finished = {
            "1_intro_prison_start", "1_intro_prison_chain_second_1", "1_intro_prison_chain_second_2", "1_intro_prison_chain_second_3",
            "1_intro_prison_try_walk", "1_intro_prison_find_pickaxe", "1_intro_prison_sarchphage_no_energy", "1_intro_prison_eat_mushrooms",
            "1_intro_prison_sarchphage_no_energy_no_eat", "1_intro_prison_sarchphage_removed", "1_intro_prison_sarchphage_pickaxe_with",
            "1_intro_prison_blockage_removed", "1_intro_prison_zone_unlocked", "1_intro_prison_leave_without_key", "1_intro_prison_find_note",
            "1_intro_prison_find_key", "1_intro_prison_leave", "2_intro_scout_new_zone", "2_intro_scout_barricade_without_axe", "2_intro_scout_axe",
            "2_intro_scout_barricade_with_axe", "2_intro_scout_barricade_remove", "2_intro_scout_living_area", "2_intro_scout_squer",
            "2_intro_scout_unbreakable_barricade_look", "2_intro_scout_unbreakable_barricade", "2_intro_scout_cross_the_corner",
            "2_intro_scout_road_to_bridge", "2_intro_scout_bridge", "2_intro_scout_into_the_house", "2_intro_scout_gate", "2_intro_scout_chees",
            "2_intro_scout_wake_up", "2_intro_scout_go_outside", "2_intro_scout_toilet", "2_intro_scout_sewers", "2_intro_scout_sewers_out",
            "3_intro_defence_head", "3_intro_defence_armour", "3_intro_defence_no_armour", "3_intro_defence_battle", "3_intro_defence_battle_start",
            "3_intro_defence_battle_lose", "3_intro_defence_barricade_destroyed", "3_intro_base_town_gate", "3_intro_defence_p_hp_reached",
            "4_intro_base_crossroad_after", "4_intro_base_crossroad", "insp_bridges"
        };
        private static readonly string[] Presentation = { "GSFireEvent(", "TeleportTo(", "DropItem(", "ShowTutorialWindow(", "OpenNotesWindow(" };
        // These events belong to the prison, scout and armour sequences that the checkpoint
        // skips. In normal play the player or a cutscene consumes them along the way.
        private static readonly (string Tag, string Event, bool Fake)[] RetiredPrompts = {
            ("intro_prison_sarcophagus", "1_intro_prison_sarcophage_2", false),
            ("intro_prison_pickaxe", "take_pickaxe", false),
            ("mushroom_brown_quest", "work", true),
            ("intro_prison_blockage", "work", true),
            ("tp_RT_prison_exit", "work", true),
            ("intro_prison_table", "work", true),
            ("intro_prison_secret_wall", "work", true),
            ("intro_scout_axe", "take_axe", false),
            ("intro_scout_barricade_strong", "2_intro_scout_zombie_baricade_3", false),
            ("intro_scout_bridge", "work", true),
            ("tp_RT_scout_building_enter", "work", true),
            ("intro_scout_chees", "work", true),
            ("tp_RT_scout_building_exit_side", "work", true),
            ("intro_scout_toilet", "work", true),
            ("npc_workshop_foreman", "3_intro_defence_armour_1", false),
            ("tp_RT_workshop_enter", "work", true),
            ("conveyor_chest_workshop_output", "work", true),
            ("flag_stand_ev_3", "work", true),
        };

        internal static void Init(ManualLogSource source) { log = source; }
        internal static void ResetSession() { armed = applying = positioned = gathering = false; pending = null; }
        internal static bool Pending => armed;
        internal static string Describe() => "intro skip: new games=" + (NewGamesSetting?.Value ?? false) + ", pending=" + armed + ", positioned=" + positioned;

        internal static void TryInstall(bool sceneReady)
        {
            // Detouring the new-game method JITs its PlayerSkinHelper references.
            // That type needs the game's loaded customization settings, not BepInEx Awake.
            if (!sceneReady || !GameUi.Ready || installed || !Enabled || MainGame.Instance == null || MainGame.Instance.gameState.ToString() != "MainMenu") return;
            installed = true;
            Install(null);
        }

        internal static void Install(Harmony harmony)
        {
            var patches = new Harmony(Plugin.Id + ".intro-skip");
            string stage = "new-game entry";
            try
            {
                patches.Patch(AccessTools.Method(typeof(MainGame), "StartNewGameWithSlotName"), prefix: new HarmonyMethod(typeof(CoopIntroSkip), nameof(NewGamePrefix)));
                stage = "new-world preparation";
                patches.Patch(AccessTools.Method(typeof(GameSave), nameof(GameSave.PrepareForGame)), postfix: new HarmonyMethod(typeof(CoopIntroSkip), nameof(Prepared)));
                stage = "new-world placement";
                patches.Patch(AccessTools.Method(typeof(MainGame), "TrySetPlayerPosition"), postfix: new HarmonyMethod(typeof(CoopIntroSkip), nameof(Positioned)));
                stage = "opening quest";
                patches.Patch(AccessTools.Method(typeof(QuestSystemData), nameof(QuestSystemData.AwaitQuest)), prefix: new HarmonyMethod(typeof(CoopIntroSkip), nameof(AwaitPrefix)));
                stage = "checkpoint presentation";
                patches.Patch(AccessTools.Method(typeof(LazyExpression), nameof(LazyExpression.Evaluate), Type.EmptyTypes), prefix: new HarmonyMethod(typeof(CoopIntroSkip), nameof(ExpressionPrefix)));
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("New-game tutorial skip unavailable at " + stage + ": " + Plugin.Unwrap(ex));
                try { patches.UnpatchSelf(); } catch (Exception cleanup) { log.LogWarning("Tutorial skip patch cleanup: " + Plugin.Unwrap(cleanup).Message); }
            }
        }

        private static void NewGamePrefix(string slotName, ref bool skipMainScene)
        {
            CoopWorldSettings.NewWorld(slotName);
            ResetSession();
            if (!Enabled || NewGamesSetting?.Value != true) return;
            // Continue and copied-world joins do not call this entry point.
            foreach (string id in Finished)
                if (!GameBalance.Me.questDefs.Any(q => q.id == id)) { log.LogWarning("Tutorial checkpoint is unavailable: missing quest " + id); return; }
            armed = true;
            skipMainScene = true;
            log.LogInfo("New-game tutorial skip: preparing the crossroads checkpoint.");
        }

        private static bool AwaitPrefix(string id) => !armed || applying || id != ConstDef.Get("new_game_start_quest").StringValue;

        private static bool ExpressionPrefix(LazyExpression __instance, ref string __result)
        {
            if (!applying) return true;
            string text = Convert.ToString(CoopDiagnostics.GetMember(__instance, "expressionStringUnparsed"))?.TrimStart() ?? "";
            if (!Presentation.Any(p => text.StartsWith(p, StringComparison.Ordinal))) return true;
            __result = "0";
            return false;
        }

        private static void Prepared(GameSave __instance)
        {
            if (!ReferenceEquals(MainGame.Instance?.GameSave, __instance)) return;
            var resources = CoopDiagnostics.GetMember(__instance.playerData, "res") as GameRes;
            if (!armed)
            {
                if (resources != null && resources.GetWithoutSystemsCheck(WorldMarker, 0f) >= 1f)
                {
                    EnsureStoryActor(__instance.worldData, "wispy_target", "prison_wisp_01", requireSpawn: false);
                    CleanCheckpointPrompts(__instance.worldData, resources);
                    PlaceVillageWatchmen(__instance.worldData, newWorld: false);
                }
                return;
            }
            if (pending != null) return;
            pending = __instance;
            applying = true;
            try
            {
                var player = __instance.playerData;
                player.currentGameSceneId = "RuinedTemple";
                // Use native start/finish effects, including interaction flags, the map tab,
                // bridge inspirations and normal battle spawns. Only presentation is suppressed.
                foreach (string id in Finished)
                {
                    var quest = __instance.questSystemData.questCollection.quests.First(q => q.id == id);
                    if (quest.status == QuestStatus.Completed) continue;
                    if (quest.status != QuestStatus.InProgress) __instance.questSystemData.StartQuest(id);
                    __instance.questSystemData.CompleteQuest(id);
                }
                __instance.questSystemData.delayedQuests.Clear();
                // Conditional town/NPC content was evaluated before the skipped quests.
                // Re-evaluate it with the checkpoint flags, as a normal later load would.
                __instance.worldData.AddMissingConditionalContent(MainGame.Instance.gameSceneConfigs);
                EnsureStoryActor(__instance.worldData, "npc_larry", "prison_larry_spawn");
                EnsureStoryActor(__instance.worldData, "npc_head_of_the_guards", "intro_defence_retreat_head_spot");
                EnsureStoryActor(__instance.worldData, "npc_workshop_foreman", "intro_defence_foreman_spot");
                PlaceVillageWatchmen(__instance.worldData, newWorld: true);
                EnsureStoryActor(__instance.worldData, "npc_scout", "intro_scout_start_03");
                // The prison wake scene creates the movement target reused by Fairy scenes.
                EnsureStoryActor(__instance.worldData, "wispy_target", "prison_wisp_01");
                // Apply the opening world's locks first. The checkpoint suppresses the
                // opening quest itself, and later tutorial effects can unlock its objects.
                string openingId = ConstDef.Get("new_game_start_quest").StringValue;
                var opening = GameBalance.Me.questDefs.First(q => q.id == openingId);
                var interactions = opening.execExpressionsStart.Concat(Finished.SelectMany(id =>
                {
                    var definition = __instance.questSystemData.questCollection.quests.First(q => q.id == id).Definition;
                    return definition.execExpressionsStart.Concat(definition.execExpressionsFinish);
                }));
                foreach (var expression in interactions)
                {
                    string command = Convert.ToString(CoopDiagnostics.GetMember(expression, "expressionStringUnparsed"))?.TrimStart() ?? "";
                    if (command.StartsWith("SetWgoInteractionState(", StringComparison.Ordinal) ||
                        command.StartsWith("AddInteractionEvent(", StringComparison.Ordinal) ||
                        command.StartsWith("RemoveInteractionEvent(", StringComparison.Ordinal)) expression.Evaluate();
                }
                resources.SetWithoutSystemsCheck(WorldMarker, 1f);
                CleanCheckpointPrompts(__instance.worldData, resources);
                resources.SetWithoutSystemsCheck("gk2coop_earned_" + CoopTutorialGear.MedallionId, 1f);
                foreach (string id in new[] { "pickaxe_0", "axe_0", "sword_0", "armor_0" }) resources.SetWithoutSystemsCheck("gk2coop_earned_" + id, 1f);
                GiveStartingKit(player, resources);
                player.position.Value = Position;
                AccessTools.Field(typeof(EnvironmentData), "day").SetValue(__instance.environmentData, 1);
                __instance.environmentData.SetTimeOfDay(0.8361f);
                log.LogInfo("New-game tutorial skip: checkpoint quest effects and starting equipment applied.");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogError("Could not prepare the new-game tutorial checkpoint: " + Plugin.Unwrap(ex));
                throw;
            }
            finally { applying = false; }
        }

        private static void CleanCheckpointPrompts(WorldData world, GameRes resources)
        {
            if (resources.GetWithoutSystemsCheck(PromptsCleanedMarker, 0f) >= 1f) return;
            int removed = 0;
            foreach (var prompt in RetiredPrompts)
            {
                var wgo = world.GetWgoDataByCustomTag(prompt.Tag);
                if (wgo?.Events != null)
                    removed += wgo.Events.RemoveAll(entry => entry.str == prompt.Event && entry.isFake == prompt.Fake);
            }
            // The active home direction cue can be added during quest completion and again
            // during the checkpoint's replay of interaction effects. Keep its first copy.
            var homeEvents = world.GetWgoDataByCustomTag("tp_RT_home_enter")?.Events;
            bool keptHomePrompt = false;
            if (homeEvents != null)
                removed += homeEvents.RemoveAll(entry =>
                {
                    if (entry.str != "work" || !entry.isFake) return false;
                    if (keptHomePrompt) return true;
                    keptHomePrompt = true;
                    return false;
                });
            // The world is still being prepared: HUD and interaction widgets will read the
            // cleaned event lists when the scene is loaded.
            resources.SetWithoutSystemsCheck(PromptsCleanedMarker, 1f);
            if (removed > 0) log.LogInfo("Tutorial checkpoint: removed " + removed + " obsolete or duplicate interaction prompts.");
        }

        private static bool gathering;

        private static void PlaceVillageWatchmen(WorldData world, bool newWorld)
        {
            // The skipped retreat scene walks these two actors from the crossroads to their
            // posts. The village entrance and the later watchmen scenes speak from those posts.
            foreach (var watchman in new[]
            {
                (Id: "npc_village_guard_01", OldPoint: "intro_defence_retreat_guard_left_spot", Post: "intro_base_village_guard_01", Facing: Vector2.right),
                (Id: "npc_village_guard_02", OldPoint: "intro_defence_retreat_guard_right_spot", Post: "intro_base_village_guard_02", Facing: Vector2.left),
            })
            {
                var post = world.gdPointsData.GetGDPointDataById(watchman.Post);
                if (post == null) continue;
                var npc = world.GetWgoDataByCustomTag(watchman.Id) ?? world.GetWgoData(watchman.Id);
                if (newWorld && npc == null)
                    world.AddWgoData(watchman.Id, post.Position, post.GameSceneDataId, watchman.Id, out npc);
                if (npc == null || npc.WorldId != post.GameSceneDataId) continue;
                if (!newWorld)
                {
                    var oldPoint = world.gdPointsData.GetGDPointDataById(watchman.OldPoint);
                    if (oldPoint == null || (npc.Position - oldPoint.Position).sqrMagnitude > 0.04f) continue;
                }
                npc.MovementComponent.ForceStop();
                npc.Position = post.Position;
                npc.MovableDirection = watchman.Facing;
                npc.IsHidden = false;
                log.LogInfo("Tutorial checkpoint: placed " + watchman.Id + " at the village entrance.");
            }
        }

        private static void EnsureStoryActor(WorldData world, string id, string point, bool requireSpawn = true)
        {
            if (world.GetWgoData(id) != null) return;
            var spawn = world.gdPointsData.GetGDPointDataById(point);
            if (spawn == null)
            {
                string error = "Missing checkpoint story actor spawn point: " + point;
                if (requireSpawn) throw new InvalidOperationException(error);
                log.LogWarning(error);
                return;
            }
            // The opening scripts spawn these actors in RuinedTemple even when the waypoint
            // belongs to the Prison scene. Later Fairy scenes use that same world object.
            CoopStableIds.AddCheckpointActor(world, id, spawn.Position, "RuinedTemple");
        }
        private static void Positioned()
        {
            if (!armed || pending == null || !ReferenceEquals(MainGame.Instance?.GameSave, pending)) return;
            MainGame.PlayerController.SetPosition(Position);
            EnvironmentEngine.Instance.SetTimeOfDayPreset("outdoor");
            positioned = true;
        }

        internal static void Tick()
        {
            if (!Enabled || MainGame.PlayerData == null) return;
            if (armed)
            {
                if (!positioned || MainGame.PlayerController == null ||
                    !MainGame.PlayerController.IsControlEnabledByType(TakenControlType.BySceneLoading) ||
                    LazyUI.Get<UILoadingOverlay>()?.IsShown == true) return;
                // Native New Game always loads Prison, regardless of the prepared player scene.
                // Use its real cross-scene teleport after that load, before opening hosting.
                if (MainGame.PlayerData.currentGameSceneId != "RuinedTemple")
                {
                    if (!gathering)
                    {
                        gathering = PlayerController.Teleport(new CoopSceneShare.PositionTeleport(pending.worldData.GetGameSceneDataById("RuinedTemple"), Position, "outdoor", null));
                    }
                    return;
                }
                if (!MainGame.PlayerController.IsControlEnabledByType(TakenControlType.ByTeleport)) return;
                AccessTools.Field(typeof(EnvironmentData), "day").SetValue(pending.environmentData, 1);
                pending.environmentData.SetTimeOfDay(0.8361f);
                EnvironmentEngine.Instance.SetTimeOfDay(0.8361f);
                // New Game normally leaves this flag for the prison's first scene to clear.
                LazyUI.Get<UIFade>()?.FadeOutInstant(FadeFlag.FlowScript);
                MainGame.PlayerController.SetControlTakenType(TakenControlType.ByFlow, true);
                MainGame.PlayerController.SetArmorView(false);
                ResetSession();
                log.LogInfo("New-game tutorial skip: ready at the crossroads after the medallion gate scene.");
            }
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || (!net.IsHost && (!CoopSession.Welcomed || !CoopPlayerProfiles.Ready))) return;
            var resources = CoopDiagnostics.GetMember(MainGame.PlayerData, "res") as GameRes;
            if (resources != null && resources.GetWithoutSystemsCheck(WorldMarker, 0f) >= 1f &&
                resources.GetWithoutSystemsCheck(KitMarker, 0f) < 1f)
            {
                GiveStartingKit(MainGame.PlayerData, resources);
                CoopPlayerProfiles.UploadNow("skipped tutorial starter equipment");
            }
        }

        private static void GiveStartingKit(PlayerData player, GameRes resources)
        {
            string[] ids = { "axe_0", "pickaxe_0", "sword_0", "armor_0" };
            ItemType[] kinds = { ItemType.Axe, ItemType.Pickaxe, ItemType.Sword, ItemType.BodyArmor };
            for (int i = 0; i < ids.Length; i++)
            {
                if (!player.toolBeltInventory.GetItemByType(kinds[i]).IsEmpty) continue;
                var item = player.inventory.GetItemByType(kinds[i]);
                if (item.IsEmpty) item = new Item(ids[i], 1);
                else player.inventory.RemoveItemFromInventoryByUID(item);
                player.EquipItem(item);
            }
            CoopTutorialGear.GrantStartingMedallion(player, resources);
            foreach (string marker in new[] { CoopTutorialGear.AxeMarker, CoopTutorialGear.PickaxeMarker,
                CoopTutorialGear.WeaponMarker, CoopTutorialGear.ArmorMarker, KitMarker })
                resources.SetWithoutSystemsCheck(marker, 1f);
        }
    }
}

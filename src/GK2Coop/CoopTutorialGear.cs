using System;
using System.Linq;
using BepInEx.Logging;
using LazyBearTechnology;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    // The host records earned story items; every player claims one personal copy.
    internal static class CoopTutorialGear
    {
        internal const string WeaponMarker = "gk2coop_tutorial_weapon_v1";
        internal const string ArmorMarker = "gk2coop_tutorial_armor_v1";
        internal const string PickaxeMarker = "gk2coop_tutorial_pickaxe_v1";
        internal const string AxeMarker = "gk2coop_tutorial_axe_v1";
        internal const string MedallionMarker = "gk2coop_story_medallion_v1";
        internal const string MedallionId = "intro_prison_medallion";
        internal const string HammerMarker = "gk2coop_tutorial_hammer_v1";
        internal const string ShovelMarker = "gk2coop_tutorial_shovel_v1";
        private const string PrisonKey = "intro_prison_key";
        internal const string PrisonSignet = "intro_prison_kings_signet";
        private sealed class Reward
        {
            internal readonly string Id, Claim;
            internal readonly ItemType[] Kinds;
            internal string Earned => "gk2coop_earned_" + Id;
            internal bool FromWorkshop => Id == "pickaxe_0" || Id == "axe_0" || Id == "sword_0" || Id == "armor_0";
            internal Reward(string id, string claim, params ItemType[] kinds) { Id = id; Claim = claim; Kinds = kinds; }
        }
        private static readonly Reward Medallion = new Reward(MedallionId, MedallionMarker);
        private static readonly Reward[] Rewards = {
            new Reward("pickaxe_0", PickaxeMarker, ItemType.Pickaxe), new Reward("axe_0", AxeMarker, ItemType.Axe),
            new Reward("sword_0", WeaponMarker, ItemType.Sword, ItemType.Bow, ItemType.Pike), new Reward("armor_0", ArmorMarker, ItemType.BodyArmor),
            Medallion,
            new Reward(PrisonKey, "gk2coop_story_prison_key_v1"),
            new Reward(PrisonSignet, "gk2coop_story_prison_signet_v1"),
            new Reward("hammer_0", HammerMarker, ItemType.Hammer), new Reward("shovel_0", ShovelMarker, ItemType.Shovel)
        };
        private static float nextGrantAttempt;
        private static bool checkedRecordedItems;
        internal static bool Enabled { get; set; } = true;
        private static ManualLogSource log;
        internal static void Init(ManualLogSource source) { log = source; }
        internal static void ResetSession() { nextGrantAttempt = 0f; checkedRecordedItems = false; }
        internal static void GrantStartingMedallion(PlayerData player, GameRes resources) => Grant(player, resources, Medallion);

        internal static bool HasMedallion(PlayerData player) => HasExact(player, MedallionId) ||
            player?.inventory?.Data?.Inventory.Any(item => item.IsBag && item.GetTotalCountInInventory(MedallionId) > 0) == true;

        internal static void MarkMedallionClaimed(PlayerData player)
        {
            if (CoopDiagnostics.GetMember(player, "res") is GameRes resources)
                resources.SetWithoutSystemsCheck(MedallionMarker, 1f);
        }

        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            var player = MainGame.PlayerData;
            if (!Enabled || net?.IsListening != true || player?.inventory == null || player.toolBeltInventory == null || MainGame.Instance?.GameSave == null ||
                (!net.IsHost && (!CoopSession.Welcomed || !CoopPlayerProfiles.Ready))) return;
            try
            {
                var resources = CoopDiagnostics.GetMember(player, "res") as GameRes;
                if (resources == null) return;
                if (net.IsHost)
                {
                    // Recover earned items from departed players, in this world's
                    // profiles only. Read each profile once, outside the recurring poll.
                    if (!checkedRecordedItems)
                    {
                        checkedRecordedItems = true;
                        foreach (string id in CoopPlayerProfiles.RecordedStoryItems(Rewards.Select(r => r.Id).ToArray()))
                        {
                            resources.SetWithoutSystemsCheck("gk2coop_earned_" + id, 1f);
                            log.LogInfo("Story equipment: recovered earned " + id + " from this world's recorded player profiles.");
                        }
                    }
                    bool workshopDone = Completed("3_intro_defence_no_armour");
                    foreach (var reward in Rewards)
                    {
                        // Completing the equipment tutorial proves only its four starter
                        // rewards. Story objects must actually have been acquired by someone.
                        bool earned = (workshopDone && reward.FromWorkshop) || HasExact(player, reward.Id);
                        if (!earned)
                            foreach (ulong id in CoopSession.MemberIds.Where(id => id != net.LocalClientId))
                            {
                                var other = CoopDropSync.ResolvePlayerDataFor(id) as PlayerData;
                                if (other != null && HasExact(other, reward.Id)) { earned = true; break; }
                            }
                        if (earned && resources.GetWithoutSystemsCheck(reward.Earned, 0f) < 1f)
                        {
                            resources.SetWithoutSystemsCheck(reward.Earned, 1f);
                            log.LogInfo("Story equipment: party earned " + reward.Id + ".");
                        }
                    }
                }
                if (Time.unscaledTime < nextGrantAttempt) return;
                bool changed = false;
                foreach (var reward in Rewards)
                {
                    // The party earns these from the prison wall. Only its story leader
                    // needs a personal copy while the corresponding gate is still closed.
                    string gate = reward.Id == PrisonKey ? "1_intro_prison_leave" :
                        reward.Id == PrisonSignet ? "3_intro_base_town_gate" : null;
                    if (gate != null && (!CoopPartyRules.LeaderOnly ||
                        CoopPartyRules.StoryLeader != net.LocalClientId || Completed(gate))) continue;
                    if (resources.GetWithoutSystemsCheck(reward.Earned, 0f) >= 1f) changed |= Grant(player, resources, reward);
                }
                if (changed) CoopPlayerProfiles.UploadNow("tutorial equipment");
            }
            catch (Exception ex)
            {
                Enabled = false;
                log.LogWarning("Tutorial equipment disabled: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool Completed(string id) => MainGame.Instance.GameSave.questSystemData.questCollection.quests.Any(q => q.id == id && q.status.ToString() == "Completed");
        private static bool HasExact(PlayerData player, string id) => (player?.inventory?.Data?.GetTotalCountInInventory(id) ?? 0) +
            (player?.toolBeltInventory?.Data?.GetTotalCountInInventory(id) ?? 0) > 0;

        private static bool Grant(PlayerData player, GameRes resources, Reward reward)
        {
            if (resources.GetWithoutSystemsCheck(reward.Claim, 0f) >= 1f) return false;
            bool owned = (reward == Medallion ? HasMedallion(player) : HasExact(player, reward.Id)) ||
                reward.Kinds.Any(kind => !player.inventory.GetItemByType(kind).IsEmpty || !player.toolBeltInventory.GetItemByType(kind).IsEmpty);
            if (!owned)
            {
                // A personal backpack copy, using the ordinary inventory path. Shared chests
                // stay shared and existing equipment is kept, including better tools/weapons.
                var item = new Item(reward.Id, 1);
                if (player.inventory.Data.CanAddItemCountToInventory(item) > 0) player.inventory.AddItemToInventory(item);
                if (!HasExact(player, reward.Id))
                {
                    nextGrantAttempt = Time.unscaledTime + 5f;
                    log.LogInfo("Story equipment: backpack full; waiting to deliver " + reward.Id + ".");
                    return false;
                }
                log.LogInfo("Story equipment: added this player's personal " + reward.Id + " to the backpack.");
            }
            resources.SetWithoutSystemsCheck(reward.Claim, 1f);
            log.LogInfo("Story equipment: recorded " + reward.Claim + (owned ? " (already owns equipment)." : "."));
            return true;
        }
    }
}

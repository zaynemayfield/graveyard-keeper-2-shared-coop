using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GK2.FlowCanvasNodes;
using Unity.Netcode;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string CrewOptionProbe(string[] args)
    {
        switch (args[1])
        {
            case "board":
            {
                var crew = T("GK2Coop.CoopCrewActivities");
                var net = Unity.Netcode.NetworkManager.Singleton;
                object current = net.IsHost ? crew.GetMethod("Current", Flags).Invoke(null, new object[] { net.LocalClientId })
                    : G(crew, "remote");
                return "CREW " + string.Join(" ", new[] { "Day", "Order", "Keepers", "First", "Second", "Third",
                    "Finished", "Supplied", "Served", "Seats", "MealOwed" }.Select(key => key + "=" + G(current, key)));
            }
            case "request":
                T("GK2Coop.CoopCrewActivities").GetMethod("Request", Flags).Invoke(null, new object[]
                {
                    (byte)(args[2] == "order" ? 1 : 2), MainGame.Instance.GameSave.environmentData.Day
                });
                return "CREW request " + args[2];
            case "contribute":
            {
                var item = MainGame.PlayerData.Inventory.Data.Inventory.First(it => it.id == args[3]);
                T("GK2Coop.CoopTransfers").GetMethod("Contribute", Flags)
                    .Invoke(null, new object[] { args[2], item, int.Parse(args[4], CultureInfo.InvariantCulture) });
                return "CREW contribute " + args[3];
            }
            case "home":
            {
                var home = MainGame.WorldData.GetWgoData("tp_RT_home_exit");
                return "HOME " + home?.WorldId + " " + home?.Position + " eligible=" +
                    ((int)T("GK2Coop.CoopCrewActivities").GetMethod("ServingSite", Flags)
                        .Invoke(null, new object[] { Unity.Netcode.NetworkManager.Singleton.LocalClientId, 0 }) != 0);
            }
            case "energy":
                return FormattableString.Invariant($"ENERGY {MainGame.PlayerData.GetRes("energy"):F2}/{PlayerEnergyGameResSystem.GetSystem().Max:F2}");
            case "find-vendor":
            {
                return string.Join("\n", MainGame.Instance.GameSave.vendorSystem.vendors
                    .SelectMany(vendor => vendor.CurrentTierData.vendorProducts.Where(item => item.itemId.Contains("_seed"))
                        .Where(item => vendor.CanSellItemToPlayer(GameBalance.Me.GetData<ItemDef>(item.itemId)))
                        .Select(item => $"SHOP {vendor.id} {item.itemId} {vendor.CurBaseCount(item)}")));
            }
            case "restock":
            {
                var vendor = MainGame.Instance.GameSave.vendorSystem.GetVendor(args[2]);
                var product = vendor.CurrentTierData.GetProduct(args[3]);
                int normal = vendor.CurBaseCount(product);
                int target = (int)T("GK2Coop.CoopShopStock").GetMethod("RestockTarget", Flags)
                    .Invoke(null, new object[] { vendor, product });
                if (args.Length > 4)
                {
                    vendor.CurMoney = 100000;
                    vendor.OnEndOfDay();
                    T("GK2Coop.CoopVendorSync").GetMethod("Share", Flags).Invoke(null, new object[] { vendor });
                }
                return $"SHOP base={normal} target={target} stock={vendor.CurCount(args[3])}";
            }
            case "morgue":
            {
                var save = MainGame.Instance.GameSave;
                var quest = save.questSystemData.questCollection.questsCache["21_base_donkey_complete"];
                var original = quest.status;
                var zone = MainGame.WorldData.GetWorldZoneDataById("morgue");
                int originalCapacity = zone.additionalQuality;
                var scheduled = T("GK2Coop.CoopScheduledDeliveries").GetField("regularDeliveryDay", Flags);
                var previousDay = scheduled.GetValue(null);
                try
                {
                    // Stage an accepted native schedule after the tutorial, without replaying its world effects.
                    quest.status = args[2] == "tutorial" ? QuestStatus.InProgress : QuestStatus.Completed;
                    if (args.Length > 3) zone.additionalQuality += 2;
                    scheduled.SetValue(null, save.environmentData.Day);
                    int count = (int)typeof(Flow_GetCorpseDropAmount).GetMethod("GetAmount", Flags)
                        .Invoke(new Flow_GetCorpseDropAmount(), null);
                    return $"MORGUE count={count} capacity={zone.GetTotalQuality()} bodies={MainGame.PlayerData.GetResInt("cur_bodies_count")}";
                }
                finally { quest.status = original; zone.additionalQuality = originalCapacity; scheduled.SetValue(null, previousDay); }
            }
            case "achievements":
            {
                var tracker = T("GK2Coop.CoopCrewAchievements");
                object state = NetworkManager.Singleton.IsHost
                    ? tracker.GetMethod("Current", Flags).Invoke(null, new object[] { NetworkManager.Singleton.LocalClientId })
                    : G(tracker, "remote");
                return "CREW-ACH " + string.Join(" ", new[] { "Earned", "Crew", "Rewarded", "Hands", "Contributors", "Servings", "Seats" }
                    .Select(field => field + "=" + G(state, field)));
            }
            case "work":
            {
                var wgo = MainGame.WorldData.GetWgoData(new SGuid(Guid.Parse(args[2])));
                var player = MainGame.PlayerController;
                var craft = wgo.CraftComponent.CurrentCraftElement;
                Item tool = player.GetToolForWorkOnCraft(wgo, craft?.Def);
                if (craft == null || tool == null || tool.IsEmpty) return "CREW-WORK unavailable";
                var workType = T("GK2Coop.CoopConcurrentWork");
                float before = MainGame.PlayerData.GetRes("energy");
                player.SetCraftActivity(wgo);
                int damage;
                try
                {
                    var activity = player.WorkerActivity;
                    float cost = activity.GetEnergyCostPerTick(tool);
                    if (!activity.CanUseTool(tool) || !activity.IsEnoughEnergy(tool, cost)) return "CREW-WORK unavailable";
                    damage = activity.GetActionDamage(tool);
                    // The animation's hit callback charges this same cost before the work tick.
                    activity.ConsumeEnergy(tool, cost);
                    activity.UseTool(tool, 1);
                }
                finally { player.ClearWorkActivity(); }
                float spent = before - MainGame.PlayerData.GetRes("energy");
                return FormattableString.Invariant($"CREW-WORK ticks={craft.ProgressTicks}/{craft.TotalProgressTicks} energy={spent:F2} damage={damage} eligible={workType.GetMethod("Eligible", Flags).Invoke(null, new object[] { wgo })}");
            }
            case "extend-work":
            {
                var station = MainGame.WorldData.GetWgoData(new SGuid(Guid.Parse(args[2])));
                var job = station.CraftComponent.CurrentCraftElement;
                typeof(CraftElementBase).GetField("totalProgressTicks", Flags).SetValue(job, 30);
                return $"CREW-WORK extended={job.TotalProgressTicks}";
            }
            case "enemies":
            {
                var fight = (FightingGameController)FightController();
                return string.Join("\n", fight.TargetsDatabase.AllTargets
                    .Where(target => !target.IsPersistent && target.Team == LazyConsts.Fighting.TeamType.WildZombie)
                    .Select(target => target.entity).OfType<Wgo>().Where(wgo => wgo.CombatEntityHpComponent.Hp > 0)
                    .GroupBy(wgo => wgo.Data.id)
                    .Select(group => "ENEMY " + group.Key + " max=" + group.First().CombatEntityHpComponent.MaxHpValue));
            }
            case "battle":
            {
                var type = T("GK2Coop.CoopPartyCombat");
                if (args.Length > 2) type.GetMethod("RespondToInvitation", Flags)
                    .Invoke(null, new object[] { args[2] == "join" });
                return $"CREW-BATTLE invite={G(type, "HasInvitation")} hp={G(type, "enemyHealthPercent")} active={G(type, "active")} " +
                    $"here={MainGame.PlayerData.currentGameSceneId}";
            }
            default: throw new ArgumentException("Unknown crew option probe.");
        }
    }
}

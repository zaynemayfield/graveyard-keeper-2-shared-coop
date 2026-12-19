using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;
using Option = GK2Coop.CoopWorldSettings.Option;

namespace GK2Coop
{
    internal static class CoopShopStock
    {
        private static readonly HashSet<string> Ingredients = new HashSet<string>
        {
            "wheat", "flour", "salt", "water", "carrot", "beet", "onion", "milk", "egg"
        };

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(Vendor), "TradeWithBank"),
                    transpiler: new HarmonyMethod(typeof(CoopShopStock), nameof(UsePartyRestockTarget)),
                    postfix: new HarmonyMethod(typeof(CoopShopStock), nameof(AddPartyIncome)));
            }
            catch (Exception ex)
            {
                log.LogWarning("Party shop scaling unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static int PartyIncrease() => NetworkManager.Singleton is { IsHost: true, IsListening: true }
            ? CoopWorldSettings.IncreasePerExtraPlayer(Option.ShopStockIncrease) : 0;

        private static IEnumerable<CodeInstruction> UsePartyRestockTarget(IEnumerable<CodeInstruction> instructions)
        {
            // Only the bank's restock target uses the larger amount. Checkout and tier
            // progression still read the original base count.
            var native = AccessTools.Method(typeof(Vendor), nameof(Vendor.CurBaseCount), new[] { typeof(VendorProductData) });
            var target = AccessTools.Method(typeof(CoopShopStock), nameof(RestockTarget));
            var code = new List<CodeInstruction>(instructions);
            var call = code.FindAll(i => i.Calls(native));
            if (call.Count != 1) throw new System.InvalidOperationException("Expected one vendor restock target");
            call[0].opcode = OpCodes.Call;
            call[0].operand = target;
            return code;
        }

        private static int RestockTarget(Vendor vendor, VendorProductData product)
        {
            int normal = vendor.CurBaseCount(product);
            int increase = PartyIncrease();
            if (normal <= 0 || increase == 0) return normal;
            var item = GameBalance.Me.GetData<ItemDef>(product.itemId);
            int quality = item.id.IndexOf(':');
            string id = quality < 0 ? item.id : item.id.Substring(0, quality);
            if (!vendor.CanSellItemToPlayer(item) || item.isQuestItem || item.itemSize != ItemSize.Small ||
                (item.type != ItemType.Bait && !id.EndsWith("_seed", System.StringComparison.Ordinal) &&
                    !Ingredients.Contains(id))) return normal;
            return (int)(((long)normal * (100 + increase) + 99) / 100);
        }

        private static void AddPartyIncome(Vendor __instance)
        {
            int increase = PartyIncrease();
            if (increase == 0) return;
            int normalIncome = __instance.CurrentTierData.dailyMoneyIncome;
            if (normalIncome <= 0) return;

            // Pay the extra income after the bank buys stock. It reaches the shop's till
            // even when the restock spends the entire native daily allowance.
            long bonus = ((long)normalIncome * increase + 99) / 100;
            __instance.CurMoney = (int)Math.Min(int.MaxValue, __instance.CurMoney + bonus);
        }
    }
}

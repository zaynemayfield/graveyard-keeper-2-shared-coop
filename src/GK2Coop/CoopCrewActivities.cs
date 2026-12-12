using System;
using System.Linq;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using Option = GK2Coop.CoopWorldSettings.Option;

namespace GK2Coop
{
    internal static class CoopCrewActivities
    {
        internal const string Message = "GK2Coop.CrewActivities.v1";
        private const byte StartOrder = 1, TakeMeal = 2, State = 3, MealAward = 4;
        private const string Prefix = "gk2coop_crew_";
        internal const string MealReceipt = Prefix + "meal_receipt";
        private const string OrderPrefix = "order:";
        private const string MealPrefix = "meal:";
        private const string Bread = "bread";
        private static readonly string[][] Menus =
        {
            new[] { Bread, "carrot", "fillet_fish_river" },
            new[] { "flour", "beet", "fillet_fish_sea" }
        };
        private static readonly int[] PerKeeper = { 2, 2, 1 };
        private static readonly string[] MealSites =
        {
            "tp_RT_home_exit", "battle_camp_multifight_sewer", "battle_camp_sewer_1", "battle_camp_town_4"
        };
        private static ManualLogSource log;
        private static Board remote;
        private static Board lastBroadcast;

        private readonly struct Board : IEquatable<Board>
        {
            internal readonly int Day, Order, Keepers, First, Second, Third, Finished, Supplied, Served, Seats, Site;
            internal readonly bool MealOwed;

            internal Board(int day, int order, int keepers, int first, int second, int third, int finished,
                int supplied, int served, int seats, int site, bool mealOwed)
            {
                Day = day; Order = order; Keepers = keepers; First = first; Second = second; Third = third;
                Finished = finished; Supplied = supplied; Served = served; Seats = seats; Site = site; MealOwed = mealOwed;
            }

            internal bool Open => Order > 0 && Keepers > 0 && Finished < Order;
            internal int Received(int i) => i == 0 ? First : i == 1 ? Second : Third;
            internal int Remaining(int i) => Math.Max(0, Keepers * PerKeeper[i] - Received(i));

            public bool Equals(Board other) => Day == other.Day && Order == other.Order && Keepers == other.Keepers &&
                First == other.First && Second == other.Second && Third == other.Third && Finished == other.Finished &&
                Supplied == other.Supplied && Served == other.Served && Seats == other.Seats && Site == other.Site &&
                MealOwed == other.MealOwed;
        }

        private static NetworkManager Net => NetworkManager.Singleton;
        private static PlayerData World => MainGame.Instance?.GameSave?.playerData;
        private static int Read(string key) => World?.GetResInt(Prefix + key) ?? 0;
        private static void Write(string key, int value) => World.SetResWithoutSystemsCheck(Prefix + key, value);
        private static int Day => MainGame.Instance?.GameSave?.environmentData?.Day ?? 0;
        internal static int CurrentDay => Day;
        internal static int ActiveOrder => Read("order_day");
        private static bool Orders => CoopWorldSettings.Value(Option.CrewOrders) != 0;
        private static bool Meals => CoopWorldSettings.Value(Option.CrewMeals) != 0;
        internal static bool Available => Net?.IsListening == true;

        internal static void Init(ManualLogSource source) => log = source;

        private static string ClaimKey(ulong peer)
        {
            string id = peer == Net.LocalClientId ? "host" : CoopPlayerProfiles.IdentityFor(peer);
            return string.IsNullOrEmpty(id) ? null : "meal_" + id;
        }

        private static Board Current(ulong player)
        {
            string id = ClaimKey(player);
            int day = Day;
            bool servedToday = Read("meal_day") == day;
            return new Board(day, Read("order_day"), Read("order_size"), Read("goods_0"),
                Read("goods_1"), Read("goods_2"), Read("order_done"),
                servedToday ? Read("meal_supplied") : 0, servedToday ? Read("meal_served") : 0,
                servedToday ? Read("meal_seats") : 0, servedToday ? Read("meal_site") : 0,
                id != null && Read(id) == day);
        }

        private static int ServingSite(ulong player, int expectedSite)
        {
            if (MainGame.WorldData == null || !CoopSceneSync.TryGetLocation(player, out string scene, out Vector3 position))
                return 0;
            for (int i = 0; i < MealSites.Length; i++)
            {
                if (expectedSite != 0 && expectedSite != i + 1) continue;
                var site = MainGame.WorldData.GetWgoData(MealSites[i]);
                if (site != null && scene == site.WorldId && Vector3.Distance(position, site.Position) <= 18f)
                    return i + 1;
            }
            return 0;
        }

        private static int MealSeats(Board state) => state.Seats == 0 ? CoopSession.PlayingIds.Length : state.Seats;

        internal static int AcceptedContribution(ulong sender, string target, string item, int count)
        {
            if (Net?.IsHost != true || Day <= 0 || !CoopSession.PlayingIds.Contains(sender)) return 0;
            Board state = Current(sender);
            if (Orders && state.Open && target == OrderPrefix + state.Order)
            {
                int i = Array.IndexOf(Menus[state.Order % Menus.Length], item);
                return i < 0 ? 0 : Math.Min(count, state.Remaining(i));
            }
            if (Meals && item == Bread && target == MealPrefix + state.Day && ServingSite(sender, state.Site) != 0)
                return Math.Min(count, Math.Max(0, MealSeats(state) - state.Supplied));
            return 0;
        }

        internal static void RecordContribution(ulong sender, string target, string item, int count)
        {
            var state = Current(sender);
            if (target.StartsWith(OrderPrefix, StringComparison.Ordinal))
            {
                int i = Array.IndexOf(Menus[state.Order % Menus.Length], item);
                Write("goods_" + i, state.Received(i) + count);
                bool complete = Enumerable.Range(0, PerKeeper.Length).All(slot => Current(sender).Remaining(slot) == 0);
                if (complete)
                {
                    Write("order_done", state.Day);
                    // The native town orders use the same shared world reward.
                    World.AddRes("happiness", state.Keepers);
                }
                CoopCrewAchievements.NoteOrder(sender, state.Order, complete);
                CoopContributionStats.Record(sender, CoopContributionStats.Stat.Donations, count);
            }
            else
            {
                Write("meal_day", state.Day);
                Write("meal_site", ServingSite(sender, state.Site));
                Write("meal_seats", MealSeats(state));
                Write("meal_served", state.Served);
                Write("meal_supplied", state.Supplied + count);
            }
        }

        private static void ApplyRequest(ulong player, byte request, int day)
        {
            if (Net?.IsHost != true || day <= 0 || day != Day || !CoopSession.PlayingIds.Contains(player)) return;
            var state = Current(player);
            if (request == StartOrder && Orders && !state.Open && state.Finished < day)
            {
                Write("order_day", day);
                Write("order_size", CoopSession.PlayingIds.Length);
                for (int i = 0; i < PerKeeper.Length; i++) Write("goods_" + i, 0);
            }
            else if (request == TakeMeal && Meals && ServingSite(player, state.Site) != 0)
            {
                string key = ClaimKey(player);
                if (key != null && (state.Supplied > state.Served || state.MealOwed))
                {
                    if (!state.MealOwed)
                    {
                        Write("meal_served", state.Served + 1);
                        Write(key, day);
                        CoopCrewAchievements.NoteMeal(player, day, MealSeats(state));
                    }
                    if (player == Net.LocalClientId) ApplyMeal(day);
                    else Send(player, MealAward, day);
                }
            }
            Broadcast();
        }

        private static void ApplyMeal(int day)
        {
            var player = MainGame.PlayerData;
            if (day <= 0 || player == null || player.GetResInt(MealReceipt) >= day) return;
            var energy = PlayerEnergyGameResSystem.GetSystem();
            if (energy == null) return;
            player.SetResWithoutSystemsCheck(MealReceipt, day);
            energy.Set(Math.Min(energy.Max, player.GetRes("energy") + energy.Max * 0.25f));
            CoopPlayerProfiles.UploadNow("crew meal");
        }

        internal static void Draw(GameUiPanel panel)
        {
            CoopCrewAchievements.Draw(panel);
            CoopProductionMilestones.Draw(panel);
            var state = Net?.IsHost == true ? Current(Net.LocalClientId) : remote;
            if (state.Day <= 0) return;
            if (Orders)
            {
                panel.Label(L.T("Town orders for the crew"), GameUi.TextKind.Header);
                if (state.Open)
                {
                    string[] goods = Menus[state.Order % Menus.Length];
                    for (int i = 0; i < goods.Length; i++)
                    {
                        int left = state.Remaining(i);
                        panel.Label(L.F("{0} · {1}/{2}", GameBalance.Me.GetData<ItemDef>(goods[i]).GetHeader(),
                            state.Received(i), state.Keepers * PerKeeper[i]));
                        if (left > 0) ContributionButton(panel, L.T("Contribute"), OrderPrefix + state.Order, goods[i], left);
                    }
                }
                else if (state.Finished >= state.Day)
                    panel.Label(L.T("Order complete. A new order is available tomorrow."));
                else if (panel.Button(L.T("Start crew order"))) Request(StartOrder, state.Day);
            }
            if (Meals)
            {
                panel.Space(8f);
                panel.Label(L.T("Meals for the crew"), GameUi.TextKind.Header);
                if (ServingSite(Net.LocalClientId, state.Site) == 0)
                    panel.Label(L.T("Serve at home or a battle camp. Take your serving where the meal was set."));
                else
                {
                    panel.Label(L.F("Servings available · {0}", state.Supplied - state.Served));
                    int more = MealSeats(state) - state.Supplied;
                    if (more > 0) ContributionButton(panel, L.T("Serve bread"), MealPrefix + state.Day, Bread, more);
                    if (MainGame.PlayerData.GetResInt(MealReceipt) >= state.Day)
                        panel.Label(L.T("You already had a serving today."));
                    else if ((state.Supplied > state.Served || state.MealOwed) && panel.Button(L.T("Take a serving")))
                        Request(TakeMeal, state.Day);
                }
            }
        }

        private static void ContributionButton(GameUiPanel panel, string label, string target, string good, int limit)
        {
            var item = MainGame.PlayerData?.inventory?.Data.Inventory.FirstOrDefault(it => it.id == good && !it.IsEmpty);
            if (item == null || CoopTransfers.Busy) return;
            int count = Math.Min(item.Count, limit);
            if (panel.Button(L.F("{0} ×{1}", label, count))) CoopTransfers.Contribute(target, item, count);
        }

        private static void Request(byte operation, int day)
        {
            try
            {
                if (Net.IsHost) ApplyRequest(Net.LocalClientId, operation, day);
                else Send(NetworkManager.ServerClientId, operation, day);
            }
            catch (Exception ex) { log.LogWarning("Could not request crew activity: " + Plugin.Unwrap(ex).Message); }
        }

        private static void Send(ulong player, byte operation, int day)
        {
            using (var writer = new FastBufferWriter(8, Allocator.Temp))
            {
                writer.WriteValueSafe(operation);
                writer.WriteValueSafe(day);
                Net.CustomMessagingManager.SendNamedMessage(Message, player, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void SendTo(ulong player)
        {
            if (!Available || Net?.IsHost != true) return;
            var state = Current(player);
            using (var writer = new FastBufferWriter(52, Allocator.Temp))
            {
                writer.WriteValueSafe(State);
                writer.WriteValueSafe(state.Day); writer.WriteValueSafe(state.Order); writer.WriteValueSafe(state.Keepers);
                writer.WriteValueSafe(state.First); writer.WriteValueSafe(state.Second); writer.WriteValueSafe(state.Third);
                writer.WriteValueSafe(state.Finished); writer.WriteValueSafe(state.Supplied); writer.WriteValueSafe(state.Served);
                writer.WriteValueSafe(state.Seats); writer.WriteValueSafe(state.Site); writer.WriteValueSafe(state.MealOwed);
                Net.CustomMessagingManager.SendNamedMessage(Message, player, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        private static void Broadcast()
        {
            foreach (ulong player in CoopSession.PlayingIds)
                if (player != Net.LocalClientId) SendTo(player);
            lastBroadcast = Current(Net.LocalClientId);
        }

        internal static void Tick()
        {
            if (!Available || Net?.IsHost != true || Day <= 0) { lastBroadcast = default; return; }
            try
            {
                if (!Current(Net.LocalClientId).Equals(lastBroadcast)) Broadcast();
            }
            catch (Exception ex) { log.LogWarning("Crew activity state unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (Net?.IsListening != true || (Net.IsHost ? !CoopSession.IsKnownGuest(sender) : sender != NetworkManager.ServerClientId))
                return;
            try
            {
                reader.ReadValueSafe(out byte operation); reader.ReadValueSafe(out int day);
                if (day <= 0 || day > 1000000) return;
                if (Net.IsHost)
                {
                    if (operation == StartOrder || operation == TakeMeal) ApplyRequest(sender, operation, day);
                    return;
                }
                if (operation == MealAward) { ApplyMeal(day); return; }
                if (operation != State) return;
                reader.ReadValueSafe(out int order); reader.ReadValueSafe(out int keepers);
                reader.ReadValueSafe(out int first); reader.ReadValueSafe(out int second); reader.ReadValueSafe(out int third);
                reader.ReadValueSafe(out int finished); reader.ReadValueSafe(out int supplied); reader.ReadValueSafe(out int served);
                reader.ReadValueSafe(out int seats); reader.ReadValueSafe(out int site); reader.ReadValueSafe(out bool owed);
                if (order < 0 || order > day || keepers < 0 || keepers > 8 || first < 0 || second < 0 || third < 0 ||
                    first > keepers * PerKeeper[0] || second > keepers * PerKeeper[1] || third > keepers * PerKeeper[2] ||
                    finished < 0 || finished > day || served < 0 || supplied < served || seats < supplied || seats > 8 ||
                    site < 0 || site > MealSites.Length) return;
                remote = new Board(day, order, keepers, first, second, third, finished, supplied, served, seats, site, owed);
            }
            catch (Exception ex) { log.LogWarning("Could not process crew activity: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset() { remote = default; lastBroadcast = default; }
    }
}

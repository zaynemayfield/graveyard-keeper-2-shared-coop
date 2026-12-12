using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using Unity.Collections;
using Unity.Netcode;
using Option = GK2Coop.CoopWorldSettings.Option;

namespace GK2Coop
{
    internal static class CoopCrewAchievements
    {
        internal const string Message = "GK2Coop.CrewAchievements.v1";
        private const int Workshop = 1, Orders = 2, Meals = 4;
        private const int All = Workshop | Orders | Meals;
        private const string Prefix = "gk2coop_achievements_";
        private static ManualLogSource log;
        private static readonly Dictionary<CraftComponent, Batch> batches = new Dictionary<CraftComponent, Batch>();
        private static readonly Dictionary<ulong, Progress> sent = new Dictionary<ulong, Progress>();
        private static Progress remote;

        private sealed class Batch
        {
            internal CraftElementBase Job;
            internal readonly HashSet<int> Keepers = new HashSet<int>();
        }

        internal sealed class WorkAttempt
        {
            internal CraftComponent Station;
            internal CraftElementBase Job;
            internal int Before, Keeper;
        }

        private readonly struct Progress : IEquatable<Progress>
        {
            internal readonly byte Earned, Crew, Rewarded, Hands, Contributors, Servings, Seats;
            internal Progress(int earned, int crew, int rewarded, int hands, int contributors, int servings, int seats)
            {
                Earned = (byte)earned; Crew = (byte)crew; Rewarded = (byte)rewarded;
                Hands = (byte)hands; Contributors = (byte)contributors; Servings = (byte)servings; Seats = (byte)seats;
            }
            public bool Equals(Progress other) => Earned == other.Earned && Crew == other.Crew && Rewarded == other.Rewarded &&
                Hands == other.Hands && Contributors == other.Contributors && Servings == other.Servings && Seats == other.Seats;
        }

        private static NetworkManager Net => NetworkManager.Singleton;
        private static PlayerData World => MainGame.Instance?.GameSave?.playerData;
        internal static bool Enabled => Net?.IsListening == true && CoopWorldSettings.Value(Option.CrewAchievements) != 0;
        private static bool Recording => Enabled && Net.IsHost && World != null;
        internal static void Init(ManualLogSource source) => log = source;
        internal static bool IsLedgerValue(string key) => key.StartsWith(Prefix, StringComparison.Ordinal);

        private static int Read(string key) => World?.GetResInt(Prefix + key) ?? 0;
        private static void Write(string key, int value) => World.SetResWithoutSystemsCheck(Prefix + key, value);

        private static int KeeperFor(ulong player, bool create)
        {
            if (!CoopSession.PlayingIds.Contains(player)) return 0;
            string identity = player == Net.LocalClientId ? "host" : CoopPlayerProfiles.IdentityFor(player);
            if (string.IsNullOrEmpty(identity)) return 0;
            string key = "identity_" + identity;
            int keeper = Read(key);
            if (keeper != 0 || !create) return keeper;
            keeper = Read("identities") + 1;
            Write("identities", keeper);
            Write(key, keeper);
            return keeper;
        }

        internal static WorkAttempt BeginWork(CraftComponent station, ulong player)
        {
            if (!Recording || !CoopConcurrentWork.Eligible(station?.CraftableObject as WgoData) ||
                !CoopWorldSettings.IsProductionRecipe(station)) return null;
            int keeper = KeeperFor(player, create: true);
            if (keeper == 0) return null;
            var job = station.CurrentCraftElement;
            return new WorkAttempt
            {
                Station = station, Job = job, Before = job.ProgressTicks, Keeper = keeper
            };
        }

        internal static void NoteCraftFinished(WgoData station, CraftElementBase job)
        {
            // The game produces output after its pre-finish delay, on a later frame than the last work hit.
            var component = station.CraftComponent;
            if (!Recording || component == null || !batches.TryGetValue(component, out var batch) ||
                !ReferenceEquals(batch.Job, job)) return;
            batches.Remove(component);
            if (batch.Keepers.Count >= 2) Award(Workshop, batch.Keepers);
        }

        internal static void NoteCraftCanceled(CraftComponent __instance)
        {
            CoopContributionStats.Canceled(__instance);
            if (__instance.CurrentCraftElement?.IsStarted != true) batches.Remove(__instance);
        }

        internal static void EndWork(WorkAttempt attempt, bool failed = false)
        {
            if (attempt == null || failed || !Recording || attempt.Job.ProgressTicks <= attempt.Before) return;
            if (!batches.TryGetValue(attempt.Station, out var batch) || !ReferenceEquals(batch.Job, attempt.Job))
            {
                batch = new Batch { Job = attempt.Job };
                batches[attempt.Station] = batch;
            }
            batch.Keepers.Add(attempt.Keeper);
        }

        internal static void NoteOrder(ulong player, int order, bool complete)
        {
            if (!Recording) return;
            var keepers = RecordParticipation("order", order, player);
            if (complete && keepers.Count >= 2) Award(Orders, keepers);
        }

        internal static void NoteMeal(ulong player, int day, int seats)
        {
            if (!Recording) return;
            int required = Math.Max(2, Math.Min(3, seats));
            Write("meal_required", required);
            var keepers = RecordParticipation("meal", day, player);
            if (keepers.Count >= required) Award(Meals, keepers);
        }

        // The native save holds the active event and its roster, including keepers who
        // contributed before leaving. Entries use stable world-local IDs, not connection IDs.
        private static List<int> RecordParticipation(string activity, int eventId, ulong player)
        {
            if (Read(activity + "_event") != eventId)
            {
                Write(activity + "_event", eventId);
                Write(activity + "_count", 0);
            }
            int count = Read(activity + "_count");
            var keepers = new List<int>(count + 1);
            for (int i = 0; i < count; i++) keepers.Add(Read(activity + "_keeper_" + i));
            int keeper = KeeperFor(player, create: true);
            if (keeper != 0 && !keepers.Contains(keeper))
            {
                Write(activity + "_keeper_" + count, keeper);
                Write(activity + "_count", count + 1);
                keepers.Add(keeper);
            }
            return keepers;
        }

        private static void Award(int achievement, IEnumerable<int> keepers)
        {
            int crew = Read("crew");
            foreach (int keeper in keepers)
            {
                string key = "earned_" + keeper;
                int before = Read(key);
                if ((before & achievement) == 0)
                {
                    Write(key, before | achievement);
                    if (keeper == KeeperFor(Net.LocalClientId, create: false))
                        CoopStatus.Announce(L.F("Crew achievement earned · {0}", Name(achievement)));
                }
            }
            if ((crew & achievement) != 0) return;
            Write("crew", crew | achievement);
            if (CoopWorldSettings.Value(Option.CrewAchievementRewards) == 0) return;
            Write("rewarded", Read("rewarded") | achievement);
            World.AddRes("happiness", 1);
        }

        private static Progress Current(ulong player)
        {
            int keeper = KeeperFor(player, create: false);
            int hands = batches.Values.Select(batch => Math.Min(2, batch.Keepers.Count)).DefaultIfEmpty().Max();
            int order = CoopCrewActivities.ActiveOrder;
            int day = CoopCrewActivities.CurrentDay;
            return new Progress(keeper == 0 ? 0 : Read("earned_" + keeper), Read("crew"), Read("rewarded"), hands,
                order != 0 && Read("order_event") == order ? Math.Min(2, Read("order_count")) : 0,
                Read("meal_event") == day ? Math.Min(3, Read("meal_count")) : 0,
                Read("meal_event") == day ? Math.Max(2, Read("meal_required")) : 2);
        }

        internal static void Tick()
        {
            if (!Recording) { batches.Clear(); sent.Clear(); return; }
            try
            {
                foreach (var pair in batches.ToArray())
                    if (!ReferenceEquals(pair.Key.CurrentCraftElement, pair.Value.Job)) batches.Remove(pair.Key);
                foreach (ulong player in sent.Keys.ToArray())
                    if (!Net.ConnectedClientsIds.Contains(player)) sent.Remove(player);
                foreach (ulong player in CoopSession.PlayingIds)
                {
                    if (player == Net.LocalClientId) continue;
                    var state = Current(player);
                    if (sent.TryGetValue(player, out var before) && state.Equals(before)) continue;
                    using (var writer = new FastBufferWriter(7, Allocator.Temp))
                    {
                        writer.WriteValueSafe(state.Earned); writer.WriteValueSafe(state.Crew); writer.WriteValueSafe(state.Rewarded);
                        writer.WriteValueSafe(state.Hands); writer.WriteValueSafe(state.Contributors);
                        writer.WriteValueSafe(state.Servings); writer.WriteValueSafe(state.Seats);
                        Net.CustomMessagingManager.SendNamedMessage(Message, player, writer, NetworkDelivery.ReliableSequenced);
                    }
                    sent[player] = state;
                }
            }
            catch (Exception ex) { log.LogWarning("Crew achievement state: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (Net?.IsListening != true || Net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte earned); reader.ReadValueSafe(out byte crew); reader.ReadValueSafe(out byte rewarded);
                reader.ReadValueSafe(out byte hands); reader.ReadValueSafe(out byte contributors);
                reader.ReadValueSafe(out byte servings); reader.ReadValueSafe(out byte seats);
                if (crew > All || (earned & ~crew) != 0 || (rewarded & ~crew) != 0 || hands > 2 || contributors > 2 ||
                    seats < 2 || seats > 3 || servings > 3) return;
                int newAwards = remote.Seats == 0 ? 0 : earned & ~remote.Earned;
                remote = new Progress(earned, crew, rewarded, hands, contributors, servings, seats);
                foreach (int achievement in new[] { Workshop, Orders, Meals })
                    if ((newAwards & achievement) != 0) CoopStatus.Announce(L.F("Crew achievement earned · {0}", Name(achievement)));
            }
            catch (Exception ex) { log.LogWarning("Crew achievement update: " + Plugin.Unwrap(ex).Message); }
        }

        private static string Name(int achievement) => achievement == Workshop ? L.T("Many Hands") :
            achievement == Orders ? L.T("Everybody Pitched In") : L.T("The Crew’s Table");

        internal static void Draw(GameUiPanel panel)
        {
            if (!Enabled) return;
            var state = Net.IsHost ? Current(Net.LocalClientId) : remote;
            panel.Label(L.T("Crew achievements"), GameUi.TextKind.Header);
            DrawAchievement(panel, state, Workshop, state.Hands, 2, L.T("Finish one batch with another keeper."));
            DrawAchievement(panel, state, Orders, state.Contributors, 2, L.T("Finish a crew order with two or more contributors."));
            DrawAchievement(panel, state, Meals, state.Servings, Math.Max(2, (int)state.Seats), L.T("Share one crew meal with at least two keepers."));
        }

        private static void DrawAchievement(GameUiPanel panel, Progress state, int achievement, int current, int target, string hint)
        {
            bool earned = (state.Earned & achievement) != 0;
            bool crew = (state.Crew & achievement) != 0;
            string title = Name(achievement);
            if (earned) panel.Label(L.F("{0} · Earned", title), GameUi.TextKind.Emphasis);
            else
            {
                panel.Label(L.F("{0} · {1}/{2}", title, Math.Min(current, target), target), GameUi.TextKind.Emphasis);
                panel.Label(hint, GameUi.TextKind.Hint);
            }
            if ((state.Rewarded & achievement) != 0) panel.Label(L.T("Crew reward · +1 town happiness"), GameUi.TextKind.Hint);
            else if (crew && !earned) panel.Label(L.T("The crew earned this. Join the next attempt for personal credit."), GameUi.TextKind.Hint);
            panel.Space(6f);
        }

        internal static void Reset()
        {
            batches.Clear();
            sent.Clear();
            remote = default;
        }
    }
}

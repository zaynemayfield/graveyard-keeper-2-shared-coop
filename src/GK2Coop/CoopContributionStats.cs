using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using BepInEx.Logging;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopContributionStats
    {
        internal const string Message = "GK2Coop.Contributions.v1";
        private const string Prefix = "gk2coop_contributions/";
        private const string Zombies = "zombies", Shared = "shared";
        private const int MaxRows = 128, MaxFish = 96, MaxCount = 16000000, MaxPacked = 60000;

        internal enum Stat
        {
            Batches, Assists, Trees, Logs, Boards, Wood, Stone, Ore, Stonework, Ingots, Metal,
            Planted, Fertilized, Crops, Fish, Sand, Clay, Foraged, Meals, Buildings, Donations, Other, Count
        }

        private sealed class Counts
        {
            internal readonly int[] Values = new int[(int)Stat.Count];
            internal readonly Dictionary<string, int> Fish = new Dictionary<string, int>(StringComparer.Ordinal);
        }

        private sealed class Row
        {
            internal int Number;
            internal string Key, Name;
            internal bool Joined;
            internal readonly Counts Session = new Counts(), Lifetime = new Counts();
        }

        private sealed class Work
        {
            internal string Starter, Last;
            internal readonly HashSet<string> Workers = new HashSet<string>(StringComparer.Ordinal);
        }

        internal sealed class Hit
        {
            internal WgoData Target;
            internal string Actor;
            internal int Before;
            internal bool Completed;
        }

        private static readonly Dictionary<string, Row> rows = new Dictionary<string, Row>();
        private static readonly Dictionary<ulong, int> sent = new Dictionary<ulong, int>();
        private static ConditionalWeakTable<CraftElementBase, Work> crafts = new ConditionalWeakTable<CraftElementBase, Work>();
        private static ConditionalWeakTable<WgoData, Work> harvesting = new ConditionalWeakTable<WgoData, Work>();
        private static Row[] remote;
        private static Hit currentHit;
        private static GameSave world;
        private static ManualLogSource log;
        private static int revision, selected;
        private static bool allTime;

        private static NetworkManager Net => NetworkManager.Singleton;
        private static bool Authority => Net?.IsListening == true && Net.IsHost && MainGame.WorldData != null;
        internal static void Init(ManualLogSource source) => log = source;

        private static void Load()
        {
            var save = MainGame.Instance?.GameSave;
            if (save == world) return;
            Reset();
            world = save;
            if (!(CoopDiagnostics.GetMember(world?.WorldData, "worldGameRes") is GameRes resources)) return;
            foreach (var entry in resources.List)
            {
                if (entry.value <= 0 || !entry.type.StartsWith(Prefix, StringComparison.Ordinal)) continue;
                string[] parts = entry.type.Substring(Prefix.Length).Split(new[] { '/' }, 3);
                if (parts.Length < 2 || parts[0].Length == 0) continue;
                var row = GetRow(parts[0]);
                if (row == null) continue;
                int count = (int)Math.Min(entry.value, MaxCount);
                if (parts[1] == "name" && parts.Length == 3) row.Name = CleanName(parts[2]);
                else if (parts[1] == "fish" && parts.Length == 3 && row.Lifetime.Fish.Count < MaxFish)
                    row.Lifetime.Fish[parts[2]] = count;
                else if (parts.Length == 2 && int.TryParse(parts[1], out int stat) && stat >= 0 && stat < (int)Stat.Count)
                    row.Lifetime.Values[stat] = count;
            }
        }

        private static string CleanName(string value) => new string((value ?? string.Empty).Where(c =>
            !char.IsControl(c) && c != '<' && c != '>' && c != '/').Take(48).ToArray());

        private static Row GetRow(string key)
        {
            if (key == null) return null;
            if (!rows.TryGetValue(key, out var row) && rows.Count < MaxRows)
            {
                row = new Row { Key = key, Number = rows.Count + 1, Name = string.Empty };
                rows.Add(key, row);
                revision++;
            }
            return row;
        }

        private static string Keeper(ulong player)
        {
            if (!Authority || CoopSession.IsServerAvatar(player)) return null;
            Load();
            string key = player == Net.LocalClientId ? "host" : CoopPlayerProfiles.IdentityFor(player);
            var row = GetRow(key);
            if (row == null) return null;
            if (!row.Joined) { row.Joined = true; revision++; }
            string name = CleanName(player == Net.LocalClientId ? CoopSession.LocalName : CoopSession.NameFor(player));
            if (name.Length > 0 && row.Name != name)
            {
                if (row.Name.Length != 0) world.WorldData.SetGameRes(Prefix + key + "/name/" + row.Name, 0);
                row.Name = name;
                world.WorldData.SetGameRes(Prefix + key + "/name/" + name, 1);
                revision++;
            }
            return key;
        }

        private static string ActingKeeper() => Authority && CoopHud.TryResolveClientId(MainGame.PlayerData, out ulong player)
            ? Keeper(player) : null;

        private static void Add(string key, Stat stat, int units = 1)
        {
            if (units <= 0 || !Authority) return;
            Load();
            var row = GetRow(key);
            if (row == null) return;
            int index = (int)stat;
            row.Session.Values[index] = Increase(row.Session.Values[index], units);
            int total = row.Lifetime.Values[index] = Increase(row.Lifetime.Values[index], units);
            world.WorldData.SetGameRes(Prefix + key + "/" + index, total);
            revision++;
        }

        private static int Increase(int before, int delta) => (int)Math.Min(MaxCount, (long)before + delta);

        internal static void Record(ulong player, Stat stat, int units = 1) => Add(Keeper(player), stat, units);

        internal static void RecordFish(ulong player, string fish)
        {
            string key = Keeper(player);
            if (key == null || string.IsNullOrEmpty(fish) || fish.Length > 100) return;
            Add(key, Stat.Fish);
            var row = rows[key];
            if (!row.Lifetime.Fish.TryGetValue(fish, out int total) && row.Lifetime.Fish.Count >= MaxFish) return;
            row.Session.Fish.TryGetValue(fish, out int session);
            row.Session.Fish[fish] = Increase(session, 1);
            row.Lifetime.Fish[fish] = Increase(total, 1);
            world.WorldData.SetGameRes(Prefix + key + "/fish/" + fish, row.Lifetime.Fish[fish]);
        }

        internal static void Queued(CraftElementBase job)
        {
            if (!Authority || job == null || job.Def?.isAuto != true &&
                job.ParamsData?.craftParamsType != CraftParamsData.CraftParamsType.GardenPlanting) return;
            string actor = ActingKeeper();
            crafts.GetOrCreateValue(job).Starter = actor;
        }

        internal static void CopyStarter(CraftElementBase source, CraftElementBase started)
        {
            if (!Authority || source == null || started == null || ReferenceEquals(source, started) ||
                !crafts.TryGetValue(source, out var queued)) return;
            crafts.GetOrCreateValue(started).Starter = queued.Starter;
        }

        internal static void Worked(CraftElementBase job, ulong player)
        {
            string keeper = Keeper(player);
            if (keeper == null) return;
            var work = crafts.GetOrCreateValue(job);
            work.Last = keeper;
            work.Workers.Add(keeper);
        }

        internal static void Canceled(CraftComponent station)
        {
            if (station.CurrentCraftElement is CraftElementBase job) crafts.Remove(job);
        }

        private static void Assists(Work work, string finisher)
        {
            if (work == null) return;
            foreach (string keeper in work.Workers)
                if (keeper != finisher) Add(keeper, Stat.Assists);
        }

        internal static void CraftOutput(CraftElementBase job, CraftComponent station, List<Item> items, bool zombie)
        {
            if (!Authority || job?.ParamsData?.craftParamsType == CraftParamsData.CraftParamsType.GardenGrowing ||
                job?.ParamsData?.craftParamsType == CraftParamsData.CraftParamsType.GardenPlanting ||
                job?.Def is not CraftDef recipe || recipe.isStarCraft || recipe.isAutopsyCraft || recipe.isObjDestroyCraft) return;
            Load();
            crafts.TryGetValue(job, out var work);
            crafts.Remove(job);
            var site = station?.CraftableObject as WgoData;
            string actor = zombie ? Zombies : work?.Last ??
                (CoopCraftSync.OutputActor(site) is ulong collector ? Keeper(collector) :
                    CoopPlayerContext.IsActive || recipe.skipQueue ? ActingKeeper() : null)
                ?? work?.Starter ?? Shared;
            bool credited = false;
            foreach (Item item in items ?? Enumerable.Empty<Item>())
            {
                if (!IsOutput(item)) continue;
                Add(actor, OutputStat(item, site?.id, job.CraftId), item.Count);
                credited = true;
            }
            if (credited)
            {
                Add(actor, Stat.Batches);
                Assists(work, actor);
            }
        }

        private static bool IsOutput(Item item) => item != null && !item.IsEmpty && item.Definition != null &&
            !item.Definition.isTechPoint && !item.id.StartsWith("game_res_", StringComparison.Ordinal);

        private static Stat OutputStat(Item item, string station = null, string recipe = null)
        {
            string id = item.id;
            if (id == "wooden_plank") return Stat.Boards;
            if (id == "wood" || id == "log" || id.StartsWith("wood_log", StringComparison.Ordinal)) return Stat.Logs;
            if (id == "sand") return Stat.Sand;
            if (id == "clay") return Stat.Clay;
            if (id.Contains("ingot")) return Stat.Ingots;
            if (station != null && (station.StartsWith("kitchen_", StringComparison.Ordinal) ||
                station.StartsWith("cooking_", StringComparison.Ordinal))) return Stat.Meals;
            if (recipe == "carrier_stone_zombie_craft" || recipe == "carrier_marble_zombie_craft") return Stat.Stone;
            if (id.StartsWith("wood", StringComparison.Ordinal) || id.Contains("flitch") || id.Contains("beam") || id.Contains("stick")) return Stat.Wood;
            if (id.Contains("stone") || id.Contains("marble") || id.Contains("brick")) return Stat.Stonework;
            if (id.EndsWith("_ore", StringComparison.Ordinal) || id.StartsWith("ore_", StringComparison.Ordinal)) return Stat.Ore;
            if (id.Contains("iron") || id.Contains("bronze") || id.Contains("steel") || id.Contains("nail")) return Stat.Metal;
            return Stat.Other;
        }

        internal static Hit BeginHit(WgoData target, PlayerData player)
        {
            if (!Authority || !CoopHud.TryResolveClientId(player, out ulong id)) return null;
            string actor = Keeper(id);
            if (actor == null) return null;
            if (target.HpComponent.Hp == target.HpComponent.MaxHpValue) harvesting.Remove(target);
            return new Hit { Target = target, Actor = actor, Before = target.HpComponent.Hp };
        }

        internal static Hit EnterHit(Hit hit)
        {
            var previous = currentHit;
            currentHit = hit;
            return previous;
        }

        internal static void EndHit(Hit hit, Hit previous)
        {
            currentHit = previous;
            if (hit == null || hit.Completed || hit.Target.HpComponent.Hp >= hit.Before) return;
            var work = harvesting.GetOrCreateValue(hit.Target);
            work.Last = hit.Actor;
            work.Workers.Add(hit.Actor);
        }

        internal static void Harvest(WgoData target, List<Item> items, Stat stat, bool zombie = false)
        {
            if (!Authority) return;
            Load();
            harvesting.TryGetValue(target, out var work);
            var hit = currentHit?.Target == target ? currentHit : null;
            if (hit != null) hit.Completed = true;
            harvesting.Remove(target);
            string actor = zombie || target.Worker is ZombieWgoData ? Zombies : hit?.Actor ?? work?.Last;
            if (actor == null) return;
            int units = items?.Where(IsOutput).Sum(item => item.Count) ?? 0;
            Add(actor, stat, stat == Stat.Trees || stat == Stat.Crops ? 1 : units);
            if (stat == Stat.Trees) Add(actor, Stat.Logs, items?.Where(item => IsOutput(item) && OutputStat(item) == Stat.Logs).Sum(item => item.Count) ?? 0);
            Assists(work, actor);
        }

        internal static void PlantFinished(CraftElementBase job, bool zombie)
        {
            if (!Authority || job?.ParamsData?.craftParamsType != CraftParamsData.CraftParamsType.GardenPlanting || job.IsFailed) return;
            crafts.TryGetValue(job, out var work);
            crafts.Remove(job);
            string actor = zombie ? Zombies : work?.Last ?? work?.Starter;
            Add(actor, Stat.Planted);
            if (actor != null) Assists(work, actor);
        }

        internal static void Fertilized(WgoData bed) => Add(bed.Worker is ZombieWgoData ? Zombies : ActingKeeper(), Stat.Fertilized);

        private static bool Visible(Row row) => row.Key == Zombies || row.Joined || row.Lifetime.Values.Any(n => n > 0);

        private static Row[] CurrentRows()
        {
            if (!Authority) return remote ?? Array.Empty<Row>();
            Load();
            return rows.Values.Where(Visible).OrderBy(row => row.Key == "host" ? 0 : row.Key == Zombies ? 2 : row.Key == Shared ? 3 : 1)
                .ThenBy(row => row.Number).ToArray();
        }

        internal static void Tick()
        {
            if (!Authority) return;
            try
            {
                Load();
                GetRow(Zombies);
                var peers = CoopSession.PlayingIds;
                foreach (ulong player in peers) Keeper(player);
                foreach (ulong left in sent.Keys.Where(player => !peers.Contains(player)).ToArray()) sent.Remove(left);
                var waiting = peers.Where(player => player != Net.LocalClientId && (!sent.TryGetValue(player, out int last) || last != revision)).ToArray();
                if (waiting.Length == 0) return;
                using var raw = new MemoryStream();
                using var packedWriter = new BinaryWriter(raw, Encoding.UTF8, true);
                Row[] snapshot = CurrentRows();
                packedWriter.Write(snapshot.Length);
                foreach (Row row in snapshot)
                {
                    packedWriter.Write(row.Number);
                    packedWriter.Write(row.Key == Zombies ? (byte)1 : row.Key == Shared ? (byte)2 : (byte)0);
                    packedWriter.Write(row.Name);
                    WriteCounts(packedWriter, row.Session);
                    WriteCounts(packedWriter, row.Lifetime);
                }
                packedWriter.Flush();
                byte[] packed = Gzip.Compress(raw.ToArray());
                if (packed.Length > MaxPacked) return;
                using var writer = new FastBufferWriter(packed.Length + sizeof(int), Allocator.Temp);
                writer.WriteValueSafe(packed.Length);
                writer.WriteBytesSafe(packed, packed.Length);
                foreach (ulong peer in waiting)
                {
                    Net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    sent[peer] = revision;
                }
            }
            catch (Exception ex) { log.LogWarning("Contribution snapshot: " + Plugin.Unwrap(ex).Message); }
        }

        private static void WriteCounts(BinaryWriter writer, Counts counts)
        {
            foreach (int value in counts.Values) writer.Write(value);
            writer.Write(counts.Fish.Count);
            foreach (var pair in counts.Fish) { writer.Write(pair.Key); writer.Write(pair.Value); }
        }

        private static void ReadCounts(BinaryReader reader, Counts counts)
        {
            for (int i = 0; i < counts.Values.Length; i++) counts.Values[i] = ReadCount(reader, MaxCount);
            int fish = ReadCount(reader, MaxFish);
            for (int i = 0; i < fish; i++)
            {
                string id = reader.ReadString();
                if (id.Length == 0 || id.Length > 100) throw new InvalidDataException();
                counts.Fish.Add(id, ReadCount(reader, MaxCount));
            }
        }

        private static int ReadCount(BinaryReader reader, int limit)
        {
            int value = reader.ReadInt32();
            if (value < 0 || value > limit) throw new InvalidDataException();
            return value;
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (Net?.IsListening != true || Net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out int size);
                if (size <= 0 || size > MaxPacked || size != reader.Length - reader.Position) return;
                var packed = new byte[size];
                reader.ReadBytesSafe(ref packed, size);
                using var raw = new MemoryStream(Gzip.Decompress(packed, 2 * 1024 * 1024));
                using var decoded = new BinaryReader(raw, Encoding.UTF8);
                var incoming = new Row[ReadCount(decoded, MaxRows)];
                var numbers = new HashSet<int>();
                for (int i = 0; i < incoming.Length; i++)
                {
                    int number = ReadCount(decoded, MaxRows);
                    byte kind = decoded.ReadByte();
                    if (kind > 2 || number == 0 || !numbers.Add(number)) return;
                    var row = new Row { Number = number, Name = CleanName(decoded.ReadString()), Key = kind == 1 ? Zombies : kind == 2 ? Shared : null };
                    ReadCounts(decoded, row.Session);
                    ReadCounts(decoded, row.Lifetime);
                    incoming[i] = row;
                }
                if (raw.Position == raw.Length) remote = incoming;
            }
            catch (Exception ex) { log.LogWarning("Contribution update: " + Plugin.Unwrap(ex).Message); }
        }

        private static string Name(Row row) => row.Key == Zombies ? L.T("Zombies") : row.Key == Shared ? L.T("Shared production") : row.Name;

        private static Counts Total(IEnumerable<Row> roster, bool lifetime)
        {
            var total = new Counts();
            foreach (Row row in roster)
            {
                var stats = lifetime ? row.Lifetime : row.Session;
                for (int i = 0; i < stats.Values.Length; i++) total.Values[i] += stats.Values[i];
                foreach (var pair in stats.Fish)
                {
                    total.Fish.TryGetValue(pair.Key, out int before);
                    total.Fish[pair.Key] = before + pair.Value;
                }
            }
            return total;
        }

        internal static void Draw(GameUiPanel panel)
        {
            panel.BeginRow();
            if (panel.Button(L.T("Session"), 180f, selected: !allTime)) allTime = false;
            if (panel.Button(L.T("All time"), 180f, selected: allTime)) allTime = true;
            panel.EndRow();
            var roster = CurrentRows();
            if (selected != 0 && !roster.Any(row => row.Number == selected)) selected = 0;
            if (selected != 0)
            {
                var row = roster.First(entry => entry.Number == selected);
                panel.Label(Name(row), GameUi.TextKind.Header);
                DrawCounts(panel, allTime ? row.Lifetime : row.Session);
                return;
            }
            foreach (Row row in roster)
                if (panel.Button(Summary(Name(row), allTime ? row.Lifetime : row.Session))) { selected = row.Number; return; }
            panel.Space(8f);
            panel.Label(L.T("Crew total"), GameUi.TextKind.Header);
            DrawCounts(panel, Total(roster, allTime));
        }

        private static string Summary(string name, Counts counts) => L.F("{0} · {1} batches · {2} assists", name,
            counts.Values[(int)Stat.Batches], counts.Values[(int)Stat.Assists]);

        private static void DrawCounts(GameUiPanel panel, Counts counts)
        {
            string[] labels = { L.T("Craft batches"), L.T("Assists"), L.T("Trees chopped"), L.T("Logs produced"), L.T("Boards made"),
                L.T("Other wood products"), L.T("Stone quarried"), L.T("Ore mined"), L.T("Stone products"), L.T("Ingots made"),
                L.T("Metal products"), L.T("Crops planted"), L.T("Beds fertilized"), L.T("Crops harvested"), L.T("Fish caught"),
                L.T("Sand dug"), L.T("Clay dug"), L.T("Items foraged"), L.T("Meals cooked"), L.T("Buildings placed"),
                L.T("Crew order items donated"), L.T("Other crafted items") };
            bool any = false;
            for (int i = 0; i < labels.Length; i++)
            {
                if (counts.Values[i] == 0) continue;
                any = true;
                panel.Label($"{labels[i]} · {counts.Values[i]}");
            }
            foreach (var pair in counts.Fish.OrderBy(entry => entry.Key, StringComparer.Ordinal))
                panel.Label($"{GameBalance.Me.GetData<ItemDef>(pair.Key)?.GetHeader() ?? pair.Key} · {pair.Value}", GameUi.TextKind.Hint);
            if (!any) panel.Label(L.T("No contributions recorded yet."), GameUi.TextKind.Hint);
        }

        internal static void Open() { selected = 0; allTime = false; }

        internal static bool CloseDetail()
        {
            if (selected == 0) return false;
            selected = 0;
            return true;
        }

        internal static void Reset()
        {
            rows.Clear();
            sent.Clear();
            revision = 0;
            remote = null;
            world = null;
            currentHit = null;
            crafts = new ConditionalWeakTable<CraftElementBase, Work>();
            harvesting = new ConditionalWeakTable<WgoData, Work>();
            Open();
        }
    }
}

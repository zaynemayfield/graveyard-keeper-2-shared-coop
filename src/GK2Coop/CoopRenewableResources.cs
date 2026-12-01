using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using static GK2Coop.CoopWorldSettings;

namespace GK2Coop
{
    internal static class CoopRenewableResources
    {
        internal const string Message = "GK2Coop.RenewableResource.v1";
        private const int MaxPending = 2048;
        private const int MaxPayload = 60 * 1024;
        private static readonly Vector3[] starterOre =
        {
            new Vector3(24.32f, 3.60f, 6.80f), new Vector3(30.08f, 3.60f, -7.00f),
            new Vector3(-35.72f, 6f, 7.43f), new Vector3(-37.84f, 6f, 6.50f)
        };

        private sealed class Node
        {
            public string scene, type, original, depleted, id;
            public Vector3 position;
            public float due;
            public bool cleared;
        }

        private static readonly List<(Node node, byte[] payload)> journal = new List<(Node, byte[])>();
        private static List<Node> scheduled;
        private static GameSave world;
        private static string loadedSlot;
        private static ManualLogSource log;
        private static bool installed, extraDrop, saveDirty, ironEnabled;
        private static string StatePath => RulesPath(SlotName, ".regrowth.tsv");

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                harmony.Patch(AccessTools.Method(typeof(WgoData), "RunLogicsAfterDeath"),
                    prefix: new HarmonyMethod(typeof(CoopRenewableResources), nameof(BeforeHarvest)));
                harmony.Patch(AccessTools.Method(typeof(WgoData), nameof(WgoData.MakeDrop), new[] { typeof(Item) }),
                    prefix: new HarmonyMethod(typeof(CoopRenewableResources), nameof(ScaleDrop)));
                installed = true;
            }
            catch (Exception ex) { log.LogWarning("Resource settings unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            journal.Clear();
            scheduled = null;
            world = null;
            loadedSlot = null;
            extraDrop = saveDirty = ironEnabled = false;
        }

        private static float Day => world.environmentData.Day + world.environmentData.TimeOfDay;

        private static void Load()
        {
            GameSave save = MainGame.Instance?.GameSave;
            string slot = SlotName;
            if (save == null || save == world && scheduled != null && loadedSlot == slot) return;
            Reset();
            world = save;
            loadedSlot = slot;
            scheduled = new List<Node>();
            try
            {
                string path = StatePath;
                if (path == null || !File.Exists(path)) return;
                foreach (string row in File.ReadLines(path).Take(MaxPending))
                {
                    string[] parts = row.Split('\t');
                    if (parts.Length != 10 || string.IsNullOrEmpty(parts[0]) || string.IsNullOrEmpty(parts[1]) ||
                        !TryNumber(parts[5], out float x) || !TryNumber(parts[6], out float y) ||
                        !TryNumber(parts[7], out float z) || !TryNumber(parts[8], out float due)) continue;
                    scheduled.Add(new Node { scene = parts[0], type = parts[1], original = parts[2], depleted = parts[3],
                        id = parts[4], position = new Vector3(x, y, z), due = due, cleared = parts[9] == "1" });
                }
            }
            catch (Exception ex) { log.LogWarning("Could not load resource schedule: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool TryNumber(string value, out float number) =>
            float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out number) &&
            !float.IsNaN(number) && !float.IsInfinity(number);

        private static string Number(float value) => value.ToString("R", CultureInfo.InvariantCulture);

        private static string FormatNode(Node node) => string.Join("\t", node.scene, node.type, node.original, node.depleted, node.id,
            Number(node.position.x), Number(node.position.y), Number(node.position.z), Number(node.due), node.cleared ? "1" : "0");

        private static bool IsStarterOre(WgoData node) => node.WorldId == "RuinedTemple" &&
            (node.id == "common_ores_01" || node.id == "common_ores_02") &&
            starterOre.Any(position => SameSpot(position, node.Position));

        private static bool SameSpot(Vector3 a, Vector3 b) => (a - b).sqrMagnitude < 0.025f;

        private static Option? Resource(WgoData node)
        {
            if (node?.Definition?.interactionType != WGODef.InteractionType.Work || node.Definition.hp <= 0 ||
                (node.WorldId != "RuinedTemple" && node.WorldId != "NorthRuinedTemple")) return null;
            string id = node.id;
            if (IsStarterOre(node)) return Option.IronDays;
            if (id.StartsWith("mushroom_", StringComparison.Ordinal) &&
                (id.StartsWith("mushroom_brown_", StringComparison.Ordinal) ||
                 id.StartsWith("mushroom_green_", StringComparison.Ordinal) ||
                 id.StartsWith("mushroom_red_", StringComparison.Ordinal)) &&
                !id.Contains("quest")) return Option.MushroomDays;
            if (id.StartsWith("bush_", StringComparison.Ordinal) && id.Contains("berry_") && !id.EndsWith("_empty", StringComparison.Ordinal))
                return Option.BerryDays;
            if (id == "flower_night" || id.StartsWith("bush_rhodod_", StringComparison.Ordinal) &&
                !id.EndsWith("_empty", StringComparison.Ordinal)) return Option.HerbDays;
            if (id.StartsWith("tree_", StringComparison.Ordinal) && !id.Contains("quest") && node.WorldZoneData == null)
                return Option.TreeDays;
            if (id.StartsWith("common_stones_", StringComparison.Ordinal) && node.WorldZoneData == null) return Option.StoneDays;
            if (id == "clay_spot") return Option.ClayDays;
            return null;
        }

        private static void BeforeHarvest(WgoData __instance)
        {
            if (!installed || !Hosting || CoopWorldSync.ApplyingRemoteDeath || !(Resource(__instance) is Option option)) return;
            int days = Value(option);
            if (days == 0 || option == Option.IronDays && __instance.id != "common_ores_02") return;
            Load();
            if (scheduled == null || scheduled.Count >= MaxPending ||
                scheduled.Any(node => node.scene == __instance.WorldId && SameSpot(node.position, __instance.Position))) return;
            scheduled.Add(new Node
            {
                scene = __instance.WorldId, position = __instance.Position, id = __instance.UniqueId.Id,
                original = __instance.id, type = option == Option.IronDays ? "common_ores_01" : __instance.id,
                depleted = __instance.Definition.reviveOnDie ? __instance.id : __instance.Definition.replaceToWgoOnDie.Evaluate(__instance),
                due = Day + days
            });
            saveDirty = true;
        }

        private static void ScaleDrop(WgoData __instance, Item item)
        {
            if (!installed || !Hosting || extraDrop || item == null || item.IsEmpty || item.Definition.isQuestItem ||
                CoopWorldSync.LocalDeathOrigin != __instance.UniqueId.Id || !Resource(__instance).HasValue) return;
            int iron = IsStarterOre(__instance) && (item.id == "iron_ore" || item.id == "1h_iron_ore") ? Value(Option.IronYield) : 0;
            int yield = Value(Option.Yield);
            if (iron == 0 && yield <= 100) return;
            int result = iron > 0 ? iron : Mathf.FloorToInt(item.Count * (yield / 100f) + UnityEngine.Random.value);
            int additional = Math.Min(160, result) - item.Count;
            if (additional <= 0)
            {
                if (iron > 0) item.Count = iron;
                return;
            }
            if (item.Definition.itemSize != ItemSize.Big)
            {
                item.Count += additional;
                return;
            }
            extraDrop = true;
            try
            {
                for (int i = 0; i < Math.Min(additional, 16); i++) __instance.MakeDrop(new Item(item.id, 1));
            }
            finally { extraDrop = false; }
        }

        internal static void Tick()
        {
            if (!installed || !Hosting || MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            Load();
            if (scheduled == null) return;
            SeedMissingOre();
            // A small batch keeps a season change from rebuilding many views in one frame.
            int completed = 0;
            for (int i = scheduled.Count - 1; i >= 0 && completed < 12; i--)
            {
                Node node = scheduled[i];
                GameSceneData scene = MainGame.WorldData?.GetGameSceneDataById(node.scene);
                if (scene == null || GameBalance.Me.GetDataOrNull<WGODef>(node.type) == null)
                {
                    scheduled.RemoveAt(i);
                    saveDirty = true;
                    continue;
                }
                if (!node.cleared)
                {
                    RemoveDepleted(scene, node, allowOriginal: false);
                    node.cleared = true;
                    Send(node, null);
                    saveDirty = true;
                }
                if (Day < node.due) continue;
                WgoData existing = scene.wgoDataList.Find(wgo => IsVariant(wgo, node));
                if (existing == null)
                {
                    var result = new WgoData(node.type, node.position, node.scene);
                    MainGame.WorldData.AddWgoData(result);
                    Send(node, result);
                }
                else if (existing.id == node.depleted && existing.id != node.type)
                {
                    scene.RemoveWgoData(existing);
                    var result = new WgoData(node.type, node.position, node.scene);
                    MainGame.WorldData.AddWgoData(result);
                    Send(node, result);
                }
                scheduled.RemoveAt(i);
                saveDirty = true;
                completed++;
            }
            if (!saveDirty) return;
            try
            {
                string path = StatePath;
                if (path != null) WriteAtomic(path, string.Join("\n", scheduled.Select(FormatNode)));
                saveDirty = false;
            }
            catch (Exception ex) { log.LogWarning("Could not save resource schedule: " + Plugin.Unwrap(ex).Message); }
        }

        private static void SeedMissingOre()
        {
            int days = Value(Option.IronDays);
            if (days == 0) { ironEnabled = false; return; }
            if (ironEnabled) return;
            ironEnabled = true;
            var scene = MainGame.WorldData?.GetGameSceneDataById("RuinedTemple");
            if (scene == null) return;
            foreach (Vector3 position in starterOre)
            {
                if (scene.wgoDataList.Any(wgo => (wgo.Position - position).sqrMagnitude < 0.36f) ||
                    scheduled.Any(node => node.scene == scene.id && SameSpot(node.position, position))) continue;
                scheduled.Add(new Node
                {
                    scene = scene.id, position = position, type = "common_ores_01", original = "common_ores_02",
                    due = Day + days, cleared = true
                });
                saveDirty = true;
            }
        }

        private static bool IsVariant(WgoData wgo, Node node) => SameSpot(wgo.Position, node.position) &&
            (wgo.id == node.original || wgo.id == node.type || wgo.id == node.depleted);

        private static void RemoveDepleted(GameSceneData scene, Node node, bool allowOriginal)
        {
            WgoData existing = scene.wgoDataList.Find(wgo => SameSpot(wgo.Position, node.position) &&
                (wgo.id == node.depleted && (node.depleted != node.original || wgo.UniqueId.Id == node.id) ||
                 allowOriginal && wgo.id == node.original && wgo.UniqueId.Id == node.id));
            if (existing != null) scene.RemoveWgoData(existing);
        }

        private static void Send(Node node, WgoData replacement)
        {
            byte[] payload = replacement == null ? Array.Empty<byte>() : Gzip.Compress(CoopGameSerializer.Serialize(replacement));
            if (payload.Length > MaxPayload) return;
            journal.RemoveAll(change => change.node.scene == node.scene && SameSpot(change.node.position, node.position));
            if (journal.Count >= 512) journal.RemoveAt(0);
            journal.Add((node, payload));
            SendState(node, payload, null);
        }

        internal static void SendTo(ulong peer)
        {
            if (!installed || !Hosting) return;
            Load();
            foreach (var change in journal) SendState(change.node, change.payload, peer);
        }

        private static void SendState(Node node, byte[] payload, ulong? target)
        {
            var net = NetworkManager.Singleton;
            using (var writer = new FastBufferWriter(480 + payload.Length, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(node.scene));
                writer.WriteValueSafe(node.position);
                writer.WriteValueSafe(new FixedString64Bytes(node.id ?? ""));
                writer.WriteValueSafe(new FixedString128Bytes(node.original));
                writer.WriteValueSafe(new FixedString128Bytes(node.depleted ?? ""));
                writer.WriteValueSafe(payload.Length);
                writer.WriteBytesSafe(payload, payload.Length);
                foreach (ulong peer in CoopSession.MemberIds)
                    if (peer != net.LocalClientId && (!target.HasValue || target == peer))
                        net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!installed || NetworkManager.Singleton?.IsListening != true || Hosting || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes sceneId);
                reader.ReadValueSafe(out Vector3 position);
                reader.ReadValueSafe(out FixedString64Bytes id);
                reader.ReadValueSafe(out FixedString128Bytes original);
                reader.ReadValueSafe(out FixedString128Bytes depleted);
                reader.ReadValueSafe(out int length);
                if (length < 0 || length > MaxPayload) return;
                var scene = MainGame.WorldData?.GetGameSceneDataById(sceneId.ToString());
                if (scene == null) return;
                var node = new Node { scene = scene.id, position = position, id = id.ToString(), original = original.ToString(), depleted = depleted.ToString() };
                if (length == 0)
                {
                    RemoveDepleted(scene, node, allowOriginal: true);
                    return;
                }
                var payload = new byte[length];
                reader.ReadBytesSafe(ref payload, length);
                var replacement = CoopGameSerializer.Deserialize(typeof(WgoData), Gzip.Decompress(payload)) as WgoData;
                if (replacement == null || replacement.WorldId != scene.id || !SameSpot(replacement.Position, position) ||
                    !Resource(replacement).HasValue || MainGame.WorldData.GetWgoData(replacement.UniqueId) != null) return;
                RemoveDepleted(scene, node, allowOriginal: true);
                replacement.PrepareForGame();
                MainGame.WorldData.AddWgoData(replacement);
            }
            catch (Exception ex) { log.LogWarning("Resource refresh sync: " + Plugin.Unwrap(ex).Message); }
        }
    }
}

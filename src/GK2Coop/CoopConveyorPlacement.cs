using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopConveyorPlacement
    {
        private const int MaxParts = 16;
        private const int MaxLinks = 128;
        private const int MaxBytes = 512 * 1024;

        private sealed class Part
        {
            internal ConveyorWgoData Data;
            internal byte[] BeforeConnecting;
            internal string[] AttachedCells;
        }

        private sealed class Link
        {
            internal string From;
            internal string To;
            internal ConveyorConnectionType Type;
            internal Direction Direction;
            internal int Slot;
        }

        private sealed class Placement
        {
            internal readonly List<Part> Parts = new List<Part>();
            internal readonly Dictionary<(string, string), Link> Links = new Dictionary<(string, string), Link>();
        }

        private static Placement current;
        private static ManualLogSource log;

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            harmony.Patch(AccessTools.DeclaredMethod(typeof(ConveyorBuildPointer), nameof(ConveyorBuildPointer.TryDoBuildAction)),
                prefix: new HarmonyMethod(typeof(CoopConveyorPlacement), nameof(Begin)),
                finalizer: new HarmonyMethod(typeof(CoopConveyorPlacement), nameof(End)));
            var connect = new HarmonyMethod(typeof(CoopConveyorPlacement), nameof(CaptureLink));
            var component = typeof(ConveyorComponent);
            var arguments = new[] { typeof(ConveyorWgoData), typeof(ConveyorConnectionType), typeof(Direction) };
            var slotArguments = arguments.Concat(new[] { typeof(int) }).ToArray();
            foreach (var type in component.Assembly.GetTypes().Where(component.IsAssignableFrom))
            {
                foreach (var signature in new[] { arguments, slotArguments })
                {
                    var method = AccessTools.DeclaredMethod(type, nameof(ConveyorComponent.Connect), signature);
                    if (method != null) harmony.Patch(method, postfix: connect);
                }
            }
        }

        private static void Begin()
        {
            var net = NetworkManager.Singleton;
            if (CoopBuildSync.Enabled && net?.IsListening == true && (net.IsHost || CoopSession.Welcomed))
                current = new Placement();
        }

        internal static void CapturePart(ConveyorWgoData data)
        {
            if (current == null) return;
            try
            {
                // Each object is added before the native pointer connects it. This keeps its
                // identity and inventory while allowing the receiver to connect both ends.
                current.Parts.Add(new Part { Data = data, BeforeConnecting = CoopGameSerializer.Serialize(data) });
            }
            catch (Exception ex)
            {
                current = null;
                log.LogWarning("Conveyor placement could not capture the new part: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void CaptureLink(ConveyorComponent __instance, object[] __args, bool __result)
        {
            if (current == null || !__result || __instance.WgoData == null || !(__args[0] is ConveyorWgoData target))
                return;
            string from = __instance.WgoData.UniqueId.Id;
            string to = target.UniqueId.Id;
            var key = (from, to);
            // A three-argument wrapper can forward the same connection to a specific slot.
            if (__args.Length == 3 && current.Links.ContainsKey(key)) return;
            current.Links[key] = new Link
            {
                From = from, To = to, Type = (ConveyorConnectionType)__args[1],
                Direction = (Direction)__args[2], Slot = __args.Length == 4 ? (int)__args[3] : -1
            };
        }

        private static void End(bool __result, Exception __exception)
        {
            var placement = current;
            current = null;
            if (__exception != null || !__result || placement == null || placement.Parts.Count == 0) return;
            try
            {
                using var stream = new MemoryStream();
                using var writer = new BinaryWriter(stream);
                writer.Write(placement.Parts.Count);
                foreach (var part in placement.Parts)
                {
                    writer.Write(part.BeforeConnecting.Length);
                    writer.Write(part.BeforeConnecting);
                    writer.Write(part.Data.HardConnectedWGOs.Count);
                    foreach (var child in part.Data.HardConnectedWGOs) writer.Write(child.Id);
                }
                writer.Write(placement.Links.Count);
                foreach (var link in placement.Links.Values)
                {
                    writer.Write(link.From);
                    writer.Write(link.To);
                    writer.Write((int)link.Type);
                    writer.Write((int)link.Direction);
                    writer.Write(link.Slot);
                }
                CoopBuildSync.PublishConveyor(placement.Parts[0].Data.UniqueId.Id, Gzip.Compress(stream.ToArray()));
                if (CoopDiagnostics.Detailed)
                    log.LogInfo($"Conveyor placement sent {placement.Parts.Count} parts and {placement.Links.Count} native links.");
            }
            catch (Exception ex)
            {
                log.LogWarning("Conveyor placement could not share the new parts: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static bool Apply(string root, byte[] payload)
        {
            using var stream = new MemoryStream(Gzip.Decompress(payload, MaxBytes));
            using var reader = new BinaryReader(stream);
            int count = reader.ReadInt32();
            if (count < 1 || count > MaxParts || MainGame.Instance?.conveyorSystem == null) return false;
            var parts = new Dictionary<string, Part>();
            for (int index = 0; index < count; index++)
            {
                int length = reader.ReadInt32();
                if (length <= 0 || length > stream.Length - stream.Position) return false;
                var data = CoopGameSerializer.Deserialize(typeof(ConveyorWgoData), reader.ReadBytes(length)) as ConveyorWgoData;
                if (data?.Definition == null || !Guid.TryParse(data.UniqueId?.Id, out _) ||
                    !GameBalance.Me.conveyorWgosCache.ContainsKey(data.id) || data.isTempObject ||
                    !(data.Position.sqrMagnitude < 1e12f) ||
                    MainGame.WorldData?.GetGameSceneDataById(data.WorldId) == null) return false;
                if (index == 0 && (data.UniqueId.Id != root ||
                    !GameBalance.Me.buildableWgos.TryGetValue(data.id, out var definition) ||
                    definition.buildingMode != BuildingDef.BuildingMode.ConveyorPlace)) return false;
                var live = MainGame.WorldData.GetWgoData(data.UniqueId);
                if (live != null && (!(live is ConveyorWgoData) || live.id != data.id || live.WorldId != data.WorldId)) return false;
                int attached = reader.ReadInt32();
                if (attached < 0 || attached >= count || parts.ContainsKey(data.UniqueId.Id)) return false;
                parts.Add(data.UniqueId.Id, new Part
                {
                    Data = data,
                    AttachedCells = Enumerable.Range(0, attached).Select(_ => reader.ReadString()).ToArray()
                });
            }
            if (parts.Values.Any(part => part.AttachedCells.Any(child =>
                child == part.Data.UniqueId.Id || !parts.TryGetValue(child, out var cell) || cell.Data.id != "conveyor_cell" ||
                cell.Data.WorldId != part.Data.WorldId || (cell.Data.Position - part.Data.Position).sqrMagnitude > 64f))) return false;
            int linksCount = reader.ReadInt32();
            if (linksCount < 0 || linksCount > MaxLinks) return false;
            var links = new List<Link>(linksCount);
            for (int index = 0; index < linksCount; index++)
            {
                var link = new Link
                {
                    From = reader.ReadString(), To = reader.ReadString(), Type = (ConveyorConnectionType)reader.ReadInt32(),
                    Direction = (Direction)reader.ReadInt32(), Slot = reader.ReadInt32()
                };
                if (link.From == link.To || (!parts.ContainsKey(link.From) && !parts.ContainsKey(link.To)) ||
                    !Enum.IsDefined(typeof(ConveyorConnectionType), link.Type) || !Enum.IsDefined(typeof(Direction), link.Direction) ||
                    link.Slot < -1 || link.Slot > 256) return false;
                var from = Resolve(parts, link.From);
                var to = Resolve(parts, link.To);
                if (from == null || to == null || from.WorldId != to.WorldId ||
                    (from.Position - to.Position).sqrMagnitude > 144f) return false;
                links.Add(link);
            }
            if (stream.Position != stream.Length) return false;

            var added = new HashSet<string>();
            foreach (var part in parts.Values)
            {
                if (MainGame.WorldData.GetWgoData(part.Data.UniqueId) != null) continue;
                CoopBuildSync.PlaceConveyorPart(part.Data);
                added.Add(part.Data.UniqueId.Id);
            }
            foreach (var link in links)
            {
                if (!added.Contains(link.From) && !added.Contains(link.To)) continue;
                var from = Resolve(parts, link.From);
                var to = Resolve(parts, link.To);
                from.ConveyorComponent.Connect(to, link.Type, link.Direction, link.Slot);
            }
            foreach (var part in parts.Values.Where(part => added.Contains(part.Data.UniqueId.Id)))
            {
                foreach (string child in part.AttachedCells)
                {
                    var cell = Resolve(parts, child);
                    cell.SetGameRes("conveyor_build_is_not_removable", 1);
                    part.Data.HardConnectedWGOs.Add(cell.UniqueId);
                }
                part.Data.ConveyorComponent.UpdateWgoPartState();
                MainGame.Instance.conveyorSystem.AddConveyorObject(part.Data.ConveyorComponent);
                GameScene.GetWgoViewGlobal(part.Data.UniqueId)?.GetComponentInChildren<ConveyorAnimator>()?.TryRegister();
            }
            return true;
        }

        private static ConveyorWgoData Resolve(Dictionary<string, Part> parts, string id)
        {
            return Guid.TryParse(id, out _) ?
                MainGame.WorldData.GetWgoData(SGuid.Parse(id)) as ConveyorWgoData ??
                    (parts.TryGetValue(id, out var part) ? part.Data : null) : null;
        }
    }
}

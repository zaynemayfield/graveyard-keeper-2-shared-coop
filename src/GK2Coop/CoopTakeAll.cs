using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopTakeAll
    {
        internal const string Message = "GK2Coop.TakeAll.v1";
        private static AccessTools.FieldRef<WGOInteractionHandlerBase, Wgo> assignedWgo;
        private static ManualLogSource log;

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                assignedWgo = AccessTools.FieldRefAccess<WGOInteractionHandlerBase, Wgo>("assignedWgo");
                harmony.Patch(AccessTools.Method(typeof(TakeAllInteractionHandler), nameof(TakeAllInteractionHandler.Interact)),
                    prefix: new HarmonyMethod(typeof(CoopTakeAll), nameof(Request)),
                    postfix: new HarmonyMethod(typeof(CoopTakeAll), nameof(ShareLocalTake)));
            }
            catch (System.Exception ex)
            {
                assignedWgo = null;
                log.LogWarning("Shared take-all pickups unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool Live(NetworkManager net) =>
            assignedWgo != null && CoopContainerSync.Enabled && net?.IsListening == true && net.IsConnectedClient;

        private static bool Request(TakeAllInteractionHandler __instance, ref bool __result)
        {
            var net = NetworkManager.Singleton;
            if (!Live(net) || net.IsHost) return true;
            var station = assignedWgo(__instance)?.Data;
            __result = station?.IsInteractable == true && !station.IsHidden;
            if (__result) Send(net, NetworkManager.ServerClientId, station.UniqueId.Id);
            return false;
        }

        private static void ShareLocalTake(TakeAllInteractionHandler __instance, bool __result, bool __runOriginal)
        {
            var net = NetworkManager.Singleton;
            if (!__runOriginal || !__result || !Live(net) || !net.IsHost) return;
            var station = assignedWgo(__instance)?.Data;
            if (station?.IsInteractable == false) Share(net, station);
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (!Live(net) || (net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId))
                return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes id);
                var station = CoopContainerSync.WorldObject(id.ToString()) as WgoData;
                if (station?.Definition.interactionType != WGODef.InteractionType.TakeAll) return;
                if (!net.IsHost)
                {
                    station.IsInteractable = false;
                    return;
                }
                if (!station.IsInteractable || station.IsHidden || !CoopCraftSync.CanReach(sender, station) ||
                    !(CoopDropSync.ResolvePlayerDataFor(sender) is PlayerData player))
                    return;

                GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.Interaction, station.id);
                foreach (Item item in station.Inventory.Data.Inventory)
                    MainGame.Instance.dropSystem.DropItem(item, station.WorldId, player.position.Value);
                station.Inventory.Clear();
                station.IsInteractable = false;
                Share(net, station);
            }
            catch (System.Exception ex) { log.LogWarning("Shared take-all pickup: " + Plugin.Unwrap(ex).Message); }
        }

        private static void Share(NetworkManager net, WgoData station)
        {
            foreach (ulong peer in CoopSession.MemberIds)
                if (peer != net.LocalClientId) Send(net, peer, station.UniqueId.Id);
        }

        internal static void SendSnapshotTo(ulong peer)
        {
            var net = NetworkManager.Singleton;
            if (!Live(net) || !net.IsHost) return;
            foreach (var scene in MainGame.WorldData.gameSceneDataList)
                foreach (var station in scene.wgoDataList)
                    if (station.Definition.interactionType == WGODef.InteractionType.TakeAll && !station.IsInteractable)
                        Send(net, peer, station.UniqueId.Id);
        }

        private static void Send(NetworkManager net, ulong peer, string id)
        {
            using (var writer = new FastBufferWriter(72, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(id));
                net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableSequenced);
            }
        }
    }
}

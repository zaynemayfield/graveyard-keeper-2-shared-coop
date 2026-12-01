using System;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>Play the host donkey's departure independently of the guest's dialogue replay.</summary>
    internal static class CoopDonkeyDeparture
    {
        internal const string Message = "GK2Coop.DonkeyDeparture.v1";
        internal const string LeaveEvent = "move_from_morgue";
        private const string Donkey = "npc_donkey";
        private const string DisableEvent = "Disable";
        private static ManualLogSource log;
        private static bool installed;
        private static string world, pendingEvent;
        private static float expires;

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                var fire = AccessTools.Method(typeof(CustomFlowScript), nameof(CustomFlowScript.FireEvent));
                harmony.Patch(fire, postfix: new HarmonyMethod(typeof(CoopDonkeyDeparture), nameof(Fired)));
                installed = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Donkey departure sync unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static bool OwnsDeparture => installed &&
            NetworkManager.Singleton?.IsListening == true;

        internal static void Reset()
        {
            world = pendingEvent = null;
            expires = 0f;
        }

        private static void Fired(CustomFlowScript __instance, string eventName)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (!installed || net?.IsHost != true || net.CustomMessagingManager == null ||
                (eventName != LeaveEvent && eventName != DisableEvent) ||
                !(__instance is WgoDataScript script) || script.wgoData?.id != Donkey) return;
            try
            {
                using (var writer = new FastBufferWriter(80, Allocator.Temp))
                {
                    writer.WriteValueSafe(new FixedString64Bytes(script.wgoData.WorldId));
                    writer.WriteValueSafe(eventName == DisableEvent);
                    foreach (ulong peer in CoopSession.MemberIds)
                        if (peer != net.LocalClientId && (eventName == DisableEvent || peer != CoopSceneShare.ReplayOwner))
                            net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Donkey departure sync: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (net == null || net.IsHost || !CoopSession.Welcomed || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes targetWorld);
                reader.ReadValueSafe(out bool finished);
                if (targetWorld.Length == 0) return;
                world = targetWorld.ToString();
                pendingEvent = finished ? DisableEvent : LeaveEvent;
                expires = Time.unscaledTime + 20f;
                Tick();
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed)
                    log.LogWarning("Donkey departure could not read the host event: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void Tick()
        {
            if (pendingEvent == null) return;
            if (Time.unscaledTime > expires)
            {
                Reset();
                return;
            }
            if (MainGame.Instance?.gameState != MainGame.GameState.InGame || MainGame.WorldData == null) return;
            try
            {
                var donkey = MainGame.WorldData.GetWgoDataByCustomTag(Donkey);
                if (donkey?.id != Donkey || donkey.WorldId != world) return;
                string action = pendingEvent;
                Reset();
                // The host's drop was already replicated. Only run the movement/disable event.
                donkey.FireEvent(action);
            }
            catch (Exception ex)
            {
                log.LogWarning("Donkey departure could not play: " + Plugin.Unwrap(ex).Message);
            }
        }
    }
}

using System;
using System.Linq;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>The host owns the party rules, including for late joiners.</summary>
    internal static class CoopPartyRules
    {
        internal const string RulesMessage = "GK2Coop.PartyRules.v2";
        internal const string NoticeMessage = "GK2Coop.PartyNotice.v1";
        internal const int PlayerLimit = 8;
        internal static ConfigEntry<bool> LeaderOnlySetting;
        internal static ConfigEntry<int> PlayersSetting;
        private static bool remoteLeaderOnly;
        private static ulong remoteLeader;
        private static ulong? assignedLeader;
        private static ulong announcedLeader;
        private static bool received;
        private static ManualLogSource log;
        private static float nextBroadcast;
        private static float nextNotice;

        internal static int MaxPlayers => Mathf.Clamp(PlayersSetting?.Value ?? PlayerLimit, 2, PlayerLimit);
        internal static bool DefaultLeaderOnly => LeaderOnlySetting?.Value ?? true;
        internal static bool LeaderOnly => IsJoiner ? !received || remoteLeaderOnly :
            CoopWorldSettings.Rule(CoopWorldSettings.Option.LeaderOnly, DefaultLeaderOnly);
        internal static bool IsJoiner => NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && !NetworkManager.Singleton.IsHost;
        internal static ulong StoryLeader
        {
            get
            {
                var net = NetworkManager.Singleton;
                if (IsJoiner) return remoteLeader;
                if (net?.IsHost != true || !CoopDedicatedHost.Enabled) return NetworkManager.ServerClientId;
                if (assignedLeader.HasValue && CoopSession.IsKnownGuest(assignedLeader.Value) &&
                    net.ConnectedClientsIds.Contains(assignedLeader.Value)) return assignedLeader.Value;
                return CoopSession.PlayingIds.Where(net.ConnectedClientsIds.Contains).DefaultIfEmpty(NetworkManager.ServerClientId).Min();
            }
        }
        internal static bool CanLeadStory(ulong player) =>
            !LeaderOnly || player == NetworkManager.ServerClientId || player == StoryLeader;
        internal static bool RestrictsGuestStory => IsJoiner && !CanLeadStory(NetworkManager.Singleton.LocalClientId);

        internal static bool AssignStoryLeader(ulong player)
        {
            var net = NetworkManager.Singleton;
            if (net?.IsHost != true || !CoopDedicatedHost.Enabled || !LeaderOnly ||
                !CoopSession.IsKnownGuest(player) || !net.ConnectedClientsIds.Contains(player) ||
                CoopSceneShare.ServerStoryActive || CoopPartyCombat.Participating || CoopQuestRecovery.Pending) return false;
            assignedLeader = player;
            BroadcastRules();
            return true;
        }

        internal static void Init(ManualLogSource source, Harmony harmony)
        {
            log = source;
            LeaderOnlySetting.SettingChanged += (_, __) => BroadcastRules();
            // Script interactions include story NPCs, quest objects and the sermon. Ordinary
            // crafting, gathering and storage have separate handlers and remain available.
            harmony.Patch(AccessTools.Method(typeof(ScriptInteractionHandler), "Interact"),
                prefix: new HarmonyMethod(typeof(CoopPartyRules), nameof(StoryInteractionPrefix)));
            harmony.Patch(AccessTools.Method(typeof(WgoDataScriptsManager), nameof(WgoDataScriptsManager.FireEvent)),
                prefix: new HarmonyMethod(typeof(CoopPartyRules), nameof(StoryObjectEventPrefix)) { priority = Priority.First });
            harmony.Patch(AccessTools.Method(typeof(TechDef), "Unlock"),
                prefix: new HarmonyMethod(typeof(CoopPartyRules), nameof(TechUnlockPrefix)));
        }

        private static bool TechUnlockPrefix()
        {
            return !RestrictsGuestStory || !CoopSession.Welcomed || CoopKnowledgeSync.ApplyingRemote || CoopQuestSync.ApplyingRemote;
        }

        private static bool StoryInteractionPrefix(WGOInteractionHandlerBase __instance, ref bool __result)
        {
            if (!RestrictsGuestStory) return true;
            var wgo = AccessTools.Field(typeof(WGOInteractionHandlerBase), "assignedWgo").GetValue(__instance) as Wgo;
            if (IsEverydayScript(wgo?.Data?.Definition?.attachedScript)) return true;
            AnnounceLeaderOnly();
            __result = true;
            return false;
        }

        private static bool StoryObjectEventPrefix(WgoData wgoData, string eventName)
        {
            if (!RestrictsGuestStory || !CoopSession.Welcomed || eventName != "interaction" ||
                IsEverydayScript(wgoData?.Definition?.attachedScript)) return true;
            AnnounceLeaderOnly();
            return false;
        }

        internal static bool IsEverydayScript(string script)
        {
            // Beds and other everyday scripted utilities do not advance the story.
            return !string.IsNullOrEmpty(script) &&
                (script.IndexOf("sleep", StringComparison.OrdinalIgnoreCase) >= 0 ||
                script.IndexOf("bed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                script == "rest_bench" || script.StartsWith("tp_", StringComparison.Ordinal) ||
                script.StartsWith("teleport_milestone", StringComparison.Ordinal));
        }

        internal static void AnnounceLeaderOnly()
        {
            if (Time.unscaledTime >= nextNotice)
            {
                nextNotice = Time.unscaledTime + 3f;
                CoopStatus.Announce(L.T("Only the leader can advance the story."), false, 5f);
            }
        }

        internal static void Tick()
        {
            var net = NetworkManager.Singleton;
            if (net == null || !net.IsListening) { Reset(); return; }
            if (net.IsHost && (Time.unscaledTime >= nextBroadcast || LeaderOnly && announcedLeader != StoryLeader))
            {
                BroadcastRules();
            }
        }

        internal static void BroadcastRules()
        {
            var net = NetworkManager.Singleton;
            if (net?.IsListening != true || !net.IsHost) return;
            nextBroadcast = Time.unscaledTime + 2f;
            announcedLeader = StoryLeader;
            foreach (ulong id in net.ConnectedClientsIds) if (id != net.LocalClientId && CoopSession.IsKnownGuest(id)) SendTo(id);
        }

        internal static void Reset()
        {
            received = remoteLeaderOnly = false;
            assignedLeader = null;
            remoteLeader = announcedLeader = NetworkManager.ServerClientId;
            nextBroadcast = nextNotice = 0f;
        }

        internal static void SendTo(ulong id)
        {
            var net = NetworkManager.Singleton;
            if (net == null || !net.IsHost) return;
            using (var writer = new FastBufferWriter(16, Allocator.Temp))
            {
                writer.WriteValueSafe(LeaderOnly);
                writer.WriteValueSafe(StoryLeader);
                net.CustomMessagingManager.SendNamedMessage(RulesMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net == null || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out bool leaderOnly);
                reader.ReadValueSafe(out ulong leader);
                remoteLeaderOnly = leaderOnly;
                remoteLeader = leader;
                received = true;
            }
            catch (Exception ex) { log.LogWarning("Party rules: " + ex.Message); }
        }

        internal static void AnnounceSleep(ulong sleeper)
        {
            var net = NetworkManager.Singleton;
            if (net == null || !net.IsHost) return;
            string name = CoopSession.NameFor(sleeper);
            CoopStatus.Announce(L.F("{0} wants to sleep.", name), false, 8f);
            using (var writer = new FastBufferWriter(128, Allocator.Temp))
            {
                writer.WriteValueSafe(new FixedString64Bytes(name));
                foreach (ulong id in net.ConnectedClientsIds)
                    if (id != net.LocalClientId) net.CustomMessagingManager.SendNamedMessage(NoticeMessage, id, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void ReceiveNotice(ulong sender, FastBufferReader reader)
        {
            var net = NetworkManager.Singleton;
            if (net == null || net.IsHost || sender != NetworkManager.ServerClientId) return;
            try { reader.ReadValueSafe(out FixedString64Bytes name); CoopStatus.Announce(L.F("{0} wants to sleep.", name.ToString()), false, 8f); }
            catch (Exception ex) { log.LogWarning("Party notice: " + ex.Message); }
        }
    }
}

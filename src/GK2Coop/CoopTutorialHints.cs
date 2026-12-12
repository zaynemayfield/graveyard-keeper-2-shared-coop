using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>Mirror one-time tutorial interaction prompts from the host's world.</summary>
    internal static class CoopTutorialHints
    {
        internal const string Message = "GK2Coop.TutorialHints.v1";
        private const string PrisonExitQuest = "1_intro_prison_leave";
        private static readonly (string Tag, string Event, string CompletionQuest)[] Prompts =
        {
            ("tp_RT_prison_exit", "work", null),
            ("intro_prison_table", "work", null),
            ("intro_prison_secret_wall", "work", null),
            ("intro_scout_axe", "take_axe", "2_intro_scout_axe")
        };
        private static readonly int AllHints = (1 << Prompts.Length) - 1;
        private static ManualLogSource log;
        private static MethodInfo notifyChanged;
        private static byte known, active;
        internal static bool MarkerFilterInstalled { get; private set; }

        internal static void Init(ManualLogSource source)
        {
            log = source;
            notifyChanged = AccessTools.Method(typeof(WgoData), "NotifyInteractionEventChanged");
            if (notifyChanged == null) log.LogWarning("Tutorial hints: could not find the game's prompt refresh method.");
        }

        internal static void Install(Harmony harmony)
        {
            try
            {
                harmony.Patch(AccessTools.Method(typeof(HUD), "HasWorkInteractionEvent", new[] { typeof(WgoData) }),
                    postfix: new HarmonyMethod(typeof(CoopTutorialHints), nameof(FilterMarkers)));
                MarkerFilterInstalled = notifyChanged != null;
            }
            catch (Exception ex)
            {
                log.LogWarning("Finished prison markers could not be hidden: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void FilterMarkers(WgoData __0, ref bool __result)
        {
            if (__result && __0.PeekFirstAddedEvent() is InteractionEvent hint &&
                (IsFinishedPrisonMarker(__0, hint) || CoopStoryMarkers.Hide(__0, hint)))
                __result = false;
        }

        internal static bool IsFinishedPrisonMarker(WgoData data, InteractionEvent hint)
        {
            if (!hint.isFake) return false;
            foreach (var prompt in Prompts)
            {
                if (prompt.CompletionQuest != null || data.CustomTag != prompt.Tag || hint.str != prompt.Event) continue;
                // The HUD can project an old indoor inspection cue onto the outdoor door.
                // Exclude it from the HUD once the prison exit is complete.
                return MainGame.Instance?.GameSave?.questSystemData?.IsQuestInStatus(PrisonExitQuest, QuestStatus.Completed) == true;
            }
            return false;
        }

        internal static void Refresh(WgoData data) => notifyChanged?.Invoke(data, null);

        internal static void Reset()
        {
            known = active = 0;
        }

        internal static void Tick()
        {
            NetworkManager net = NetworkManager.Singleton;
            if (notifyChanged == null || net?.IsListening != true ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame || MainGame.WorldData == null) return;
            try
            {
                if (net.IsHost)
                {
                    if (net.ConnectedClientsIds.Count <= 1) return;
                    ReadHost(out byte currentKnown, out byte currentActive);
                    if (currentKnown == known && currentActive == active) return;
                    foreach (ulong peer in net.ConnectedClientsIds)
                    {
                        if (peer != net.LocalClientId && CoopSession.KnowsName(peer))
                            Send(net, peer, currentKnown, currentActive);
                    }
                    known = currentKnown;
                    active = currentActive;
                }
                else if (CoopSession.Welcomed && known != 0)
                {
                    Apply();
                }
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed) log.LogWarning("Tutorial hints: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void SendToNewPeer(ulong peer)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (notifyChanged == null || net?.IsHost != true || MainGame.Instance?.GameSave == null) return;
            try
            {
                ReadHost(out byte currentKnown, out byte currentActive);
                if (currentKnown != 0) Send(net, peer, currentKnown, currentActive);
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed) log.LogWarning("Tutorial hints: could not prime a guest: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static WgoData Find(int index) => MainGame.WorldData?.GetWgoDataByCustomTag(Prompts[index].Tag);
        private static bool Matches(InteractionEvent entry, (string Tag, string Event, string CompletionQuest) prompt) =>
            entry != null && entry.isFake == (prompt.CompletionQuest == null) && entry.str == prompt.Event;

        private static void ReadHost(out byte found, out byte shown)
        {
            found = shown = 0;
            for (int i = 0; i < Prompts.Length; i++)
            {
                byte bit = (byte)(1 << i);
                var prompt = Prompts[i];
                if (prompt.CompletionQuest != null)
                {
                    // Taking the axe removes the host's pickup object. The completed quest
                    // still tells returning guests to clear the prompt on their local copy.
                    if (MainGame.Instance.GameSave.questSystemData.IsQuestInStatus(prompt.CompletionQuest, QuestStatus.Completed))
                        found |= bit;
                    continue;
                }
                WgoData data = Find(i);
                if (data?.Events == null) continue;
                found |= bit;
                if (data.Events.Exists(entry => Matches(entry, prompt))) shown |= bit;
            }
        }

        private static void Send(NetworkManager net, ulong peer, byte found, byte shown)
        {
            using (var writer = new FastBufferWriter(8, Allocator.Temp))
            {
                writer.WriteValueSafe(found);
                writer.WriteValueSafe(shown);
                net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            NetworkManager net = NetworkManager.Singleton;
            if (net?.IsHost != false || !CoopSession.Welcomed || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte found);
                reader.ReadValueSafe(out byte shown);
                if ((found & ~AllHints) != 0 || (shown & ~found) != 0) return;
                known = found;
                active = shown;
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed) log.LogWarning("Tutorial hints: invalid state: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void Apply()
        {
            for (int i = 0; i < Prompts.Length; i++)
            {
                int bit = 1 << i;
                if ((known & bit) == 0) continue;
                WgoData data = Find(i);
                if (data?.Events == null) continue;
                var prompt = Prompts[i];
                if ((active & bit) != 0)
                {
                    // The scout scene supplies the real pickup action. Only recreate cosmetic cues.
                    if (prompt.CompletionQuest == null && !data.Events.Exists(entry => Matches(entry, prompt)))
                        data.AddInteractionEvent(prompt.Event, isFake: true);
                }
                else if (data.Events.RemoveAll(entry => Matches(entry, prompt)) > 0)
                {
                    // A native interaction pops this cue and redraws the icon. Applying the
                    // result here must not fire a second interaction or run the story again.
                    Refresh(data);
                }
            }
        }
    }
}

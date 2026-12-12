using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopStoryMarkers
    {
        internal const string Message = "GK2Coop.StoryMarkerCheck.v1";

        private sealed class Rule
        {
            internal readonly HashSet<string> Quests = new HashSet<string>(StringComparer.Ordinal);
            internal readonly HashSet<string> RetirementQuests = new HashSet<string>(StringComparer.Ordinal);
        }

        // The tutorial skip already identifies these one-time inspection cues. Their
        // own checkpoints tell us when the cue can be retired in a normal playthrough.
        private static readonly (string Tag, string Quest)[] ScriptedTutorialMarkers =
        {
            ("intro_prison_blockage", "1_intro_prison_leave"),
            ("mushroom_brown_quest", "1_intro_prison_leave"),
            ("intro_scout_chees", "2_intro_scout_chees"),
            ("intro_scout_toilet", "2_intro_scout_toilet")
        };

        private static readonly Regex MarkerEffect = new Regex(
            @"^\s*(?<op>Add|Remove)InteractionEvent\(\s*""(?<target>[^""]+)""\s*,\s*""(?<cue>[^""]+)""\s*(?:,\s*(?:true|false)\s*)?\)\s*$");
        private static readonly Dictionary<SGuid, WgoData> hidden = new Dictionary<SGuid, WgoData>();
        private static Dictionary<(string Target, string Cue), Rule> rules;
        private static bool requested;
        internal static (int Hidden, int Kept)? LastCheck { get; private set; }
        internal static bool Available => CoopQuestSync.Enabled && CoopTutorialHints.MarkerFilterInstalled;
        internal static string CheckReport => LastCheck is { } report
            ? L.F("In your world copy · Hidden {0} · Kept {1}", report.Hidden, report.Kept)
            : null;
        internal static void ClearReport() => LastCheck = null;

        internal static void Reset()
        {
            requested = false;
            rules = null;
            hidden.Clear();
            LastCheck = null;
        }

        internal static bool CheckOnServer(NetworkManager net)
        {
            if (net?.IsHost != true || !Available || !TryCheck()) return false;
            foreach (ulong peer in net.ConnectedClientsIds)
                if (peer != net.LocalClientId && CoopSession.KnowsName(peer))
                    Send(net, peer);
            return true;
        }

        internal static void SendToNewPeer(NetworkManager net, ulong peer)
        {
            if (rules != null) Send(net, peer);
        }

        private static void Send(NetworkManager net, ulong peer)
        {
            using (var writer = new FastBufferWriter(1, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)1);
                net.CustomMessagingManager.SendNamedMessage(Message, peer, writer, NetworkDelivery.ReliableSequenced);
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (NetworkManager.Singleton?.IsHost != false || !CoopSession.Welcomed ||
                sender != NetworkManager.ServerClientId || !Available)
                return;
            try
            {
                reader.ReadValueSafe(out byte check);
                if (check == 1) requested = true;
            }
            catch (Exception ex)
            {
                if (CoopDiagnostics.Detailed) Plugin.Instance.LogSource.LogWarning("Story marker message: " + Plugin.Unwrap(ex).Message);
            }
        }

        internal static void Tick()
        {
            if (requested && TryCheck()) requested = false;
            if (hidden.Count == 0 || MainGame.WorldData == null) return;

            // The HUD stops tracking a hidden marker. If a reset or a later shared quest
            // needs the same prompt again, ask the HUD to track it when it becomes eligible.
            foreach (var entry in hidden.ToArray())
            {
                WgoData data = entry.Value;
                bool exists = MainGame.WorldData.GetWgoData(entry.Key) == data;
                if (exists && ShouldHide(data, data.PeekFirstAddedEvent())) continue;
                hidden.Remove(entry.Key);
                if (exists && data.PeekFirstAddedEvent()?.type == InteractionEvent.Type.Work)
                    CoopTutorialHints.Refresh(data);
            }
        }

        private static bool TryCheck()
        {
            if (MainGame.Instance?.gameState != MainGame.GameState.InGame || MainGame.WorldData == null ||
                MainGame.Instance.GameSave?.questSystemData == null || GameBalance.Me?.questDefs == null) return false;
            try
            {
                if (rules == null) rules = BuildRules();
                int cleared = 0, kept = 0;
                foreach (var scene in MainGame.WorldData.gameSceneDataList)
                foreach (WgoData data in scene.wgoDataList)
                {
                    var hint = data?.PeekFirstAddedEvent();
                    if (hint?.type != InteractionEvent.Type.Work) continue;
                    if (CoopTutorialHints.IsFinishedPrisonMarker(data, hint) || Hide(data, hint)) cleared++;
                    else kept++;
                }
                LastCheck = (cleared, kept);
                return true;
            }
            catch (Exception ex)
            {
                Plugin.Instance.LogSource.LogWarning("Could not check story markers: " + Plugin.Unwrap(ex).Message);
                requested = false;
                return false;
            }
        }

        internal static bool Hide(WgoData data, InteractionEvent hint)
        {
            if (!ShouldHide(data, hint)) return false;
            hidden[data.UniqueId] = data;
            return true;
        }

        private static bool ShouldHide(WgoData data, InteractionEvent hint)
        {
            if (rules == null || hint?.type != InteractionEvent.Type.Work || hint.str == null) return false;
            rules.TryGetValue((data.CustomTag, hint.str), out Rule tagged);
            rules.TryGetValue((data.id, hint.str), out Rule byType);
            if (tagged == null && byType == null && (!hint.isFake || hint.str != "work")) return false;

            // A type or tag used by multiple world objects cannot identify which marker was consumed.
            var world = MainGame.WorldData;
            var quests = MainGame.Instance?.GameSave?.questSystemData;
            if (quests == null || NeedsMarker(tagged, quests) || NeedsMarker(byType, quests)) return false;
            bool uniqueTag = world?.GetWgoDataListByCustomTag(data.CustomTag)?.Count == 1;
            if (uniqueTag && (Retired(tagged, quests) || hint.isFake && hint.str == "work" &&
                ScriptedTutorialMarkers.Any(marker => data.CustomTag == marker.Tag && quests.IsQuestInStatus(marker.Quest, QuestStatus.Completed))))
                return true;
            return Retired(byType, quests) && world?.GetWgoDataList(data.id)?.Count == 1;
        }

        private static bool Retired(Rule rule, QuestSystemData quests)
        {
            return rule != null && rule.RetirementQuests.Any(quest => quests.IsQuestInStatus(quest, QuestStatus.Completed));
        }

        private static bool NeedsMarker(Rule rule, QuestSystemData quests)
        {
            var cache = quests.questCollection?.questsCache;
            return rule != null && rule.Quests.Any(id => cache?.TryGetValue(id, out var quest) == true && CoopQuestRecovery.IsActive(quest));
        }

        private static Dictionary<(string Target, string Cue), Rule> BuildRules()
        {
            var result = new Dictionary<(string, string), Rule>();
            void Add(string target, string cue, string quest, bool removes)
            {
                if (cue != "work" && !cue.EndsWith("_work", StringComparison.Ordinal)) return;
                if (!result.TryGetValue((target, cue), out Rule rule))
                    result[(target, cue)] = rule = new Rule();
                rule.Quests.Add(quest);
                if (removes) rule.RetirementQuests.Add(quest);
            }

            foreach (var quest in GameBalance.Me.questDefs)
            {
                if (quest == null) continue;
                foreach (var check in new QuestCheck[] { quest.startCheck, quest.finishCheck })
                {
                    if (check?.hasTrigger != true || string.IsNullOrEmpty(check.triggerId)) continue;
                    string field = check.triggerId;
                    if (check.triggerType == GlobalEventsSystem.Event.Type.Interaction)
                        Add(field, "work", quest.id, false);
                    else if (check.triggerType == GlobalEventsSystem.Event.Type.CustomInteraction)
                    {
                        int separator = field.IndexOf(':');
                        if (separator > 0 && separator < field.Length - 1)
                            Add(field.Substring(0, separator), field.Substring(separator + 1), quest.id, false);
                    }
                }
                foreach (var stage in new[] { (quest.execExpressionsStart, false), (quest.execExpressionsFinish, true) })
                {
                    if (stage.Item1 == null) continue;
                    foreach (var effect in stage.Item1)
                    {
                        var match = MarkerEffect.Match(effect?.GetRawExpressionString() ?? "");
                        if (match.Success)
                            Add(match.Groups["target"].Value, match.Groups["cue"].Value, quest.id,
                                stage.Item2 && match.Groups["op"].Value == "Remove");
                    }
                }
            }
            return result;
        }
    }
}

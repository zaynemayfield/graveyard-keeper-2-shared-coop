using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    /// <summary>
    /// Phase 3b: share quest progress between players.
    ///
    /// Until now each peer ran its own copy of every quest, which is why a shared world was
    /// unplayable: once an object was harvested it was gone for both, but only the player who
    /// harvested it advanced. With progress shared, one player doing the work advances the story
    /// for both, and world objects no longer need to yield twice.
    ///
    /// Quest transitions are mirrored rather than requested, matching how world deaths already
    /// work. Each transition is applied through the game's own <c>QuestSystemData</c> methods, so
    /// the quest's own guards still run: a quest already Completed or Cancelled is left alone, and
    /// an unknown id is reported rather than invented. That makes a duplicate or out-of-order
    /// message harmless on its own, with sequence numbers as a second line of defence.
    /// </summary>
    internal static class CoopQuestSync
    {
        internal const string QuestMessage = "GK2Coop.Quest.v2";
        private const string FinalSewerArenaQuest = "59_town_sewrena_AR10";
        private const string FinalSewerArenaFight = "fight_AR10_1";

        private const byte OpStart = 1;
        private const byte OpAwait = 2;
        private const byte OpComplete = 3;
        private const byte OpCancel = 4;
        private const byte OpLegacyComplete = 5;

        private static ManualLogSource log;
        private static int sent;
        private static int received;
        private static int applied;
        private static int rejected;
        private static int outgoingSequence;
        private static readonly Dictionary<int, int> lastSequencePerSender = new Dictionary<int, int>();
        private static readonly MethodInfo notifyInteraction = AccessTools.Method(typeof(WgoData), "NotifyInteractionEventChanged");
        private static QuestCollectionData checkedCompletedQuests;
        private static int detailedLogsLeft = 8;

        internal static bool Enabled { get; set; }

        /// <summary>True while mirroring a peer's transition, so it cannot echo back.</summary>
        private static bool applyingRemote;
        private static string completingLegacy;

        /// <summary>True while another player's quest transition is being applied here.</summary>
        internal static bool ApplyingRemote => applyingRemote;
        private const int MaxJournal = 512;
        private static readonly List<QuestTransition> journal = new List<QuestTransition>();
        private static bool journalTruncated;

        internal static void Init(ManualLogSource source)
        {
            log = source;
        }

        internal static string Describe()
        {
            return "quest sync: sent=" + sent + ", received=" + received +
                   ", applied=" + applied + ", rejected=" + rejected;
        }

        internal static void Install(Harmony harmony)
        {
            if (!Enabled)
            {
                return;
            }
            Type questSystem = Plugin.FindGameType("QuestSystemData");
            if (questSystem == null)
            {
                log.LogWarning("QuestSystemData not found; quest progress will not be shared.");
                Enabled = false;
                return;
            }
            Hook(harmony, questSystem, "StartQuest");
            Hook(harmony, questSystem, "AwaitQuest");
            Hook(harmony, questSystem, "CompleteQuest");
            Hook(harmony, questSystem, "CancelQuest");
            Hook(harmony, questSystem, "OnStartFailed");
            try
            {
                harmony.Patch(AccessTools.Method(typeof(GlobalEventsSystem), nameof(GlobalEventsSystem.FireTrigger)),
                    prefix: new HarmonyMethod(typeof(CoopQuestRecovery), nameof(CoopQuestRecovery.Observe)),
                    postfix: new HarmonyMethod(typeof(CoopQuestSync), nameof(OnBattleResult)));
            }
            catch (Exception ex) { log.LogWarning("Final Sewer Arena victory hook unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool NeedsSewerArenaCompletion(QuestSystemData system) =>
            Enabled && NetworkManager.Singleton is { IsHost: true, IsListening: true } &&
            FindQuest(system, FinalSewerArenaQuest) is QuestData quest && quest.status == QuestStatus.InProgress &&
            quest.Definition?.finishCheck?.hasTrigger == false;

        private static void OnBattleResult(GlobalEventsSystem.Event.Type type, string id)
        {
            if (type == GlobalEventsSystem.Event.Type.FightLost && id == "fight_C1_1")
                CompleteLegacy(CoopLegacyQuests.PalaceDefeat);
            if (type != GlobalEventsSystem.Event.Type.FightWon || id != FinalSewerArenaFight) return;
            try
            {
                var system = MainGame.Instance?.GameSave?.questSystemData;
                // The base game's map and save cleanup associate this quest with AR10, but
                // its definition omits the FightWon condition used by the earlier rounds.
                if (NeedsSewerArenaCompletion(system)) system.CompleteQuest(FinalSewerArenaQuest);
            }
            catch (Exception ex) { log.LogWarning("Could not finish the final Sewer Arena quest: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void CompleteLegacy(string id)
        {
            if (!Enabled || applyingRemote || completingLegacy != null ||
                NetworkManager.Singleton is not { IsHost: true, IsListening: true }) return;
            var system = MainGame.Instance?.GameSave?.questSystemData;
            var quest = FindQuest(system, id);
            if (quest == null || quest.status == QuestStatus.Completed) return;
            completingLegacy = id;
            try { CoopLegacyQuests.Apply(system, quest, grantReward: true); }
            catch (Exception ex) { log.LogWarning("Could not fix legacy quest " + id + ": " + Plugin.Unwrap(ex).Message); }
            finally { completingLegacy = null; }
            if (quest.status == QuestStatus.Completed) Report(OpLegacyComplete, id);
        }

        private static void Hook(Harmony harmony, Type owner, string method)
        {
            try
            {
                MethodInfo original = AccessTools.Method(owner, method);
                if (original == null)
                {
                    log.LogWarning("Quest sync: " + method + " not found.");
                    return;
                }
                if (method == "OnStartFailed")
                    harmony.Patch(original, prefix: new HarmonyMethod(typeof(CoopQuestSync), nameof(ProgressionPrefix)));
                else
                    harmony.Patch(original,
                        prefix: new HarmonyMethod(typeof(CoopQuestSync), nameof(CaptureStatus)),
                        finalizer: new HarmonyMethod(typeof(CoopQuestSync), nameof(ReportCommittedTransition)));
                log.LogInfo("Quest sync: patched " + method + ".");
            }
            catch (Exception ex)
            {
                log.LogWarning("Quest sync: could not patch " + method + ": " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ capture

        private static bool ProgressionPrefix() => applyingRemote || !CoopPartyRules.RestrictsGuestStory;

        private static bool CaptureStatus(QuestSystemData __instance, MethodBase __originalMethod, string __0,
            out QuestStatus? __state)
        {
            __state = null;
            if (!ProgressionPrefix()) return false;
            if (!Enabled || __0 == completingLegacy || !(FindQuest(__instance, __0) is QuestData quest)) return true;
            if (applyingRemote)
            {
                // The source can report a follow-up before its parent's postfix runs.
                // Its mirrored parent must leave that already started follow-up alone.
                return __originalMethod.Name != "StartQuest" ||
                    (quest.status != QuestStatus.InProgress && !IsFinished(quest.status));
            }
            __state = quest.status;
            return true;
        }

        private static bool IsFinished(QuestStatus status) => status == QuestStatus.Completed || status == QuestStatus.Canceled;

        private static QuestData FindQuest(QuestSystemData system, string id) =>
            !string.IsNullOrEmpty(id) && system?.questCollection?.questsCache != null &&
            system.questCollection.questsCache.TryGetValue(id, out var quest) ? quest : null;

        private static void ReportCommittedTransition(QuestSystemData __instance, MethodBase __originalMethod,
            string __0, QuestStatus? __state)
        {
            if (!__state.HasValue || !(FindQuest(__instance, __0) is QuestData quest) || quest.status == __state.Value)
                return;

            // The game writes the journal before it runs effects and completion callbacks.
            // Report that committed change even if a callback throws. The finalizer leaves
            // the original exception intact. Delayed and rejected calls change no status.
            switch (__originalMethod.Name)
            {
                case "StartQuest" when quest.status == QuestStatus.InProgress: Report(OpStart, __0); break;
                case "AwaitQuest" when quest.status == QuestStatus.Awaiting: Report(OpAwait, __0); break;
                case "CompleteQuest" when quest.status == QuestStatus.Completed:
                    Report(OpComplete, __0);
                    CompleteInteractionAlternatives(__instance, quest);
                    break;
                case "CancelQuest" when quest.status == QuestStatus.Canceled: Report(OpCancel, __0); break;
            }
        }

        /// <summary>
        /// Quest transitions are ordered, so the journal keeps them in the order they happened
        /// and replays them the same way. Only the last transition per quest would be wrong:
        /// the game's own guards expect Start before Complete.
        /// </summary>
        /// <summary>
        /// At the end of a session, either side: the next host numbers from the start again, and this
        /// session's transitions belong to this world — replayed after the host loaded another save,
        /// they would have walked a joiner's quests in that world.
        /// </summary>
        internal static void ResetSession()
        {
            lastSequencePerSender.Clear();
            journal.Clear();
            journalTruncated = false;
            checkedCompletedQuests = null;
            CoopQuestRecovery.Reset();
        }

        internal static void Tick()
        {
            if (!Enabled || NetworkManager.Singleton?.IsListening != true || MainGame.Instance?.gameState != MainGame.GameState.InGame) return;
            var save = MainGame.Instance.GameSave;
            var collection = save?.questSystemData?.questCollection;
            if (collection?.questsCache == null) return;
            if (NetworkManager.Singleton.IsHost && MainGame.PlayerData != null)
            {
                try { CoopLegacyQuests.Reconcile(save); }
                catch (Exception ex) { if (CoopDiagnostics.Detailed) log.LogWarning("Legacy quests: " + Plugin.Unwrap(ex).Message); }
            }
            if (collection == checkedCompletedQuests) return;
            checkedCompletedQuests = collection;
            try
            {
                // A save from before the fix can already contain the native victory stage.
                if (NeedsSewerArenaCompletion(save.questSystemData) &&
                    save.worldData?.gameSceneDataList?.Any(scene => scene?.fightingLevels?.Any(level =>
                        level?.id == FinalSewerArenaFight && level.CurStageId == 5) == true) == true)
                    save.questSystemData.CompleteQuest(FinalSewerArenaQuest);
                foreach (var quest in collection.quests)
                {
                    if (quest?.status != QuestStatus.Completed) continue;
                    ReconcileCompletedQuest(collection, quest);
                    CompleteInteractionAlternatives(save.questSystemData, quest);
                }
            }
            catch (Exception ex) { log.LogWarning("Could not reconcile completed quests in the saved world: " + Plugin.Unwrap(ex).Message); }
        }

        private static void ReconcileCompletedQuest(QuestCollectionData collection, QuestData quest)
        {
            ClearFinishedInteraction(collection, quest);
            if (quest.id != "150_base_90not_god_give_eye") return;

            // The native gift sets this actor's state inside the dialogue graph. The
            // shared quest also needs to persist that result for peers who skip the scene.
            var world = MainGame.WorldData;
            var oldGod = world?.GetWgoDataByCustomTag("npc_red_eye") ?? world?.GetWgoDataList("npc_red_eye")?.FirstOrDefault();
            if (oldGod == null || oldGod.GetGameResInt("has_red_eye") == 1) return;
            oldGod.SetGameRes("has_red_eye", 1);
            GameScene.GetWgoViewGlobal(oldGod.UniqueId)?.UpdateViewAsset();
        }

        private static void ClearFinishedInteraction(QuestCollectionData collection, QuestData quest)
        {
            var finish = quest?.Definition?.finishCheck;
            if (notifyInteraction == null || quest?.status != QuestStatus.Completed ||
                finish?.triggerType != GlobalEventsSystem.Event.Type.CustomInteraction || string.IsNullOrEmpty(finish.triggerId)) return;
            int separator = finish.triggerId.IndexOf(':');
            if (separator <= 0 || separator == finish.triggerId.Length - 1) return;
            var world = MainGame.WorldData;
            if (world == null) return;
            string target = finish.triggerId.Substring(0, separator);
            if (collection.quests.Any(other => other?.status == QuestStatus.InProgress &&
                other.Definition?.finishCheck?.triggerType == finish.triggerType &&
                other.Definition.finishCheck.triggerId == finish.triggerId)) return;

            // The initiating player consumed this event before completing the quest. Applying
            // the quest on another PC must retire the prompt without firing the scene again.
            string cue = finish.triggerId.Substring(separator + 1);
            var tagged = world.GetWgoDataByCustomTag(target);
            var candidates = world.GetWgoDataList(target);
            if (candidates != null)
                foreach (var candidate in candidates)
                    ClearInteraction(candidate, cue);
            if (tagged != null && candidates?.Contains(tagged) != true) ClearInteraction(tagged, cue);
        }

        private static void ClearInteraction(WgoData candidate, string cue)
        {
            if (candidate?.Events?.RemoveAll(entry => entry != null && !entry.isFake && entry.str == cue) > 0)
                notifyInteraction.Invoke(candidate, null);
        }

        private static void CompleteInteractionAlternatives(QuestSystemData system, QuestData completed)
        {
            if (NetworkManager.Singleton is not { IsHost: true, IsListening: true } ||
                completed?.Definition?.execExpressionsFinish == null) return;
            try
            {
                var effects = completed.Definition.execExpressionsFinish;
                if (!effects.Any(effect => effect?.GetRawExpressionString().TrimStart()
                        .StartsWith("RemoveInteractionEvent(", StringComparison.Ordinal) == true)) return;
                // The game offers some scenes through a hidden interaction quest as well as
                // the primary objective. Only follow the removed cue when its sole effect
                // completes that same objective. Either order reaches the same final state.
                string complete = $"CompleteQuest(\"{completed.id}\")";
                foreach (QuestData alternative in system.questCollection.quests)
                {
                    var definition = alternative?.Definition;
                    var finish = definition?.finishCheck;
                    if (alternative?.status != QuestStatus.InProgress || !alternative.isHidden ||
                        finish?.triggerType != GlobalEventsSystem.Event.Type.CustomInteraction ||
                        !string.IsNullOrEmpty(finish.phrase) || definition.childDefinitionList.Count != 0 ||
                        definition.execExpressionsFinish.Count != 1 ||
                        definition.execExpressionsFinish[0]?.GetRawExpressionString().Trim() != complete) continue;
                    int separator = finish.triggerId?.IndexOf(':') ?? -1;
                    if (separator <= 0 || separator == finish.triggerId.Length - 1) continue;
                    string target = finish.triggerId.Substring(0, separator);
                    string cue = finish.triggerId.Substring(separator + 1);
                    string remove = $"RemoveInteractionEvent(\"{target}\", \"{cue}\")";
                    string compact = $"RemoveInteractionEvent(\"{target}\",\"{cue}\")";
                    if (effects.Any(effect =>
                    {
                        string expression = effect?.GetRawExpressionString().Trim();
                        return expression == remove || expression == compact;
                    }))
                        system.CompleteQuest(alternative.id);
                }
            }
            catch (Exception ex) { log.LogWarning("Could not close alternate interaction quests for " + completed.id + ": " + Plugin.Unwrap(ex).Message); }
        }

        private static void RecordTransition(byte op, string questId)
        {
            journal.Add(new QuestTransition(op, questId));
            if (journal.Count > MaxJournal)
            {
                journal.RemoveAt(0);
                journalTruncated = true;
            }
        }

        internal static int SendSnapshotTo(ulong clientId)
        {
            NetworkManager netcode = NetworkManager.Singleton;
            if (!Enabled || netcode == null || !netcode.IsListening || !netcode.IsHost)
            {
                return 0;
            }
            if (journalTruncated)
            {
                log.LogWarning("Quest journal was truncated at " + MaxJournal +
                               " entries; a joining client may miss early transitions.");
            }
            int count = 0;
            foreach (QuestTransition transition in journal)
            {
                using (var writer = new FastBufferWriter(256, Allocator.Temp))
                {
                    writer.WriteValueSafe((int)netcode.LocalClientId);
                    writer.WriteValueSafe(++outgoingSequence);
                    writer.WriteValueSafe(transition.Op);
                    writer.WriteValueSafe(new FixedString128Bytes(transition.QuestId));
                    netcode.CustomMessagingManager.SendNamedMessage(
                        QuestMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                }
                sent++;
                count++;
            }
            return count;
        }

        private struct QuestTransition
        {
            internal readonly byte Op;
            internal readonly string QuestId;

            internal QuestTransition(byte op, string questId)
            {
                Op = op;
                QuestId = questId;
            }
        }

        private static void Report(byte op, string questId)
        {
            if (!Enabled || applyingRemote || CoopPartyRules.RestrictsGuestStory)
            {
                return;
            }
            try
            {
                // Journalled before the session check, so quest progress made before anyone
                // connected still reaches a client that joins later.
                if (string.IsNullOrEmpty(questId))
                {
                    return;
                }
                RecordTransition(op, questId);

                NetworkManager netcode = NetworkManager.Singleton;
                if (netcode == null || !netcode.IsListening || !netcode.IsConnectedClient)
                {
                    return;
                }

                using (var writer = new FastBufferWriter(256, Allocator.Temp))
                {
                    writer.WriteValueSafe((int)netcode.LocalClientId);
                    writer.WriteValueSafe(++outgoingSequence);
                    writer.WriteValueSafe(op);
                    writer.WriteValueSafe(new FixedString128Bytes(questId));
                    if (netcode.IsHost)
                    {
                        foreach (ulong clientId in netcode.ConnectedClientsIds)
                        {
                            if (clientId != netcode.LocalClientId)
                            {
                                netcode.CustomMessagingManager.SendNamedMessage(
                                    QuestMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                            }
                        }
                    }
                    else
                    {
                        netcode.CustomMessagingManager.SendNamedMessage(
                            QuestMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                    }
                }
                sent++;
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not report a quest transition: " + ex.Message);
            }
        }

        // ------------------------------------------------------------------ apply

        internal static void Receive(ulong senderClientId, FastBufferReader reader)
        {
            received++;
            try
            {
                var authority = NetworkManager.Singleton;
                if (authority == null || (authority.IsHost ? !CoopPartyRules.CanLeadStory(senderClientId) : senderClientId != NetworkManager.ServerClientId)) return;
                int actorClientId;
                int sequence;
                byte op;
                FixedString128Bytes questId;
                reader.ReadValueSafe(out actorClientId);
                reader.ReadValueSafe(out sequence);
                reader.ReadValueSafe(out op);
                reader.ReadValueSafe(out questId);
                if (op == OpLegacyComplete && authority.IsHost) return;
                if (op == OpComplete && authority.IsHost && !CoopQuestCosts.CanReceiveCompletion(senderClientId, questId.ToString())) return;

                int lastSequence;
                if (lastSequencePerSender.TryGetValue(actorClientId, out lastSequence) && sequence <= lastSequence)
                {
                    return;
                }
                lastSequencePerSender[actorClientId] = sequence;

                if (!Apply(op, questId.ToString())) return;

                // Forwarded to the other clients: a client sends only to the server, so the third
                // player would otherwise keep a quest log that quietly diverges.
                NetworkManager netcode = NetworkManager.Singleton;
                if (netcode != null && netcode.IsHost)
                {
                    using (var writer = new FastBufferWriter(256, Allocator.Temp))
                    {
                        writer.WriteValueSafe(actorClientId);
                        writer.WriteValueSafe(++outgoingSequence);
                        writer.WriteValueSafe(op);
                        writer.WriteValueSafe(questId);
                        foreach (ulong clientId in netcode.ConnectedClientsIds)
                        {
                            if (clientId != netcode.LocalClientId && clientId != senderClientId)
                            {
                                netcode.CustomMessagingManager.SendNamedMessage(
                                    QuestMessage, clientId, writer, NetworkDelivery.ReliableFragmentedSequenced);
                            }
                        }
                    }
                    sent++;
                    if (op == OpComplete)
                    {
                        var system = MainGame.Instance?.GameSave?.questSystemData;
                        CompleteInteractionAlternatives(system, FindQuest(system, questId.ToString()));
                    }
                }
            }
            catch (Exception ex)
            {
                log.LogWarning("Could not read a replicated quest transition: " + ex.Message);
            }
        }

        private static bool Apply(byte op, string questId)
        {
            var questSystem = MainGame.Instance?.GameSave?.questSystemData;
            var quest = FindQuest(questSystem, questId);
            if (quest == null)
            {
                rejected++;
                return false;
            }

            QuestStatus expected;
            switch (op)
            {
                case OpStart: expected = QuestStatus.InProgress; break;
                case OpAwait: expected = QuestStatus.Awaiting; break;
                case OpComplete: expected = QuestStatus.Completed; break;
                case OpLegacyComplete: expected = QuestStatus.Completed; break;
                case OpCancel: expected = QuestStatus.Canceled; break;
                default: return false;
            }

            // A parent quest can start or complete another quest on this copy too.
            // Ignore the duplicate event and stale events targeting a closed quest.
            if (quest.status == expected || (op != OpLegacyComplete && IsFinished(quest.status)))
                return false;

            applyingRemote = true;
            try
            {
                try
                {
                    switch (op)
                    {
                        case OpStart: questSystem.StartQuest(questId); break;
                        case OpAwait: questSystem.AwaitQuest(questId); break;
                        case OpComplete: questSystem.CompleteQuest(questId); break;
                        case OpLegacyComplete: CoopLegacyQuests.Apply(questSystem, quest); break;
                        case OpCancel: questSystem.CancelQuest(questId); break;
                    }
                }
                catch (Exception ex)
                {
                    log.LogWarning("Could not run mirrored quest effects for " + questId + ": " + Plugin.Unwrap(ex).Message);
                }
                if (quest.status != expected)
                {
                    rejected++;
                    return false;
                }

                // The game may commit the state before a local scripted effect throws.
                // Peers still need that committed state and their own chance to apply it.
                if (NetworkManager.Singleton?.IsHost == true) RecordTransition(op, questId);
                if (op == OpComplete)
                {
                    try { ReconcileCompletedQuest(questSystem.questCollection, quest); }
                    catch (Exception ex) { log.LogWarning("Could not reconcile completed quest " + questId + ": " + Plugin.Unwrap(ex).Message); }
                }
                applied++;
                if (detailedLogsLeft > 0)
                {
                    detailedLogsLeft--;
                    log.LogInfo("Mirrored quest transition: " + questId + " -> " + expected + ".");
                }
                return true;
            }
            finally
            {
                applyingRemote = false;
            }
        }

    }
}

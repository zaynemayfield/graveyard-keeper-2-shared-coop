using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;
using EventType = GlobalEventsSystem.Event.Type;

namespace GK2Coop
{
    internal static class CoopQuestRecovery
    {
        internal const string SearchPockets = "5_intro_graveyard_search_pockets";
        internal const string AutopsyTutorial = "5_intro_graveyard_autopsy_tutorial";
        private const string PlaceBody = "5_intro_graveyard_place_body";
        private const string TutorialTableId = "462fc087-68fe-46ec-a666-cabb94205ad8";
        private const float ArrivalTimeout = 16f;

        internal enum Outcome { Advanced, Changed, NeedsObjective, NeedsMorgue, Busy }

        private sealed class Attempt
        {
            internal string Quest, Scene;
            internal QuestStatus Status;
            internal Vector3 Position;
            internal ulong Player;
            internal float Deadline;
            internal Func<bool> Authorized;
            internal Action<Outcome> Reply;
        }

        private static Dictionary<(EventType, string), QuestCheck[]> authored;
        private static readonly HashSet<(string, QuestStatus)> observed = new HashSet<(string, QuestStatus)>();
        private static Attempt pending;
        internal static bool Pending => pending != null;

        private static QuestSystemData Quests => MainGame.Instance?.GameSave?.questSystemData;
        private static QuestData Find(string id) =>
            Quests?.questCollection?.questsCache?.TryGetValue(id, out var quest) == true ? quest : null;
        internal static bool IsActive(QuestData quest) =>
            quest != null && (quest.status == QuestStatus.InProgress || quest.status == QuestStatus.Awaiting);

        internal static void Reset()
        {
            pending = null;
            observed.Clear();
            authored = null;
        }

        internal static void Observe(EventType type, string id)
        {
            if (Pending || NetworkManager.Singleton is not { IsHost: true, IsListening: true } || CoopSceneShare.Replaying ||
                MainGame.Instance?.gameState != MainGame.GameState.InGame || type == EventType.None) return;
            if (authored == null)
            {
                var definitions = GameBalance.Me?.questDefs;
                if (definitions == null) return;
                authored = definitions.Where(def => def != null).SelectMany(def => new QuestCheck[] { def.startCheck, def.finishCheck })
                    .Where(check => check?.hasTrigger == true)
                    .GroupBy(check => (check.triggerType, check.triggerId ?? string.Empty))
                    .ToDictionary(group => group.Key, group => group.ToArray());
            }
            if (!authored.TryGetValue((type, id ?? string.Empty), out var checks)) return;
            foreach (QuestCheck check in checks)
            {
                QuestStatus status = check is QuestFinishCheck ? QuestStatus.InProgress : QuestStatus.Awaiting;
                if (Find(check.questId)?.status == status) observed.Add((check.questId, status));
            }
        }

        internal static void Request(ulong sender, string id, QuestStatus expected, Func<bool> authorized, Action<Outcome> reply)
        {
            if (!authorized())
            {
                reply(Outcome.Busy);
                return;
            }

            var quest = Find(id);
            if (!IsActive(quest) || quest.status != expected)
            {
                reply(Outcome.Changed);
                return;
            }
            if (!CoopSceneShare.CanStartQuestRecovery || Pending)
            {
                reply(Outcome.Busy);
                return;
            }
            if (!CanRetry(quest))
            {
                reply(Outcome.NeedsObjective);
                return;
            }

            bool morgue = IsMorgue(id);
            ulong[] players = morgue && CoopDedicatedHost.Enabled
                ? CoopSession.PlayingIds.OrderBy(player => player == sender ? 0 : 1).ToArray()
                : new[] { sender };
            foreach (ulong player in players)
            {
                if (CoopSession.IsServerAvatar(player) ||
                    !CoopPartyTools.TryRecoveryLocation(player, out string scene, out var position, out string preset)) continue;
                if (morgue && !MorgueReady(scene, position)) continue;
                if (!MeetsConditions(quest, player)) continue;
                var destination = MainGame.WorldData.GetGameSceneDataById(scene);
                if (destination == null) continue;

                var attempt = new Attempt
                {
                    Quest = id, Status = expected, Scene = scene, Position = position, Player = player,
                    Deadline = Time.unscaledTime + ArrivalTimeout, Authorized = authorized, Reply = reply
                };
                pending = attempt;
                // Only an unattended keeper travels to retry another player's objective.
                if (AtDestination(attempt) || (CoopDedicatedHost.Enabled &&
                    PlayerController.Teleport(new CoopSceneShare.PositionTeleport(destination, position, preset, null))))
                    return;
                pending = null;
            }
            reply(morgue ? Outcome.NeedsMorgue : Outcome.NeedsObjective);
        }

        internal static void Update()
        {
            Attempt attempt = pending;
            if (attempt == null) return;
            if (!attempt.Authorized() || Time.unscaledTime >= attempt.Deadline)
            {
                pending = null;
                attempt.Reply(Outcome.Busy);
                return;
            }
            if (!AtDestination(attempt)) return;
            pending = null;

            var quest = Find(attempt.Quest);
            if (quest?.status != attempt.Status)
            {
                attempt.Reply(Outcome.Changed);
                return;
            }
            if (!CoopSceneShare.CanStartQuestRecovery)
            {
                attempt.Reply(Outcome.Busy);
                return;
            }
            if (IsMorgue(quest.id) && !MorgueReady(attempt.Scene, attempt.Position))
            {
                attempt.Reply(Outcome.NeedsMorgue);
                return;
            }
            if (!CanRetry(quest) || !CoopSession.PlayingIds.Contains(attempt.Player) || !MeetsConditions(quest, attempt.Player))
            {
                attempt.Reply(Outcome.NeedsObjective);
                return;
            }

            // Apply only the selected check. Firing a shared native trigger can advance unrelated
            // quests that use the same window or control handoff. Native Start and Complete run the authored effects.
            CoopSceneShare.ClearRecoveryLanding();
            if (attempt.Status == QuestStatus.Awaiting) Quests.StartQuest(quest.id);
            else Quests.CompleteQuest(quest.id);
            observed.Remove((quest.id, attempt.Status));
            attempt.Reply(quest.status != attempt.Status ? Outcome.Advanced : Outcome.Changed);
        }

        internal static bool IsMorgue(string id) => id == SearchPockets || id == AutopsyTutorial;
        private static QuestCheck CurrentCheck(QuestData quest) => quest.status == QuestStatus.Awaiting
            ? quest.Definition?.startCheck : quest.Definition?.finishCheck;

        private static bool CanRetry(QuestData quest)
        {
            QuestCheck check = CurrentCheck(quest);
            if (check?.hasTrigger != true || check.runModificator == QuestCheck.RunModificator.TriggerSolo ||
                check is QuestFinishCheck finish && finish.phraseReqs.Any(req => req.requirement == QuestPhraseRequirement.Requirement.Price))
                return false;
            return IsMorgue(quest.id) || observed.Contains((quest.id, quest.status)) ||
                quest.status == QuestStatus.InProgress && check.triggerType == EventType.CloseUIWindow &&
                check is QuestFinishCheck window && string.IsNullOrEmpty(window.phrase) && window.phraseReqs.Count == 0;
        }

        private static bool MeetsConditions(QuestData quest, ulong player)
        {
            QuestCheck check = CurrentCheck(quest);
            var actor = CoopDropSync.ResolvePlayerDataFor(player) as PlayerData;
            bool Ready() => check.OnTriggerPassed() && (!(check is QuestFinishCheck finish) || finish.IsReadyToFinish());
            if (actor != null && ReferenceEquals(actor, MainGame.PlayerData)) return Ready();
            bool ready = false;
            return actor != null && CoopPlayerContext.Run(actor, null, "quest recovery check", () =>
                ready = Ready()) && ready;
        }

        private static bool MorgueReady(string scene, Vector3 position)
        {
            var table = MainGame.WorldData.GetWgoData(SGuid.Parse(TutorialTableId));
            return Find(PlaceBody)?.status == QuestStatus.Completed && CoopBodySync.IsAutopsy(table) &&
                table.WorldId == scene && (table.Position - position).sqrMagnitude <= 36f &&
                table.Inventory.Data.Inventory.Any(item => item.id == "body_corpse");
        }

        private static bool AtDestination(Attempt attempt) =>
            MainGame.PlayerData?.currentGameSceneId == attempt.Scene && MainGame.PlayerController is PlayerController player &&
            player.IsControlEnabledByType(TakenControlType.ByTeleport) &&
            (player.transform.position - attempt.Position).sqrMagnitude <= 4f && CoopSceneShare.HasGround(player.transform.position);
    }
}

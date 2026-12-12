using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using LazyBearTechnology;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static string ExportQuestCosts(bool graphs)
    {
        string folder = Environment.GetEnvironmentVariable("GK2COOP_TEST_SAVE_FOLDER");
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            throw new InvalidOperationException("Run the quest audit in a private test copy.");

        var balance = GameBalance.Me;
        var questRows = new StringBuilder();
        var requirementRows = new StringBuilder();
        AppendCatalogRow(questRows, "quest", "hidden", "parents", "npc", "start", "finish", "phrase",
            "startConditions", "finishConditions", "startEffects", "finishEffects", "nativePhraseOwner");
        AppendCatalogRow(requirementRows, "quest", "requirement", "entity", "id", "count", "itemType", "size", "stack", "questItem");
        foreach (var quest in balance.questDefs.OrderBy(def => def.id, StringComparer.Ordinal))
        {
            var start = quest.startCheck;
            var finish = quest.finishCheck;
            bool ownsPhrase = !string.IsNullOrEmpty(finish?.phrase) &&
                balance.questDefByReqPhrase.TryGetValue(finish.phrase, out var owner) && owner.id == quest.id;
            AppendCatalogRow(questRows, quest.id, quest.isHidden, string.Join(",", quest.parents), quest.wgoNpcId,
                Trigger(start), Trigger(finish), finish?.phrase, Expressions(start?.condExpressions),
                Expressions(finish?.condExpressions), Expressions(quest.execExpressionsStart),
                Expressions(quest.execExpressionsFinish), ownsPhrase);

            if (finish?.phraseReqs == null) continue;
            foreach (var entry in finish.phraseReqs)
            {
                switch (entry.entity)
                {
                    case QuestPhraseRequirement.Entity.Item:
                        var item = balance.GetDataOrNull<ItemDef>(entry.itemCount.itemId);
                        AppendCatalogRow(requirementRows, quest.id, entry.requirement, entry.entity,
                            entry.itemCount.itemId, entry.itemCount.count, item?.type, item?.itemSize, item?.stackCount, item?.isQuestItem);
                        break;
                    case QuestPhraseRequirement.Entity.GameResAtom:
                        AppendCatalogRow(requirementRows, quest.id, entry.requirement, entry.entity,
                            entry.gameResAtom.type, entry.gameResAtom.value, "", "", "", "");
                        break;
                    default:
                        AppendCatalogRow(requirementRows, quest.id, entry.requirement, entry.entity,
                            entry.entity == QuestPhraseRequirement.Entity.Day ? entry.dayNumber : entry.order, "", "", "", "", "");
                        break;
                }
            }
        }
        File.WriteAllText(Path.Combine(folder, "quest-definitions.tsv"), questRows.ToString());
        File.WriteAllText(Path.Combine(folder, "quest-phrase-requirements.tsv"), requirementRows.ToString());
        return "QUEST-COSTS " + Application.version + " definitions=" + balance.questDefs.Count +
            (graphs ? ExportQuestAnswerGraphs(folder) : "");
    }

    private static string Expressions(IEnumerable<LazyExpressionBase> expressions) =>
        expressions == null ? "" : string.Join(" | ", expressions.Select(expression => G(expression, "expressionStringUnparsed") ?? expression));

    private static string Trigger(QuestCheck check) => check == null ? "" : check.triggerType + ":" + check.triggerId;

    private static string ExportQuestAnswerGraphs(string folder)
    {
        const string root = "Assets/AddressableAssets/VisualScripts/";
        Type policy = Named("FlowScriptAssetLoadPolicy");
        var load = policy.GetMethods(Flags).First(method => method.Name == "Load" &&
            method.IsStatic && method.GetParameters().FirstOrDefault()?.ParameterType == typeof(string));
        var release = policy.GetMethod("ReleaseGraph", Flags);
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        foreach (object locator in (IEnumerable)G(T("UnityEngine.AddressableAssets.Addressables"), "ResourceLocators"))
            foreach (object key in (IEnumerable)G(locator, "Keys"))
                if (key is string path && path.StartsWith(root, StringComparison.Ordinal) && path.EndsWith(".asset", StringComparison.Ordinal))
                    keys.Add(path);
        var rows = new StringBuilder();
        var errors = new StringBuilder();
        AppendCatalogRow(rows, "asset", "phrase", "customAnswerSource", "downstream");
        int scanned = 0;
        foreach (string path in keys)
        {
            object graph = null;
            try
            {
                var args = load.GetParameters().Select(parameter => parameter.HasDefaultValue ? parameter.DefaultValue : null).ToArray();
                args[0] = path.Substring(0, path.Length - ".asset".Length);
                graph = load.Invoke(null, args);
                if (graph == null) throw new InvalidOperationException("Graph did not load.");
                foreach (var answer in List(graph, "allNodes").OfType<Flow_MultiAnswer>())
                {
                    var valueInputs = List(answer, "inConnections").Cast<object>().ToArray();
                    var outputs = List(answer, "outConnections").Cast<object>().ToArray();
                    for (int i = 0; i < answer.AnswerOptions.Count; i++)
                    {
                        var option = answer.AnswerOptions[i];
                        string inputId = Convert.ToString(G(option.valueInput, "ID"));
                        // FlowCanvas uses the serialized #N value port when its live ports have
                        // not been built yet. The output port ID is explicitly out_N in the game.
                        string suffix = "#" + i + "</color>";
                        string source = string.Join(",", valueInputs.Where(connection =>
                        {
                            string target = Convert.ToString(G(connection, "targetPortID"));
                            return (!string.IsNullOrEmpty(inputId) && target == inputId) ||
                                   target == "#" + i || target.EndsWith(suffix, StringComparison.Ordinal);
                        }).Select(connection => G(connection, "sourceNode")?.GetType().Name));
                        var first = outputs.Where(connection => Convert.ToString(G(connection, "sourcePortID")) == "out_" + i)
                            .Select(connection => G(connection, "targetNode"));
                        AppendCatalogRow(rows, path.Substring(root.Length), option.id, source, FlowBranchTypes(first));
                    }
                }
                scanned++;
            }
            catch (Exception ex)
            {
                AppendCatalogRow(errors, path, (ex.InnerException ?? ex).Message);
            }
            finally
            {
                if (graph != null) release?.Invoke(null, new[] { graph });
            }
        }
        File.WriteAllText(Path.Combine(folder, "quest-answer-graphs.tsv"), rows.ToString());
        File.WriteAllText(Path.Combine(folder, "quest-graph-errors.tsv"), errors.ToString());
        return " graphs=" + scanned + "/" + keys.Count;
    }

    private static string FlowBranchTypes(IEnumerable<object> first)
    {
        var seen = new HashSet<object>();
        var queue = new Queue<object>(first.Where(node => node != null));
        var types = new SortedSet<string>(StringComparer.Ordinal);
        while (queue.Count > 0)
        {
            object node = queue.Dequeue();
            if (!seen.Add(node)) continue;
            types.Add(node.GetType().Name);
            if (node is Flow_MultiAnswer) continue;
            foreach (object connection in List(node, "outConnections"))
            {
                object target = G(connection, "targetNode");
                if (target != null) queue.Enqueue(target);
            }
        }
        return string.Join(",", types);
    }
}

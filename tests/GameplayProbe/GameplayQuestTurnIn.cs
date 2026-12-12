using System;
using System.Collections.Generic;
using System.Linq;

public sealed partial class GameplayProbe
{
    private static string QuestTurnIn(string[] args)
    {
        if (args[1] == "close")
        {
            UIMultiAnswer.ForceDisableAll();
            return "TURN-IN closed";
        }

        if (args[1] == "quotes")
        {
            return string.Join("\n", GameBalance.Me.questDefByReqPhrase.Values.OrderBy(definition => definition.id)
                .Select(definition => new { definition.id, Cost = definition.finishCheck.GetAnswerDataByReqs().costRes?.items })
                .Where(entry => entry.Cost?.Count > 0)
                .Select(entry => "QUOTE " + entry.id + " " +
                    string.Join(",", entry.Cost.Select(item => item.itemId + "=" + item.count))));
        }

        if (args[1] != "open") throw new ArgumentException("Unknown turn-in probe");
        if (UIMultiAnswer.IsShowing) throw new InvalidOperationException("Close the current answer before opening the fixture.");
        var def = GameBalance.Me.questDefs.First(quest => quest.id == args[2]);
        var check = def.finishCheck;
        var answer = new AnswerVisualData { id = check.phrase, answerData = check.GetAnswerDataByReqs() };
        Bubble.ShowMultiAnswer(new List<AnswerVisualData> { answer }, MainGame.PlayerController.BubblePoint, null,
            chosen => GlobalEventsSystem.FireTrigger(GlobalEventsSystem.Event.Type.MultiAnswerSay, chosen), () => { });
        return "TURN-IN " + answer.id;
    }
}

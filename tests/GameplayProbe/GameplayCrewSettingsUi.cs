using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class GameplayProbe
{
    private static string CrewSettingsUi(string[] args)
    {
        object panel = G(T("GK2Coop.CoopPauseEntry"), "panel");
        if (!(G(panel, "content") is RectTransform content) || !content.gameObject.activeInHierarchy)
            return "CREW-UI closed";

        var textType = T("TMPro.TextMeshProUGUI");
        string Text(Button button) => G(button.GetComponentInChildren(textType), "text") as string;
        string Click(Button button)
        {
            if (button == null) return "CREW-UI no button";
            if (!button.IsInteractable()) return "CREW-UI disabled";
            T("GK2Coop.GameUi").GetMethod("ClickForTest", Flags).Invoke(null, new object[] { button });
            return "CREW-UI clicked";
        }

        if (args[1] == "editor-type")
        {
            var field = List(panel, "items").Cast<object>().Last(item => G(item, "Input") != null);
            field.GetType().GetField("Typed", Flags).SetValue(field, args[2]);
            return "CREW-UI typed";
        }

        if (args[1] == "editor-click")
        {
            var controls = content.GetComponentsInChildren<Button>();
            var apply = controls.LastOrDefault(button => Text(button) == "Apply");
            return Click(args[2] == "Apply" ? apply : controls.SkipWhile(button => button != apply).Skip(1).FirstOrDefault());
        }

        var label = content.GetComponentsInChildren(textType).SingleOrDefault(text => G(text, "text") as string == args[2]);
        if (label == null) return "CREW-UI missing " + args[2];

        var row = (RectTransform)label.transform.parent;
        var buttons = row.GetComponentsInChildren<Button>();
        if (args[1] == "click")
            return Click(buttons.SingleOrDefault(item => Text(item) == args[3]));

        Canvas.ForceUpdateCanvases();
        var corners = new Vector3[4];
        row.GetWorldCorners(corners);
        float left = content.InverseTransformPoint(corners[0]).x;
        float right = content.InverseTransformPoint(corners[2]).x;
        var texts = row.GetComponentsInChildren(textType);
        bool fits = left >= content.rect.xMin - 1f && right <= content.rect.xMax + 1f &&
            texts.All(text => !(G(text, "isTextOverflowing") is true));
        string values = string.Join(",", texts.Where(text => text != label && text.GetComponentInParent<Button>() == null)
            .Select(text => G(text, "text")));
        return "CREW-UI fits=" + fits + " values=[" + values + "] buttons=[" +
            string.Join(",", buttons.Select(button => Text(button) + ":" + button.IsInteractable() + ":" +
                (button.targetGraphic.color == Color.white))) + "]";
    }
}

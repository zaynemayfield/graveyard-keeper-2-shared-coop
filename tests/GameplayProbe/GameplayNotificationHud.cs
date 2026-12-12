using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public sealed partial class GameplayProbe
{
    private static readonly List<string> recentNotices = new List<string>();

    private static void TraceNotificationHud()
    {
        PatchTestPostfix(typeof(UINotificator).GetMethod("ShowNotification", Flags), nameof(TraceNotice));
        PatchTestPostfix(typeof(UIMoneyChangedNotification).GetMethod(nameof(UIMoneyChangedNotification.Draw)), nameof(TraceMoney));
    }

    private static void TraceNotice(UIBaseNotification __0) => LogNotice(__0);
    private static void TraceMoney(UIMoneyChangedNotification __instance) => LogNotice(__instance);

    private static void LogNotice(UIBaseNotification notice)
    {
        if (recentNotices.Count == 100) recentNotices.RemoveAt(0);
        recentNotices.Add(DescribeNotice(notice));
    }

    private static string DescribeNotice(UIBaseNotification notice)
    {
        var labels = notice.GetComponentsInChildren<Behaviour>()
            .Where(behaviour => behaviour.isActiveAndEnabled && behaviour.GetType().Name == "TextMeshProUGUI")
            .Select(behaviour => Convert.ToString(G(behaviour, "text")) ?? "").ToArray();
        string payload = notice switch
        {
            UIMoneyChangedNotification money => "money=" + money.DisplayingCount,
            UISimpleTextNotification text => "key=" + text.LocalizationKey + " text=" + text.Text,
            UISimpleTextWithIconNotification icon => "key=" + icon.LocalizationKey + " text=" + icon.Text + " icon=" + icon.IconId,
            UIItemAddNotification item => "item=" + item.ItemId + " count=" + item.DisplayingCount,
            _ => ""
        };
        return $"{notice.GetType().Name} {payload} size={notice.RectTransform.sizeDelta} y={notice.RectTransform.anchoredPosition.y:F1} " +
            $"blankText={labels.All(string.IsNullOrWhiteSpace)} labels=[{string.Join(" | ", labels)}]";
    }

    private static string NotificationHud(string[] args)
    {
        var hud = UINotificator.Instance;
        switch (args[1])
        {
            case "state":
                var notices = hud == null ? Array.Empty<UIBaseNotification>() : hud.GetComponentsInChildren<UIBaseNotification>()
                    .Where(notice => notice.gameObject.activeInHierarchy).ToArray();
                return "NOTICE-HUD\n" + string.Join("\n", notices.Select(notice =>
                    "NOTICE " + DescribeNotice(notice) + " tracked=" + hud.DisplayingItems.Contains(notice)));
            case "trace":
                return "NOTICE-TRACE\n" + string.Join("\n", recentNotices.Select(line => "NOTICE " + line));
            case "reset":
                recentNotices.Clear();
                return "NOTICE-TRACE reset";
            case "coins":
                hud.ShowMoneyNotification(int.Parse(args[2]));
                return "NOTICE-TEST coins";
            default:
                throw new InvalidOperationException("Unknown notification probe.");
        }
    }
}

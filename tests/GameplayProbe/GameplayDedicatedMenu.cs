using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

public sealed partial class GameplayProbe
{
    private static string DedicatedMenu(string[] args)
    {
        if (args[1] == "stop-private-server")
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("GK2COOP_TEST_SAVE_FOLDER")))
                throw new InvalidOperationException("Use a private save folder.");
            T("GK2Coop.CoopDedicatedLauncher").GetMethod("Command", Flags).Invoke(null, new object[] { "stop", null });
            return "DEDICATED-MENU requested private server stop";
        }
        if (args[1] == "keep-resolution")
        {
            UnityEngine.Object.FindFirstObjectByType<GameplayProbe>().quiet = false;
            return "DEDICATED-MENU using game resolution";
        }
        if (args[1] == "save-pairing")
        {
            string folder = Environment.GetEnvironmentVariable("GK2COOP_TEST_SAVE_FOLDER");
            string destination = Path.GetFullPath(args[2]);
            if (string.IsNullOrEmpty(folder) || !destination.StartsWith(Path.GetDirectoryName(folder) + "\\", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Use a destination next to the private save folder.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            File.WriteAllText(destination, (string)G(T("GK2Coop.CoopDedicatedServerMenu"), "pairingCode"));
            return "DEDICATED-MENU pairing recorded";
        }
        var panel = G(G(T("GK2Coop.CoopMenu"), "gameUi"), "Panel");
        var content = G(panel, "content") as RectTransform;
        var text = T("TMPro.TextMeshProUGUI");
        var label = content.GetComponentsInChildren(text).FirstOrDefault(component => (string)G(component, "text") == args[2]);
        if (label == null) return "DEDICATED-MENU missing label";
        var row = label.transform.parent;
        if (args[1] == "type")
        {
            var input = row.GetComponentInChildren(T("TMPro.TMP_InputField"));
            var item = List(panel, "items").Cast<object>().Single(candidate => ReferenceEquals(G(candidate, "Input"), input));
            item.GetType().GetField("Typed", Flags).SetValue(item, args[3]);
            return "DEDICATED-MENU typed";
        }
        var button = row.GetComponentsInChildren<Button>().SingleOrDefault(control =>
            control.IsInteractable() && (string)G(control.GetComponentInChildren(text), "text") == args[3]);
        if (button == null) return "DEDICATED-MENU no button";
        T("GK2Coop.GameUi").GetMethod("ClickForTest", Flags).Invoke(null, new object[] { button });
        return "DEDICATED-MENU clicked";
    }
}

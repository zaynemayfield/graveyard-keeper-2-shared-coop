using System;
using System.Linq;
using LazyBearTechnology;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopZombiePointsMenu
    {
        private const int PageSize = 6;
        private static string selected, search = string.Empty;
        private static string red = "0", green = "0", blue = "0";
        private static int page;
        private static float refreshAt;
        private static (string Id, string Label)[] choices = Array.Empty<(string, string)>();

        internal static void Open()
        {
            selected = null;
            search = string.Empty;
            page = 0;
            refreshAt = 0f;
            choices = Array.Empty<(string, string)>();
            CoopServerOperators.ClearZombieGrantFeedback();
        }

        internal static bool Back()
        {
            if (selected == null) return false;
            selected = null;
            CoopServerOperators.ClearZombieGrantFeedback();
            return true;
        }

        internal static void Draw(GameUiPanel panel)
        {
            if (!CoopServerOperators.CanGrantZombiePoints)
            {
                panel.Label(L.T("Server operator access removed."));
                return;
            }
            if (selected == null) DrawChoices(panel);
            else if (CoopZombieProgress.Find(selected) is ZombieWgoData zombie) DrawGrant(panel, zombie);
            else
            {
                panel.Label(L.T("This zombie is no longer available."));
                if (panel.Button(L.T("Choose a zombie"))) Back();
            }
        }

        private static string Label(ZombieWgoData zombie)
        {
            var zone = zombie.AttachedWgoData?.WorldZoneData ?? zombie.WorldZoneData;
            string name = string.IsNullOrWhiteSpace(zombie.Name) ? zombie.UniqueId.Id.Substring(0, 8) : LLBase.L(zombie.Name);
            return zone == null ? name : L.F("{0} · {1}", name, LLBase.L("wz_" + zone.id));
        }

        private static void DrawChoices(GameUiPanel panel)
        {
            panel.Label(L.T("Find a zombie"));
            string query = panel.Input(search, 60);
            if (search != query)
            {
                search = query;
                page = 0;
                refreshAt = 0f;
            }
            if (Time.unscaledTime >= refreshAt)
            {
                refreshAt = Time.unscaledTime + 0.5f;
                var rows = CoopZombieProgress.Zombies().Select(zombie => (Id: zombie.UniqueId.Id, Label: Label(zombie)))
                    .Where(row => row.Label.IndexOf(search.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0)
                    .OrderBy(row => row.Label, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Id).ToArray();
                var labels = rows.ToLookup(row => row.Label, StringComparer.CurrentCultureIgnoreCase);
                choices = rows.Select(row => (row.Id, labels[row.Label].Count() > 1 ? $"{row.Label} [{row.Id.Substring(0, 8)}]" : row.Label)).ToArray();
            }
            int pages = Math.Max(1, (choices.Length + PageSize - 1) / PageSize);
            page = Math.Min(page, pages - 1);
            if (pages > 1)
            {
                panel.BeginRow();
                if (panel.Button("<", 48f, enabled: page > 0)) page--;
                panel.Label($"{page + 1} / {pages}", GameUi.TextKind.Body, 65f);
                if (panel.Button(">", 48f, enabled: page + 1 < pages)) page++;
                panel.EndRow();
            }
            if (choices.Length == 0) panel.Label(L.T("No matching zombies."), GameUi.TextKind.Hint);
            foreach (var choice in choices.Skip(page * PageSize).Take(PageSize))
            {
                if (!panel.Button(choice.Label, enabled: !CoopServerOperators.RequestInFlight)) continue;
                selected = choice.Id;
                red = green = blue = "0";
                panel.ResetNavigation();
                break;
            }
        }

        private static void DrawGrant(GameUiPanel panel, ZombieWgoData zombie)
        {
            panel.Label(Label(zombie), GameUi.TextKind.Emphasis);
            bool hasRed = DrawAmount(panel, L.T("Red points"), zombie.techRed, ref red, out int r);
            bool hasGreen = DrawAmount(panel, L.T("Green points"), zombie.techGreen, ref green, out int g);
            bool hasBlue = DrawAmount(panel, L.T("Blue points"), zombie.techBlue, ref blue, out int b);
            bool enabled = hasRed && hasGreen && hasBlue && CoopZombieProgress.CanGrant(zombie, r, g, b) &&
                !CoopServerOperators.RequestInFlight;
            if (panel.Button(L.T("Grant zombie points"), enabled: enabled) && CoopServerOperators.GrantZombiePoints(selected, r, g, b))
                red = green = blue = "0";
            string feedback = CoopServerOperators.ZombieGrantFeedback;
            if (!string.IsNullOrEmpty(feedback)) panel.Label(feedback, GameUi.TextKind.Body);
        }

        private static bool DrawAmount(GameUiPanel panel, string color, int current, ref string value, out int amount)
        {
            panel.BeginRow();
            panel.Label(color, GameUi.TextKind.Body, 110f);
            value = panel.Input(value, 4, 60f);
            bool valid = int.TryParse(value, out amount) && amount >= 0 && amount <= CoopZombieProgress.MaxGrant;
            panel.Label(valid && amount > 0 ? $"{current} → {(long)current + amount}" : current.ToString(), GameUi.TextKind.Body);
            panel.EndRow();
            return valid;
        }
    }
}

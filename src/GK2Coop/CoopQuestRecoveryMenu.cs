using System;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace GK2Coop
{
    internal static class CoopQuestRecoveryMenu
    {
        private const int PageSize = 4;
        private static string search;
        private static int page;
        private static QuestData selected;
        private static QuestStatus selectedStatus;

        internal static void Open()
        {
            search = string.Empty;
            page = 0;
            selected = null;
        }

        internal static bool Draw(GameUiPanel panel, bool ready)
        {
            if (selected != null)
            {
                panel.Label(Title(selected), GameUi.TextKind.Emphasis);
                panel.Label(L.T("Advance this step in the shared world?"));
                if (panel.Button(L.T("Advance quest step"), enabled: ready && selected.status == selectedStatus))
                    return CoopServerOperators.RecoverQuest(selected.id, selectedStatus);
                if (panel.Button(L.T("Choose a quest")))
                {
                    selected = null;
                    panel.ResetNavigation();
                }
                return false;
            }

            panel.Label(L.T("Find an active quest"));
            string term = panel.Input(search, 60);
            if (term != search) { search = term; page = 0; }
            var quests = MainGame.Instance?.GameSave?.questSystemData?.questCollection?.quests;
            if (quests == null) return false;
            var matches = quests.Where(CoopQuestRecovery.IsActive)
                .Select(quest => (Quest: quest, Name: Title(quest)))
                .Where(entry => entry.Name.IndexOf(search, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                    entry.Quest.id.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(entry => entry.Quest.id == CoopQuestRecovery.SearchPockets ? 0 : CoopQuestRecovery.IsMorgue(entry.Quest.id) ? 1 : 2)
                .ThenBy(entry => entry.Quest.status != QuestStatus.InProgress)
                .ThenBy(entry => entry.Quest.isHidden)
                .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
            int pages = Math.Max(1, (matches.Length + PageSize - 1) / PageSize);
            page = Math.Min(page, pages - 1);
            if (pages > 1)
            {
                panel.BeginRow();
                if (panel.Button("<", 48f, enabled: page > 0)) page--;
                panel.Label($"{page + 1} / {pages}", GameUi.TextKind.Body, 65f);
                if (panel.Button(">", 48f, enabled: page + 1 < pages)) page++;
                panel.EndRow();
            }
            if (matches.Length == 0) panel.Label(L.T("No matching quests."));
            foreach (var entry in matches.Skip(page * PageSize).Take(PageSize))
            {
                string name = entry.Name.Length <= 64 ? entry.Name : entry.Name.Substring(0, 63) + "…";
                if (!panel.Button(name, enabled: ready)) continue;
                selected = entry.Quest;
                selectedStatus = selected.status;
                panel.ResetNavigation();
                break;
            }
            return false;
        }

        private static string Title(QuestData quest)
        {
            if (quest.id == CoopQuestRecovery.SearchPockets) return L.T("Search Pockets");
            if (quest.id == CoopQuestRecovery.AutopsyTutorial) return L.T("Autopsy Tutorial");
            string description = quest.Description?.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (!string.IsNullOrEmpty(description) && !description.Contains("quest_open_")) return description;
            string name = Regex.Replace(quest.id, @"^\d+_(?:(?:intro|tut)_)?", "").Replace('_', ' ');
            return CultureInfo.CurrentCulture.TextInfo.ToTitleCase(name);
        }
    }
}

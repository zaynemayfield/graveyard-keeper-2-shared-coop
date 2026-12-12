using System;
using System.Linq;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopOperatorItemsMenu
    {
        private const int PageSize = 6;
        private static ulong? recipient;
        private static string search = string.Empty, quantity = "1", itemId;
        private static string lastSearch, language;
        private static int page;
        private static (string Id, string Name)[] catalog = Array.Empty<(string, string)>(), matches = Array.Empty<(string, string)>();

        internal static void Open()
        {
            recipient = null;
            itemId = null;
            search = string.Empty;
            page = 0;
            CoopServerOperators.ClearItemGrantFeedback();
        }

        internal static void Draw(GameUiPanel panel)
        {
            if (!CoopServerOperators.CanGiveItems)
            {
                panel.Label(L.T("Server operator access removed."));
                return;
            }
            ulong[] players = CoopSession.PlayingIds;
            if (recipient.HasValue && !players.Contains(recipient.Value)) recipient = null;
            if (!recipient.HasValue)
            {
                panel.Label(L.T("Choose a player"), GameUi.TextKind.Emphasis);
                foreach (ulong player in players)
                {
                    if (!panel.Button(PlayerLabel(player, players), enabled: !CoopServerOperators.ItemGrantBusy)) continue;
                    recipient = player;
                    itemId = null;
                    panel.ResetNavigation();
                    return;
                }
            }
            else
            {
                panel.BeginRow();
                panel.Label(PlayerLabel(recipient.Value, players), GameUi.TextKind.Emphasis);
                bool changePlayer = panel.Button(L.T("Change player"), enabled: !CoopServerOperators.ItemGrantBusy);
                panel.EndRow();
                if (changePlayer)
                {
                    recipient = null;
                    CoopServerOperators.ClearItemGrantFeedback();
                    panel.ResetNavigation();
                    return;
                }
                if (itemId == null) DrawItems(panel);
                else DrawQuantity(panel);
            }
            string feedback = CoopServerOperators.ItemGrantFeedback;
            if (!string.IsNullOrEmpty(feedback)) panel.Label(feedback, GameUi.TextKind.Body);
        }

        private static string PlayerLabel(ulong id, ulong[] players)
        {
            ulong local = NetworkManager.Singleton.LocalClientId;
            string Name(ulong player) => player == local ? CoopSession.LocalName : CoopSession.NameFor(player);
            string name = Name(id);
            return players.Any(other => other != id &&
                string.Equals(name, Name(other), StringComparison.OrdinalIgnoreCase)) ? name + " #" + id : name;
        }

        private static void DrawItems(GameUiPanel panel)
        {
            panel.Label(L.T("Find an item"));
            search = panel.Input(search, 60);
            RefreshItems();
            int pages = Math.Max(1, (matches.Length + PageSize - 1) / PageSize);
            if (pages > 1)
            {
                panel.BeginRow();
                if (panel.Button("<", 48f, enabled: page > 0)) page--;
                panel.Label($"{page + 1} / {pages}", GameUi.TextKind.Body, 65f);
                if (panel.Button(">", 48f, enabled: page + 1 < pages)) page++;
                panel.EndRow();
            }
            if (matches.Length == 0) panel.Label(L.T("No matching items."), GameUi.TextKind.Hint);
            foreach (var item in matches.Skip(page * PageSize).Take(PageSize))
            {
                if (!panel.Button(item.Name)) continue;
                itemId = item.Id;
                quantity = "1";
                panel.ResetNavigation();
                break;
            }
        }

        private static void DrawQuantity(GameUiPanel panel)
        {
            string name = catalog.FirstOrDefault(item => item.Id == itemId).Name ?? itemId;
            panel.BeginRow();
            panel.Label(name);
            bool changeItem = panel.Button(L.T("Change item"), enabled: !CoopServerOperators.ItemGrantBusy);
            panel.EndRow();
            if (changeItem)
            {
                itemId = null;
                CoopServerOperators.ClearItemGrantFeedback();
                panel.ResetNavigation();
                return;
            }
            int max = CoopServerOperators.MaxGrantQuantity(itemId);
            int amount = 1;
            bool valid = true;
            panel.BeginRow();
            panel.Label(L.T("Quantity"), GameUi.TextKind.Body, 120f);
            if (max == 1) panel.Label("1", GameUi.TextKind.Body, 70f);
            else
            {
                quantity = panel.Input(quantity, 4, 70f);
                valid = int.TryParse(quantity, out amount) && amount >= 1 && amount <= max;
            }
            panel.EndRow();
            if (panel.Button(L.T("Give items"), enabled: valid && !CoopServerOperators.ItemGrantBusy))
                CoopServerOperators.GiveItems(recipient.Value, itemId, amount);
        }

        private static void RefreshItems()
        {
            if (catalog.Length == 0 || language != L.Language)
            {
                language = L.Language;
                catalog = CoopInventoryRules.Items().Where(CoopServerOperators.IsGrantable)
                    .Select(item => (Id: item.id, Name: item.GetHeader()))
                    .Select(item => (item.Id, Name: string.IsNullOrEmpty(item.Name) ? item.Id : item.Name))
                    .OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Id).ToArray();
                lastSearch = null;
            }
            if (search == lastSearch) return;
            lastSearch = search;
            string term = search.Trim();
            matches = catalog.Where(item => item.Name.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                item.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            page = 0;
        }
    }
}

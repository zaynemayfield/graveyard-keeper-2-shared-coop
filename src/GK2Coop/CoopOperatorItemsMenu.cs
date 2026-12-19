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
            CoopServerOperators.ClearItemGrantFeedback();
        }

        internal static bool Back()
        {
            if (!CoopServerOperators.CanGiveItems || !recipient.HasValue) return false;
            if (itemId == null) recipient = null;
            else itemId = null;
            CoopServerOperators.ClearItemGrantFeedback();
            return true;
        }

        internal static void Draw(GameUiPanel panel)
        {
            if (!CoopServerOperators.CanGiveItems)
            {
                panel.Label(L.T("Server operator access removed."));
                return;
            }
            ulong[] players = CoopSession.PlayingIds;
            if (recipient.HasValue && !players.Contains(recipient.Value))
            {
                Open();
                panel.ResetNavigation();
            }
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
                    Open();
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
                Back();
                panel.ResetNavigation();
                return;
            }
            var definition = GameBalance.Me?.GetDataOrNull<ItemDef>(itemId);
            bool nearby = CoopServerOperators.DropsNearby(definition);
            int max = CoopServerOperators.MaxGrantQuantity(definition);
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
            if (panel.Button(nearby ? L.T("Place nearby") : L.T("Give items"), enabled: valid && !CoopServerOperators.ItemGrantBusy))
                CoopServerOperators.GiveItems(recipient.Value, itemId, amount);
        }

        private static void RefreshItems()
        {
            if (catalog.Length == 0 || language != L.Language)
            {
                language = L.Language;
                catalog = BuildCatalog();
                lastSearch = null;
            }
            if (search == lastSearch) return;
            lastSearch = search;
            string[] terms = search.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            matches = catalog.Where(item => terms.All(term =>
                item.Name.IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                item.Id.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
            page = 0;
        }

        private static (string Id, string Name)[] BuildCatalog()
        {
            var comparer = StringComparer.CurrentCultureIgnoreCase;
            var rows = CoopInventoryRules.Items().Where(CoopServerOperators.IsGrantable)
                .Select(item =>
                {
                    string header = item.GetHeader();
                    return (Item: item, Header: string.IsNullOrEmpty(header) ? item.id : header);
                })
                .GroupBy(entry => entry.Header, comparer)
                .SelectMany(group =>
                {
                    bool hasStars = group.Any(entry => entry.Item.qualityType == ItemDef.QualityType.Star);
                    bool hasVariants = group.Count() > 1;
                    return group.Select(entry => (Id: entry.Item.id, entry.Header, Rank: entry.Item.quality,
                        Name: VariantName(entry.Item, entry.Header, hasStars, hasVariants)));
                }).ToArray();
            var names = rows.ToLookup(row => row.Name, comparer);
            return rows.OrderBy(row => row.Header, comparer).ThenBy(row => row.Rank)
                .ThenBy(row => row.Id, StringComparer.Ordinal)
                .Select(row => (row.Id, names[row.Name].Count() > 1 ? $"{row.Name} [{row.Id}]" : row.Name))
                .ToArray();
        }

        private static string VariantName(ItemDef item, string name, bool hasStars, bool hasVariants)
        {
            string detail = QualityName(item, hasStars);
            if (hasVariants && (item.type == ItemType.Skull || item.itemGroupIds?.Contains("bodypart") == true))
            {
                string skulls = L.F("{0} red / {1} white", item.redSkulls, item.whiteSkulls);
                detail = detail == null ? skulls : detail + ", " + skulls;
            }
            return detail == null ? name : $"{name} ({detail})";
        }

        private static string QualityName(ItemDef item, bool hasStars)
        {
            if (item.qualityType == ItemDef.QualityType.Star)
            {
                return item.quality switch
                {
                    0 => L.T("No star"),
                    1 => L.T("Bronze star"),
                    2 => L.T("Silver star"),
                    3 => L.T("Gold star"),
                    _ => L.F("Quality {0}", item.quality)
                };
            }
            if (!string.IsNullOrEmpty(item.qualityIcon) && item.quality != 0)
                return L.F("Quality {0}", item.quality);
            return hasStars ? L.T("No star") : null;
        }
    }
}

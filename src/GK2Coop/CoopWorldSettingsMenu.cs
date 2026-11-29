using System;
using System.Globalization;
using System.Linq;
using static GK2Coop.CoopWorldSettings;

namespace GK2Coop
{
    internal static class CoopWorldSettingsMenu
    {
        private static int tab;
        private const int PageSize = 20;
        private const float CompactInputWidth = 102f;
        private static bool browsingStacks;
        private static int page, lastSlots = -1;
        private static bool lastLobby;
        private static string search = "", selected, stackInput = "", slotsInput;
        private static string catalogLanguage, lastSearch;
        private static (string id, string name)[] items = Array.Empty<(string, string)>();
        private static (string id, string name)[] filtered = Array.Empty<(string, string)>();

        internal static bool DrawTabs(CoopMenu.IMenuUi ui)
        {
            float width = Math.Min(208f, (ui.ContentWidth - 60f) / 5f);
            int previousTab = tab;
            if (ui.Button(L.T("Resources"), width, tab == 0)) tab = 0;
            if (ui.Button(L.T("Pacing"), width, tab == 1)) tab = 1;
            if (ui.Button(L.T("Party"), width, tab == 2)) tab = 2;
            if (ui.Button(L.T("Player"), width, tab == 3)) { tab = 3; CloseStackLimits(ui); }
            if (tab != previousTab) ui.ScrollToTop();
            return ui.Button("Back", width) && !CloseStackLimits(ui);
        }

        internal static bool CloseStackLimits(CoopMenu.IMenuUi ui)
        {
            if (tab != 3 || !browsingStacks) return false;
            browsingStacks = false;
            selected = null;
            ui.ScrollToTop();
            return true;
        }

        internal static void Draw(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            ui.Label(lobby ? L.T("Defaults for worlds without their own settings.") :
                readOnly ? L.T("These rules are set by the host.") : L.T("Changes are saved for this world."), GameUi.TextKind.Hint);
            ui.Space(6f);
            if (tab == 0)
            {
                ResourceNumber(ui, L.T("Fish per species per spot"), Option.FishStock, lobby, readOnly);
                ResourceNumber(ui, L.T("Fish refill interval (game hours)"), Option.FishHours, lobby, readOnly);
                ResourceNumber(ui, L.T("Fish added per refill"), Option.FishRefill, lobby, readOnly);
                ResourceNumber(ui, L.T("Mushroom regrowth (days)"), Option.MushroomDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Berry regrowth (days)"), Option.BerryDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Herb regrowth (days)"), Option.HerbDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Starter iron respawn (days)"), Option.IronDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Ore per starter iron deposit"), Option.IronYield, lobby, readOnly);
                ResourceNumber(ui, L.T("Tree regrowth (days)"), Option.TreeDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Stone respawn (days)"), Option.StoneDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Clay respawn (days)"), Option.ClayDays, lobby, readOnly);
                ResourceNumber(ui, L.T("Gathering yield"), Option.Yield, lobby, readOnly);
            }
            else if (tab == 1)
            {
                NumberRow(ui, L.T("Crop growth speed"), Option.CropSpeed, lobby, readOnly, 100, 25, 25, percent: true);
                NumberRow(ui, L.T("Timed crafting speed"), Option.CraftSpeed, lobby, readOnly, 100, 25, 25, percent: true);
                NumberRow(ui, L.T("Manual crafting speed"), Option.ManualSpeed, lobby, readOnly, 100, 100, 100, percent: true);
                NumberRow(ui, L.T("Work energy cost"), Option.WorkEnergy, lobby, readOnly, 100, 25, 25, percent: true);
            }
            else if (tab == 2)
            {
                DrawParty(ui, lobby, readOnly);
            }
            else DrawPlayer(ui, lobby, readOnly);
            ui.Space(4f);
        }

        private static void ResourceNumber(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly)
        {
            bool percent = option == Option.Yield;
            int baseline = readOnly ? 0 : ResourceBaseline(option, lobby);
            NumberRow(ui, label, option, lobby, readOnly, baseline, percent ? 25 : 1,
                percent ? 100 : baseline == 0 ? 0 : 1, percent);
        }

        private static void NumberRow(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly,
            int baseline, int step, int minimum, bool percent)
        {
            int value = Value(option, lobby);
            bool sprint = option == Option.SprintSpeed;
            string display = value == 0 || percent && value == baseline ? L.T(sprint ? "Off" : "Default")
                : value.ToString(CultureInfo.InvariantCulture) + (percent ? "%" : "");
            ui.BeginRow();
            ui.Label(label, GameUi.TextKind.Body, NumberLabelWidth(ui));
            if (readOnly)
            {
                ui.Label(display, GameUi.TextKind.Hint, 144f);
            }
            else
            {
                int limit = Limit(option);
                baseline = Math.Min(limit, baseline);
                int current = value == 0 ? baseline : Math.Max(minimum, value);
                int lower = sprint && current <= minimum ? 0 : Math.Max(minimum, current - step);
                int higher = sprint && current == 0 ? 150 : Math.Min(limit, current + step);
                if (ui.Button("-", 64f, lower != current) && lower != current)
                    Set(option, lower == baseline ? 0 : lower, lobby);
                if (ui.Button(display, 144f) && value != 0) Set(option, 0, lobby);
                if (ui.Button("+", 64f, higher != current) && higher != current)
                    Set(option, higher == baseline ? 0 : higher, lobby);
            }
            ui.EndRow();
        }

        private static float NumberLabelWidth(CoopMenu.IMenuUi ui) => Math.Min(560f, Math.Max(120f, ui.ContentWidth - 320f));

        private static void DrawParty(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            int teleport = Value(Option.Teleport, lobby);
            bool allowTravel = teleport == 0 ? CoopPartyTools.AllowPlayerTeleport : teleport == 1;
            ui.BeginRow();
            ui.Label(L.T("Guest teleport to party members"), GameUi.TextKind.Body, 420f);
            if (readOnly)
            {
                ui.Label(allowTravel ? L.T("On") : L.T("Off"), GameUi.TextKind.Hint, 160f);
            }
            else
            {
                if (ui.Button(L.T("On"), 100f, allowTravel) && !allowTravel) Set(Option.Teleport, 1, lobby);
                if (ui.Button(L.T("Off"), 100f, !allowTravel) && allowTravel) Set(Option.Teleport, 2, lobby);
            }
            ui.EndRow();
            ui.Label(L.T("Guests can use Go to from the Co-op pause menu when both players are free of cutscenes, combat, and sleep."), GameUi.TextKind.Hint);
            ui.Space(12f);

            int economy = lobby ? Value(Option.SharedEconomy, lobby: true) : 0;
            bool sharing = economy == 0 ? CoopSharedGems.Shared : economy == 1;
            ui.BeginRow();
            ui.Label(L.T("Shared money and tech points"), GameUi.TextKind.Body, 420f);
            ui.Label(sharing ? L.T("On") : L.T("Off"), GameUi.TextKind.Hint, 160f);
            ui.EndRow();
            ui.Label(L.T("Separate balances are coming soon."), GameUi.TextKind.Hint);
        }

        private static void DrawPlayer(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            if (browsingStacks)
            {
                DrawStacks(ui, lobby, readOnly);
                return;
            }
            int slots = Value(Option.InventorySlots, lobby);
            ui.BeginRow();
            ui.Label(L.F("Inventory slots ({0})", slots == 0 ? CoopInventoryRules.DefaultSlots : slots),
                GameUi.TextKind.Body, NumberLabelWidth(ui));
            if (!readOnly)
            {
                if (lastSlots != slots || lastLobby != lobby)
                {
                    lastLobby = lobby;
                    lastSlots = slots;
                    slotsInput = null;
                }
                slotsInput = ui.Input(slotsInput ?? (slots == 0 ? CoopInventoryRules.DefaultSlots : slots).ToString(CultureInfo.InvariantCulture),
                    2, CompactInputWidth);
                if (ui.Button(L.T("Apply")) && int.TryParse(slotsInput, out int count) && count >= 1)
                    Set(Option.InventorySlots, count, lobby);
                if (ui.Button(L.T("Default")) && Set(Option.InventorySlots, 0, lobby)) slotsInput = null;
            }
            ui.EndRow();
            if (!readOnly) ui.Label(L.T("Shrinking waits for occupied slots to empty."), GameUi.TextKind.Hint);
            NumberRow(ui, L.T("Shift-to-run speed"), Option.SprintSpeed, lobby, readOnly, 0, 25, 100, percent: true);
            if (ui.Button(L.T("Item stack limits")))
            {
                browsingStacks = true;
                selected = null;
                page = 0;
                ui.ScrollToTop();
            }
        }

        private static void DrawStacks(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            ui.Label(L.T("Item stack limits"));
            ui.Label(L.T("Find an item"));
            search = ui.Input(search, 60);
            RefreshItems();
            int pages = Math.Max(1, (filtered.Length + PageSize - 1) / PageSize);
            ui.BeginRow();
            if (ui.Button("<", 64f, page > 0) && page > 0) { page--; selected = null; ui.ScrollToTop(); }
            ui.Label($"{page + 1} / {pages}", GameUi.TextKind.Body, 100f);
            if (ui.Button(">", 64f, page + 1 < pages) && page + 1 < pages) { page++; selected = null; ui.ScrollToTop(); }
            ui.EndRow();
            if (filtered.Length == 0) ui.Label(L.T("No matching items."), GameUi.TextKind.Hint);
            for (int i = page * PageSize; i < Math.Min(filtered.Length, (page + 1) * PageSize); i++)
            {
                var item = filtered[i];
                int limit = CoopInventoryRules.StackLimit(item.id, lobby);
                string label = $"{item.name} ×{limit}";
                if (readOnly || !CoopInventoryRules.CanEdit(item.id))
                {
                    ui.Label(label, readOnly ? GameUi.TextKind.Body : GameUi.TextKind.Hint);
                    continue;
                }
                if (ui.Button(label))
                {
                    selected = selected == item.id ? null : item.id;
                    stackInput = limit.ToString(CultureInfo.InvariantCulture);
                }
                if (selected == item.id) DrawStackLimit(ui, item.id, lobby);
            }
        }

        private static void DrawStackLimit(CoopMenu.IMenuUi ui, string itemId, bool lobby)
        {
            ui.BeginRow();
            stackInput = ui.Input(stackInput, 4, CompactInputWidth);
            if (ui.Button(L.T("Apply")) && int.TryParse(stackInput, out int amount))
                CoopInventoryRules.SetStack(itemId, amount, lobby);
            int native = CoopInventoryRules.NativeStack(itemId);
            if (ui.Button(L.T("Default")) && CoopInventoryRules.SetStack(itemId, native, lobby))
                stackInput = native.ToString(CultureInfo.InvariantCulture);
            ui.EndRow();
        }

        private static void RefreshItems()
        {
            if (items.Length == 0 || catalogLanguage != L.Language)
            {
                catalogLanguage = L.Language;
                items = CoopInventoryRules.Items().Select(definition => (id: definition.id, name: definition.GetHeader()))
                    .Select(item => (item.id, name: string.IsNullOrEmpty(item.name) ? item.id : item.name))
                    .OrderBy(item => item.name, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.id).ToArray();
                lastSearch = null;
            }
            if (search == lastSearch) return;
            lastSearch = search;
            selected = null;
            string query = search.Trim();
            filtered = items.Where(item => item.name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                item.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            page = 0;
        }

    }
}

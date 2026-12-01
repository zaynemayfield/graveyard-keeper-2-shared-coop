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
        private static bool browsingStacks;
        private static int page, lastSlots = -1;
        private static bool lastLobby;
        private static string search = "", selected, stackInput = "", slotsInput;
        private static string catalogLanguage, lastSearch;
        private static (string id, string name)[] items = Array.Empty<(string, string)>();
        private static (string id, string name)[] filtered = Array.Empty<(string, string)>();

        internal static void Draw(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            ui.Title("World settings");
            ui.Label(lobby ? L.T("Defaults for worlds without their own settings.") :
                readOnly ? L.T("These rules are set by the host.") : L.T("Changes are saved for this world."), GameUi.TextKind.Hint);
            ui.BeginRow();
            if (ui.Button(L.T("Resources"), 88f, tab == 0)) tab = 0;
            if (ui.Button(L.T("Pacing"), 74f, tab == 1)) tab = 1;
            if (ui.Button(L.T("Party"), 68f, tab == 2)) tab = 2;
            if (ui.Button(L.T("Player"), 78f, tab == 3)) { tab = 3; ui.ScrollToTop(); }
            ui.EndRow();
            ui.Space(6f);
            if (tab == 0)
            {
                Number(ui, L.T("Fish per species per spot"), Option.FishStock, 1, lobby, readOnly);
                Number(ui, L.T("Fish refill interval (game hours)"), Option.FishHours, 1, lobby, readOnly);
                Number(ui, L.T("Fish added per refill"), Option.FishRefill, 1, lobby, readOnly);
                Number(ui, L.T("Mushroom regrowth (days)"), Option.MushroomDays, 1, lobby, readOnly);
                Number(ui, L.T("Berry regrowth (days)"), Option.BerryDays, 1, lobby, readOnly);
                Number(ui, L.T("Herb regrowth (days)"), Option.HerbDays, 1, lobby, readOnly);
                Number(ui, L.T("Starter iron respawn (days)"), Option.IronDays, 1, lobby, readOnly);
                Number(ui, L.T("Ore per starter iron deposit"), Option.IronYield, 1, lobby, readOnly);
                Number(ui, L.T("Tree regrowth (days)"), Option.TreeDays, 1, lobby, readOnly);
                Number(ui, L.T("Stone respawn (days)"), Option.StoneDays, 1, lobby, readOnly);
                Number(ui, L.T("Clay respawn (days)"), Option.ClayDays, 1, lobby, readOnly);
                Number(ui, L.T("Gathering yield"), Option.Yield, 25, lobby, readOnly, percent: true, minimum: 100);
            }
            else if (tab == 1)
            {
                Number(ui, L.T("Crop growth speed"), Option.CropSpeed, 25, lobby, readOnly, percent: true, minimum: 25);
                Number(ui, L.T("Timed crafting speed"), Option.CraftSpeed, 25, lobby, readOnly, percent: true, minimum: 25);
                Number(ui, L.T("Manual crafting speed"), Option.ManualSpeed, 100, lobby, readOnly, percent: true, minimum: 100);
                Number(ui, L.T("Work energy cost"), Option.WorkEnergy, 25, lobby, readOnly, percent: true, minimum: 25);
            }
            else if (tab == 2)
            {
                Choice(ui, L.T("Shared rest starts when"), Option.HostRest, L.T("The host sleeps"), L.T("Everyone sleeps"), lobby, readOnly);
                Choice(ui, L.T("Only the leader can advance the story."), Option.LeaderOnly, L.T("On"), L.T("Off"), lobby, readOnly);
                Choice(ui, L.T("Guest teleport to party members"), Option.Teleport, L.T("On"), L.T("Off"), lobby, readOnly);
                Choice(ui, L.T("Shared money and tech points"), Option.SharedEconomy, L.T("On"), L.T("Off"), lobby, readOnly);
                if (!lobby) ui.Label(L.T("Economy changes take effect the next time you host this world."), GameUi.TextKind.Hint);
                if (lobby && !readOnly && CoopIntroSkip.NewGamesSetting != null &&
                    ui.Button(L.T("Skip opening tutorial for new games"), 0f, CoopIntroSkip.NewGamesSetting.Value))
                    CoopIntroSkip.NewGamesSetting.Value = !CoopIntroSkip.NewGamesSetting.Value;
            }
            else DrawPlayer(ui, lobby, readOnly);
            ui.Space(4f);
        }

        private static void DrawPlayer(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            if (browsingStacks)
            {
                DrawStacks(ui, lobby, readOnly);
                return;
            }
            int slots = Value(Option.InventorySlots, lobby);
            ui.Label(L.F("Inventory slots ({0})", slots == 0 ? CoopInventoryRules.DefaultSlots : slots));
            if (!readOnly)
            {
                if (lastSlots != slots || lastLobby != lobby)
                {
                    lastLobby = lobby;
                    lastSlots = slots;
                    slotsInput = null;
                }
                slotsInput = ui.Input(slotsInput ?? (slots == 0 ? CoopInventoryRules.DefaultSlots : slots).ToString(CultureInfo.InvariantCulture), 2);
                ui.BeginRow();
                if (ui.Button(L.T("Apply")) && int.TryParse(slotsInput, out int count) && count >= 1)
                    Set(Option.InventorySlots, count, lobby);
                if (ui.Button(L.T("Default")) && Set(Option.InventorySlots, 0, lobby)) slotsInput = null;
                ui.EndRow();
                ui.Label(L.T("Shrinking waits for occupied slots to empty."), GameUi.TextKind.Hint);
            }
            Number(ui, L.T("Shift-to-run speed"), Option.SprintSpeed, 25, lobby, readOnly, percent: true, minimum: 100);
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
            if (selected != null && !readOnly)
            {
                var item = items.First(entry => entry.id == selected);
                ui.Label(item.name);
                ui.Label(L.F("Default stack limit {0}", CoopInventoryRules.NativeStack(item.id)), GameUi.TextKind.Hint);
                stackInput = ui.Input(stackInput, 4);
                ui.BeginRow();
                if (ui.Button(L.T("Apply")) && int.TryParse(stackInput, out int amount) &&
                    CoopInventoryRules.SetStack(item.id, amount, lobby)) selected = null;
                if (ui.Button(L.T("Default")) && CoopInventoryRules.SetStack(item.id, CoopInventoryRules.NativeStack(item.id), lobby))
                    selected = null;
                ui.EndRow();
                if (ui.Button("‹ " + L.T("Item stack limits"))) selected = null;
                return;
            }
            ui.Label(L.T("Item stack limits"));
            if (ui.Button(L.T("Back to player settings")))
            {
                browsingStacks = false;
                ui.ScrollToTop();
                return;
            }
            ui.Label(L.T("Find an item"));
            search = ui.Input(search, 60);
            RefreshItems();
            int pages = Math.Max(1, (filtered.Length + PageSize - 1) / PageSize);
            ui.BeginRow();
            if (ui.Button("‹", 32f) && page > 0) { page--; ui.ScrollToTop(); }
            ui.Label($"{page + 1} / {pages}");
            if (ui.Button("›", 32f) && page + 1 < pages) { page++; ui.ScrollToTop(); }
            ui.EndRow();
            if (filtered.Length == 0) ui.Label(L.T("No matching items."), GameUi.TextKind.Hint);
            for (int i = page * PageSize; i < Math.Min(filtered.Length, (page + 1) * PageSize); i++)
            {
                var item = filtered[i];
                int limit = CoopInventoryRules.StackLimit(item.id, lobby);
                string label = $"{item.name} ×{limit}";
                if (readOnly || !CoopInventoryRules.CanEdit(item.id))
                    ui.Label(label, readOnly ? GameUi.TextKind.Body : GameUi.TextKind.Hint);
                else if (ui.Button(label))
                {
                    selected = item.id;
                    stackInput = limit.ToString(CultureInfo.InvariantCulture);
                    ui.ScrollToTop();
                }
            }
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
            string query = search.Trim();
            filtered = items.Where(item => item.name.IndexOf(query, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                item.id.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            page = 0;
        }

        private static void Number(CoopMenu.IMenuUi ui, string label, Option option, int step, bool lobby,
            bool readOnly, bool percent = false, int minimum = 1)
        {
            int value = Value(option, lobby);
            string display = value == 0 ? (option == Option.SprintSpeed ? L.T("Off") : L.T("Default"))
                : value.ToString(CultureInfo.InvariantCulture) + (percent ? "%" : "");
            ui.Label(label);
            if (readOnly) { ui.Label(display, GameUi.TextKind.Hint); return; }
            ui.BeginRow();
            if (ui.Button("−", 34f) && value > 0) Set(option, value <= minimum ? 0 : Math.Max(minimum, value - step), lobby);
            if (ui.Button(display, 100f) && value != 0) Set(option, 0, lobby);
            if (ui.Button("+", 34f) && value < Limit(option))
                Set(option, value == 0 ? (option == Option.SprintSpeed ? 150 : percent ? 100 : minimum) : Math.Min(Limit(option), value + step), lobby);
            ui.EndRow();
        }

        private static void Choice(CoopMenu.IMenuUi ui, string label, Option option, string first, string second, bool lobby, bool readOnly)
        {
            int value = Value(option, lobby);
            string current = value == 1 ? first : value == 2 ? second : L.T("Default");
            ui.Label(label);
            if (readOnly) { ui.Label(current, GameUi.TextKind.Hint); return; }
            if (ui.Button(current)) Set(option, (value + 1) % 3, lobby);
        }
    }
}

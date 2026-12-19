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
        private const float ApplyButtonWidth = 112f;
        private const float DefaultButtonWidth = 288f;
        private const float PartyControlsWidth = 288f;
        private static CoopDedicatedRules serverRules;
        private static bool browsingStacks;
        private static bool multiplierOpen;
        private static int stackMultiplier = CoopInventoryRules.MinMultiplier;
        private static int page, lastSlots = -1;
        private static bool lastLobby;
        private static string search = "", selected, stackInput = "", slotsInput;
        private static string stackAmountInput = "";
        private static string catalogLanguage, lastSearch;
        private static Option? editingValue;
        private static string valueInput;
        private static bool editingLobby;
        private static CoopDedicatedRules editingServerRules;
        private static (string id, string name)[] items = Array.Empty<(string, string)>();
        private static (string id, string name)[] filtered = Array.Empty<(string, string)>();

        internal static bool DrawTabs(CoopMenu.IMenuUi ui, bool compact = false)
        {
            float width = Math.Min(208f, compact ? (ui.ContentWidth - 36f) / 3f : (ui.ContentWidth - 60f) / 5f);
            int previousTab = tab;
            if (compact) ui.BeginRow();
            if (ui.Button(L.T("Resources"), width, tab == 0)) tab = 0;
            if (ui.Button(L.T("Pacing"), width, tab == 1)) tab = 1;
            if (ui.Button(L.T("Party"), width, tab == 2)) tab = 2;
            if (compact)
            {
                ui.EndRow();
                ui.BeginRow();
            }
            if (ui.Button(L.T("Player"), width, tab == 3)) { tab = 3; CloseStackLimits(ui); }
            if (tab != previousTab) { editingValue = null; ui.ScrollToTop(); }
            bool back = ui.Button("Back", width) && !CloseStackLimits(ui);
            if (back) editingValue = null;
            if (compact) ui.EndRow();
            return back;
        }

        internal static bool CloseStackLimits(CoopMenu.IMenuUi ui)
        {
            if (tab != 3 || !browsingStacks) return false;
            browsingStacks = false;
            multiplierOpen = false;
            selected = null;
            ui.ScrollToTop();
            return true;
        }

        internal static void Draw(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            if (readOnly || editingLobby != lobby || editingServerRules != serverRules)
            {
                editingValue = null;
                editingLobby = lobby;
                editingServerRules = serverRules;
            }
            ui.Label(serverRules != null ? L.T("Changes are saved to this server copy.") :
                lobby ? L.T("Defaults for worlds without their own settings.") :
                readOnly ? L.T("These rules are set by the host.") :
                CoopServerOperators.CanEditWorld ? L.T("Changes apply to everyone on this server.") :
                L.T("Changes are saved for this world."), GameUi.TextKind.Hint);
            ui.Space(6f);
            if (tab == 0)
            {
                ResourceNumber(ui, L.T("Fish per species per spot"), Option.FishStock, lobby, readOnly);
                ResourceNumber(ui, L.T("Fish refill interval (game hours)"), Option.FishHours, lobby, readOnly);
                ResourceNumber(ui, L.T("Fish added per refill"), Option.FishRefill, lobby, readOnly);
                ResourceNumber(ui, L.T("Beehive refill interval (minutes)"), Option.BeehiveMinutes, lobby, readOnly);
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
                ui.Space(8f);
                ui.Label(L.T("Production milestones"), GameUi.TextKind.Header);
                PartyToggle(ui, L.T("Track production milestones"), Option.ProductionMilestones, lobby, readOnly);
                PartyToggle(ui, L.T("Production speed bonuses"), Option.ProductionSpeedBonuses, lobby, readOnly);
                PartyToggle(ui, L.T("Include zombie workers"), Option.ZombieProductionBonuses, lobby, readOnly);
                foreach (var tier in CoopProductionMilestones.Tiers)
                    BonusRow(ui, L.F("Bonus at {0} units", tier.Units), tier.Setting, lobby, readOnly);
            }
            else if (tab == 2)
            {
                DrawParty(ui, lobby, readOnly);
            }
            else DrawPlayer(ui, lobby, readOnly);
            ui.Space(4f);
        }

        internal static void DrawServer(CoopMenu.IMenuUi ui, CoopDedicatedRules rules, bool readOnly)
        {
            serverRules = rules;
            try { Draw(ui, lobby: false, readOnly: readOnly); }
            finally { serverRules = null; }
        }

        private static int Read(Option option, bool lobby) =>
            serverRules != null ? serverRules.Values[(int)option] : Value(option, lobby);

        private static void ResourceNumber(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly)
        {
            bool percent = option == Option.Yield;
            int baseline = ResourceBaseline(option, lobby, serverRules?.Values);
            NumberRow(ui, label, option, lobby, readOnly, baseline, percent ? 25 : 1,
                percent ? 100 : baseline == 0 ? 0 : 1, percent);
        }

        private static string DefaultLabel(object value) => L.F("Default ({0})", value);

        private static void NumberRow(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly,
            int baseline, int step, int minimum, bool percent)
        {
            bool locked = Locked(option, lobby);
            int value = Read(option, lobby);
            bool sprint = option == Option.SprintSpeed;
            float valueWidth = sprint ? 144f : DefaultButtonWidth;
            string Format(int amount) => amount.ToString(CultureInfo.InvariantCulture) + (percent ? "%" : "");
            string defaultText = sprint ? L.T("Off") : baseline > 0 ? Format(baseline) : L.T("varies");
            string display = value > 0 ? Format(value) : sprint ? defaultText : DefaultLabel(defaultText);
            ui.BeginRow();
            ui.Label(label, GameUi.TextKind.Body, NumberLabelWidth(ui, valueWidth + 128f));
            if (readOnly || locked)
            {
                ui.Label(display, GameUi.TextKind.Hint, locked ? 192f : 0f);
                if (locked) ui.Label(L.T("Set in server config"), GameUi.TextKind.Hint);
            }
            else
            {
                int limit = Limit(option);
                baseline = Math.Min(limit, baseline);
                int current = value == 0 ? baseline : Math.Max(minimum, value);
                int lower = sprint && current <= minimum ? 0 : Math.Max(minimum, current - step);
                int higher = sprint && current == 0 ? 150 : Math.Min(limit, current + step);
                if (ui.Button("-", 64f, lower != current) && lower != current)
                    Change(option, lower == baseline ? 0 : lower, lobby);
                if (ui.Button(display, valueWidth))
                    ToggleNumberEditor(option, current == 0 && !sprint ? (int?)null : current);
                if (ui.Button("+", 64f, higher != current) && higher != current)
                    Change(option, higher == baseline ? 0 : higher, lobby);
            }
            ui.EndRow();
            DrawNumberEditor(ui, option, lobby, readOnly || locked, sprint ? 0 : minimum, 0, defaultText);
        }

        private static float NumberLabelWidth(CoopMenu.IMenuUi ui, float controlsWidth) =>
            Math.Min(560f, Math.Max(120f, ui.ContentWidth - controlsWidth - 36f));

        private static void BonusRow(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly)
        {
            int value = Read(option, lobby);
            bool locked = Locked(option, lobby);
            if (BeginPartyRow(ui, label, $"+{value}%", readOnly, locked))
            {
                if (ui.Button("-", 64f, enabled: value > 0)) Change(option, value - 1, lobby);
                if (ui.Button($"+{value}%", 144f)) ToggleNumberEditor(option, value);
                if (ui.Button("+", 64f, enabled: value < Limit(option))) Change(option, value + 1, lobby);
            }
            EndPartyRow(ui);
            int defaultBonus = Default(option);
            DrawNumberEditor(ui, option, lobby, readOnly || locked, 0, defaultBonus, $"+{defaultBonus}%");
        }

        private static void ToggleNumberEditor(Option option, int? value)
        {
            editingValue = editingValue == option ? (Option?)null : option;
            valueInput = value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        }

        private static void DrawNumberEditor(CoopMenu.IMenuUi ui, Option option, bool lobby, bool readOnly,
            int minimum, int defaultValue, string defaultText)
        {
            if (editingValue != option) return;
            if (readOnly)
            {
                editingValue = null;
                return;
            }

            ui.BeginRow();
            valueInput = ui.Input(valueInput, 9, CompactInputWidth);
            bool valid = int.TryParse(valueInput, NumberStyles.None, CultureInfo.InvariantCulture, out int amount) &&
                amount >= minimum && IsValidValue(option, amount);
            if (ui.Button(L.T("Apply"), ApplyButtonWidth, enabled: valid) && Change(option, amount, lobby)) editingValue = null;
            if (ui.ContentWidth < CompactInputWidth + ApplyButtonWidth + DefaultButtonWidth + 36f)
            {
                ui.EndRow();
                ui.BeginRow();
            }
            if (ui.Button(DefaultLabel(defaultText), DefaultButtonWidth) && Change(option, defaultValue, lobby)) editingValue = null;
            ui.EndRow();
        }

        private static bool Locked(Option option, bool lobby) =>
            serverRules == null && !lobby && CoopServerOperators.CanEditWorld && !CoopServerOperators.CanEdit(option);

        private static bool Change(Option option, int value, bool lobby) =>
            serverRules != null ? serverRules.SetOption(option, value) :
                !lobby && CoopServerOperators.CanEditWorld ? CoopServerOperators.SetOption(option, value) : Set(option, value, lobby);

        private static bool ChangeStack(string itemId, int value, bool lobby) =>
            serverRules != null ? serverRules.SetStack(itemId, value) :
                !lobby && CoopServerOperators.CanEditWorld ? CoopServerOperators.SetStack(itemId, value) : CoopInventoryRules.SetStack(itemId, value, lobby);

        private static bool ChangeStackMultiplier(int value, bool lobby) =>
            serverRules != null ? serverRules.SetStackMultiplier(value) :
                !lobby && CoopServerOperators.CanEditWorld ? CoopServerOperators.SetStackMultiplier(value) :
                CoopInventoryRules.SetStackMultiplier(value, lobby);

        private static bool ChangeStackAmount(int value, bool lobby) =>
            serverRules != null ? serverRules.SetAllStacks(value) :
                !lobby && CoopServerOperators.CanEditWorld ? CoopServerOperators.SetAllStacks(value) :
                CoopInventoryRules.SetAllStacks(value, lobby);

        private static bool BeginPartyRow(CoopMenu.IMenuUi ui, string label, string display, bool readOnly, bool locked)
        {
            ui.BeginRow();
            ui.Label(label, GameUi.TextKind.Body, Math.Max(120f, ui.ContentWidth - PartyControlsWidth - 24f));
            ui.BeginRow(PartyControlsWidth);
            if (readOnly || locked)
            {
                ui.Label(display, GameUi.TextKind.Emphasis, locked ? 76f : PartyControlsWidth);
                if (locked) ui.Label(L.T("Set in server config"), GameUi.TextKind.Hint, 200f);
            }
            return !readOnly && !locked;
        }

        private static void EndPartyRow(CoopMenu.IMenuUi ui)
        {
            ui.EndRow();
            ui.EndRow();
        }

        private static void PartyToggle(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly)
        {
            int value = Read(option, lobby);
            bool teleport = option == Option.Teleport;
            bool economy = option == Option.SharedEconomy;
            bool on = value == 1 || teleport && value == 0 && CoopPartyTools.AllowPlayerTeleport ||
                economy && value == 0 && CoopSharedGems.Shared;
            if (BeginPartyRow(ui, label, L.T(on ? "On" : "Off"), readOnly, Locked(option, lobby)))
            {
                if (ui.Button("Off", 138f, !on) && on) Change(option, teleport || economy ? 2 : 0, lobby);
                if (ui.Button("On", 138f, on) && !on) Change(option, 1, lobby);
            }
            EndPartyRow(ui);
        }

        private static void PartyPercentage(CoopMenu.IMenuUi ui, string label, Option option, bool lobby, bool readOnly)
        {
            const int step = 25;
            int value = Read(option, lobby);
            int limit = Limit(option);
            bool locked = Locked(option, lobby);
            string display = value == 0 ? L.T("Off") : value.ToString(CultureInfo.InvariantCulture) + "%";
            if (BeginPartyRow(ui, label, display, readOnly, locked))
            {
                if (ui.Button("-", 58f, selected: value > 0, enabled: value > 0)) Change(option, value - step, lobby);
                if (ui.Button(display, 148f)) ToggleNumberEditor(option, value);
                if (ui.Button("+", 58f, selected: value < limit, enabled: value < limit)) Change(option, value + step, lobby);
            }
            EndPartyRow(ui);
            DrawNumberEditor(ui, option, lobby, readOnly || locked, 0, 0, L.T("Off"));
        }

        private static void DrawParty(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            int mode = Read(Option.LeaderOnly, lobby);
            bool singleLeader = lobby || serverRules != null
                ? mode == 1 || mode == 0 && CoopPartyRules.DefaultLeaderOnly : CoopPartyRules.LeaderOnly;
            if (BeginPartyRow(ui, L.T("Who can advance the story?"), L.T(singleLeader ? "Leader Only" : "Anyone"),
                readOnly, Locked(Option.LeaderOnly, lobby)))
            {
                if (ui.Button("Leader Only", 138f, singleLeader) && !singleLeader) Change(Option.LeaderOnly, 1, lobby);
                if (ui.Button("Anyone", 138f, !singleLeader) && singleLeader) Change(Option.LeaderOnly, 2, lobby);
            }
            EndPartyRow(ui);
            ui.Space(12f);
            ui.Label(L.T("Crew options"), GameUi.TextKind.Header);
            PartyToggle(ui, L.T("Help with active work"), Option.HelpWithWork, lobby, readOnly);
            PartyToggle(ui, L.T("Town orders for the crew"), Option.CrewOrders, lobby, readOnly);
            PartyPercentage(ui, L.T("Shop stock and cash per guest"), Option.ShopStockIncrease, lobby, readOnly);
            PartyToggle(ui, L.T("Battle difficulty by participants"), Option.PartyBattleDifficulty, lobby, readOnly);
            PartyToggle(ui, L.T("Extra morgue deliveries"), Option.CrewMorgue, lobby, readOnly);
            PartyToggle(ui, L.T("Meals for the crew"), Option.CrewMeals, lobby, readOnly);
            PartyToggle(ui, L.T("Crew achievements"), Option.CrewAchievements, lobby, readOnly);
            PartyToggle(ui, L.T("Achievement gameplay rewards"), Option.CrewAchievementRewards, lobby, readOnly);
            ui.Label(L.T("Rewards add 1 town happiness for each new crew achievement."), GameUi.TextKind.Hint);
            ui.Space(12f);

            PartyToggle(ui, L.T("Guest teleport to party members"), Option.Teleport, lobby, readOnly);
            ui.Label(L.T("Guests can use Go to from the Co-op pause menu when both players are free of cutscenes, combat, and sleep."), GameUi.TextKind.Hint);
            ui.Space(12f);
            PartyPercentage(ui, L.T("Quest turn-in increase per extra player"), Option.QuestTurnInIncrease, lobby, readOnly);
            ui.Label(L.T("Applies to 30 quest turn-ins. One player pays for the party."), GameUi.TextKind.Hint);
            ui.Space(12f);

            if (serverRules != null)
            {
                PartyToggle(ui, L.T("Shared money and tech points"), Option.SharedEconomy, lobby, readOnly);
                return;
            }
            int economy = lobby ? Read(Option.SharedEconomy, lobby: true) : 0;
            bool sharing = economy == 0 ? CoopSharedGems.Shared : economy == 1;
            BeginPartyRow(ui, L.T("Shared money and tech points"), L.T(sharing ? "On" : "Off"), true, false);
            EndPartyRow(ui);
            if (CoopSession.IsServerAvatar(Unity.Netcode.NetworkManager.ServerClientId))
                ui.Label(L.T("Change this in server config and restart."), GameUi.TextKind.Hint);
            else ui.Label(L.T("Separate balances are coming soon."), GameUi.TextKind.Hint);
        }

        private static void DrawPlayer(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            if (browsingStacks)
            {
                DrawStacks(ui, lobby, readOnly);
                return;
            }
            int slots = Read(Option.InventorySlots, lobby);
            bool editSlots = !readOnly && !Locked(Option.InventorySlots, lobby);
            ui.BeginRow();
            ui.Label(L.F("Inventory slots ({0})", slots == 0 ? CoopInventoryRules.DefaultSlots : slots),
                GameUi.TextKind.Body, NumberLabelWidth(ui, CompactInputWidth + ApplyButtonWidth + DefaultButtonWidth));
            if (editSlots)
            {
                if (lastSlots != slots || lastLobby != lobby)
                {
                    lastLobby = lobby;
                    lastSlots = slots;
                    slotsInput = null;
                }
                slotsInput = ui.Input(slotsInput ?? (slots == 0 ? CoopInventoryRules.DefaultSlots : slots).ToString(CultureInfo.InvariantCulture),
                    2, CompactInputWidth);
                if (ui.Button(L.T("Apply"), ApplyButtonWidth) && int.TryParse(slotsInput, out int count) && count >= 1)
                    Change(Option.InventorySlots, count, lobby);
                if (ui.Button(DefaultLabel(CoopInventoryRules.DefaultSlots), DefaultButtonWidth) && Change(Option.InventorySlots, 0, lobby)) slotsInput = null;
            }
            else if (Locked(Option.InventorySlots, lobby)) ui.Label(L.T("Set in server config"), GameUi.TextKind.Hint);
            ui.EndRow();
            if (editSlots) ui.Label(L.T("Shrinking waits for occupied slots to empty."), GameUi.TextKind.Hint);
            NumberRow(ui, L.T("Shift-to-run speed"), Option.SprintSpeed, lobby, readOnly, 0, 25, 100, percent: true);
            if (ui.Button(L.T("Item stack limits")))
            {
                browsingStacks = true;
                selected = null;
                stackAmountInput = "";
                page = 0;
                ui.ScrollToTop();
            }
        }

        private static void DrawStacks(CoopMenu.IMenuUi ui, bool lobby, bool readOnly)
        {
            ui.Label(L.T("Item stack limits"));
            if (!readOnly)
            {
                DrawStackMultiplier(ui, lobby);
                DrawStackAmount(ui, lobby);
            }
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
                int limit = serverRules != null ? serverRules.Stack(item.id) : CoopInventoryRules.StackLimit(item.id, lobby);
                string label = $"{item.name} ×{limit}";
                if (serverRules == null && !lobby && CoopServerOperators.CanEditWorld && !CoopServerOperators.CanEdit(item.id))
                {
                    ui.BeginRow();
                    ui.Label(label);
                    ui.Label(L.T("Set in server config"), GameUi.TextKind.Hint);
                    ui.EndRow();
                    continue;
                }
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

        private static void DrawStackMultiplier(CoopMenu.IMenuUi ui, bool lobby)
        {
            ui.Label(L.T("Stack multiplier"));
            ui.BeginRow();
            if (ui.Button($"{stackMultiplier}×  {(multiplierOpen ? "^" : "v")}", 120f)) multiplierOpen = !multiplierOpen;
            if (ui.Button(L.T("Apply to all"), 220f) && ChangeStackMultiplier(stackMultiplier, lobby))
            {
                selected = null;
                multiplierOpen = false;
            }
            ui.EndRow();
            if (multiplierOpen)
            {
                for (int first = CoopInventoryRules.MinMultiplier; first <= CoopInventoryRules.MaxMultiplier; first += 3)
                {
                    ui.BeginRow();
                    for (int value = first; value < first + 3 && value <= CoopInventoryRules.MaxMultiplier; value++)
                        if (ui.Button($"{value}×", 104f, selected: value == stackMultiplier))
                        {
                            stackMultiplier = value;
                            multiplierOpen = false;
                        }
                    ui.EndRow();
                }
            }
            ui.Label(L.T("Multiplies the default limit of every editable item."), GameUi.TextKind.Hint);
            ui.Space(8f);
        }

        private static void DrawStackAmount(CoopMenu.IMenuUi ui, bool lobby)
        {
            ui.Label(L.F("Fixed stack limit (1–{0})", CoopInventoryRules.MaxStack));
            ui.BeginRow();
            stackAmountInput = ui.Input(stackAmountInput, 9, 120f);
            bool valid = int.TryParse(stackAmountInput, NumberStyles.None, CultureInfo.InvariantCulture, out int amount) &&
                amount >= 1 && amount <= CoopInventoryRules.MaxStack;
            if (ui.Button(L.T("Apply amount to all"), 220f, enabled: valid) && ChangeStackAmount(amount, lobby))
                selected = null;
            ui.EndRow();
            ui.Space(8f);
        }

        private static void DrawStackLimit(CoopMenu.IMenuUi ui, string itemId, bool lobby)
        {
            ui.BeginRow();
            stackInput = ui.Input(stackInput, 4, CompactInputWidth);
            if (ui.Button(L.T("Apply"), ApplyButtonWidth) && int.TryParse(stackInput, out int amount))
                ChangeStack(itemId, amount, lobby);
            int native = CoopInventoryRules.NativeStack(itemId);
            if (ui.Button(DefaultLabel(native), DefaultButtonWidth) && ChangeStack(itemId, native, lobby))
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

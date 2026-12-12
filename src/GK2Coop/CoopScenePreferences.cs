using BepInEx.Configuration;

namespace GK2Coop
{
    internal static class CoopScenePreferences
    {
        private static ConfigEntry<bool> askBeforeTeleport, neverTeleport, ownPace, stayOnTimeout, regroup;

        internal static bool AskBeforeTeleport
        {
            get => askBeforeTeleport.Value;
            set => askBeforeTeleport.Value = value;
        }

        internal static bool NeverTeleport => neverTeleport.Value;
        internal static bool OwnPace => ownPace.Value;
        internal static bool StayOnTimeout => stayOnTimeout.Value;
        internal static bool Regroup => regroup.Value && !NeverTeleport;

        internal static void Bind(ConfigFile config)
        {
            askBeforeTeleport = config.Bind("Coop", "AskBeforeSceneTeleport", true, "Ask before travelling for another player's story scene.");
            neverTeleport = config.Bind("Coop", "NeverTeleportForScenes", false, "Stay where you are for shared cutscenes. Nearby scenes can play until they require travel.");
            ownPace = config.Bind("Coop", "WatchScenesAtOwnPace", false, "Watch a personal replay and advance dialogue at your own pace. Story choices are shared.");
            stayOnTimeout = config.Bind("Coop", "StayWhenScenePromptExpires", false, "Stay where you are if a cutscene invitation expires.");
            regroup = config.Bind("Coop", "RegroupAfterWatchingScenes", true, "Let shared scenes regroup you at the story leader's ending.");
        }

        internal static void Draw(CoopMenu.IMenuUi ui)
        {
            ui.Label(L.T("These settings apply only to you."), GameUi.TextKind.Hint);
            Toggle(ui, L.T("Never teleport for cutscenes"), neverTeleport);
            if (NeverTeleport) ui.Label(L.T("Nearby scenes can play where you are."), GameUi.TextKind.Hint);
            Toggle(ui, L.T("Watch at my own pace"), ownPace);
            if (OwnPace) ui.Label(L.T("Advance dialogue yourself. Story choices are shared."), GameUi.TextKind.Hint);
            Toggle(ui, L.T("Ask before cutscene travel"), askBeforeTeleport, !NeverTeleport);
            Toggle(ui, L.T("Stay if the timer runs out"), stayOnTimeout, !NeverTeleport && AskBeforeTeleport);
            Toggle(ui, L.T("Regroup after cutscenes"), regroup, !NeverTeleport);
        }

        private static void Toggle(CoopMenu.IMenuUi ui, string label, ConfigEntry<bool> setting, bool enabled = true)
        {
            if (ui.Button(L.F("{0} · {1}", label, setting.Value ? L.T("On") : L.T("Off")), enabled: enabled))
                setting.Value = !setting.Value;
        }
    }
}

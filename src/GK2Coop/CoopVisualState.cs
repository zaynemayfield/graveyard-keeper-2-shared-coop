using System;
using BepInEx.Logging;
using LazyBearTechnology;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopVisualState
    {
        internal static bool Enabled { get; set; } = true;
        private static ManualLogSource log;
        private static int repairs;
        internal static void Init(ManualLogSource source) { log = source; }
        internal static void ResetSession() { repairs = 0; }
        internal static string Describe()
        {
            var controller = MainGame.Instance == null ? null : MainGame.PlayerController;
            return "roaming appearance: armor view=" + CoopDiagnostics.GetMember(controller, "isArmorViewActive") + ", resets=" + repairs;
        }
        internal static void Tick()
        {
            if (!Enabled || NetworkManager.Singleton?.IsListening != true || MainGame.Instance?.GameSave == null) return;
            var player = MainGame.PlayerController;
            if (player == null || !player.IsControlsEnabled ||
                CoopSceneShare.StoryOwnsScreen || GameUi.InCinematic || CoopPartyCombat.Participating) return;
            try
            {
                if (LazySingleton<FightingGameController>.Instance.CurrentFightState != FightState.Disabled ||
                    !(CoopDiagnostics.GetMember(player, "isArmorViewActive") is bool active) || !active) return;
                // Armour view swaps the character preset and animation layers. After a shared
                // battle/story leaves it set, gathering can animate the armour rig incorrectly.
                player.SetArmorView(false);
                repairs++;
                log.LogInfo("Roaming appearance: restored the player preset and normal animation layers after combat.");
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("Roaming appearance recovery disabled: " + Plugin.Unwrap(ex).Message); }
        }
    }
}

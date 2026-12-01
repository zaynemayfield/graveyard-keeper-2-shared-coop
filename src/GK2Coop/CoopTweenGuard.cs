using System;
using BepInEx.Logging;
using DG.Tweening;
using HarmonyLib;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>Keep a stale animation cleanup entry from interrupting the game's UI updates.</summary>
    internal static class CoopTweenGuard
    {
        private static AccessTools.FieldRef<Tween, int> activeId;
        private static bool installed;
        private static int stale;
        internal static void Reset() => stale = 0;
        internal static string Describe() => "animation cleanup: stale entries skipped=" + stale;

        internal static void Install(Harmony harmony, ManualLogSource log)
        {
            try
            {
                Type manager = typeof(Tween).Assembly.GetType("DG.Tweening.Core.TweenManager", throwOnError: true);
                activeId = AccessTools.FieldRefAccess<Tween, int>("activeId");
                var despawn = AccessTools.Method(manager, "Despawn", new[] { typeof(Tween), typeof(bool) });
                var remove = AccessTools.Method(manager, "RemoveActiveTween", new[] { typeof(Tween) });
                harmony.Patch(despawn, prefix: new HarmonyMethod(typeof(CoopTweenGuard), nameof(DespawnPrefix)));
                harmony.Patch(remove, prefix: new HarmonyMethod(typeof(CoopTweenGuard), nameof(RemovePrefix)));
                installed = true;
            }
            catch (Exception ex)
            {
                log.LogWarning("Animation cleanup guard unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static bool DespawnPrefix(Tween t, bool modifyActiveLists, Tween[] ____activeTweens) =>
            !modifyActiveLists || CheckSlot(t, ____activeTweens);

        private static bool RemovePrefix(Tween t, Tween[] ____activeTweens) =>
            CheckSlot(t, ____activeTweens);

        private static bool CheckSlot(Tween tween, Tween[] activeTweens)
        {
            if (!installed || NetworkManager.Singleton?.IsListening != true) return true;
            // DOTween flags tweens inactive before draining its kill list. Slot ownership
            // distinguishes a pending kill from an entry that has already been removed.
            if (tween != null)
            {
                int slot = activeId(tween);
                if (activeTweens != null && slot >= 0 && slot < activeTweens.Length &&
                    ReferenceEquals(activeTweens[slot], tween)) return true;
            }
            stale++;
            return false;
        }
    }
}

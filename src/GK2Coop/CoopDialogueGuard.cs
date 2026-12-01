using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopDialogueGuard
    {
        private static ManualLogSource log;
        private static int wrapped, duplicates;
        private static AccessTools.FieldRef<UISpeechBubble, Action> reuseCallback;
        private static Dictionary<int, UISpeechBubble> activeBubbles;
        private static readonly Queue<Action> pendingReuse = new Queue<Action>();
        private static bool drainingReuse;
        internal static bool Enabled { get; set; } = true;
        internal static void Init(ManualLogSource source) { log = source; }
        internal static string Describe() => "dialogue callbacks: wrapped=" + wrapped + ", duplicate completions suppressed=" + duplicates;
        internal static void Install(Harmony harmony)
        {
            if (!Enabled) return;
            try
            {
                var method = typeof(UISpeechBubble).GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
                    .Single(m => m.Name == "ShowMessage" && m.GetParameters().Any(p => p.Name == "setVoiceParameters"));
                reuseCallback = AccessTools.FieldRefAccess<UISpeechBubble, Action>("onDisappearedForReusingBubbles");
                activeBubbles = (Dictionary<int, UISpeechBubble>)AccessTools.Field(typeof(UISpeechBubble), "activeBubbles").GetValue(null);
                harmony.Patch(method, prefix: new HarmonyMethod(typeof(CoopDialogueGuard), nameof(ShowPrefix)),
                    postfix: new HarmonyMethod(typeof(CoopDialogueGuard), nameof(ShowPostfix)));
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("Dialogue callback guard disabled: " + Plugin.Unwrap(ex).Message); }
        }
        private static void ShowPrefix(int speakerId, bool forceCreateNewBubbleInsteadReuse, ref Action onDisappeared, out Action __state)
        {
            __state = null;
            if (!Enabled || NetworkManager.Singleton?.IsListening != true) return;
            if (UISpeechBubble.canReuseBubbles && !forceCreateNewBubbleInsteadReuse &&
                activeBubbles.TryGetValue(speakerId, out UISpeechBubble bubble) && bubble != null)
            {
                // Reusing the slot invokes its old callback inside ShowMessage. If that
                // callback starts another line, the outer ShowMessage overwrites it.
                __state = reuseCallback(bubble);
                reuseCallback(bubble) = null;
            }
            if (onDisappeared == null) return;
            Action original = onDisappeared;
            int completed = 0;
            wrapped++;
            // Native bubble reuse invokes its previous callback before replacing it. A callback
            // that starts another line for that same speaker otherwise invokes itself recursively.
            onDisappeared = () =>
            {
                if (Interlocked.Exchange(ref completed, 1) != 0) { duplicates++; return; }
                original();
            };
        }

        private static void ShowPostfix(Action __state)
        {
            if (__state != null) pendingReuse.Enqueue(__state);
            if (drainingReuse || pendingReuse.Count == 0) return;
            drainingReuse = true;
            try
            {
                // Finish callbacks after the replacement is installed. A callback can
                // replace it again, so drain new completions without recursing.
                while (pendingReuse.Count > 0) pendingReuse.Dequeue().Invoke();
            }
            finally
            {
                pendingReuse.Clear();
                drainingReuse = false;
            }
        }
    }
}

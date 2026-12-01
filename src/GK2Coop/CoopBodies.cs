using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;

namespace GK2Coop
{
    /// <summary>
    /// The player bodies in the loaded scenes, kept as the game makes them. Looking them up with
    /// <c>Resources.FindObjectsOfTypeAll</c> goes through every object in memory: 8 to 11 ms each
    /// time in a day-18 world, and five parts of the mod did it every second (a hitch every
    /// second). The game prepares every body it uses through <c>PlayerPhysicalBody.Init</c> /
    /// <c>PrepareForGame</c> / <c>InitNetworkPlayer</c>; a body is noted there. The full search
    /// is still made once after each scene load, in case a body came another way, and every
    /// two seconds if the game no longer has those methods.
    /// </summary>
    internal static class CoopBodies
    {
        private static ManualLogSource log;
        private static readonly List<PlayerPhysicalBody> known = new List<PlayerPhysicalBody>();
        private static bool hooked;
        private static bool searchDue = true;
        private static float nextSearch;
        private static int searches;
        private static AccessTools.FieldRef<Collider> reachabilityCollider;
        private static readonly List<Tuple<Collider, Collider>> passThrough = new List<Tuple<Collider, Collider>>();

        internal static void RefreshCollisions()
        {
            if (NetworkManager.Singleton?.IsListening != true) { ResetCollisions(); return; }
            Component[] bodies = All();
            for (int i = 0; i < bodies.Length; i++)
                for (int j = i + 1; j < bodies.Length; j++)
                    foreach (Collider a in bodies[i].GetComponentsInChildren<Collider>(true))
                        foreach (Collider b in bodies[j].GetComponentsInChildren<Collider>(true))
                        {
                            if (a.isTrigger || b.isTrigger || !a.enabled || !b.enabled || !a.gameObject.activeInHierarchy || !b.gameObject.activeInHierarchy) continue;
                            // Only pairs owned by different players: walls, floors, interaction
                            // triggers and combat targets retain their native collision rules.
                            if (Physics.GetIgnoreCollision(a, b)) continue;
                            Physics.IgnoreCollision(a, b, true);
                            if (!passThrough.Exists(pair => pair.Item1 == a && pair.Item2 == b || pair.Item1 == b && pair.Item2 == a))
                                passThrough.Add(Tuple.Create(a, b));
                        }
            passThrough.RemoveAll(pair => pair.Item1 == null || pair.Item2 == null);
        }

        internal static void ResetCollisions()
        {
            foreach (var pair in passThrough)
                if (pair.Item1 != null && pair.Item2 != null) Physics.IgnoreCollision(pair.Item1, pair.Item2, false);
            passThrough.Clear();
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            SceneManager.sceneLoaded += (scene, mode) => searchDue = true;
            try
            {
                var postfix = new HarmonyMethod(typeof(CoopBodies), nameof(Seen));
                harmony.Patch(AccessTools.Method(typeof(PlayerPhysicalBody), nameof(PlayerPhysicalBody.Init)), postfix: postfix);
                harmony.Patch(AccessTools.Method(typeof(PlayerPhysicalBody), nameof(PlayerPhysicalBody.PrepareForGame)), postfix: postfix);
                harmony.Patch(AccessTools.Method(typeof(PlayerPhysicalBody), nameof(PlayerPhysicalBody.InitNetworkPlayer)), postfix: postfix);
                hooked = true;
                log.LogInfo("Player bodies: followed as the game prepares them.");
            }
            catch (Exception ex)
            {
                hooked = false;
                log.LogWarning("Player bodies: could not follow the game's bodies (" + ex.Message + "); searching for them every 2 s instead.");
            }
            try
            {
                var localOnly = new HarmonyMethod(typeof(CoopBodies), nameof(StoryZoneUsesLocalBody));
                harmony.Patch(AccessTools.Method(typeof(GDZone), "OnTriggerEnter"), prefix: localOnly);
                harmony.Patch(AccessTools.Method(typeof(GDZone), "OnTriggerExit"), prefix: localOnly);
            }
            catch (Exception ex)
            {
                log.LogWarning("Story zone body filtering unavailable: " + Plugin.Unwrap(ex).Message);
            }
            try
            {
                reachabilityCollider = AccessTools.StaticFieldRefAccess<Collider>(
                    AccessTools.Field(typeof(PlayerColliderTester), "thisCollider"));
                harmony.Patch(AccessTools.DeclaredMethod(typeof(PlayerColliderTester), nameof(PlayerColliderTester.IsPositionReachable)),
                    prefix: new HarmonyMethod(typeof(CoopBodies), nameof(UseActingPlayerCollider)));
            }
            catch (Exception ex)
            {
                log.LogWarning("Player work reachability binding unavailable: " + Plugin.Unwrap(ex).Message);
            }
        }

        private static void UseActingPlayerCollider()
        {
            if (NetworkManager.Singleton?.IsListening != true || MainGame.Instance == null) return;
            var body = MainGame.PlayerController?.PhysicalBody;
            if (body == null) return;
            // The native test collider is static. A remote avatar can overwrite it
            // on spawn and leave it pointing to a destroyed object on disconnect.
            ref Collider current = ref reachabilityCollider();
            if (current != null && current.transform.IsChildOf(body.transform)) return;
            var tester = body.GetComponentInChildren<PlayerColliderTester>();
            if (tester != null && tester.TryGetComponent<Collider>(out var local)) current = local;
        }

        private static bool StoryZoneUsesLocalBody(Collider collision)
        {
            if (NetworkManager.Singleton?.IsListening != true || collision.gameObject.layer != 10) return true;
            var enteringBody = collision.GetComponentInParent<PlayerPhysicalBody>();
            var localBody = MainGame.Instance == null ? null : MainGame.PlayerController?.PhysicalBody;
            // Each player's own body fires the story trigger on their PC. Its remote
            // avatars must not change another player's inside/outside state.
            return enteringBody == null || localBody == null || enteringBody == localBody;
        }

        private static void Seen(PlayerPhysicalBody __instance)
        {
            if ((object)__instance != null && !known.Contains(__instance))
            {
                known.Add(__instance);
            }
        }

        /// <summary>
        /// The live player bodies in the loaded scenes, active or not (a new array: callers may
        /// destroy bodies while they go through it).
        /// </summary>
        internal static Component[] All()
        {
            float now = Time.unscaledTime;
            if (searchDue || (!hooked && now >= nextSearch))
            {
                searchDue = false;
                nextSearch = now + 2f;
                Search();
            }
            known.RemoveAll(body => body == null || !body.gameObject.scene.IsValid());
            var bodies = new Component[known.Count];
            for (int i = 0; i < known.Count; i++)
            {
                bodies[i] = known[i];
            }
            return bodies;
        }

        private static void Search()
        {
            searches++;
            foreach (PlayerPhysicalBody body in Resources.FindObjectsOfTypeAll<PlayerPhysicalBody>())
            {
                if (body != null && body.gameObject.scene.IsValid() && !known.Contains(body))
                {
                    known.Add(body);
                }
            }
        }

        internal static string Describe()
        {
            return "bodies: known=" + known.Count + ", searches=" + searches + ", followed=" + hooked;
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using Unity.Netcode;
using UnityEngine;

namespace GK2Coop
{
    internal static class CoopConcurrentWork
    {
        private static readonly Dictionary<WgoData, (CraftElementBase Job, ulong Player, float Until)> active =
            new Dictionary<WgoData, (CraftElementBase, ulong, float)>();

        internal static bool Eligible(WgoData station) =>
            station?.Definition?.interactionType == WGODef.InteractionType.Craft &&
            !station.Definition.isAutoCrafter && station.Worker is not ZombieWgoData &&
            station.CraftComponent is { IsManualActualCraftable: true } craft &&
            craft.CurrentCraftElement is CraftElement { IsStarted: true, Def: CraftDef recipe } &&
            !recipe.isStarCraft && !recipe.isAutopsyCraft && string.IsNullOrEmpty(recipe.replaceWgoId);

        internal static bool CanReach(ulong player, WgoData station) =>
            CoopSceneSync.TryGetLocation(player, out string scene, out Vector3 position)
                ? scene == station.WorldId && Vector3.Distance(position, station.Position) <= 8f
                : CoopCraftSync.CanReach(player, station);

        internal static bool Allow(WgoData station, ulong player)
        {
            if (!Eligible(station)) return true;
            // Both keepers use their native tool cycle and energy. The station still owns
            // the only job, so progress is additive and the output is produced once.
            if (CoopWorldSettings.Value(CoopWorldSettings.Option.HelpWithWork) != 0) return true;
            float now = Time.unscaledTime;
            var job = station.CraftComponent.CurrentCraftElement;
            if (active.TryGetValue(station, out var last) && ReferenceEquals(last.Job, job) &&
                last.Player != player && last.Until > now &&
                NetworkManager.Singleton.ConnectedClientsIds.Contains(last.Player)) return false;
            active[station] = (job, player, now + 1.2f);
            return true;
        }

        internal static void Reset() => active.Clear();
    }
}

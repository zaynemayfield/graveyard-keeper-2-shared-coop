using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Logging;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    internal static class CoopZombieProgress
    {
        internal const string BuyMessage = "GK2Coop.ZombieTalentBuy.v1";
        internal const string ProgressMessage = "GK2Coop.ZombieProgress.v1";
        internal const int MaxGrant = 9999;
        private const int MaxPayload = 64 * 1024;
        private static readonly HashSet<SGuid> dirty = new HashSet<SGuid>();
        private static readonly Dictionary<SGuid, Progress> received = new Dictionary<SGuid, Progress>();
        private static ManualLogSource log;
        private static HashSet<string> talentPerks;
        private static bool installed;
        internal static bool Available => installed && CoopZombieSync.Enabled;
        private static bool Live => Available && NetworkManager.Singleton?.IsListening == true &&
            MainGame.Instance?.gameState == MainGame.GameState.InGame;

        [Serializable]
        private sealed class Progress
        {
            public int Red, Green, Blue;
            public Branch[] Talents;
            public string[] Disabled;
            public string[] TalentPerks;
        }

        [Serializable]
        private sealed class Branch
        {
            public string Id;
            public int Mastery;
            public string[] Unlocked;
        }

        internal static void Install(Harmony harmony, ManualLogSource source)
        {
            log = source;
            try
            {
                var type = typeof(ZombieWgoData);
                var changed = new HarmonyMethod(typeof(CoopZombieProgress), nameof(Changed));
                harmony.Patch(AccessTools.Method(type, nameof(ZombieWgoData.PurchaseTalentLevelUp)),
                    prefix: new HarmonyMethod(typeof(CoopZombieProgress), nameof(BuyPrefix)), postfix: changed);
                harmony.Patch(AccessTools.Method(type, nameof(ZombieWgoData.DoTechPointsReward)),
                    postfix: new HarmonyMethod(typeof(CoopZombieProgress), nameof(PointsChanged)));
                harmony.Patch(AccessTools.Method(type, nameof(ZombieWgoData.RespecSpentTalents)), postfix: changed);
                harmony.Patch(AccessTools.Method(type, nameof(ZombieWgoData.CheckRedSkulls)), postfix: changed);
                installed = true;
            }
            catch (Exception ex) { log.LogWarning("Zombie progression sync unavailable: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void Reset()
        {
            dirty.Clear();
            received.Clear();
            talentPerks = null;
        }

        internal static IEnumerable<ZombieWgoData> Zombies()
        {
            var system = MainGame.Instance?.GameSave?.zombieSystemData;
            if (system == null) return Enumerable.Empty<ZombieWgoData>();
            return system.zombieOnSceneWgoIds.Select(system.GetZombie).Concat(system.zombieDrops)
                .Where(zombie => zombie?.ZombieItem?.IsEmpty == false).Distinct();
        }

        internal static ZombieWgoData Find(string id) => Guid.TryParse(id, out var guid)
            ? MainGame.Instance?.GameSave?.zombieSystemData?.GetZombie(new SGuid(guid)) : null;

        internal static bool CanGrant(ZombieWgoData zombie, int red, int green, int blue) => zombie?.ZombieItem?.IsEmpty == false &&
            red >= 0 && red <= MaxGrant && green >= 0 && green <= MaxGrant && blue >= 0 && blue <= MaxGrant &&
            (red > 0 || green > 0 || blue > 0) && zombie.techRed <= int.MaxValue - red &&
            zombie.techGreen <= int.MaxValue - green && zombie.techBlue <= int.MaxValue - blue;

        internal static bool Grant(string id, int red, int green, int blue)
        {
            if (!Live || !NetworkManager.Singleton.IsHost) return false;
            var zombie = Find(id);
            if (!CanGrant(zombie, red, green, blue)) return false;
            zombie.DoTechPointsReward(zombie.AttachedWgoData ?? zombie, red, green, blue);
            log.LogInfo($"Granted zombie {id} points (red {red}, green {green}, blue {blue}).");
            return true;
        }

        private static bool BuyPrefix(ZombieWgoData __instance, TalentLevelUpDef def, bool free)
        {
            if (!Live) return true;
            var network = NetworkManager.Singleton;
            if (network.IsHost) return free || CanBuy(__instance, def);
            if (!free && CanBuy(__instance, def) && CoopSession.Welcomed)
            {
                using var writer = new FastBufferWriter(200, Allocator.Temp);
                writer.WriteValueSafe(new FixedString64Bytes(__instance.UniqueId.Id));
                writer.WriteValueSafe(new FixedString128Bytes(def.id));
                network.CustomMessagingManager.SendNamedMessage(BuyMessage, NetworkManager.ServerClientId, writer,
                    NetworkDelivery.ReliableSequenced);
            }
            return false;
        }

        private static bool CanBuy(ZombieWgoData zombie, TalentLevelUpDef def) => zombie != null && def?.isZombiePerk == true &&
            zombie.GetTalentBranch(def.talentId) != null && zombie.techRed >= def.techRed && zombie.techGreen >= def.techGreen &&
            zombie.techBlue >= def.techBlue && zombie.GetLevelUpState(def) == TalentLevelUpDef.State.Available;

        internal static void ReceiveBuy(ulong sender, FastBufferReader reader)
        {
            if (!Live || !NetworkManager.Singleton.IsHost || !CoopSession.IsKnownGuest(sender)) return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes id);
                reader.ReadValueSafe(out FixedString128Bytes talent);
                var zombie = Find(id.ToString());
                var def = GameBalance.Me.GetDataOrNull<TalentLevelUpDef>(talent.ToString());
                if (CanBuy(zombie, def) && CanReach(sender, zombie)) zombie.PurchaseTalentLevelUp(def);
                else if (zombie != null) Send(zombie, sender);
            }
            catch (Exception ex) { log.LogWarning("Zombie talent purchase failed: " + Plugin.Unwrap(ex).Message); }
        }

        private static bool CanReach(ulong sender, ZombieWgoData zombie)
        {
            var player = CoopDropSync.ResolvePlayerDataFor(sender) as PlayerData;
            string scene = CoopSceneSync.SceneOf(sender);
            if (player == null || string.IsNullOrEmpty(scene)) return false;
            var data = MainGame.WorldData.GetGameSceneDataById(scene);
            var drop = data?.droppedItems.Find(item => item.UniqueId == zombie.UniqueId && !item.IsRemoving);
            if (drop != null) return (drop.Position - player.position.Value).sqrMagnitude <= 64f;
            if (zombie.WorldId != scene || !MainGame.ZombieSystemData.zombieOnSceneWgoIds.Contains(zombie.UniqueId)) return false;
            if ((zombie.Position - player.position.Value).sqrMagnitude <= 64f) return true;
            var station = zombie.AttachedWgoData;
            return station?.WorldId == scene && (station.Position - player.position.Value).sqrMagnitude <= 64f;
        }

        private static void Changed(ZombieWgoData __instance)
        {
            if (Live && NetworkManager.Singleton.IsHost && !SGuid.IsNullOrEmpty(__instance.UniqueId)) dirty.Add(__instance.UniqueId);
        }

        private static void PointsChanged(ZombieWgoData __instance, int r, int g, int b)
        {
            if (r > 0 || g > 0 || b > 0) Changed(__instance);
        }

        internal static void Tick()
        {
            if (!Live || !NetworkManager.Singleton.IsHost || dirty.Count == 0) return;
            var ids = dirty.ToArray();
            dirty.Clear();
            if (NetworkManager.Singleton.ConnectedClientsIds.Count <= 1) return;
            foreach (var id in ids)
                if (MainGame.ZombieSystemData.GetZombie(id) is ZombieWgoData zombie) Send(zombie);
        }

        internal static void SendSnapshotTo(ulong client)
        {
            if (!Live || !NetworkManager.Singleton.IsHost) return;
            foreach (var zombie in Zombies()) Send(zombie, client);
        }

        private static void Send(ZombieWgoData zombie, ulong? client = null)
        {
            try
            {
                byte[] payload = Gzip.Compress(CoopGameSerializer.Serialize(Capture(zombie)));
                if (payload.Length > MaxPayload) return;
                using var writer = new FastBufferWriter(80 + payload.Length, Allocator.Temp);
                writer.WriteValueSafe(new FixedString64Bytes(zombie.UniqueId.Id));
                writer.WriteValueSafe(payload.Length);
                writer.WriteBytesSafe(payload, payload.Length);
                var network = NetworkManager.Singleton;
                foreach (ulong peer in network.ConnectedClientsIds)
                    if (peer != NetworkManager.ServerClientId && (client == null || peer == client))
                        network.CustomMessagingManager.SendNamedMessage(ProgressMessage, peer, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
            catch (Exception ex) { log.LogWarning("Could not share zombie progression: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void ReceiveProgress(ulong sender, FastBufferReader reader)
        {
            if (!Live || NetworkManager.Singleton.IsHost || sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out FixedString64Bytes id);
                reader.ReadValueSafe(out int size);
                if (!Guid.TryParse(id.ToString(), out var guid) || size <= 0 || size > MaxPayload) return;
                byte[] packed = new byte[size];
                reader.ReadBytesSafe(ref packed, size);
                var progress = (Progress)CoopGameSerializer.Deserialize(typeof(Progress), Gzip.Decompress(packed, MaxPayload * 4));
                if (progress?.Talents == null || progress.Disabled == null || progress.TalentPerks == null) return;
                var key = new SGuid(guid);
                received[key] = progress;
                var zombie = MainGame.ZombieSystemData.GetZombie(key);
                if (zombie == null) return;
                Apply(zombie, progress);
                Refresh(zombie);
            }
            catch (Exception ex) { log.LogWarning("Could not apply zombie progression: " + Plugin.Unwrap(ex).Message); }
        }

        internal static void PreserveOnPlacement(ZombieWgoData zombie, ZombieWgoData previous, bool host)
        {
            if (!Available) return;
            if (host && previous != null) Apply(zombie, Capture(previous));
            else if (!host && received.TryGetValue(zombie.UniqueId, out var progress)) Apply(zombie, progress);
        }

        private static HashSet<string> TalentPerkIds() => talentPerks ??= new HashSet<string>(GameBalance.Me.talentLevelUpDefs
            .Where(def => def.isZombiePerk && !string.IsNullOrEmpty(def.linkedPerk)).Select(def => def.linkedPerk), StringComparer.Ordinal);

        private static Progress Capture(ZombieWgoData zombie)
        {
            var linked = TalentPerkIds();
            return new Progress { Red = zombie.techRed, Green = zombie.techGreen, Blue = zombie.techBlue,
                Talents = zombie.talentData.Select(branch => new Branch { Id = branch.id, Mastery = branch.curTalentValue,
                    Unlocked = branch.studiedLevelUps.ToArray() }).ToArray(),
                Disabled = zombie.disabledTalentLevelUps.ToArray(),
                TalentPerks = zombie.ActivePerks.Where(perk => linked.Contains(perk.id)).Select(perk => perk.id).ToArray() };
        }

        private static void Apply(ZombieWgoData zombie, Progress progress)
        {
            zombie.techRed = progress.Red;
            zombie.techGreen = progress.Green;
            zombie.techBlue = progress.Blue;
            // The game can keep several rows for the same branch ID. Preserve their
            // order and values because the native game reads the first matching row.
            zombie.talentData = progress.Talents.Select(source => new ZombieTalentData(source.Id)
            {
                curTalentValue = source.Mastery,
                studiedLevelUps = new List<string>(source.Unlocked)
            }).ToList();
            zombie.disabledTalentLevelUps = new List<string>(progress.Disabled);
            var linked = TalentPerkIds();
            zombie.ActivePerks.RemoveAll(perk => linked.Contains(perk.id) && !progress.TalentPerks.Contains(perk.id));
            foreach (string perk in progress.TalentPerks)
                if (!zombie.HasPerk(perk)) zombie.ActivePerks.Add(new PerkData(perk));
        }

        private static void Refresh(ZombieWgoData zombie)
        {
            var window = LazyUI.GetWindow<UIZombieWorkerWindow>();
            if (window?.IsShown == true && CoopDiagnostics.GetMember(window, "data") is UIZombieWorkerWindowData data &&
                data.ZombieWgoData == zombie)
            {
                var tab = data.ZombieProgressionWidgetData;
                string talent = tab.ZombieTalentData?.id;
                if (zombie.GetTalentBranch(talent) != null) tab.SwitchTalent(talent);
                window.Redraw();
            }
        }
    }
}

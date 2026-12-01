using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using BepInEx.Logging;
using HarmonyLib;
using Unity.Collections;
using Unity.Netcode;

namespace GK2Coop
{
    // Guest actions are requests. The host applies them once and distributes typed state.
    internal static class CoopSharedTalents
    {
        internal const string TalentMessage = "GK2Coop.SharedTalents.v2";
        private static readonly string[] Methods = { "AddToInspiration", "PurchaseInspiration", "AddTalentValue", "PurchaseLevel" };
        private static ManualLogSource log;
        private static bool applying;
        private static byte[] previous;
        private static readonly Dictionary<string, Tuple<int, int>> pendingClaims = new Dictionary<string, Tuple<int, int>>();
        private static CharInspirationPageWidget visiblePage;
        private static bool Session => Enabled && NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening && MainGame.Instance?.GameSave?.talentSystemData != null && (NetworkManager.Singleton.IsHost || CoopSession.Welcomed);

        internal static bool Enabled { get; set; } = true;
        internal static void Init(ManualLogSource source) { log = source; }

        internal static void Install(Harmony harmony)
        {
            try
            {
                foreach (string name in Methods)
                {
                    var method = AccessTools.Method(typeof(TalentSystemData), name);
                    harmony.Patch(method, prefix: new HarmonyMethod(typeof(CoopSharedTalents), name == "AddTalentValue" ? nameof(TalentValuePrefix) : nameof(ActionPrefix)));
                }
                harmony.Patch(AccessTools.Method(typeof(InspirationWidgetData), "OnInspirationPress"), prefix: new HarmonyMethod(typeof(CoopSharedTalents), nameof(InspirationPressPrefix)));
                harmony.Patch(AccessTools.Method(typeof(CharInspirationPageWidget), "Redraw"), postfix: new HarmonyMethod(typeof(CoopSharedTalents), nameof(PageDrawn)));
            }
            catch (Exception ex) { Enabled = false; log.LogWarning("CoopSharedTalents disabled: " + Plugin.Unwrap(ex)); }
        }

        private static void PageDrawn(CharInspirationPageWidget __instance) { visiblePage = __instance; }
        private static void RefreshPage()
        {
            if (visiblePage != null && visiblePage.gameObject.activeInHierarchy) visiblePage.Redraw();
        }
        private static bool InspirationPressPrefix(InspirationWidgetData __instance)
        {
            if (!Session || NetworkManager.Singleton.IsHost || applying) return true;
            if (__instance.InspirationData != null) MainGame.Instance.GameSave.talentSystemData.PurchaseInspiration(__instance.InspirationData.id);
            return false; // The request path charges the guest once and refunds a rejected claim.
        }

        private static bool ActionPrefix(MethodBase __originalMethod, object[] __args)
        {
            if (!Session || applying) return true;
            if (CoopSceneShare.Replaying || CoopQuestSync.ApplyingRemote || CoopWorldSync.ApplyingRemoteDeath || CoopKnowledgeSync.ApplyingRemote) return false;
            if (NetworkManager.Singleton.IsHost) return true;
            if (CoopCraftEndSync.Applying) return false; // The host already applied the shared reward.
            byte op = (byte)Array.IndexOf(Methods, __originalMethod.Name);
            string id = Convert.ToString(__args[0]);
            int amount = op == 0 || op == 2 ? Convert.ToInt32(__args[1]) : 0;
            if (op == 1)
            {
                if (pendingClaims.ContainsKey(id) || !TalentSystemCache.Instance.inspirations.TryGetValue(id, out var inspiration) || !inspiration.IsAvailableToBuy)
                { RefreshPage(); return false; }
                int price = InspirationDef.GetDataForLevel(id, inspiration.curLevel).completionPrice;
                amount = inspiration.curLevel;
                pendingClaims[id] = Tuple.Create(amount, price);
                MainGame.PlayerData.inventory.Data.RemoveItemFromInventoryById("faith", price);
            }
            using (var writer = new FastBufferWriter(192, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)0); writer.WriteValueSafe(op);
                writer.WriteValueSafe(new FixedString128Bytes(id)); writer.WriteValueSafe(amount);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(TalentMessage, NetworkManager.ServerClientId, writer, NetworkDelivery.ReliableSequenced);
            }
            return false;
        }

        private static bool TalentValuePrefix(string talentId, int value, ref bool __result)
        {
            bool local = ActionPrefix(AccessTools.Method(typeof(TalentSystemData), "AddTalentValue"), new object[] { talentId, value });
            if (!local) __result = MainGame.Instance.GameSave.talentSystemData.GetTalentBranch(talentId) != null;
            return local;
        }

        internal static void ResetSession() { previous = null; applying = false; pendingClaims.Clear(); visiblePage = null; }

        internal static void Tick()
        {
            if (!Session) { previous = null; return; }
            if (!NetworkManager.Singleton.IsHost) return;
            byte[] now = Encode();
            if (previous != null && previous.SequenceEqual(now)) return;
            previous = now;
            foreach (ulong id in CoopSession.MemberIds) if (id != NetworkManager.Singleton.LocalClientId) Send(id, now);
        }

        internal static void SendTo(ulong id)
        {
            if (Session && NetworkManager.Singleton.IsHost) Send(id, Encode());
        }

        private static void Send(ulong id, byte[] data)
        {
            if (data.Length > 128 * 1024) throw new InvalidOperationException("Shared talent state exceeds its limit.");
            using (var writer = new FastBufferWriter(data.Length + 8, Allocator.Temp))
            {
                writer.WriteValueSafe((byte)1); writer.WriteValueSafe(data.Length); writer.WriteBytesSafe(data, data.Length);
                NetworkManager.Singleton.CustomMessagingManager.SendNamedMessage(TalentMessage, id, writer, NetworkDelivery.ReliableFragmentedSequenced);
            }
        }

        private static byte[] Encode()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                var branches = MainGame.Instance.GameSave.talentSystemData.talentData;
                writer.Write(branches.Count);
                foreach (var b in branches)
                {
                    writer.Write(b.id); writer.Write(b.curExp); writer.Write(b.curTalentLevel);
                    writer.Write(b.talentExpPoints); writer.Write(b.curTalentValue);
                    writer.Write(b.studiedLevelUps.Count);
                    foreach (string id in b.studiedLevelUps) writer.Write(id);
                    writer.Write(b.inspirationsProgression.Count);
                    foreach (var i in b.inspirationsProgression)
                    { writer.Write(i.id); writer.Write(i.currentValue); writer.Write(i.completionGoalValue); }
                }
                return stream.ToArray();
            }
        }

        internal static void Receive(ulong sender, FastBufferReader reader)
        {
            if (!Session) return;
            var net = NetworkManager.Singleton;
            if (net.IsHost ? !CoopSession.MemberIds.Contains(sender) : sender != NetworkManager.ServerClientId) return;
            try
            {
                reader.ReadValueSafe(out byte kind);
                if (kind == 0 && net.IsHost)
                {
                    reader.ReadValueSafe(out byte op); reader.ReadValueSafe(out FixedString128Bytes idText); reader.ReadValueSafe(out int amount);
                    if (op >= Methods.Length || amount < -10000 || amount > 10000) return;
                    string id = idText.ToString();
                    var talents = MainGame.Instance.GameSave.talentSystemData;
                    if (op == 0) talents.AddToInspiration(id, amount);
                    else if (op == 1)
                    {
                        // Faith belongs to the requesting player, not the host. The guest has
                        // reserved its price; the host validates the shared completion and level.
                        bool accepted = TalentSystemCache.Instance.inspirations.TryGetValue(id, out var inspiration) &&
                            inspiration.IsCompleted && !inspiration.isAllLevelsBought && inspiration.curLevel == amount;
                        if (accepted) talents.PurchaseInspiration(id);
                        using (var reply = new FastBufferWriter(192, Allocator.Temp))
                        {
                            reply.WriteValueSafe((byte)2); reply.WriteValueSafe(idText); reply.WriteValueSafe(amount); reply.WriteValueSafe(accepted);
                            net.CustomMessagingManager.SendNamedMessage(TalentMessage, sender, reply, NetworkDelivery.ReliableSequenced);
                        }
                        // Even a rejected stale request gets current state, to unlock its Get button.
                        SendTo(sender);
                    }
                    else if (op == 2) talents.AddTalentValue(id, amount);
                    else if (op == 3 && talents.CanPurchaseLevel(id, out TalentData branch) && !branch.studiedLevelUps.Contains(id)) talents.PurchaseLevel(id);
                    Tick();
                }
                else if (kind == 1 && !net.IsHost)
                {
                    reader.ReadValueSafe(out int length);
                    if (length <= 0 || length > 128 * 1024 || length > reader.Length - reader.Position) return;
                    byte[] data = new byte[length]; reader.ReadBytesSafe(ref data, length);
                    Apply(data);
                }
                else if (kind == 2 && !net.IsHost)
                {
                    reader.ReadValueSafe(out FixedString128Bytes id); reader.ReadValueSafe(out int level); reader.ReadValueSafe(out bool accepted);
                    if (pendingClaims.TryGetValue(id.ToString(), out var claim) && claim.Item1 == level)
                    {
                        pendingClaims.Remove(id.ToString());
                        if (!accepted && claim.Item2 > 0) MainGame.PlayerData.inventory.AddItemToInventory(new Item("faith", claim.Item2));
                        CoopPlayerProfiles.UploadNow(accepted ? "inspiration claimed" : "stale inspiration refunded");
                        RefreshPage();
                    }
                }
            }
            catch (Exception ex) { log.LogWarning("Shared talents: " + Plugin.Unwrap(ex).Message); }
        }

        private static int Count(BinaryReader reader, int max)
        {
            int n = reader.ReadInt32();
            if (n < 0 || n > max) throw new FormatException("Invalid talent count.");
            return n;
        }
        private static void Apply(byte[] data)
        {
            // Decode before changing anything. No polymorphic object deserialization.
            var decoded = new System.Collections.Generic.List<TalentData>();
            using (var reader = new BinaryReader(new MemoryStream(data)))
            {
                int n = Count(reader, 128);
                for (int j = 0; j < n; j++)
                {
                    var branch = new TalentData(reader.ReadString()) { curExp = reader.ReadInt32(), curTalentLevel = reader.ReadInt32(), talentExpPoints = reader.ReadInt32(), curTalentValue = reader.ReadInt32() };
                    int levels = Count(reader, 4096);
                    for (int k = 0; k < levels; k++) branch.studiedLevelUps.Add(reader.ReadString());
                    int inspirations = Count(reader, 4096);
                    for (int k = 0; k < inspirations; k++) branch.inspirationsProgression.Add(new InspirationProgressData(reader.ReadString(), reader.ReadInt32(), reader.ReadInt32()));
                    decoded.Add(branch);
                }
                if (reader.BaseStream.Position != data.Length) throw new FormatException("Trailing talent data.");
            }
            applying = true;
            try
            {
                var talents = MainGame.Instance.GameSave.talentSystemData;
                var claimed = new List<string>();
                var learned = new List<Tuple<string, string>>();
                foreach (var source in decoded)
                {
                    var target = talents.GetTalentBranch(source.id);
                    if (target == null) continue;
                    foreach (var inspiration in source.inspirationsProgression)
                    {
                        var old = target.inspirationsProgression.FirstOrDefault(i => i.id == inspiration.id);
                        if (inspiration.completionGoalValue > (old?.completionGoalValue ?? 0)) claimed.Add(inspiration.id);
                    }
                    foreach (string id in source.studiedLevelUps)
                        if (!target.studiedLevelUps.Contains(id)) learned.Add(Tuple.Create(source.id, id));
                    target.curExp = source.curExp; target.curTalentLevel = source.curTalentLevel;
                    target.talentExpPoints = source.talentExpPoints; target.curTalentValue = source.curTalentValue;
                    target.studiedLevelUps = source.studiedLevelUps; target.inspirationsProgression = source.inspirationsProgression;
                }
                talents.PrepareForGame();
                // Native PrepareForGame reconciles linked perks. Notify the open page too.
                foreach (var level in learned)
                {
                    Notify(talents, "OnTalentLevelPurchased", level.Item1, level.Item2);
                }
                foreach (string id in claimed) Notify(talents, "OnInspirationPurchased", id);
                RefreshPage();
            }
            finally { applying = false; }
        }
        private static void Notify(TalentSystemData talents, string name, params object[] args)
        {
            (AccessTools.Field(typeof(TalentSystemData), name)?.GetValue(talents) as Delegate)?.DynamicInvoke(args);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using static GK2Coop.CoopWorldSettings;

namespace GK2Coop
{
    internal sealed class CoopDedicatedRules
    {
        private readonly string rulesPath, stackPath;
        internal int[] Values { get; }
        private Dictionary<string, int> stacks;

        internal CoopDedicatedRules(string slot)
        {
            if (!CoopDedicatedLauncher.HasCopy(slot)) throw new InvalidOperationException(L.T("Choose a saved game first."));
            string name = Path.Combine(CoopDedicatedLauncher.WorldPath(slot), "GK2Coop", "world-rules", slot);
            rulesPath = name + ".txt";
            stackPath = name + ".stack-limits.txt";
            Values = ReadRules(rulesPath);
        }

        internal int Stack(string item)
        {
            if (stacks == null) stacks = CoopInventoryRules.ReadServerStacks(stackPath);
            return stacks.TryGetValue(item, out int limit) ? limit : CoopInventoryRules.NativeStack(item);
        }

        internal bool SetOption(Option option, int value)
        {
            if (!IsValidValue(option, value) || CoopDedicatedLauncher.ReadStatus().Active) return false;
            var values = (int[])Values.Clone();
            values[(int)option] = value;
            WriteAtomic(rulesPath, string.Join(",", values.Select(number => number.ToString(CultureInfo.InvariantCulture))));
            Values[(int)option] = value;
            return true;
        }

        internal bool SetStack(string item, int value)
        {
            if (value < 1 || value > CoopInventoryRules.MaxStack || !CoopInventoryRules.CanEdit(item) ||
                CoopDedicatedLauncher.ReadStatus().Active) return false;
            int native = CoopInventoryRules.NativeStack(item);
            if (stacks == null) stacks = CoopInventoryRules.ReadServerStacks(stackPath);
            var updated = new Dictionary<string, int>(stacks, StringComparer.Ordinal);
            if (value == native) updated.Remove(item);
            else updated[item] = value;
            StoreStacks(updated);
            return true;
        }

        internal bool SetStackMultiplier(int multiplier)
        {
            if (CoopDedicatedLauncher.ReadStatus().Active) return false;
            if (stacks == null) stacks = CoopInventoryRules.ReadServerStacks(stackPath);
            var updated = CoopInventoryRules.MultiplyStackRules(stacks, multiplier);
            if (updated == null) return false;
            StoreStacks(updated);
            return true;
        }

        internal bool SetAllStacks(int amount)
        {
            if (CoopDedicatedLauncher.ReadStatus().Active) return false;
            if (stacks == null) stacks = CoopInventoryRules.ReadServerStacks(stackPath);
            var updated = CoopInventoryRules.SetAllStackRules(stacks, amount);
            if (updated == null) return false;
            StoreStacks(updated);
            return true;
        }

        private void StoreStacks(Dictionary<string, int> updated)
        {
            WriteAtomic(stackPath, CoopInventoryRules.SerializeStacks(updated));
            stacks = updated;
        }
    }
}

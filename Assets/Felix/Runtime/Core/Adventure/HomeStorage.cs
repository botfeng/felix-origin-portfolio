#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Felix.Core.Adventure
{
    public sealed class TrialHomeStorage
    {
        private const int SlotCapacity = 48;
        private readonly TrialInventory carried;
        private readonly TrialInventory storage;

        public TrialHomeStorage(TrialRules rules, TrialInventory carried)
        {
            this.carried = carried;
            storage = new TrialInventory(SlotCapacity, rules.Items, rules.Cultivation);
        }

        public IReadOnlyList<TrialItem> Items => storage.Bag;
        public int Capacity => storage.Capacity;

        public InventoryResult Store(int index, int count)
        {
            if (!CanMove(carried.Bag, index, count)) return InventoryResult.Invalid;

            var item = carried.Bag[index].WithCount(count);
            var result = InventoryResult.Invalid;
            // The private destination has no observers. The bag publishes after both sides commit.
            carried.TryTrade(next =>
            {
                if (!next.Remove(index, count)) return false;
                result = storage.TryAdd(item);
                return result == InventoryResult.Success;
            }, () => { });
            return result;
        }

        public InventoryResult Retrieve(int index, int count)
        {
            if (!CanMove(storage.Bag, index, count)) return InventoryResult.Invalid;

            var item = storage.Bag[index].WithCount(count);
            var result = InventoryResult.Invalid;
            carried.TryTrade(next =>
            {
                result = next.TryAdd(item);
                return result == InventoryResult.Success;
            }, () => storage.Remove(index, count));
            return result;
        }

        public TrialItemData[] Snapshot() => storage.Bag.Select(TrialItemData.From).ToArray();

        public bool Restore(TrialItemData[]? data)
        {
            if (storage.Bag.Count != 0) return false;
            if (data == null) return true;
            if (data.Length > Capacity) return false;

            var decoded = new TrialItem[data.Length];
            for (int i = 0; i < data.Length; i++)
            {
                var row = data[i];
                if (row == null || row.slot != (int)TrialSlot.None) return false;
                var item = row.ToItem(readGrowth: true);
                if (item.InstanceId != Guid.Empty && carried.FindEquipment(item.InstanceId).HasValue) return false;
                decoded[i] = item;
            }
            return storage.Restore(decoded, Array.Empty<TrialItem>(), TrialCharacter.Swordsman, 1);
        }

        private static bool CanMove(IReadOnlyList<TrialItem> from, int index, int count) =>
            index >= 0 && index < from.Count && count > 0 && count <= from[index].Count;
    }
}

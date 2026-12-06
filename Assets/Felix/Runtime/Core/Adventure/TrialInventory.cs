#nullable enable

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Felix.Core.Adventure
{
    public enum TrialSlot { None, MainWeapon, Chest, Necklace, OffHand, Head, Hands, Feet, Ring, RingTwo }
    public enum TrialQuality { Common, Fine, Rare, Epic, Legendary, Mythic, Ancient, Final }
    public enum InventoryResult { Success, Invalid, Full, Restricted }

    public readonly struct TrialStats
    {
        public TrialStats(int health, int attack, int defense, int technique = 0, int critical = 0)
        {
            Health = health;
            Attack = attack;
            Defense = defense;
            Technique = technique;
            Critical = critical;
        }

        public int Health { get; }
        public int Attack { get; }
        public int Defense { get; }
        public int Technique { get; }
        public int Critical { get; }
        internal bool IsValid => Health is >= 0 and <= 10000 && Attack is >= 0 and <= 10000 &&
            Defense is >= 0 and <= 10000 && Technique is >= 0 and <= 10000 && Critical is >= 0 and <= 10000;
        public static TrialStats operator +(TrialStats a, TrialStats b) =>
            new(a.Health + b.Health, a.Attack + b.Attack, a.Defense + b.Defense, a.Technique + b.Technique, a.Critical + b.Critical);
        internal TrialStats Times(int n) => new(Health * n, Attack * n, Defense * n, Technique * n, Critical * n);
    }

    public sealed class TrialItemDefinition
    {
        public TrialItemDefinition(string id, string name, string description, TrialQuality quality, TrialSlot slot,
            int stackLimit, int levelRequired, string classRequired, TrialStats stats, TrialStats maxRoll)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) ||
                !Enum.IsDefined(typeof(TrialSlot), slot) || !Enum.IsDefined(typeof(TrialQuality), quality) ||
                stackLimit is < 1 or > 999 || levelRequired is < 1 or > 100 ||
                !stats.IsValid || !maxRoll.IsValid || slot != TrialSlot.None && stackLimit != 1)
                throw new ArgumentException("Invalid trial item definition.", nameof(id));

            Id = id;
            Name = name;
            Description = description;
            Quality = quality;
            Slot = slot;
            StackLimit = stackLimit;
            LevelRequired = levelRequired;
            ClassRequired = classRequired;
            Stats = stats;
            MaxRoll = maxRoll;
        }

        public string Id { get; }
        public string Name { get; }
        public string Description { get; }
        public TrialQuality Quality { get; }
        public TrialSlot Slot { get; }
        public int StackLimit { get; }
        public int LevelRequired { get; }
        public string ClassRequired { get; }
        public TrialStats Stats { get; }
        public TrialStats MaxRoll { get; }
    }

    public readonly struct TrialItem
    {
        public TrialItem(string definitionId, int count, Guid instanceId = default, TrialStats roll = default, int enhancement = 0, bool socketed = false)
        {
            DefinitionId = definitionId;
            Count = count;
            InstanceId = instanceId;
            Roll = roll;
            Enhancement = enhancement;
            Socketed = socketed;
        }

        public string DefinitionId { get; }
        public int Count { get; }
        public Guid InstanceId { get; }
        public TrialStats Roll { get; }
        public int Enhancement { get; }
        public bool Socketed { get; }
        internal TrialItem WithCount(int count) => new(DefinitionId, count, InstanceId, Roll, Enhancement, Socketed);
        internal TrialItem WithAugment(int level,bool socket) => new(DefinitionId,Count,InstanceId,Roll,level,socket);
    }

    public sealed class TrialInventory
    {
        private readonly IReadOnlyDictionary<string, TrialItemDefinition> catalog;
        private readonly GrowthCatalog? growth;
        private readonly List<TrialItem> bag = new();
        private readonly Dictionary<TrialSlot, TrialItem> worn = new();
        public static IReadOnlyList<TrialSlot> GearSlots { get; } = Array.AsReadOnly(new[]
        {
            TrialSlot.MainWeapon, TrialSlot.OffHand, TrialSlot.Head, TrialSlot.Chest, TrialSlot.Hands,
            TrialSlot.Feet, TrialSlot.Necklace, TrialSlot.Ring, TrialSlot.RingTwo
        });

        public TrialInventory(int capacity, IReadOnlyDictionary<string, TrialItemDefinition> catalog, GrowthCatalog? growth = null)
        {
            if (capacity is < 1 or > 96) throw new ArgumentOutOfRangeException(nameof(capacity));
            Capacity = capacity;
            this.catalog = catalog;
            this.growth = growth;
            Bag = bag.AsReadOnly();
            Worn = new ReadOnlyDictionary<TrialSlot, TrialItem>(worn);
        }

        public int Capacity { get; }
        public IReadOnlyList<TrialItem> Bag { get; }
        public IReadOnlyDictionary<TrialSlot, TrialItem> Worn { get; }
        public event Action? Changed;
        public TrialItemDefinition Definition(TrialItem item) => catalog[item.DefinitionId];
        public TrialStats ItemStats(TrialItem item) => Definition(item).Stats + item.Roll +
            (growth?.Augment(Definition(item).Slot,item.Enhancement,item.Socketed) ?? default);
        public TrialStats EquipmentStats => worn.Values.Aggregate(default(TrialStats),(sum,item)=>sum+ItemStats(item));

        public InventoryResult TryAdd(TrialItem item)
        {
            if (!Valid(item) || ContainsInstance(item.InstanceId)) return InventoryResult.Invalid;
            TrialItemDefinition def = Definition(item);
            int freeUnits = (Capacity - bag.Count) * def.StackLimit;
            if (def.Slot == TrialSlot.None)
                foreach (TrialItem entry in bag)
                    if (entry.DefinitionId == item.DefinitionId) freeUnits += def.StackLimit - entry.Count;
            if (item.Count > freeUnits) return InventoryResult.Full;

            int left = item.Count;
            if (def.Slot == TrialSlot.None)
                for (int i = 0; i < bag.Count && left > 0; i++)
                {
                    if (bag[i].DefinitionId != item.DefinitionId) continue;
                    int merged = Math.Min(left, def.StackLimit - bag[i].Count);
                    bag[i] = bag[i].WithCount(bag[i].Count + merged);
                    left -= merged;
                }
            while (left > 0)
            {
                int count = Math.Min(left, def.StackLimit);
                bag.Add(item.WithCount(count));
                left -= count;
            }
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        public int CountOf(string id) => bag.Where(entry => entry.DefinitionId == id).Sum(entry => entry.Count);

        // Plan against a copy. No partial deduction or reward when the bag is full.
        internal bool TryExchange(string costId,int cost,TrialItem? reward,Action commit) =>
            TryTrade(next=>next.Spend(costId,cost) && (!reward.HasValue || next.TryAdd(reward.Value)==InventoryResult.Success),commit);

        internal bool TryTrade(Func<TrialInventory,bool> plan,Action commit)
        {
            var next = new TrialInventory(Capacity,catalog,growth);
            next.bag.AddRange(bag);
            foreach (var pair in worn) next.worn.Add(pair.Key,pair.Value);
            if (!plan(next)) return false;
            bag.Clear();
            bag.AddRange(next.bag);
            worn.Clear();
            foreach (var pair in next.worn) worn.Add(pair.Key,pair.Value);
            commit();
            Changed?.Invoke();
            return true;
        }

        internal bool Spend(string id,int count)
        {
            if (count<0 || CountOf(id)<count) return false;
            for (int i=bag.Count-1;i>=0 && count>0;i--)
            {
                if (bag[i].DefinitionId!=id) continue;
                int take=Math.Min(bag[i].Count,count);
                Remove(i,take);
                count-=take;
            }
            return true;
        }

        public TrialItem? FindEquipment(Guid id)
        {
            if (id==Guid.Empty) return null;
            foreach (var item in bag.Concat(worn.Values))
                if (item.InstanceId==id) return item;
            return null;
        }

        internal bool ReplaceEquipment(TrialItem item)
        {
            if (!Valid(item) || item.InstanceId==Guid.Empty) return false;
            int index=bag.FindIndex(x=>x.InstanceId==item.InstanceId && x.DefinitionId==item.DefinitionId);
            if (index>=0) { bag[index]=item; return true; }
            foreach (var slot in GearSlots)
                if (worn.TryGetValue(slot, out var prior) && prior.InstanceId == item.InstanceId && prior.DefinitionId == item.DefinitionId)
                {
                    worn[slot] = item;
                    return true;
                }
            return false;
        }

        public bool Remove(int index, int count)
        {
            if (index < 0 || index >= bag.Count || count <= 0 || count > bag[index].Count) return false;
            int left = bag[index].Count - count;
            if (left == 0) bag.RemoveAt(index);
            else bag[index] = bag[index].WithCount(left);
            Changed?.Invoke();
            return true;
        }

        public InventoryResult Equip(Guid instance, string characterClass, int level)
        {
            int index = bag.FindIndex(item => item.InstanceId == instance && instance != Guid.Empty);
            if (index < 0) return InventoryResult.Invalid;
            TrialItem next = bag[index];
            TrialItemDefinition def = Definition(next);
            if (!Eligible(def, characterClass, level)) return InventoryResult.Restricted;
            TrialSlot slot = SlotFor(def);
            bool replacing = worn.TryGetValue(slot, out TrialItem old);
            // The formal transaction reserves a space for old gear before taking the new piece.
            if (replacing && bag.Count == Capacity) return InventoryResult.Full;
            bag.RemoveAt(index);
            if (replacing) bag.Add(old);
            worn[slot] = next;
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        public InventoryResult Unequip(TrialSlot slot)
        {
            if (!worn.TryGetValue(slot, out TrialItem item)) return InventoryResult.Invalid;
            if (bag.Count == Capacity) return InventoryResult.Full;
            worn.Remove(slot);
            bag.Add(item);
            Changed?.Invoke();
            return InventoryResult.Success;
        }

        internal bool Restore(IReadOnlyList<TrialItem> carried, IReadOnlyList<TrialItem> equipped, string characterClass, int level,
            IReadOnlyList<TrialSlot>? positions = null)
        {
            if (bag.Count != 0 || worn.Count != 0 || carried.Count > Capacity || equipped.Count > GearSlots.Count || positions != null && positions.Count != equipped.Count) return false;
            var instances = new HashSet<Guid>();
            var slots = new Dictionary<TrialSlot, TrialItem>();
            foreach (TrialItem item in carried.Concat(equipped))
                if (!Valid(item) || item.Count > Definition(item).StackLimit ||
                    item.InstanceId != Guid.Empty && !instances.Add(item.InstanceId)) return false;
            for (int i = 0; i < equipped.Count; i++)
            {
                TrialItem item = equipped[i];
                TrialItemDefinition def = Definition(item);
                TrialSlot slot = positions == null ? def.Slot : positions[i];
                if (!Eligible(def, characterClass, level) ||
                    !(slot == def.Slot || def.Slot == TrialSlot.Ring && slot == TrialSlot.RingTwo) ||
                    !slots.TryAdd(slot, item)) return false;
            }
            bag.AddRange(carried);
            foreach (var entry in slots) worn.Add(entry.Key, entry.Value);
            return true;
        }

        public TrialSlot SlotFor(TrialItemDefinition definition) =>
            definition.Slot == TrialSlot.Ring && worn.ContainsKey(TrialSlot.Ring) && !worn.ContainsKey(TrialSlot.RingTwo)
                ? TrialSlot.RingTwo : definition.Slot;

        private static bool Eligible(TrialItemDefinition d, string characterClass, int level) =>
            d.Slot != TrialSlot.None && d.LevelRequired <= level &&
            (string.IsNullOrEmpty(d.ClassRequired) || d.ClassRequired == characterClass);

        private bool ContainsInstance(Guid id) => id != Guid.Empty &&
            (bag.Any(item => item.InstanceId == id) || worn.Values.Any(item => item.InstanceId == id));

        private bool Valid(TrialItem item)
        {
            if (string.IsNullOrEmpty(item.DefinitionId) || !catalog.TryGetValue(item.DefinitionId, out var def) ||
                item.Count <= 0 || !item.Roll.IsValid || item.Enhancement<0 || item.Enhancement>(growth?.enhanceCap ?? 0) ||
                item.Socketed && item.Enhancement<1) return false;
            if (def.Slot == TrialSlot.None)
                return item.InstanceId == Guid.Empty && item.Enhancement==0 && item.Roll.Equals(default(TrialStats));
            TrialStats max = def.MaxRoll;
            return item.InstanceId != Guid.Empty && item.Count == 1 && item.Roll.Health <= max.Health &&
                item.Roll.Attack <= max.Attack && item.Roll.Defense <= max.Defense && item.Roll.Technique <= max.Technique && item.Roll.Critical <= max.Critical;
        }
    }
}

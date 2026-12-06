#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Felix.Core.Adventure
{
    public enum ExpeditionRole { Companion, Pet, Mount }

    [Serializable]
    public sealed class ExpeditionMemberData
    {
        public string id = "";
        public ExpeditionRole role;
        public int level = 1;
        public bool active;
    }

    [Serializable]
    public sealed class ExpeditionData
    {
        public ExpeditionMemberData[] members = Array.Empty<ExpeditionMemberData>();
        public int marks;
    }

    public sealed class ExpeditionProgress
    {
        private readonly Dictionary<string, ExpeditionMemberData> members = new(StringComparer.Ordinal);
        public int Marks { get; private set; }

        public int Level(string id) => members.TryGetValue(id, out var member) ? member.level : 0;
        public bool Active(string id) => members.TryGetValue(id, out var member) && member.active;

        internal void Unlock(string id, ExpeditionRole role) => members.TryAdd(id, new ExpeditionMemberData { id = id, role = role });
        internal void Award(int marks) => Marks += Math.Min(marks, 9999 - Marks);

        public bool Toggle(string id)
        {
            if (!members.TryGetValue(id, out var member)) return false;
            if (!member.active && members.Values.Count(other => other.role == member.role && other.active) >= Limit(member.role))
                return false;
            member.active = !member.active;
            return true;
        }

        public bool Train(string id, int cap, int costPerLevel)
        {
            if (!members.TryGetValue(id, out var member) || member.role == ExpeditionRole.Mount ||
                member.level >= cap || Marks < costPerLevel * member.level) return false;
            Marks -= costPerLevel * member.level;
            member.level++;
            return true;
        }

        private static int Limit(ExpeditionRole role) => role == ExpeditionRole.Companion ? 2 : 1;

        internal ExpeditionData Snapshot() => new()
        {
            marks = Marks,
            members = members.Values.OrderBy(member => member.id, StringComparer.Ordinal)
                .Select(m => new ExpeditionMemberData { id = m.id, role = m.role, level = m.level, active = m.active }).ToArray()
        };

        internal bool Restore(ExpeditionData? data)
        {
            if (data?.members == null || data.marks is < 0 or > 9999 || data.members.Length > 128) return false;
            foreach (var member in data.members)
            {
                if (member == null || string.IsNullOrWhiteSpace(member.id) || member.id.Length > 128 ||
                    member.level is < 1 or > 20 || !Enum.IsDefined(typeof(ExpeditionRole), member.role) ||
                    !members.TryAdd(member.id, member)) return false;
            }
            if (members.Values.Where(m => m.active).GroupBy(m => m.role).Any(group => group.Count() > Limit(group.Key)))
                return false;
            Marks = data.marks;
            return true;
        }

        public bool Matches(Func<string, ExpeditionRole, int, bool> valid) =>
            members.Values.All(member => valid(member.id, member.role, member.level));
    }

    public sealed partial class TrialCharacter
    {
        public ExpeditionProgress Expedition { get; } = new();

        public GrowthResult ClaimExpedition(string id, float repeatDelay, int xp, int gold, int marks, string itemId,
            string unlockId = "", ExpeditionRole role = ExpeditionRole.Companion)
        {
            var world = Journal.Campaign;
            if (repeatDelay > 0 ? world.Waiting(id) : world.HasEvent(id)) return GrowthResult.Already;
            TrialItem? reward = itemId.Length > 0 ? CreateItem(itemId) : null;
            bool granted = Inventory.TryExchange("", 0, reward, () =>
            {
                world.Record(id);
                if (repeatDelay > 0)
                {
                    world.Delay(id, repeatDelay);
                    world.ClearExpeditionClaim(id);
                }
                if (unlockId.Length > 0) Expedition.Unlock(unlockId, role);
                Expedition.Award(marks);
                AwardGold(gold);
            });
            if (!granted) return GrowthResult.Capacity;
            AddExperience(xp);
            return GrowthResult.Success;
        }
    }
}

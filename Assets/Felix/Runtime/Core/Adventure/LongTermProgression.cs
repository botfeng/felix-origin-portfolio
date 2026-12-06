#nullable enable
using System;
using System.Linq;

namespace Felix.Core.Adventure
{
    public enum PrimaryAttribute { Strength, Agility, Intelligence, Constitution, Spirit, Luck }

    [Serializable]
    public sealed class ProgressionProfile
    {
        [Serializable]
        public sealed class Vocation
        {
            public string id = "";
            public int[] start = Array.Empty<int>(), gain = Array.Empty<int>();
            internal int Focus => id == TrialCharacter.Mage ? 2 : id == TrialCharacter.Archer ? 1 : 0;
        }

        public Vocation[] vocations = Array.Empty<Vocation>();
        public int[] experience = Array.Empty<int>();
        public int pointsPerLevel = 5;

        public bool IsValid => experience.Length == 99 && experience.All(value => value > 0) &&
            vocations.Length == 3 && vocations.Select(v => v.id).Distinct().Count() == 3 &&
            vocations.All(v => TrialCharacter.IsClass(v.id) && ValidAttributes(v.start) && ValidAttributes(v.gain)) &&
            pointsPerLevel is >= 0 and <= 10;

        private static bool ValidAttributes(int[] row) => row.Length == 6 && row.All(value => value is >= 0 and <= 30);
        internal Vocation For(string id) => Array.Find(vocations, v => v.id == id)!;
    }

    public sealed partial class TrialCharacter
    {
        private readonly int[] assigned = new int[6];
        private TrialStats calculatedStats;
        private bool dirtyStats = true;
        private int assignedTotal;
        public int AttributePoints => Math.Max(0, (Level - 1) * (rules.Profile?.pointsPerLevel ?? 0) - assignedTotal);

        public int Attribute(PrimaryAttribute id)
        {
            int index = (int)id;
            if (index < 0 || index >= assigned.Length || rules.Profile?.For(ClassId) is not { } vocation) return 0;
            return vocation.start[index] + vocation.gain[index] * (Level - 1) + assigned[index];
        }

        public bool AssignAttribute(PrimaryAttribute id)
        {
            int index = (int)id;
            if (index < 0 || index >= assigned.Length || !Journal.Campaign.Awakened || AttributePoints == 0) return false;
            assigned[index]++;
            assignedTotal++;
            dirtyStats = true;
            Changed?.Invoke(false);
            return true;
        }

        private bool RestoreAttributes(int[]? stored)
        {
            if (stored == null) return true;
            if (stored.Length != assigned.Length) return false;
            int available = (Level - 1) * (rules.Profile?.pointsPerLevel ?? 0);
            foreach (int value in stored)
            {
                if (value < 0 || value > available - assignedTotal) return false;
                assignedTotal += value;
            }
            Array.Copy(stored, assigned, assigned.Length);
            return true;
        }

        private TrialStats ResolveStats()
        {
            if (!dirtyStats) return calculatedStats;
            var result = rules.Starting + rules.Growth.Times(Level - 1) + Inventory.EquipmentStats +
                (Growth?.ranks[Rank - 1].Bonus ?? default);
            if (rules.Profile?.For(ClassId) is { } vocation)
            {
                int Delta(int index) => Attribute((PrimaryAttribute)index) - vocation.start[index];
                result += new TrialStats(
                    Delta(3) * 2, Delta(vocation.Focus), Delta(3) / 4 + Delta(0) / 8,
                    Delta(4) * 2, Math.Min(2500, 500 + Delta(5) * 18 + Delta(1) * 3));
            }
            calculatedStats = result;
            dirtyStats = false;
            return result;
        }
    }
}


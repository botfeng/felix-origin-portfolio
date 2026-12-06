#nullable enable
using System;

namespace Felix.Core.Adventure
{
    public enum TalentGrade { Unknown, A, S, SS, SSS }

    [Serializable]
    public sealed class TalentAwakeningRules
    {
        [Serializable]
        public sealed class Entry
        {
            public TalentGrade grade;
            public int weight, level;
        }

        public Entry[] ranks = Array.Empty<Entry>();

        public bool Valid(int levelCap)
        {
            if (ranks.Length != 4) return false;
            int total = 0;
            for (int i = 0; i < ranks.Length; i++)
            {
                var entry = ranks[i];
                if (entry == null || (int)entry.grade != i + 1 || entry.weight < 0 || entry.weight > 100 ||
                    entry.level < 1 || entry.level > levelCap || entry.grade == TalentGrade.SSS && entry.weight != 0)
                    return false;
                total += entry.weight;
            }
            return total == 100;
        }

        public Entry Resolve(int roll)
        {
            if (roll is < 0 or >= 100) throw new ArgumentOutOfRangeException(nameof(roll));
            foreach (var entry in ranks)
            {
                roll -= entry.weight;
                if (roll < 0) return entry;
            }
            throw new InvalidOperationException("Talent weights do not cover all rolls.");
        }
    }

    public sealed partial class TrialCharacter
    {
        // Only copy the result to the live hero after the independently validated save has replaced the old save.
        public bool CommitFirstTalent(TalentAwakeningRules.Entry entry, Func<TrialCharacter, bool> persist)
        {
            var state = Journal.Campaign;
            if (!state.NeedsTalent || state.Awakened || entry.grade is not (TalentGrade.A or TalentGrade.S or TalentGrade.SS) ||
                entry.level < Level || entry.level > rules.LevelCap) return false;
            var updated = Restore(rules, Snapshot());
            if (updated == null) return false;
            long experience = 0;
            for (int level = Level; level < entry.level; level++) experience += rules.ExperienceNeeded(level);
            if (experience > 0) updated.AddExperience(experience - Experience);
            if (updated.Level != entry.level) return false;
            updated.Journal.Campaign.RecordTalent(entry.grade, entry.level);
            if (!persist(updated)) return false;

            bool leveled = Level != updated.Level;
            Level = updated.Level;
            Experience = updated.Experience;
            state.RecordTalent(entry.grade, entry.level);
            dirtyStats = true;
            Changed?.Invoke(leveled);
            return true;
        }
    }
}

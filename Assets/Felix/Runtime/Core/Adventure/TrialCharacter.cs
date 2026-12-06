#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;

namespace Felix.Core.Adventure
{
    public sealed class TrialRules
    {
        public TrialRules(TrialStats starting, TrialStats growth, int firstLevelCost, int costIncrease, int levelCap,
            int killExperience, int capacity, IReadOnlyDictionary<string, TrialItemDefinition> items, GrowthCatalog? cultivation = null, ProgressionProfile? profile = null)
        {
            if (!starting.IsValid || starting.Health <= 0 || starting.Attack <= 0 || starting.Technique <= 0 ||
                !growth.IsValid || firstLevelCost <= 0 || costIncrease < 0 || levelCap is < 1 or > 100 ||
                killExperience <= 0 || capacity is < 1 or > 96)
                throw new ArgumentException("Invalid trial growth rule.");
            Starting = starting;
            Growth = growth;
            FirstLevelCost = firstLevelCost;
            CostIncrease = costIncrease;
            LevelCap = levelCap;
            KillExperience = killExperience;
            Capacity = capacity;
            Items = items;
            Cultivation = cultivation;
            Profile = profile;
            if (profile != null && !profile.IsValid) throw new ArgumentException("Invalid progression profile.");
            if (cultivation != null && !cultivation.Valid(items)) throw new ArgumentException("Invalid growth catalog.");
        }

        public GrowthCatalog? Cultivation { get; }
        public ProgressionProfile? Profile { get; }
        public TrialStats Starting { get; }
        public TrialStats Growth { get; }
        private int FirstLevelCost { get; }
        private int CostIncrease { get; }
        public int LevelCap { get; }
        public int KillExperience { get; }
        public int Capacity { get; }
        public IReadOnlyDictionary<string, TrialItemDefinition> Items { get; }
        public long ExperienceNeeded(int level) => level < 1 || level >= LevelCap ? 0 : Profile != null ? Profile.experience[level - 1] : FirstLevelCost + ((long)level - 1) * CostIncrease;
    }

    public enum HeroIdentity { Legacy, Female, Male }

    public sealed partial class TrialCharacter
    {
        public const string Swordsman = "class.swordsman";
        private readonly TrialRules rules;
        private readonly HashSet<Guid> awardedLives = new();

        public const string Mage = "class.mage", Archer = "class.archer";
        public string ClassId { get; private set; }
        public HeroIdentity Identity { get; private set; }
        public static bool IsClass(string id) => id == Swordsman || id == Mage || id == Archer;

        public TrialCharacter(TrialRules rules, string classId = Swordsman) : this(rules, Guid.NewGuid(), 1, 0, classId) { }

        private TrialCharacter(TrialRules rules, Guid id, int level, long experience, string classId)
        {
            if (!IsClass(classId)) throw new ArgumentException("Unknown class.", nameof(classId));
            ClassId = classId;
            this.rules = rules;
            Id = id;
            Level = level;
            Experience = experience;
            Inventory = new TrialInventory(rules.Capacity, rules.Items, rules.Cultivation);
            HomeStorage = new TrialHomeStorage(rules, Inventory);
            Gold = rules.Cultivation?.initialGold ?? 0;
            Inventory.Changed += () => { dirtyStats = true; Changed?.Invoke(false); };
        }

        public Guid Id { get; }
        public int Level { get; private set; }
        public long Experience { get; private set; }
        public long ExperienceNeeded => rules.ExperienceNeeded(Level);
        public TrialInventory Inventory { get; }
        public TrialHomeStorage HomeStorage { get; }
        public FieldJournal Journal { get; } = new();
        public TrialStats Stats => ResolveStats();
        public event Action<bool>? Changed;

        public static TrialCharacter BeginCampaign(TrialRules rules, HeroIdentity identity = HeroIdentity.Legacy, string classId = Swordsman)
        {
            var character = new TrialCharacter(rules, classId) { Identity = identity };
            character.Journal.Campaign.Begin();
            return character;
        }

        public InventoryResult SelectStartingIdentity(HeroIdentity identity, string classId)
        {
            if (Journal.Campaign.Awakened || Identity != HeroIdentity.Legacy ||
                identity is not (HeroIdentity.Female or HeroIdentity.Male) || !IsClass(classId))
                return InventoryResult.Restricted;

            var incompatible = Inventory.Worn.Where(entry =>
            {
                string required = Inventory.Definition(entry.Value).ClassRequired;
                return required.Length != 0 && required != classId;
            }).Select(entry => entry.Key).ToArray();
            if (Inventory.Bag.Count + incompatible.Length > Inventory.Capacity) return InventoryResult.Full;

            foreach (var slot in incompatible) Inventory.Unequip(slot);
            Identity = identity;
            ClassId = classId;
            dirtyStats = true;
            Changed?.Invoke(false);
            return InventoryResult.Success;
        }

        public bool Awaken(string classId)
        {
            if (Journal.Campaign.Awakened || Journal.Campaign.NeedsTalent || !IsClass(classId) ||
                (Identity != HeroIdentity.Legacy && classId != ClassId)) return false;
            ClassId = classId;
            Journal.Campaign.Awaken();
            dirtyStats = true;
            Changed?.Invoke(false);
            return true;
        }

        public bool RewardKill(Guid lifeId, int experience = 0, int gold = -1, int enemyLevel = 0)
        {
            if (lifeId == Guid.Empty || !awardedLives.Add(lifeId)) return false;
            AwardGold(gold >= 0 ? gold : Growth?.killGold ?? 0);
            int reward = experience > 0 ? experience : rules.KillExperience;
            if (rules.Profile != null && enemyLevel > 0)
                reward = Math.Max(1, (int)((long)reward * Math.Max(5, 100 - Math.Max(0, Level - enemyLevel - 2) * 18) / 100));
            AddExperience(reward);
            return true;
        }

        public void AddExperience(long amount)
        {
            if (amount <= 0 || Level >= rules.LevelCap) return;
            int before = Level;
            Experience += Math.Min(amount, long.MaxValue - Experience);
            while (Level < rules.LevelCap && Experience >= ExperienceNeeded)
            {
                Experience -= ExperienceNeeded;
                Level++;
            }
            if (Level == rules.LevelCap) Experience = 0;
            if (Level != before) dirtyStats = true;
            Changed?.Invoke(Level != before);
        }

        public TrialSaveData Snapshot() => new()
        {
            schemaVersion = TrialSaveData.Version,
            slotId = TrialSaveData.ManualSlot,
            world = Journal.Snapshot(),
            expedition = Expedition.Snapshot(),
            characterId = Id.ToString("D"),
            characterClass = ClassId,
            heroIdentity = Identity switch { HeroIdentity.Female => "female", HeroIdentity.Male => "male", _ => "" },
            level = Level,
            experience = Experience,
            rank = Rank, gold = Gold, school = School, skillSlots = (string[])skillSlots.Clone(),
            skills = lessons.Select(x=>new LearnedArtData { id=x.Key, level=x.Value }).ToArray(),
            exams = Growth == null ? Array.Empty<string>() : Growth.ranks.Skip(1).Take(Rank-1).Select(x=>x.exam).ToArray(),
            bag = Inventory.Bag.Select(TrialItemData.From).ToArray(),
            allocated = (int[])assigned.Clone(),
            homeStorage = HomeStorage.Snapshot(),
            equipped = Inventory.Worn.Select(pair => TrialItemData.FromEquipped(pair.Key, pair.Value)).ToArray()
        };

        public static TrialCharacter? Restore(TrialRules rules, TrialSaveData? data)
        {
            if (data == null || (data.schemaVersion < 1 || data.schemaVersion > TrialSaveData.Version) || data.slotId != TrialSaveData.ManualSlot ||
                (!string.IsNullOrEmpty(data.characterClass) && !IsClass(data.characterClass)) || !Guid.TryParseExact(data.characterId, "D", out Guid id) ||
                id == Guid.Empty || data.level < 1 || data.level > rules.LevelCap || data.experience < 0 ||
                data.experience >= Math.Max(1L, rules.ExperienceNeeded(data.level)) || data.bag == null ||
                data.equipped == null || data.bag.Length > rules.Capacity || data.equipped.Length > (data.schemaVersion >= 5 ? TrialInventory.GearSlots.Count : 3))
                return null;
            var restored = new TrialCharacter(rules, id, data.level, data.experience, string.IsNullOrEmpty(data.characterClass) ? Swordsman : data.characterClass);
            if (data.schemaVersion >= 7)
            {
                switch (data.heroIdentity)
                {
                    case "female": restored.Identity = HeroIdentity.Female; break;
                    case "male": restored.Identity = HeroIdentity.Male; break;
                    case null:
                    case "": break;
                    default: return null;
                }
            }
            if (data.schemaVersion >= 2 && !restored.Journal.Restore(data.world)) return null;
            if (data.schemaVersion >= 4)
            {
                if (data.world?.campaign == null || !restored.Journal.Campaign.Restore(data.world.campaign)) return null;
            }
            else restored.Journal.MigrateCampaign();
            var campaign = restored.Journal.Campaign;
            if (campaign.TalentStartingLevel > data.level) return null;
            if (data.schemaVersion < 8 && campaign.Awakened && campaign.HasEvent("academy.intro") &&
                campaign.HasEvent("m10.academy.tutorial"))
                campaign.RecordTalent(TalentGrade.SS, 0);
            if (!restored.RestoreGrowth(data) || data.schemaVersion >= 5 && !restored.RestoreAttributes(data.allocated) ||
                data.schemaVersion >= 6 && !restored.Expedition.Restore(data.expedition)) return null;
            return restored.Inventory.Restore(data.bag.Select(x => x?.ToItem(data.schemaVersion>=3) ?? default).ToArray(),
                data.equipped.Select(x => x?.ToItem(data.schemaVersion>=3) ?? default).ToArray(), restored.ClassId, data.level,
                data.schemaVersion >= 5 ? data.equipped.Select(x => (TrialSlot)(x?.slot ?? 0)).ToArray() : null) &&
                restored.HomeStorage.Restore(data.homeStorage) ? restored : null;
        }

        public bool ClaimChapterStep(string step, int xp, int gold, string item, int count)
        {
            if (Journal.Campaign.HasEvent(step)) return false;
            TrialItem? reward = null;
            if (item.Length != 0)
            {
                var preview = new TrialItem(item,count);
                reward = Inventory.Definition(preview).Slot == TrialSlot.None ? preview :
                    new TrialItem(item,1,Guid.NewGuid());
            }
            return Inventory.TryExchange("",0,reward,() =>
            {
                Journal.Campaign.Record(step);
                if (gold > 0) AwardGold(gold);
                if (xp > 0) AddExperience(xp);
            });
        }
    }

    [Serializable]
    public sealed class TrialSaveData
    {
        public const int Version = 9;
        public ExpeditionData? expedition;
        public TrialItemData[]? homeStorage;
        public int[]? allocated;
        public int rank = 1, gold;
        public string school = "";
        public string[]? skillSlots, exams;
        public LearnedArtData[]? skills;
        public FieldWorldData? world;
        public const string ManualSlot = "manual.1";
        public int schemaVersion;
        public string slotId = "";
        public string characterId = "";
        public string characterClass = "";
        public string heroIdentity = "";
        public int level;
        public long experience;
        public TrialItemData[]? bag;
        public TrialItemData[]? equipped;
    }

    [Serializable]
    public sealed class TrialItemData
    {
        public string definitionId = "";
        public string instanceId = "";
        public int count, enhancement, slot, critical;
        public bool socketed;
        public int health, attack, defense, technique;

        internal static TrialItemData From(TrialItem item) => new()
        {
            definitionId = item.DefinitionId, instanceId = item.InstanceId == Guid.Empty ? "" : item.InstanceId.ToString("D"),
            count = item.Count, health = item.Roll.Health, attack = item.Roll.Attack, defense = item.Roll.Defense, critical = item.Roll.Critical,
            technique = item.Roll.Technique, enhancement = item.Enhancement, socketed = item.Socketed
        };

        internal static TrialItemData FromEquipped(TrialSlot slot, TrialItem item)
        {
            var data = From(item);
            data.slot = (int)slot;
            return data;
        }

        internal TrialItem ToItem(bool readGrowth)
        {
            Guid id = default;
            if (!string.IsNullOrEmpty(instanceId) && (!Guid.TryParseExact(instanceId, "D", out id) || id == Guid.Empty))
                return default;
            return new TrialItem(definitionId, count, id, new TrialStats(health, attack, defense, technique, critical), readGrowth?enhancement:0, readGrowth&&socketed);
        }
    }

    public readonly struct TrialDrop
    {
        public TrialDrop(TrialItemDefinition definition, int percent, int min, int max)
        {
            if (percent is < 0 or > 100 || min < 1 || max < min || max > 999 ||
                definition.Slot != TrialSlot.None && max != 1) throw new ArgumentException("Invalid drop entry.");
            Definition = definition;
            Percent = percent;
            Min = min;
            Max = max;
        }

        private TrialItemDefinition Definition { get; }
        private int Percent { get; }
        private int Min { get; }
        private int Max { get; }

        public TrialItem? Roll(Random random, Func<Guid> nextId)
        {
            if (random.Next(100) >= Percent) return null;
            if (Definition.Slot == TrialSlot.None)
                return new TrialItem(Definition.Id, random.Next(Min, Max + 1));
            TrialStats limit = Definition.MaxRoll;
            return new TrialItem(Definition.Id, 1, nextId(), new TrialStats(random.Next(limit.Health + 1),
                random.Next(limit.Attack + 1), random.Next(limit.Defense + 1), random.Next(limit.Technique + 1), limit.Critical > 0 ? random.Next(limit.Critical + 1) : 0));
        }
    }
}

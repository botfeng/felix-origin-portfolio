#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Felix.Core.Adventure
{
    public enum GrowthResult { Success, Unavailable, Requirement, Materials, Gold, Capacity, Invalid, Already }

    [Serializable]
    public sealed class GrowthCatalog
    {
        public const string Scrap = "item.material.ash_scrap";
        public const string Book = "item.material.field_manual";
        public const string Shard = "item.material.ember_shard";
        public const string Tonic = "item.consumable.field_tonic";

        [Serializable]
        public sealed class Rank
        {
            public int level, material, health, attack, defense, gold;
            public string exam = "", quest = "", region = "", enemy = "", chapter = "";
            public bool open = true;
            public TrialStats Bonus => new(health,attack,defense);
        }

        [Serializable]
        public sealed class Art
        {
            public string id = "", vocation = "", effect = "", school = "";
            public string Path => school.Length == 0 ? id : school;
            public int level, rank, maxLevel, type, count = 1, targets = 1, hitStop;
            public float damage, cooldown, cost, windup, recovery, reach, angle, speed = 26, radius, spread, duration, tickDamage, slow, weakPoint = 1;
            public float DamageAt(int grade, float growth) => damage * (1f + (grade-1) * growth);
        }

        [Serializable]
        public sealed class Product
        {
            public string id = "";
            public int buy, sell;
            public string region = "";
        }

        public Rank[] ranks = Array.Empty<Rank>();
        public Art[] arts = Array.Empty<Art>();
        public Product[] products = Array.Empty<Product>();
        public Recipe[] recipes = Array.Empty<Recipe>();

        [Serializable] public sealed class Recipe
        {
            public string id = "", material = "";
            public int quantity, gold;
        }
        public int killGold, questGold, initialGold, enhanceCost, enhanceMaterial, enhanceCap, socketCost,
            lessonCost, upgradeCost, upgradeMaterial, tonicHeal, equipmentSale;
        public float skillGrowth;

        private Dictionary<string, Art>? skills;
        public Art? Skill(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            skills ??= arts.ToDictionary(art => art.id, StringComparer.Ordinal);
            return skills.TryGetValue(id, out var found) ? found : null;
        }

        public Art[] Paths(string vocation) => arts.Where(a => a.vocation == vocation && a.Path == a.id).ToArray();
        public Art[] Techniques(string school) => arts.Where(a => a.Path == school).ToArray();
        public Product? Offer(string id) => Array.Find(products, p => p.id == id);
        public TrialStats Augment(TrialSlot slot,int grade,bool socket) => slot switch
        {
            TrialSlot.MainWeapon => new TrialStats(0,2*grade+(socket?3:0),0),
            TrialSlot.Chest => new TrialStats(2*grade,0,grade+(socket?3:0)),
            TrialSlot.Necklace => new TrialStats(2*grade+(socket?6:0),0,0,grade),
            TrialSlot.OffHand => new TrialStats(grade, grade, grade, socket ? 4 : 0),
            TrialSlot.Head or TrialSlot.Hands or TrialSlot.Feet => new TrialStats(grade, 0, grade + (socket ? 2 : 0)),
            TrialSlot.Ring or TrialSlot.RingTwo => new TrialStats(grade, 0, 0, grade, grade * 15 + (socket ? 100 : 0)),
            _ => default
        };

        public bool Valid(IReadOnlyDictionary<string,TrialItemDefinition> items)
        {
            if (ranks.Length!=10 || ranks[0].level!=1 || ranks[0].exam.Length!=0 ||
                ranks.Skip(1).Any(r=>r.level<2 || r.level>100 || r.material<1 || !r.Bonus.IsValid || r.exam.Length==0) ||
                ranks.Select(r=>r.level).Distinct().Count()!=ranks.Length ||
                !ranks.SequenceEqual(ranks.OrderBy(r=>r.level))) return false;
            if (arts.Length<9 || arts.Select(a=>a.id).Distinct().Count()!=arts.Length ||
                new[] { TrialCharacter.Swordsman, TrialCharacter.Mage, TrialCharacter.Archer }.Any(id => Paths(id).Length != 3) ||
                arts.Any(a => Array.Find(arts, root => root.id == a.Path && root.vocation == a.vocation && root.Path == root.id) == null) ||
                arts.Any(a=>!TrialCharacter.IsClass(a.vocation) || !a.id.StartsWith("school.",StringComparison.Ordinal) ||
                    a.rank<1 || a.rank>10 || a.level<1 || a.level>100 || a.maxLevel<1 || a.maxLevel>10 ||
                    a.type<0 || a.type>5 || a.count<1 || a.count>3 || a.targets<1 || a.targets>3 ||
                    !(a.damage>0 && a.reach>0 && a.cost>=0 && a.cooldown>0 && a.windup>=0 && a.recovery>0))) return false;
            return products.Select(p=>p.id).Distinct().Count()==products.Length &&
                products.All(p=>items.ContainsKey(p.id) && p.buy>0 && p.sell>=0 && p.sell<p.buy) &&
                recipes.All(recipe => items.ContainsKey(recipe.id) && items.ContainsKey(recipe.material) &&
                    recipe.quantity > 0 && recipe.gold >= 0) &&
                killGold>=0 && questGold>=0 && initialGold>=0 && enhanceCost>0 && enhanceMaterial>0 &&
                enhanceCap is >=1 and <=10 && socketCost>0 && lessonCost>=0 && upgradeCost>0 && upgradeMaterial>0 &&
                tonicHeal>0 && equipmentSale>=0 && skillGrowth>0 && skillGrowth<=1;
        }
    }

    public sealed partial class TrialCharacter
    {
        private readonly Dictionary<string,int> lessons = new(StringComparer.Ordinal);
        private readonly HashSet<string> exams = new(StringComparer.Ordinal);
        private readonly string[] skillSlots = { "", "", "" };
        public GrowthCatalog? Growth => rules.Cultivation;
        public int Rank { get; private set; } = 1;
        public int Gold { get; private set; }
        public string School { get; private set; } = "";
        public bool Passed(string exam) => exams.Contains(exam) || exam == "forest.beacon" && Journal.BossDefeated ||
            exam == "rank.exam.3" && Journal.Submitted("relay_report");
        public int SkillLevel(string id) => lessons.TryGetValue(id,out int level) ? level : 0;
        public string SkillInSlot(int slot) => slot is >=1 and <=3 ? skillSlots[slot-1] : "";
        private GrowthCatalog.Art? EligibleArt(string id)
        {
            var art = Growth?.Skill(id);
            return art!=null && art.vocation==ClassId && Rank>=art.rank && Level>=art.level ? art : null;
        }

        internal void AwardGold(int amount)
        {
            if (Growth!=null && amount>0) Gold += Math.Min(amount,int.MaxValue-Gold);
        }

        public GrowthResult Promote()
        {
            var growth = Growth;
            if (growth == null || Rank >= growth.ranks.Length || !growth.ranks[Rank].open) return GrowthResult.Unavailable;
            return Promote(Passed);
        }

        public bool RankConditions(GrowthCatalog.Rank next) =>
            (next.quest.Length == 0 || Journal.Submitted(next.quest)) &&
            (next.region.Length == 0 || Journal.Campaign.IsUnlocked(next.region)) &&
            (next.enemy.Length == 0 || Journal.Campaign.HasEvent(next.enemy) ||
                next.enemy == "forest.beacon" && Journal.BossDefeated);

        public GrowthResult Promote(Func<string,bool> examCleared)
        {
            if (Growth is not { } g || Rank>=g.ranks.Length) return GrowthResult.Unavailable;
            GrowthCatalog.Rank next = g.ranks[Rank];
            if (Level < next.level || !examCleared(next.exam) || next.open && !RankConditions(next)) return GrowthResult.Requirement;
            return Exchange(next.gold, GrowthCatalog.Scrap, next.material, null, () => { exams.Add(next.exam); Rank++; });
        }

        public GrowthResult Learn(string id, bool tutor)
        {
            if (Growth is not { } g || EligibleArt(id)==null) return GrowthResult.Requirement;
            if (SkillLevel(id)!=0) return GrowthResult.Already;
            return Exchange(tutor?g.lessonCost:0,tutor?"":GrowthCatalog.Book,tutor?0:1,null,()=>lessons.Add(id,1));
        }

        public GrowthResult SelectSchool(string id)
        {
            if (SkillLevel(id) == 0 || EligibleArt(id) is not { } learned) return GrowthResult.Requirement;
            if (School == learned.Path) return GrowthResult.Already;
            School = learned.Path;
            Array.Fill(skillSlots, string.Empty);
            Changed?.Invoke(false);
            return GrowthResult.Success;
        }

        public GrowthResult Bind(int slot,string id)
        {
            if (slot is <1 or >3) return GrowthResult.Invalid;
            if (id.Length != 0 && (SkillLevel(id) == 0 || EligibleArt(id)?.Path != School)) return GrowthResult.Requirement;
            if (id.Length!=0)
                for (int i=0;i<skillSlots.Length;i++)
                    if (skillSlots[i]==id) skillSlots[i]="";
            skillSlots[slot-1]=id;
            Changed?.Invoke(false);
            return GrowthResult.Success;
        }

        public GrowthResult Upgrade(string id)
        {
            int level=SkillLevel(id);
            if (Growth is not { } g || EligibleArt(id) is not { } art || level<1 || level>=art.maxLevel ||
                level>=Rank+1) return GrowthResult.Requirement;
            return Exchange(g.upgradeCost*level,GrowthCatalog.Scrap,g.upgradeMaterial*level,null,()=>lessons[id]=level+1);
        }

        public GrowthResult Buy(string id)
        {
            if (Growth?.Offer(id) is not { } offer) return GrowthResult.Invalid;
            return Exchange(offer.buy, "", 0, CreateItem(id), () => { });
        }

        public GrowthResult Craft(string id)
        {
            var recipe = Growth?.recipes.FirstOrDefault(entry => entry.id == id);
            return recipe == null ? GrowthResult.Unavailable :
                Exchange(recipe.gold, recipe.material, recipe.quantity, CreateItem(id), () => { });
        }

        public GrowthResult Disassemble(int index, TrialItem expected)
        {
            if (Growth == null || index < 0 || index >= Inventory.Bag.Count ||
                !Inventory.Bag[index].Equals(expected) || expected.InstanceId == Guid.Empty) return GrowthResult.Invalid;
            int quantity = 1 + Math.Min(3, (int)Inventory.Definition(expected).Quality / 2);
            return Inventory.TryTrade(next => next.Remove(index, 1) &&
                next.TryAdd(new TrialItem(GrowthCatalog.Scrap, quantity)) == InventoryResult.Success, () => { })
                ? GrowthResult.Success : GrowthResult.Capacity;
        }

        private TrialItem CreateItem(string id)
        {
            var definition = rules.Items[id];
            return new TrialItem(id, 1, definition.Slot == TrialSlot.None ? Guid.Empty : Guid.NewGuid());
        }

        public int SalePrice(TrialItem item) => Growth is { } g ? g.Offer(item.DefinitionId)?.sell ??
            (item.InstanceId!=Guid.Empty?g.equipmentSale+item.Enhancement*2:1) : 0;

        public GrowthResult Sell(int index,TrialItem expected)
        {
            if (Growth==null || index<0 || index>=Inventory.Bag.Count ||
                !Inventory.Bag[index].Equals(expected)) return GrowthResult.Invalid;
            var item = Inventory.Bag[index];
            int value=SalePrice(item);
            if (value<=0 || Gold>int.MaxValue-value) return GrowthResult.Invalid;
            return Inventory.TryTrade(next=>next.Remove(index,1),()=>Gold+=value)
                ? GrowthResult.Success : GrowthResult.Invalid;
        }

        public GrowthResult Enhance(Guid id, bool socket)
        {
            if (Growth is not { } g || Inventory.FindEquipment(id) is not { } item) return GrowthResult.Invalid;
            if (socket ? item.Socketed || item.Enhancement<1 : item.Enhancement>=g.enhanceCap) return GrowthResult.Requirement;
            int grade=item.Enhancement+1;
            string material=socket?GrowthCatalog.Shard:GrowthCatalog.Scrap;
            int needed=socket?1:g.enhanceMaterial*grade;
            int cost=socket?g.socketCost:g.enhanceCost*grade;
            if (Gold<cost) return GrowthResult.Gold;
            if (Inventory.CountOf(material)<needed) return GrowthResult.Materials;
            return Inventory.TryTrade(next=>next.Spend(material,needed) &&
                next.ReplaceEquipment(item.WithAugment(socket?item.Enhancement:grade,item.Socketed||socket)),
                ()=>Gold-=cost) ? GrowthResult.Success : GrowthResult.Invalid;
        }

        public GrowthResult DrinkTonic(Action<float> heal)
        {
            if (Growth is not { } g) return GrowthResult.Unavailable;
            return Exchange(0,GrowthCatalog.Tonic,1,null,()=>heal(g.tonicHeal));
        }

        private GrowthResult Exchange(int gold,string material,int count,TrialItem? reward,Action commit)
        {
            if (Gold<gold) return GrowthResult.Gold;
            if (Inventory.CountOf(material)<count) return GrowthResult.Materials;
            return Inventory.TryExchange(material,count,reward,()=>{ Gold-=gold; commit(); })
                ? GrowthResult.Success : GrowthResult.Capacity;
        }

        private bool RestoreGrowth(TrialSaveData data)
        {
            if (data.schemaVersion<3 || Growth==null) return true;
            if (data.rank<1 || data.rank>Growth.ranks.Length || data.gold<0 ||
                data.skills==null || data.exams==null || data.skillSlots==null || data.skillSlots.Length!=3 ||
                data.exams.Length!=data.rank-1 || data.skills.Length>Growth.arts.Length) return false;
            for (int i=1;i<data.rank;i++)
            {
                if (Level<Growth.ranks[i].level || data.exams[i-1]!=Growth.ranks[i].exam ||
                    data.exams[i-1]=="forest.beacon" && !Journal.BossDefeated ||
                    data.exams[i-1]=="rank.exam.3" && !Journal.Submitted("relay_report") || !exams.Add(data.exams[i-1])) return false;
            }
            Rank=data.rank; Gold=data.gold;
            foreach (var skill in data.skills)
            {
                if (skill==null || EligibleArt(skill.id) is not { } art ||
                    skill.level<1 || skill.level>Math.Min(art.maxLevel,Rank+1) || !lessons.TryAdd(skill.id,skill.level)) return false;
            }
            School=data.school ?? "";
            if (School.Length != 0 && !lessons.Keys.Any(id => Growth.Skill(id)?.Path == School)) return false;
            var bound = new HashSet<string>(StringComparer.Ordinal);
            for (int i=0;i<skillSlots.Length;i++)
            {
                string id=data.skillSlots[i] ?? "";
                if (id.Length > 0 && (SkillLevel(id) == 0 || Growth.Skill(id)?.Path != School || !bound.Add(id))) return false;
                skillSlots[i]=id;
            }
            return true;
        }
    }

    [Serializable]
    public sealed class LearnedArtData { public string id = ""; public int level; }
}

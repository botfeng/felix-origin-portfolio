#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Felix.Core.Adventure
{
    public enum QuestStage { Available, Active, Ready, Submitted }
    [Serializable] public sealed class QuestObjective
    {
        public string kind = "", target = "", place = "";
    }

    [Serializable] public sealed class FieldQuest
    {
        public string id = "", prerequisite = "", giver = "", receiver = "", target = "", item = "", rewardItem = "";
        public int goal, xp, gold = -1;
        public string region = "", chapter = "", place = "";
        public QuestObjective[] objectives = Array.Empty<QuestObjective>();
        public bool autoStart, autoComplete, creditBeforeStart;
    }
    [Serializable] public sealed class FieldEntry
    {
        public string id = "";
        public int progress;
        public bool submitted;
        public string[] completed = Array.Empty<string>();
    }
    [Serializable] public sealed class FieldWorldData
    {
        public FieldEntry[] entries = Array.Empty<FieldEntry>();
        public FieldEntry[] preStartProgress = Array.Empty<FieldEntry>();
        public string tracked = "", checkpoint = "camp";
        public bool bossDefeated;
        public int seenPresentations;
        public CampaignData? campaign;
    }

    public sealed class FieldJournal
    {
        private readonly Dictionary<string, FieldEntry> entries = new();
        private readonly Dictionary<string, int> preStartProgress = new();
        private readonly HashSet<Guid> credited = new();
        public string Tracked { get; private set; } = "";
        public bool BossDefeated { get; private set; }
        public CampaignProgress Campaign { get; } = new();

        internal void MigrateCampaign()
        {
            // Earlier adventures began after awakening, in the forest camp or its watch station.
            Campaign.SetLocation("forest", Checkpoint);
            entries.Add("enrollment", new FieldEntry { id = "enrollment", progress = 1, submitted = true });
            entries.Add("dispatch", new FieldEntry { id = "dispatch", progress = 1, submitted = true });
            Campaign.Record("academy.intro");
        }

        public QuestObjective? NextObjective(FieldQuest quest)
        {
            entries.TryGetValue(quest.id, out var entry);
            return quest.objectives.FirstOrDefault(objective => entry == null || !entry.completed.Contains(objective.target));
        }
        private int seenPresentations;
        public string Checkpoint { get; private set; } = "camp";
        public bool Submitted(string id) => entries.TryGetValue(id,out var e) && e.submitted;
        public bool Unlocked(FieldQuest q) => q.prerequisite.Length == 0 || Submitted(q.prerequisite);
        public int Progress(FieldQuest q, TrialInventory bag) => Math.Min(q.goal, q.item.Length > 0 ?
            bag.CountOf(q.item) : entries.TryGetValue(q.id,out var e) ? e.progress : 0);
        public QuestStage Stage(FieldQuest q, TrialInventory bag) => !entries.ContainsKey(q.id) ? QuestStage.Available :
            Submitted(q.id) ? QuestStage.Submitted : Progress(q,bag) >= q.goal ? QuestStage.Ready : QuestStage.Active;
        public bool Accept(FieldQuest q, bool select = true)
        {
            var entry = new FieldEntry { id = q.id };
            if (!Unlocked(q) || !entries.TryAdd(q.id, entry)) return false;
            if (preStartProgress.Remove(q.id, out int progress))
                entry.progress = Math.Min(q.goal, progress);
            if (select && Tracked.Length == 0) Track(q.id);
            return true;
        }
        public void ClearTracking() => Tracked = "";
        public void Track(string id)
        {
            if (entries.ContainsKey(id) && !Submitted(id)) Tracked=id;
        }
        public void VisitWatch() => Checkpoint = "watch";
        public void ReturnToCamp() => Checkpoint = "camp";
        public bool HasPresented(int cue) => cue > 0 && (seenPresentations & cue) != 0;
        public bool TryPresent(int cue)
        {
            if (cue <= 0 || HasPresented(cue)) return false;
            seenPresentations |= cue;
            return true;
        }
        public void Observe(IEnumerable<FieldQuest> quests,string target, Guid life = default)
        {
            if (life != Guid.Empty && !credited.Add(life)) return;
            if (target == "boss") BossDefeated = true;
            foreach (var q in quests)
            {
                if (q.objectives.Length != 0)
                {
                    if (entries.TryGetValue(q.id, out var multi) && !multi.submitted &&
                        q.objectives.Any(objective => objective.target == target) && !multi.completed.Contains(target))
                    {
                        multi.completed = multi.completed.Append(target).ToArray();
                        multi.progress = multi.completed.Length;
                    }
                    continue;
                }
                if (q.target != target) continue;
                if (entries.TryGetValue(q.id, out var entry))
                {
                    if (!entry.submitted) entry.progress = Math.Min(q.goal, entry.progress + 1);
                }
                else if (q.autoStart && q.creditBeforeStart && life != Guid.Empty)
                {
                    preStartProgress.TryGetValue(q.id, out int progress);
                    preStartProgress[q.id] = Math.Min(q.goal, progress + 1);
                }
            }
        }
        public bool Claim(FieldQuest q,TrialCharacter owner)
        {
            if (Stage(q,owner.Inventory) != QuestStage.Ready) return false;
            TrialItem? reward=null;
            if (q.rewardItem.Length > 0)
            {
                var template = new TrialItem(q.rewardItem,1);
                reward = owner.Inventory.Definition(template).Slot == TrialSlot.None ? template :
                    new TrialItem(q.rewardItem,1,Guid.NewGuid());
            }
            return owner.Inventory.TryExchange(q.item,q.item.Length>0?q.goal:0,reward,() =>
            {
                entries[q.id].submitted=true;
                if (Tracked==q.id) Tracked="";
                owner.AwardGold(q.gold >= 0 ? q.gold : owner.Growth?.questGold ?? 0);
                owner.AddExperience(q.xp);
            });
        }
        // Definitions list prerequisites before their successors.
        public void Advance(IReadOnlyList<FieldQuest> quests, TrialCharacter owner, Action<FieldQuest> rewardDelivered)
        {
            foreach (var quest in quests)
            {
                if (quest.autoStart && Unlocked(quest)) Accept(quest, false);
                if (quest.autoComplete && Claim(quest, owner)) rewardDelivered(quest);
            }
        }

        public bool Matches(IReadOnlyList<FieldQuest> quests)
        {
            foreach (var entry in entries.Values)
            {
                var quest=quests.FirstOrDefault(q=>q.id==entry.id);
                if (quest==null || !Unlocked(quest) || entry.progress>quest.goal ||
                    (entry.submitted && quest.item.Length==0 && entry.progress!=quest.goal) ||
                    (quest.objectives.Length == 0 ? entry.completed.Length != 0 :
                    entry.completed.Length != entry.progress || entry.completed.Any(key => !quest.objectives.Any(o => o.target == key))))
                    return false;
            }
            foreach (var pending in preStartProgress)
            {
                var quest = quests.FirstOrDefault(q => q.id == pending.Key);
                if (quest == null || !quest.autoStart || !quest.creditBeforeStart ||
                    pending.Value > quest.goal || entries.ContainsKey(pending.Key)) return false;
            }
            var final=quests.FirstOrDefault(q=>q.target=="boss");
            return final!=null && BossDefeated==(entries.TryGetValue(final.id,out var recorded) && recorded.progress==final.goal);
        }
        private static FieldEntry Copy(FieldEntry e) => new()
        {
            id = e.id, progress = e.progress, submitted = e.submitted,
            completed = e.completed == null ? Array.Empty<string>() : (string[])e.completed.Clone()
        };
        public FieldWorldData Snapshot() => new()
        {
            entries = entries.Values.Select(Copy).ToArray(),
            preStartProgress = preStartProgress.Select(progress =>
                new FieldEntry { id = progress.Key, progress = progress.Value }).ToArray(),
            tracked = Tracked,
            checkpoint = Checkpoint,
            bossDefeated = BossDefeated,
            seenPresentations = seenPresentations,
            campaign = Campaign.Snapshot()
        };
        internal bool Restore(FieldWorldData? world)
        {
            if (world?.entries == null || world.entries.Length>256 || (world.checkpoint!="camp" && world.checkpoint!="watch")) return false;
            foreach(var entry in world.entries)
                if (entry==null || string.IsNullOrEmpty(entry.id) || entry.progress<0 || entry.completed?.Length > 32 ||
                    entry.completed?.Distinct().Count() != entry.completed?.Length || !entries.TryAdd(entry.id,Copy(entry))) return false;
            if (world.preStartProgress?.Length > 256) return false;
            foreach (var entry in world.preStartProgress ?? Array.Empty<FieldEntry>())
                if (entry == null || string.IsNullOrEmpty(entry.id) || entry.progress <= 0 || entry.submitted ||
                    !preStartProgress.TryAdd(entry.id, entry.progress)) return false;
            if (!string.IsNullOrEmpty(world.tracked) && (!entries.ContainsKey(world.tracked) || Submitted(world.tracked))) return false;
            Tracked=world.tracked ?? ""; Checkpoint=world.checkpoint; BossDefeated=world.bossDefeated;
            seenPresentations = Math.Max(0, world.seenPresentations);
            return true;
        }
    }
}

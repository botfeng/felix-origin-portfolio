#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;

namespace Felix.Core.Adventure
{
    [Serializable]
    public sealed class CampaignData
    {
        public bool awakened = true;
        public bool usesTalent;
        public TalentGrade talent;
        public int talentStartingLevel;
        public string region = "forest", spawn = "camp", trackedSite = "";
        public string[] discovered = Array.Empty<string>(), events = Array.Empty<string>(), unlocked = Array.Empty<string>();
        public CampaignCooldown[] cooldowns = Array.Empty<CampaignCooldown>();
        public float elapsed;
    }

    [Serializable]
    public sealed class CampaignCooldown
    {
        public string id = "";
        public float until;
    }

    public sealed class CampaignProgress
    {
        private readonly HashSet<string> discovered = new(StringComparer.Ordinal);
        private readonly HashSet<string> events = new(StringComparer.Ordinal);
        private readonly HashSet<string> unlocked = new(StringComparer.Ordinal) { "academy", "forest" };
        private readonly Dictionary<string, float> cooldowns = new(StringComparer.Ordinal);
        public bool Awakened { get; private set; } = true;
        public bool UsesTalent { get; private set; }
        public TalentGrade Talent { get; private set; }
        public int TalentStartingLevel { get; private set; }
        public bool NeedsTalent => UsesTalent && Talent == TalentGrade.Unknown;
        public string Region { get; private set; } = "forest";
        public string Spawn { get; private set; } = "camp";
        public float Elapsed { get; private set; }
        public string TrackedSite { get; set; } = "";

        internal void Begin()
        {
            Awakened = false;
            unlocked.Remove("forest");
            SetLocation("academy", "camp");
        }

        internal void Awaken() => Awakened = true;
        public void EnableFirstTalent()
        {
            if (!Awakened && Talent == TalentGrade.Unknown) UsesTalent = true;
        }

        internal void RecordTalent(TalentGrade grade, int initialLevel)
        {
            Talent = grade;
            TalentStartingLevel = initialLevel;
        }
        public void SetLocation(string region, string spawn)
        {
            Region = region;
            Spawn = spawn;
        }

        public bool IsUnlocked(string region) => unlocked.Contains(region);
        public void Unlock(string region) => unlocked.Add(region);
        public bool Discover(string region, string place) => discovered.Add(region + "/" + place);
        public bool Discovered(string region, string place) => discovered.Contains(region + "/" + place);
        public bool HasEvent(string id) => events.Contains(id);
        public bool Record(string id) => events.Add(id);
        internal void ClearExpeditionClaim(string id) => events.Remove(id + ".ready");
        public void Tick(float seconds) => Elapsed += Math.Max(0f, seconds);
        public bool Waiting(string id) => cooldowns.TryGetValue(id, out float until) && until > Elapsed;
        public void Delay(string id, float seconds) => cooldowns[id] = Elapsed + seconds;

        internal CampaignData Snapshot() => new()
        {
            awakened = Awakened, usesTalent = UsesTalent, talent = Talent, talentStartingLevel = TalentStartingLevel,
            region = Region, spawn = Spawn, elapsed = Elapsed, trackedSite = TrackedSite,
            discovered = discovered.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            events = events.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            unlocked = unlocked.OrderBy(id => id, StringComparer.Ordinal).ToArray(),
            cooldowns = cooldowns.Where(pair => pair.Value > Elapsed).OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new CampaignCooldown { id = pair.Key, until = pair.Value }).ToArray()
        };

        internal bool Restore(CampaignData data)
        {
            if ((!string.IsNullOrEmpty(data.trackedSite) && !ValidId(data.trackedSite)) || !ValidId(data.region) || !ValidId(data.spawn) || !float.IsFinite(data.elapsed) || data.elapsed < 0 ||
                !ValidIds(data.discovered) || !ValidIds(data.events) || !ValidIds(data.unlocked) ||
                data.cooldowns == null || data.cooldowns.Length > 2048 || (!data.awakened && data.region != "academy") ||
                data.talent < TalentGrade.Unknown || data.talent > TalentGrade.SSS || data.talentStartingLevel is < 0 or > 100 ||
                data.usesTalent && (data.talent == TalentGrade.Unknown ? data.awakened || data.talentStartingLevel != 0 :
                    data.talentStartingLevel < 1 || !data.awakened && data.talent == TalentGrade.SSS) ||
                !data.usesTalent && data.talentStartingLevel != 0)
                return false;
            TrackedSite = data.trackedSite ?? "";
            Awakened = data.awakened;
            UsesTalent = data.usesTalent;
            RecordTalent(data.talent, data.talentStartingLevel);
            SetLocation(data.region, data.spawn);
            Elapsed = data.elapsed;
            discovered.UnionWith(data.discovered);
            events.UnionWith(data.events);
            unlocked.Clear();
            unlocked.UnionWith(data.unlocked);
            unlocked.Add("academy");
            foreach (var row in data.cooldowns)
                if (row == null || !ValidId(row.id) || !float.IsFinite(row.until) || row.until < 0 ||
                    !cooldowns.TryAdd(row.id, row.until)) return false;
            return true;
        }

        private static bool ValidId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 128;
        private static bool ValidIds(string[] rows) => rows != null && rows.Length <= 2048 && rows.All(ValidId);
    }
}


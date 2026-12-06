#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Felix.Core.Adventure;
using UnityEngine;

namespace Felix.Runtime.Adventure
{
    [Serializable]
    internal sealed class RegionLink
    {
        public string id = "", destination = "", spawn = "camp", requires = "";
    }

    [Serializable]
    public sealed class FieldInteraction
    {
        public string id = "", eventId = "", mode = "", model = "";
        public float x, y, z;
        public bool exactY;
    }

    internal enum MapCategory { City, Exploration, Story }

    [Serializable]
    public sealed class MapTrail
    {
        public FieldPoint[] points = Array.Empty<FieldPoint>();
    }

    [Serializable]
    internal sealed class CampaignRegion
    {
        public string id = "", scene = "", map = "", content = "";
        public string sceneFolder = "";
        public string chapterLayout = "";
        internal ChapterPlacement? CustomChapter { get; private set; }
        internal void ApplyChapterLayout()
        {
            if (chapterLayout.Length == 0) return;
            if (!LegacyForest || !Authored) throw new InvalidOperationException("A custom chapter requires a forest scene path.");
            CustomChapter = ChapterPlacement.Read(chapterLayout);
            CustomChapter.Apply(this);
        }
        public float arrivalYaw, fallLimit, safeRadius;
        public int referenceLevel;
        internal bool Authored => !string.IsNullOrEmpty(sceneFolder);
        internal string ScenePath => (Authored ? sceneFolder : "Assets/Felix/Scenes/") + scene + ".unity";
        private SurveyGround? ground;
        internal SurveyGround Ground => ground ??= Resources.Load<SurveyGround>("Art17Local/" + id + "Ground") ??
            throw new InvalidOperationException("Missing surveyed ground for " + id);
        public MapCategory category;
        public string unlocksWith = "";
        public float mapMinX, mapMaxX, mapMinZ, mapMaxZ;
        // UV rectangle uses bottom-left origin, independently of the surveyed world bounds.
        public Vector4 mapUv = new(0, 0, 1, 1);
        public MapTrail[] trails = Array.Empty<MapTrail>();
        public float spawnRadius, retireRadius;
        internal bool SafeHub => category == MapCategory.City;
        public RegionLink[] links = Array.Empty<RegionLink>();
        public FieldPoint[] arrivals = Array.Empty<FieldPoint>();
        public string[] saves = Array.Empty<string>();
        internal MarchDefinition Content { get; set; } = null!;
        internal bool LegacyForest => id == "forest";
        internal string Label => "world." + id;
        internal FieldPoint? Arrival(string marker) => Arrivals().FirstOrDefault(point => point.id == marker);
        internal IEnumerable<FieldPoint> Arrivals() => arrivals.Concat(Content.route);
    }

    [Serializable]
    internal sealed class CampaignDefinition
    {
        public CampaignRegion[] regions = Array.Empty<CampaignRegion>();
        internal FieldQuest[] Quests { get; private set; } = Array.Empty<FieldQuest>();
        internal CampaignRegion? Find(string id) => regions.FirstOrDefault(region => region.id == id);
        internal CampaignRegion Start => Find("academy") ?? throw new InvalidOperationException("Academy region is missing.");

        internal RegionLink? NextLink(CampaignRegion start, string target, Func<RegionLink, bool> available)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal) { start.id };
            var queue = new Queue<(CampaignRegion Region, RegionLink? First)>();
            queue.Enqueue((start, null));
            while (queue.Count > 0)
            {
                var (current, first) = queue.Dequeue();
                foreach (var link in current.links)
                {
                    if (!available(link) || !seen.Add(link.destination)) continue;
                    if (link.destination == target) return first ?? link;
                    if (Find(link.destination) is { } region) queue.Enqueue((region, first ?? link));
                }
            }
            return null;
        }

        private static CampaignDefinition? cached;
        internal static CampaignDefinition Load() => cached ??= Create();

        private static CampaignDefinition Create()
        {
            var result = Read<CampaignDefinition>("Campaign");
            foreach (var region in result.regions)
            {
                region.Content = Read<MarchDefinition>(region.content);
                region.ApplyChapterLayout();
            }

            result.Quests = result.regions.SelectMany(region => region.Content.quests).ToArray();
            var questIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var region in result.regions)
            {
                foreach (var quest in region.Content.quests)
                {
                    if (quest.id.Length == 0 || !questIds.Add(quest.id))
                        throw new InvalidOperationException("Invalid campaign quest: " + quest.id);
                    quest.region = region.id;
                    if (quest.chapter.Length == 0) quest.chapter = "forest";
                    if (quest.objectives.Length > 0 &&
                        (quest.objectives.Length != quest.goal || quest.objectives.Select(o => o.target).Distinct().Count() != quest.goal))
                        throw new InvalidOperationException("Invalid quest objectives: " + quest.id);
                }
                if (region.Arrival("camp") == null || region.mapMinX >= region.mapMaxX || region.mapMinZ >= region.mapMaxZ ||
                    !Enum.IsDefined(typeof(MapCategory), region.category) || region.SafeHub && region.Content.spawns.Length != 0 ||
                    region.spawnRadius < 0f || region.spawnRadius > 0f && region.retireRadius <= region.spawnRadius ||
                    region.saves.Any(id => region.Arrival(id) == null))
                    throw new InvalidOperationException("Invalid campaign region: " + region.id);
            }
            foreach (var region in result.regions)
            {
                if (region.unlocksWith.Length > 0 && !questIds.Contains(region.unlocksWith))
                    throw new InvalidOperationException("Invalid region unlock: " + region.id);
                foreach (var link in region.links)
                    if (region.Arrival(link.id) == null || result.Find(link.destination)?.Arrival(link.spawn) == null ||
                        (link.requires.Length != 0 && !questIds.Contains(link.requires)))
                        throw new InvalidOperationException("Invalid campaign route: " + region.id + "/" + link.id);
            }
            // A return-to-town quest can depend on a later region in the catalogue.
            var ordered = new List<FieldQuest>(result.Quests.Length);
            var resolved = new HashSet<string>(StringComparer.Ordinal);
            while (ordered.Count < result.Quests.Length)
            {
                int before = ordered.Count;
                foreach (var quest in result.Quests)
                    if (!resolved.Contains(quest.id) && (quest.prerequisite.Length == 0 || resolved.Contains(quest.prerequisite)))
                    {
                        ordered.Add(quest);
                        resolved.Add(quest.id);
                    }
                if (before == ordered.Count)
                    throw new InvalidOperationException("Missing or cyclic campaign quest prerequisites: " +
                        string.Join(", ", result.Quests.Where(q => !resolved.Contains(q.id)).Select(q => q.id)));
            }
            result.Quests = ordered.ToArray();
            return result;
        }

        private static T Read<T>(string name)
        {
            var asset = Resources.Load<TextAsset>(name);
            if (asset == null) throw new InvalidOperationException("Missing campaign resource: " + name);
            return JsonUtility.FromJson<T>(asset.text);
        }
    }
}


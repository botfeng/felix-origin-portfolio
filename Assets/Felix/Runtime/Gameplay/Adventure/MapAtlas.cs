using System;
using System.Collections.Generic;
using System.Linq;
using Felix.Core.Adventure;
using UnityEngine;
using UnityEngine.UI;
using L = Felix.Runtime.UI.GameLanguage;

namespace Felix.Runtime.Adventure
{
    internal enum ChartKind { Anchor, Service, Passage, Landmark, Activity, Camp }

    internal sealed class ChartMark
    {
        internal string Id, Key, Icon;
        internal Vector2 Metres;
        internal ChartKind Kind;
        internal ExpeditionSite Site;
        internal string Family;
        internal bool Discoverable, Underground;
        internal string Name => Kind == ChartKind.Camp ? L.Format("chart.campNumber", Id.Substring(Id.LastIndexOf('.') + 1)) : L.Get(Key);
    }

    // Both maps share surveyed coordinates, discovery rules, icon keys and the same region catalog.
    internal sealed class MapAtlas
    {
        [Serializable] private sealed class CampSurvey { public FieldPoint[] sites = Array.Empty<FieldPoint>(); }
        private readonly ForestMarch current;
        private readonly AdventureTrial trial;
        private readonly Dictionary<string, List<ChartMark>> catalogs = new();
        private static readonly Dictionary<string, Sprite> pictures = new();
        private float nextDiscovery;
        private CampaignProgress Progress => trial.Character.Journal.Campaign;
        internal MapAtlas(AdventureTrial trial, ForestMarch current) { this.trial = trial; this.current = current; }

        internal static Vector2 Surveyed(CampaignRegion region, float x, float z)
        {
            if (region != null && region.Authored && !M11MapSheet.IsSpring(region) &&
                region.Ground.TryPoint(x, z, out Vector3 point))
                return new Vector2(point.x, point.z);
            return new Vector2(x, z);
        }

        internal static Rect Bounds(CampaignRegion region) => region == null ? Rect.MinMaxRect(-28,-6,28,134) :
            Rect.MinMaxRect(region.mapMinX, region.mapMinZ, region.mapMaxX, region.mapMaxZ);
        internal static Rect TextureRect(CampaignRegion region)
        {
            Vector4 uv = region?.mapUv ?? new Vector4(.3046875f,.01171875f,.390625f,.9765625f);
            return new Rect(uv.x, uv.y, uv.z, uv.w);
        }
        internal static Texture2D Texture(CampaignRegion area)
        {
            if (area?.map == "Art094Local/Maps/world_wilds_forest_map")
            {
                var revisedForest = Resources.Load<Texture2D>("Felix/Art023/Maps/world_wilds_forest_map");
                if (revisedForest) return revisedForest;
            }
            return Resources.Load<Texture2D>(string.IsNullOrEmpty(area?.map) ? "UI/Maps/forest_march_map" : area.map);
        }
        internal static Sprite SpriteFor(string key, string folder = "MapMarkers")
        {
            if (string.IsNullOrEmpty(key)) return null;
            string path = "Art094Local/" + folder + "/" + key;
            if (pictures.TryGetValue(path, out var sprite)) return sprite;
            var texture = Resources.Load<Texture2D>(path);
            if (texture != null)
            {
                Vector4 border = folder=="Maps/M11/ART028/UI" && key=="map_details" ? Vector4.one*24f : Vector4.zero;
                sprite = Sprite.Create(texture, new Rect(0,0,texture.width,texture.height), Vector2.one * .5f,
                    100,0,SpriteMeshType.FullRect,border);
                sprite.name = key;
            }
            else if (folder == "MapMarkers") sprite = Resources.Load<Sprite>("UI/Icons/Map/" + key);
            pictures[path] = sprite;
            return sprite;
        }

        internal List<ChartMark> Marks(CampaignRegion area)
        {
            string key = area?.id ?? "";
            if (catalogs.TryGetValue(key, out var marks)) return marks;
            catalogs[key] = marks = new List<ChartMark>();
            MarchDefinition content = area?.Content ?? current.Definition;
            void Add(FieldPoint point, ChartKind kind, string label, string icon, bool discover = false)
            {
                if (point == null || marks.Any(m => m.Id == point.id)) return;
                marks.Add(new ChartMark {Id=point.id, Metres=Surveyed(area,point.x,point.z), Key=label, Icon=icon, Kind=kind, Discoverable=discover});
            }
            if (area != null)
            {
                foreach (string id in area.saves)
                    Add(area.Arrival(id), ChartKind.Anchor, CheckpointKey(area,id),"map_waypoint_normal");
                foreach (var link in area.links)
                    Add(area.Arrival(link.id),ChartKind.Passage,
                        M11MapSheet.IsSpring(area) && link.destination=="academy" ? "m11.map.gate" :
                        M11MapSheet.IsSpring(trial.World?.Find(link.destination)) ? "m11.map.academyGate" :
                        "march."+link.id,link.destination=="academy"?"map_return_town":"map_gate");
            }
            foreach (var npc in content.stations) Add(npc, ChartKind.Service, "march."+npc.id,"map_npc");
            foreach (var actor in content.interactions.Where(i=>i.mode is "awake" or "growth" or "expedition"))
                Add(new FieldPoint{id=actor.id,x=actor.x,z=actor.z},ChartKind.Service,"march."+actor.id,"map_npc");
            foreach (var point in content.route)
                Add(point,ChartKind.Landmark,point.id == "beacon" ? "march.destination.beacon" : "march."+point.id, "map_savepoint");
            if (area == null) return marks;

            foreach (var site in trial.ExpeditionCatalog?.sites ?? Array.Empty<ExpeditionSite>())
            {
                if (site.region!=area.id || site.paused) continue;
                var icon = site.kind switch { "gather"=>"map_gather","chest"=>"map_treasure","challenge"=>"map_hidden_challenge",
                    "investigate"=>"map_quest_target",_=>"map_npc" };
                var mark = new ChartMark { Id=site.id, Key=site.Label, Icon=icon, Kind=ChartKind.Activity,
                    Site=site, Metres=Surveyed(area,site.x,site.z), Discoverable=true };
                marks.Add(mark);
            }
            foreach (var spawn in content.spawns.Where(s=>s.kind=="elite" || s.role=="elite"))
                Add(new FieldPoint{id=spawn.id,x=spawn.x,z=spawn.z},ChartKind.Activity,"chart.elite","map_elite",true);
            if (M11MapSheet.IsSpring(area))
            {
                // Survey/CoordinateRegister.tsv and the validated spring side of PassRoad.tsv.
                AddSpringSurvey("m11.map.home",new Vector2(68.9f,-198.89f),ChartKind.Service,"map_savepoint");
                AddSpringSurvey("m11.map.merchant",new Vector2(57f,-191f),ChartKind.Service,"map_npc");
                AddSpringSurvey("m11.map.workshop",new Vector2(94.2f,-175.9f),ChartKind.Service,"map_npc");
                AddSpringSurvey(M11MapSheet.CaveMarker,M11MapSheet.Metres(M11MapSheet.CaveEntry),ChartKind.Passage,"map_gate");
                AddSpringSurvey("m11.map.caveExit",M11MapSheet.Metres(M11MapSheet.CaveExit),ChartKind.Passage,"map_return_town",true);
                AddSpringSurvey(M11MapSheet.PassMarker,M11MapSheet.PassMarkerPosition,ChartKind.Passage,"map_gate");
                AddSpringSurvey("m11.map.road",new Vector2(-46.8f,-172.9f),ChartKind.Service,"map_savepoint");
                AddSpringSurvey("m11.map.temple",new Vector2(139.2f,136.1f),ChartKind.Service,"map_savepoint");
                AddSpringSurvey("m11.map.beacon",new Vector2(349.2f,295.1f),ChartKind.Service,"map_savepoint");
                AddSpringSurvey("m11.map.chapterBoss",new Vector2(344.27f,287.58f),ChartKind.Activity,"map_elite");
                if (area == current.Area)
                    foreach (var camp in current.TribeCamps)
                    {
                        if (marks.Any(mark => mark.Id == camp.siteId)) continue;
                        marks.Add(new ChartMark { Id=camp.siteId,Kind=ChartKind.Camp,Key="chart.camp",
                            Metres=M11MapSheet.Metres(camp.transform.position),Discoverable=true,
                            Family=camp.Layout?.StartsWith("A",StringComparison.Ordinal)==true?"armory":"" });
                    }
            }
            if (area.id == "wilds")
            {
                // M094CampMap is surveyed from the twelve scene prefab roots, in metres.
                var records = JsonUtility.FromJson<CampSurvey>(Resources.Load<TextAsset>("M094CampMap").text);
                var rules = ForestCampSites.Read();
                foreach (var site in records.sites)
                {
                    var root = current.Area == area ? current.TribeCamps.Find(c=>c.siteId==site.id) : null;
                    var position = root == null ? new Vector2(site.x,site.z) : new Vector2(root.transform.position.x,root.transform.position.z);
                    marks.Add(new ChartMark { Id=site.id, Kind=ChartKind.Camp, Key="chart.camp", Metres=position,
                        Family=Array.Find(rules.sites,slot=>slot.id==site.id)?.family, Discoverable=true });
                }
            }
            return marks;

            void AddSpringSurvey(string id,Vector2 position,ChartKind kind,string icon,bool underground=false)
            {
                if (marks.Any(mark=>mark.Kind==kind && mark.Underground==underground &&
                    (mark.Metres-position).sqrMagnitude<.5f)) return;
                marks.Add(new ChartMark { Id=id,Key=id,Icon=icon,Metres=position,Kind=kind,Underground=underground });
            }
        }

        internal static string CheckpointKey(CampaignRegion area,string id) =>
            area.id=="academy" && id=="camp" ? "map.travel.cityCamp" :
            M11MapSheet.IsSpring(area) && id=="camp" ? "m11.map.anchor.home" :
            M11MapSheet.IsSpring(area) && id=="temple" ? "m11.map.anchor.temple" :
            M11MapSheet.IsSpring(area) && id=="watch" ? "m11.map.anchor.watch" :
            id is "camp" or "watch" ? "march."+id : "march.checkpoint."+id;

        private bool Eligible(ChartMark mark)
        {
            var site=mark.Site;
            return site==null || Progress.Awakened && (site.quest.Length==0 || trial.Character.Journal.Submitted(site.quest)) &&
                (site.requires.Length==0 || Progress.HasEvent(site.requires));
        }

        internal void DiscoverNearby(Vector2 player)
        {
            if (current.Area == null || Time.time < nextDiscovery) return;
            nextDiscovery=Time.time+.45f;
            foreach (var mark in Marks(current.Area))
            {
                if (M11MapSheet.IsSpring(current.Area) && mark.Underground != trial.SpringInCave) continue;
                if (!mark.Discoverable || !Eligible(mark) || Progress.Discovered(current.Area.id,mark.Id)) continue;
                float radius=mark.Kind==ChartKind.Camp ? 25f : mark.Site?.kind=="chest" ? 6f : 12f;
                if ((mark.Metres-player).sqrMagnitude <= radius*radius) Progress.Discover(current.Area.id,mark.Id);
            }
        }

        internal bool Visible(CampaignRegion area,ChartMark mark)
        {
            if (area==null) return true;
            if (!Progress.IsUnlocked(area.id)) return false;
            if (mark.Id=="m11.map.chapterBoss") return trial.SpringQuestNumber==4;
            if (mark.Kind is ChartKind.Anchor or ChartKind.Service or ChartKind.Passage) return true;
            if (mark.Site?.kind=="chest" && Progress.HasEvent(mark.Id)) return false;
            if (mark.Site?.kind=="gather" && Progress.Waiting(mark.Id)) return false;
            bool known=Progress.Discovered(area.id,mark.Id) || Progress.HasEvent(mark.Id) ||
                mark.Kind==ChartKind.Camp && Progress.HasEvent(mark.Id+".cleared") ||
                mark.Site?.kind=="challenge" && mark.Site.requires.Length>0 && Progress.HasEvent(mark.Site.requires);
            return known && Eligible(mark);
        }

        internal string Icon(CampaignRegion area,ChartMark mark,bool selected)
        {
            if (mark.Id == M11MapSheet.PassMarker && !trial.SpringNorthOpen) return "map_waypoint_locked";
            if (mark.Kind==ChartKind.Anchor) return !Progress.Discovered(area.id,mark.Id) ? "map_waypoint_locked" :
                selected ? "map_waypoint_selected" : "map_waypoint_normal";
            if (mark.Kind==ChartKind.Camp)
                return Progress.HasEvent(mark.Id+".rare") ? "map_advanced_camp" : mark.Family=="armory" ? "map_outpost" : "map_wild_camp";
            return mark.Icon;
        }

        internal Sprite Marker(CampaignRegion area,ChartMark mark,bool selected)
        {
            string asset = mark.Id switch
            {
                "m11.map.home" => "home",
                "m11.map.cave" or "m11.map.caveExit" => "cave",
                "m11.map.pass" when !trial.SpringNorthOpen => "snow_pass_lock",
                "m11.map.temple" => "ruins",
                "m11.map.beacon" => "beacon",
                "m11.map.chapterBoss" => "chapter_boss",
                _ => ""
            };
            if (mark.Kind==ChartKind.Passage && (mark.Key=="m11.map.gate" || mark.Key=="m11.map.academyGate"))
                asset="portal_pair";
            if (M11MapSheet.IsSpring(area) && mark.Kind==ChartKind.Anchor && !selected)
                asset=Progress.Discovered(area.id,mark.Id)?"found":"unknown";
            var resolved=asset.Length>0 ? SpriteFor(asset,"Maps/M11/ART028/Markers") : null;
            return resolved ? resolved : SpriteFor(Icon(area,mark,selected));
        }
    }
}

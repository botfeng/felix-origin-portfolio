using UnityEngine;
using L = Felix.Runtime.UI.GameLanguage;

namespace Felix.Runtime.Adventure
{
    internal enum SpringMapView { World, Spring, Underground }

    internal static class M11MapSheet
    {
        internal const string SpringRegion = AdventureTrial.SpringRegion;
        internal const string PassMarker = "m11.map.pass";
        internal const string CaveMarker = "m11.map.cave";
        internal const float PassLine = 628.10f;
        internal static readonly Vector2 PassMarkerPosition = new(407.653f,PassLine);
        private const string ResourceRoot = "Art094Local/Maps/M11/";

        // The surface and underground bounds come from MapProjection.tsv and 地下分图配准.tsv.
        private static readonly Rect SpringBounds = Rect.MinMaxRect(-499.8f,-499.9f,500.2f,500.1f);
        private static readonly Rect CaveBounds = Rect.MinMaxRect(-183.03048f,-281.12710f,-99.15952f,-214.35290f);
        private static readonly Rect FullTexture = new(0f,0f,1f,1f);
        // Pixel-centre positions are inclusive in the source. Subtract the top-origin row from 666.
        private static readonly Rect CaveTexture = Rect.MinMaxRect(
            40.5f / 1180f,(666f - 586.5f) / 666f,560.5f / 1180f,(666f - 172.5f) / 666f);

        internal static readonly Vector3 CaveEntry = new(-124.8f,3.36f,-226.9f);
        internal static readonly Vector3 CaveExit = new(-155.09f,6.28f,-231.78f);

        internal static bool IsSpring(CampaignRegion area) => area?.id == SpringRegion;
        internal static Vector2 Metres(Vector3 point) => new(point.x,point.z);
        internal static SpringMapView LocalView(Vector3 player,bool inCave) =>
            inCave ? SpringMapView.Underground :
            SpringBounds.Contains(Metres(player)) ? SpringMapView.Spring : SpringMapView.World;

        internal static Rect Bounds(CampaignRegion area,SpringMapView view) => !IsSpring(area) ? MapAtlas.Bounds(area) : view switch
        {
            SpringMapView.Spring => SpringBounds,
            SpringMapView.Underground => CaveBounds,
            _ => MapAtlas.Bounds(area)
        };

        internal static Texture2D Art028(string key) => Resources.Load<Texture2D>(ResourceRoot+"ART028/"+key);

        internal static Rect TextureRect(CampaignRegion area,SpringMapView view) => !IsSpring(area) ? MapAtlas.TextureRect(area) :
            view == SpringMapView.Underground && !Art028("Maps/spring_cave_depth") ? CaveTexture : FullTexture;

        internal static Texture2D Texture(CampaignRegion area,SpringMapView view)
        {
            if (!IsSpring(area)) return MapAtlas.Texture(area);
            var authored=Art028("Maps/"+(view switch
            {
                SpringMapView.Spring => "region_spring",
                SpringMapView.Underground => "spring_cave_depth",
                _ => "world_spring_snow"
            }));
            if (authored) return authored;
            if (view == SpringMapView.World)
                return MapAtlas.Texture(area) ?? Resources.Load<Texture2D>(ResourceRoot + "World_North");
            return Resources.Load<Texture2D>(ResourceRoot +
                (view == SpringMapView.Spring ? "Spring_North" : "Spring_CaveSurvey"));
        }

        internal static bool OnSheet(ChartMark mark,SpringMapView view) =>
            mark.Underground == (view == SpringMapView.Underground);

        internal static Vector3 TargetOnFloor(Vector3 target,bool targetUnderground,bool cave) =>
            targetUnderground == cave ? target : cave ? CaveExit : CaveEntry;

        internal static string FloorLabel(bool targetUnderground,bool cave,string label) =>
            targetUnderground == cave ? label : L.Get(cave ? "m11.map.caveExit" : CaveMarker);

        internal static string ScaleLabel(SpringMapView view) => L.Get("m11.map.view." + view);
        internal static float Zoom(CampaignRegion area,SpringMapView view) => IsSpring(area) ? view switch
        {
            SpringMapView.World => 2.35f,
            SpringMapView.Spring => 1.6f,
            _ => 1.2f
        } : area?.id == "wilds" ? 5f : 2f;
    }
}

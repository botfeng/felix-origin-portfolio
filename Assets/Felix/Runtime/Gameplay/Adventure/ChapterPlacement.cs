#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Felix.Runtime.Adventure
{
    [Serializable]
    internal sealed class ChapterPlacement
    {
        [Serializable]
        internal sealed class Marker
        {
            public string id = "", group = "";
            public float x, z, radius;
        }

        public Marker[] anchors = Array.Empty<Marker>(), placements = Array.Empty<Marker>();
        public string navMesh = "", gateObject = "";
        private readonly Dictionary<string, Marker> index = new(StringComparer.Ordinal);
        private static ChapterPlacement? legacy;

        internal static ChapterPlacement Legacy => legacy ??= Read("M101FirstMarchLayout");
        internal static ChapterPlacement Read(string key)
        {
            var asset = Resources.Load<TextAsset>(key);
            if (!asset) throw new InvalidOperationException("Missing chapter layout " + key);
            var layout = JsonUtility.FromJson<ChapterPlacement>(asset.text);
            foreach (var marker in layout.anchors)
            {
                if (marker == null || marker.id.Length == 0 || !float.IsFinite(marker.x) || !float.IsFinite(marker.z) ||
                    !float.IsFinite(marker.radius) || marker.radius < 0f || !layout.index.TryAdd(marker.id, marker))
                    throw new InvalidOperationException("Invalid chapter cue placement in " + key);
            }
            return layout;
        }

        internal Marker Anchor(string id) => index.TryGetValue(id, out var marker) ? marker :
            throw new InvalidOperationException("Missing chapter cue anchor " + id);
        internal bool Reached(string id, Vector3 local)
        {
            var marker = Anchor(id);
            return marker.radius <= 0f ? local.z >= marker.z :
                (new Vector2(local.x - marker.x, local.z - marker.z)).sqrMagnitude <= marker.radius * marker.radius;
        }

        internal void Apply(CampaignRegion region)
        {
            foreach (var required in Legacy.anchors)
                if (Anchor(required.id).radius <= 0f)
                    throw new InvalidOperationException("Custom chapter cues require a radius: " + required.id);
            if (gateObject.Length == 0 || !Resources.Load<UnityEngine.AI.NavMeshData>(navMesh))
                throw new InvalidOperationException("A custom chapter requires a gate and baked navigation.");

            var remaining = placements.ToDictionary(row => (row.group, row.id));
            Marker Consume(string group, string id)
            {
                if (!remaining.Remove((group,id),out var row) || row == null || !float.IsFinite(row.x) || !float.IsFinite(row.z) ||
                    row.x < region.mapMinX || row.x > region.mapMaxX || row.z < region.mapMinZ || row.z > region.mapMaxZ)
                    throw new InvalidOperationException("Missing or out-of-map chapter placement: " + group + "/" + id);
                return row;
            }
            void Points(string group, FieldPoint[] points)
            {
                foreach (var point in points)
                {
                    var row = Consume(group,point.id);
                    (point.x, point.z) = (row.x, row.z);
                }
            }
            Points("arrival",region.arrivals);
            Points("route",region.Content.route);
            Points("station",region.Content.stations);
            foreach (var point in region.Content.interactions)
            {
                var row = Consume("interaction",point.id);
                (point.x, point.z) = (row.x,row.z);
            }
            foreach (var spawn in region.Content.spawns)
            {
                var row = Consume("spawn",spawn.id);
                (spawn.x, spawn.z) = (row.x,row.z);
            }
            if (remaining.Count != 0) throw new InvalidOperationException("Unknown chapter placement entries for " + region.id);
        }
    }
}

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Felix.Runtime.Adventure
{
    public sealed class SpringPortal
    {
        public Transform Interaction = null!, Landing = null!, Camera = null!;
        public Transform? FirstHome;
        public Action<bool> Open = null!;
        public Action Cue = null!;
    }

    public sealed class SpringAuthoredScene
    {
        public static Func<Scene, SpringAuthoredScene>? Discover;
        public static Func<GameObject,Transform?>? RitualTouch;
        public static Func<GameObject,Animator,Animator?,Transform,int,Action?>? BeginRitual;
        public static Func<string,Transform,Transform?>? CreateSpeaker;
        public SpringPortal? Portal;
        public Action<bool>? SetPassOpen;
        public Action<Vector3>? ObserveWeather;
        public Func<Vector3,Vector3,Vector3>? FilterMovement;
        public Func<Vector3>? SouthOfPass;
        public float StopLine;
        public Action<string,bool>? LightAnchor;
        public Action<string,string>? PlayCue;
        public readonly Dictionary<string,Transform> ArtHooks = new(StringComparer.Ordinal);
        public readonly List<(Transform Entrance, Transform Exit)> CaveDoors = new();

        internal Transform? CaveArrival(bool inside) =>
            CaveDoors.FirstOrDefault(door => EntersCave(door) == inside).Exit;

        internal static bool EntersCave((Transform Entrance, Transform Exit) door) =>
            door.Exit.position.z < -228f &&
            (door.Entrance.position.z > -228f || door.Exit.position.y < door.Entrance.position.y - 2f);
    }

    internal static class SpringHooks
    {
        [Serializable] private sealed class Points
        {
            public Point[] points = Array.Empty<Point>();
        }
        [Serializable] private sealed class Point
        {
            public string id = "";
            public float x,y,z;
        }
        private static Dictionary<string,Vector3>? positions;
        private static Dictionary<string,Vector3> Load()
        {
            var file = Resources.Load<TextAsset>("M11Local/WorldHooks");
            if (!file) throw new InvalidOperationException("Restore the approved ART-027 world hooks.");
            return JsonUtility.FromJson<Points>(file.text).points.ToDictionary(
                point => point.id, point => new Vector3(point.x,point.y,point.z),StringComparer.Ordinal);
        }

        internal static Vector3 PointAt(string key) =>
            (positions ??= Load()).TryGetValue(key,out var result) ? result :
            throw new InvalidOperationException("Unresolved ART-027 world hook: " + key);
    }
}

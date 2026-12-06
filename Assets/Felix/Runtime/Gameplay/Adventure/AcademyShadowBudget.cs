using System;
using System.Collections.Generic;
using Felix.Runtime.Presentation;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace Felix.Runtime.Adventure
{
    /// <summary>Limits additional shadow-map faces in the Academy's dense authored lighting.</summary>
    internal sealed class AcademyShadowBudget
    {
#if DEVELOPMENT_BUILD
        internal static readonly bool OptimizationsEnabled =
            System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-felixLegacyRender") < 0;
#else
        internal const bool OptimizationsEnabled = true;
#endif

        private const float MaximumDistance = 22f;
        private const int MaximumLights = 3;
        private const int MaximumFaces = 8;
        private readonly Camera camera;
        private readonly List<Fixture> fixtures = new();
        private readonly List<DetailShadow> detailShadows = new();
        private Vector3 lastPosition;
        private bool initialized;
        private float nextUpdate;

        private sealed class Fixture
        {
            internal readonly Light Light;
            internal readonly LightShadows OriginalShadows;
            internal readonly int Faces;
            internal bool Selected;
            internal bool WasSelected;

            internal Fixture(Light light)
            {
                Light = light;
                OriginalShadows = light.shadows;
                Faces = light.type == LightType.Point ? 6 : 1;
            }
        }

        internal static bool TryDetailShadow(MeshRenderer renderer, out Bounds bounds)
        {
            bounds = renderer.bounds;
            var extents = bounds.extents;
            return renderer.shadowCastingMode == ShadowCastingMode.On &&
                extents.sqrMagnitude <= .36f &&
                renderer.GetComponentInParent<Animator>() == null &&
                renderer.GetComponentInParent<Rigidbody>() == null;
        }

        private sealed class DetailShadow
        {
            internal readonly MeshRenderer Renderer;
            internal readonly Bounds Bounds;
            internal readonly float FarDistance;
            internal bool Suppressed;

            internal DetailShadow(MeshRenderer renderer, Bounds bounds)
            {
                Renderer = renderer;
                Bounds = bounds;
                FarDistance = Mathf.Max(14f, bounds.extents.magnitude * 36f);
            }
        }

        internal AcademyShadowBudget(Scene scene, Camera camera)
        {
            this.camera = camera;
            string[] args = Environment.GetCommandLineArgs();
            bool isolateDetailBudget = M094PerformanceCapture.WantsAcademySample(args) &&
                Array.IndexOf(args, "-felixM10FullDetailShadows") >= 0;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                if (!isolateDetailBudget)
                    foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                        if (TryDetailShadow(renderer, out var bounds))
                            detailShadows.Add(new DetailShadow(renderer, bounds));

                foreach (Light light in root.GetComponentsInChildren<Light>(true))
                {
                    if (light.type is not (LightType.Point or LightType.Spot) ||
                        light.shadows == LightShadows.None || light.bakingOutput.lightmapBakeType == LightmapBakeType.Baked)
                        continue;

                    fixtures.Add(new Fixture(light));
                    light.shadows = LightShadows.None;
                }
            }
        }

        internal void Refresh()
        {
            if (!camera || !camera.isActiveAndEnabled || Time.unscaledTime < nextUpdate) return;
            nextUpdate = Time.unscaledTime + .25f;
            Vector3 position = camera.transform.position;
            if (initialized && (position - lastPosition).sqrMagnitude < 1f) return;
            initialized = true;
            lastPosition = position;
            UpdateDetailShadows(position);
            int faces = MaximumFaces;
            foreach (var fixture in fixtures)
            {
                fixture.WasSelected = fixture.Selected;
                fixture.Selected = false;
            }

            for (int i = 0; i < MaximumLights && faces > 0; i++)
            {
                Fixture closest = null;
                float bestScore = float.PositiveInfinity;
                foreach (var fixture in fixtures)
                {
                    var light = fixture.Light;
                    if (!light || !light.isActiveAndEnabled || fixture.Selected || fixture.Faces > faces) continue;
                    float distance = (light.transform.position - position).sqrMagnitude;
                    if (distance > MaximumDistance * MaximumDistance) continue;
                    // A modest preference for retained fixtures avoids toggling two
                    // equally placed lamps back and forth while the camera moves.
                    float score = fixture.WasSelected ? distance * .72f : distance;
                    if (score >= bestScore) continue;
                    bestScore = score;
                    closest = fixture;
                }
                if (closest == null) break;
                closest.Selected = true;
                faces -= closest.Faces;
            }

            foreach (var fixture in fixtures)
            {
                if (!fixture.Light || fixture.WasSelected == fixture.Selected) continue;
                fixture.Light.shadows = fixture.Selected ? fixture.OriginalShadows : LightShadows.None;
            }
        }

        // Small static props remain visible and keep full shadows near the player.
        private void UpdateDetailShadows(Vector3 position)
        {
            foreach (var detail in detailShadows)
            {
                if (!detail.Renderer || !detail.Renderer.enabled) continue;
                float threshold = detail.FarDistance - (detail.Suppressed ? 2f : 0f);
                bool suppress = detail.Bounds.SqrDistance(position) > threshold * threshold;
                if (suppress == detail.Suppressed) continue;
                detail.Renderer.shadowCastingMode = suppress ? ShadowCastingMode.Off : ShadowCastingMode.On;
                detail.Suppressed = suppress;
            }
        }

        internal void Restore()
        {
            foreach (var detail in detailShadows)
                if (detail.Suppressed && detail.Renderer) detail.Renderer.shadowCastingMode = ShadowCastingMode.On;
            foreach (var fixture in fixtures)
                if (fixture.Light) fixture.Light.shadows = fixture.OriginalShadows;
        }
    }
}

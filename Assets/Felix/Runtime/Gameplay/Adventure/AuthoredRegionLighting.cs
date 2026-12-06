using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Felix.Editor")]

namespace Felix.Runtime.Adventure
{
    internal sealed class AuthoredRegionLighting
    {
        private readonly Camera camera;
        private readonly CameraClearFlags clear;
        private readonly float far;
        private readonly bool hdr, post;
        private readonly LayerMask volumeMask;
        private readonly Transform volumeTrigger;
        private readonly AntialiasingMode aa;
        private readonly AntialiasingQuality aaQuality;
        private readonly UniversalRenderPipelineAsset pipeline;
        private readonly UniversalAdditionalCameraData data;
        private readonly List<Behaviour> suspended = new();
        private readonly Volume[] sceneVolumes;
        private readonly Light[] sceneLights;
        private Volume regionVolume;
        private VolumeProfile regionProfile;
        private readonly AcademyShadowBudget academyShadows;
        private readonly SpringLighting spring;
        private readonly bool stopNaN;
        private readonly bool town;
        private readonly AmbientMode townAmbientMode;
        private readonly Color townSkyLight, townWallLight, townGroundLight;
        private readonly float townAmbientIntensity;
        private int previousRenderer = -1;
        private bool switchedRenderer;

        internal AuthoredRegionLighting(Camera heroCamera, Scene gameplay, Scene authored)
        {
            camera = heroCamera;
            clear = camera.clearFlags;
            far = camera.farClipPlane;
            hdr = camera.allowHDR;
            data = camera.GetUniversalAdditionalCameraData();
            post = data.renderPostProcessing;
            stopNaN = data.stopNaN;
            aa = data.antialiasing;
            aaQuality = data.antialiasingQuality;
            pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;
            volumeMask = data.volumeLayerMask;
            volumeTrigger = data.volumeTrigger;
            foreach (var root in gameplay.GetRootGameObjects())
            {
                foreach (var light in root.GetComponentsInChildren<Light>())
                    if (light.type == LightType.Directional && light.enabled) Suspend(light);
                foreach (var volume in root.GetComponentsInChildren<Volume>())
                    if (volume.isGlobal && volume.enabled) Suspend(volume);
            }
            var authoredRoots = authored.GetRootGameObjects();
            sceneVolumes = authoredRoots.SelectMany(root => root.GetComponentsInChildren<Volume>(true)).ToArray();
            sceneLights = authoredRoots.SelectMany(root => root.GetComponentsInChildren<Light>(true)).ToArray();
            foreach (var root in authoredRoots)
                foreach (var listener in root.GetComponentsInChildren<AudioListener>(true)) listener.enabled = false;
            camera.clearFlags = CameraClearFlags.Skybox;
            camera.allowHDR = true;
            // The town occupies a small part of the authored backdrop. Keep the outer
            // hills visible while culling geometry well beyond the playable streets.
            camera.farClipPlane = authored.name == "Town" ? 400f : Mathf.Max(far, 900f);
            data.renderPostProcessing = true;
            data.volumeLayerMask = ~0;
            town = authored.name == "Town";
            if (town)
            {
                townAmbientMode = RenderSettings.ambientMode;
                townSkyLight = RenderSettings.ambientSkyColor;
                townWallLight = RenderSettings.ambientEquatorColor;
                townGroundLight = RenderSettings.ambientGroundColor;
                townAmbientIntensity = RenderSettings.ambientIntensity;
                // The authored Town saves a zero ambient intensity. Give shaded facades a controlled base light.
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(.35f, .37f, .43f);
                RenderSettings.ambientEquatorColor = new Color(.22f, .23f, .25f);
                RenderSettings.ambientGroundColor = new Color(.10f, .085f, .071f);
                RenderSettings.ambientIntensity = .7f;
                // Lab uses Forward and supplies its own grading. The game's PC default adds bloom.
                if (pipeline)
                {
                    var renderers = pipeline.rendererDataList;
                    for (int i = 0; i < renderers.Length; i++)
                        if (renderers[i] && renderers[i].name == "Academy Forward")
                        {
                            var previous = data.scriptableRenderer;
                            if (previous != pipeline.GetRenderer(-1))
                                for (int j = 0; j < renderers.Length; j++)
                                    if (pipeline.GetRenderer(j) == previous) previousRenderer = j;
                            data.SetRenderer(i);
                            switchedRenderer = true;
                            break;
                        }
                }
                if (AcademyShadowBudget.OptimizationsEnabled)
                    academyShadows = new AcademyShadowBudget(authored, camera);
                data.stopNaN = true;
                var profile = AddProfile(authored, "Market camera post-processing", 1f);
                profile.Add<Bloom>().intensity.Override(0f);
                var grading = profile.Add<ColorAdjustments>();
                grading.contrast.Override(-8f);
                grading.saturation.Override(-13f);
            }
            else if (authored.name == "Adventure027")
            {
                spring = new SpringLighting(camera, authored);
                int layers = 0;
                foreach (var volume in sceneVolumes)
                    if (volume && volume.isActiveAndEnabled) layers |= 1 << volume.gameObject.layer;
                data.volumeLayerMask = layers != 0 ? layers : volumeMask;
                data.volumeTrigger = camera.transform;
            }
            else if (authored.name == "Forest")
            {
                // The source profile has threshold .2 and contrast 40. Keep its tonemapping and sky,
                // while bright trim retains its silhouette and shadow-side creatures stay readable.
                var profile = AddProfile(authored, "Forest combat readability", 1f);
                var bloom = profile.Add<Bloom>();
                bloom.threshold.Override(1.04f);
                bloom.intensity.Override(.27f);
                bloom.maxIterations.Override(4);
                profile.Add<ColorAdjustments>().contrast.Override(32f);
            }
        }

        private VolumeProfile AddProfile(Scene authored, string label, float priority)
        {
            var local = new GameObject(label);
            SceneManager.MoveGameObjectToScene(local, authored);
            regionProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            regionVolume = local.AddComponent<Volume>();
            regionVolume.isGlobal = true;
            regionVolume.priority = priority;
            regionVolume.sharedProfile = regionProfile;
            return regionProfile;
        }

        internal void Refresh()
        {
            academyShadows?.Refresh();
            spring?.Refresh();
        }

        private void Suspend(Behaviour behaviour) { suspended.Add(behaviour); behaviour.enabled = false; }
        internal void Restore()
        {
            academyShadows?.Restore();
            spring?.Restore();
            if (town && SceneManager.GetActiveScene().name == "Town")
            {
                RenderSettings.ambientMode = townAmbientMode;
                RenderSettings.ambientSkyColor = townSkyLight;
                RenderSettings.ambientEquatorColor = townWallLight;
                RenderSettings.ambientGroundColor = townGroundLight;
                RenderSettings.ambientIntensity = townAmbientIntensity;
            }
            foreach (var item in suspended) if (item) item.enabled = true;
            // Region switching activates the next scene before the previous additive scene
            // has fully unloaded. Its authored lights and global volumes must stop contributing.
            foreach (var volume in sceneVolumes) if (volume) volume.enabled = false;
            foreach (var light in sceneLights) if (light) light.enabled = false;
            if (regionVolume)
            {
                regionVolume.enabled = false;
                Object.Destroy(regionVolume.gameObject);
            }
            if (regionProfile)
            {
                foreach (var item in regionProfile.components) Object.Destroy(item);
                Object.Destroy(regionProfile);
            }
            if (!camera) return;
            if (switchedRenderer) data.SetRenderer(previousRenderer);
            data.stopNaN = stopNaN;
            data.antialiasing = aa;
            data.antialiasingQuality = aaQuality;
            camera.clearFlags = clear;
            camera.farClipPlane = far;
            camera.allowHDR = hdr;
            data.renderPostProcessing = post;
            data.volumeLayerMask = volumeMask;
            if (spring != null) data.volumeTrigger = volumeTrigger;
        }
    }
}

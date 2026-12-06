#nullable enable
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Felix.Runtime.Adventure
{
    internal sealed class SpringLighting
    {
        private readonly Camera camera;
        private readonly Scene scene;
        private readonly MonoBehaviour? weather;
        private readonly SpringAtmosphere? daylight;
        private readonly float[] originalCullDistances;
        private readonly bool originalSphericalCull;
        private readonly List<LocalLight> lamps = new();
        private Vector3 lastEye;
        private float next;
        private bool sampled;

        // Use the approved ART-029 rig data but keep writes scoped to our active world.
        // The disabled author walkthrough driver can otherwise capture the wrong scene's settings.
        private sealed class SpringAtmosphere
        {
            private readonly Scene scene;
            private readonly Volume volume;
            private readonly float sky, ground;
            private Light? sun;
            private LightShadows shadows;
            private Quaternion rotation;
            private Color color, oldSky, oldEquator, oldGround;
            private float intensity, strength, oldAmbientIntensity;
            private AmbientMode oldAmbientMode;
            private SphericalHarmonicsL2 oldProbe;
            private bool active;

            internal SpringAtmosphere(Scene scene, Volume volume, float sky, float ground)
            {
                this.scene = scene;
                this.volume = volume;
                this.sky = sky;
                this.ground = ground;
            }

            internal void Tick(float eyeZ)
            {
                if (SceneManager.GetActiveScene() != scene) return;
                bool daylight = eyeZ < 700.1f;
                if (volume && volume.enabled != daylight) volume.enabled = daylight;
                if (daylight && !active) Apply();
                else if (!daylight && active) Restore();
            }

            private void Apply()
            {
                var primary = RenderSettings.sun;
                if (primary && primary.gameObject.scene == scene)
                {
                    sun = primary;
                    rotation = sun.transform.rotation;
                    color = sun.color;
                    intensity = sun.intensity;
                    strength = sun.shadowStrength;
                    shadows = sun.shadows;
                    sun.transform.rotation = Quaternion.Euler(37, 124, 0);
                    sun.color = new Color(1, .864f, .661f);
                    sun.intensity = 1.29f;
                    sun.shadowStrength = .81f;
                    sun.shadows = LightShadows.Soft;
                }
                oldAmbientMode = RenderSettings.ambientMode;
                oldAmbientIntensity = RenderSettings.ambientIntensity;
                oldSky = RenderSettings.ambientSkyColor;
                oldEquator = RenderSettings.ambientEquatorColor;
                oldGround = RenderSettings.ambientGroundColor;
                oldProbe = RenderSettings.ambientProbe;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = new Color(sky * .74f, sky * .84f, sky);
                RenderSettings.ambientEquatorColor = new Color(.34f, .4f, .43f);
                RenderSettings.ambientGroundColor = new Color(ground, ground * .91f, ground * .79f);
                RenderSettings.ambientIntensity = .86f;
                var probe = new SphericalHarmonicsL2();
                probe.AddAmbientLight(new Color(.36f, .40f, .41f));
                probe.AddDirectionalLight(new Vector3(-.37f, .86f, .30f), new Color(.43f, .56f, .70f), .33f);
                RenderSettings.ambientProbe = probe;
                active = true;
            }

            internal void Restore()
            {
                if (!active) return;
                active = false;
                if (sun)
                {
                    sun.transform.rotation = rotation;
                    sun.color = color;
                    sun.intensity = intensity;
                    sun.shadowStrength = strength;
                    sun.shadows = shadows;
                }
                sun = null;
                if (SceneManager.GetActiveScene() != scene) return;
                RenderSettings.ambientMode = oldAmbientMode;
                RenderSettings.ambientIntensity = oldAmbientIntensity;
                RenderSettings.ambientSkyColor = oldSky;
                RenderSettings.ambientEquatorColor = oldEquator;
                RenderSettings.ambientGroundColor = oldGround;
                RenderSettings.ambientProbe = oldProbe;
            }
        }

        private readonly struct LocalLight
        {
            internal readonly Light Source;
            internal readonly float NearSquared, FarSquared;

            internal LocalLight(Light source)
            {
                Source = source;
                float range = Mathf.Max(32, source.range + 26);
                NearSquared = range * range;
                FarSquared = (range + 4f) * (range + 4f);
            }
        }

        internal SpringLighting(Camera camera, Scene scene)
        {
            this.camera = camera;
            this.scene = scene;
            originalCullDistances = (float[])camera.layerCullDistances.Clone();
            originalSphericalCull = camera.layerCullSpherical;
            var culls = (float[])originalCullDistances.Clone();
            culls[26] = 94;
            culls[27] = 200;
            camera.layerCullDistances = culls;
            camera.layerCullSpherical = true;
            camera.farClipPlane = 1000f;

            var candidates = new HashSet<Light>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (root.name == "Pass_Snowline")
                    weather = Array.Find(root.GetComponents<MonoBehaviour>(), x => x && x.GetType().Name == "PassWeather027");
                if (root.name == "ART029 Spring chapter")
                    daylight = ReadAtmosphere(root, scene);
                if (root.name != "ExplorerCamera") continue;
                var guide = Array.Find(root.GetComponents<MonoBehaviour>(), x => x && x.GetType().Name == "FieldLighting027");
                // The staged walkthrough component remains disabled. Its serialized list is the
                // author's set of ambient lamps, excluding game-driven gate and encounter lights.
                if (guide && guide.GetType().GetField("localLights")?.GetValue(guide) is Light[] authored)
                    foreach (var light in authored)
                        if (light && light.enabled && light.gameObject.scene == scene &&
                            light.type is LightType.Point or LightType.Spot && candidates.Add(light))
                            lamps.Add(new LocalLight(light));
            }
        }

        internal void Refresh()
        {
            if (!camera) return;
            Vector3 eye = camera.transform.position;
            daylight?.Tick(eye.z);
            if (lamps.Count == 0) return;
            float moved = (eye - lastEye).sqrMagnitude;
            float now = Time.unscaledTime;
            if (sampled && moved < 900f && (now < next || moved < 4f)) return;
            sampled = true;
            lastEye = eye;
            next = now + .3f;
            foreach (var lamp in lamps)
            {
                var light = lamp.Source;
                if (!light || !light.gameObject.activeInHierarchy) continue;
                bool active = (light.transform.position - eye).sqrMagnitude <
                    (light.enabled ? lamp.FarSquared : lamp.NearSquared);
                if (active != light.enabled) light.enabled = active;
            }
        }

        internal void Restore()
        {
            foreach (var lamp in lamps)
                if (lamp.Source) lamp.Source.enabled = true;
            daylight?.Restore();
            StopWeather();
            if (!camera) return;
            camera.layerCullSpherical = originalSphericalCull;
            camera.layerCullDistances = originalCullDistances;
        }

        private static SpringAtmosphere? ReadAtmosphere(GameObject host, Scene scene)
        {
            var lighting = host.transform.Find("Lighting and atmosphere");
            if (!lighting) return null;
            var volume = lighting.Find("Spring daylight")?.GetComponent<Volume>();
            var rig = Array.Find(lighting.GetComponents<MonoBehaviour>(), component =>
                component && component.GetType().Name == "WorldLight");
            if (!volume || !rig) return null;
            var type = rig.GetType();
            if (type.GetField("sky")?.GetValue(rig) is not float sky ||
                type.GetField("ground")?.GetValue(rig) is not float ground)
                return null;
            return new SpringAtmosphere(scene, volume, sky, ground);
        }

        private void StopWeather()
        {
            if (!weather || !weather.enabled) return;
            if (SceneManager.GetActiveScene() == scene)
            {
                weather.enabled = false;
                return;
            }

            // PassWeather027 restores its original fog in OnDisable. If cleanup occurs after
            // the active scene changed, preserve the destination scene's current settings.
            bool enabled = RenderSettings.fog;
            FogMode mode = RenderSettings.fogMode;
            Color color = RenderSettings.fogColor;
            float density = RenderSettings.fogDensity;
            weather.enabled = false;
            RenderSettings.fog = enabled;
            RenderSettings.fogMode = mode;
            RenderSettings.fogColor = color;
            RenderSettings.fogDensity = density;
        }
    }
}

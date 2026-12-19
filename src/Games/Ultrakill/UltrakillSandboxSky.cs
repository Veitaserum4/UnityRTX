using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace UnityRemix.Games.Ultrakill
{
    /// <summary>
    /// The sandbox's time of day (its shop's Time of Day panel) for NUMOS's sky. Each button
    /// turns on "Activators/&lt;option&gt; Activator", whose TimeOfDayChanger fades in that option's
    /// three directional lights (OutdoorsLighting/&lt;option&gt;, from intensity 0) and swaps the
    /// skybox: NUMOS's sun or moon goes where the option's key light comes from, so the sky's
    /// sun and the scene's light agree. Before any button, the scene's Day group is lit.
    /// </summary>
    internal sealed class UltrakillSandboxSky
    {
        // Lust's pink-purple and Greed's yellow sky: the air's scattering per channel (NUMOS's
        // airTint, over its blue-heavy Rayleigh spectrum) and the haze's (aerosolTint). Red over
        // the blue with almost no green is magenta; red and green with almost no blue, yellow.
        private static readonly IList<KeyValuePair<string, float>> LustAir = Tint(7f, 0.12f, 1.6f, 1f, 0.3f, 0.9f);
        private static readonly IList<KeyValuePair<string, float>> GreedAir = Tint(7f, 3.6f, 0.05f, 1f, 0.8f, 0.12f);

        // Their clouds: NUMOS's cloud colour, and the sunlight on them (sunIlluminance; the air
        // above takes the sky's colour out of it). The night's: NUMOS's night is physical, about
        // a hundred-millionth of the day, black at a day's exposure; night gain brightens the
        // moonlit sky, stars and clouds together, and the moon's disc is taken back down. Each
        // goes back to the saved profile's after, else NUMOS's default.
        private const string CloudColor = "rtx.atmosphere.cloudColor", SunIlluminance = "rtx.atmosphere.sunIlluminance";
        private const string NightGain = "rtx.atmosphere.nightGainStops", StarGain = "rtx.atmosphere.starGainStops",
                             MoonDiscGain = "rtx.atmosphere.moonDiscGainStops";
        private static readonly IList<SkySetting> LustSettings = new[]
        {
            new SkySetting(CloudColor, "1, 0.3, 0.85", "0.89, 0.92, 1"),
            new SkySetting(SunIlluminance, "15, 6, 13", "15, 15, 15"),
        };
        private static readonly IList<SkySetting> GreedSettings = new[]
        {
            new SkySetting(CloudColor, "1, 0.75, 0.12", "0.89, 0.92, 1"),
            new SkySetting(SunIlluminance, "15, 11, 2.5", "15, 15, 15"),
        };
        private static readonly IList<SkySetting> NightSettings = new[]
        {
            new SkySetting(NightGain, "13", "0"),
            new SkySetting(StarGain, "3", "0"),
            new SkySetting(MoonDiscGain, "-9", "0"),
        };
        private static readonly IList<SkySetting> DarkNightSettings = new[]
        {
            new SkySetting(NightGain, "14", "0"),
            new SkySetting(StarGain, "1", "0"),
        };

        private static IList<KeyValuePair<string, float>> Tint(float airR, float airG, float airB, float hazeR, float hazeG, float hazeB) =>
            new[]
            {
                new KeyValuePair<string, float>("airTintR", airR),
                new KeyValuePair<string, float>("airTintG", airG),
                new KeyValuePair<string, float>("airTintB", airB),
                new KeyValuePair<string, float>("aerosolTintR", hazeR),
                new KeyValuePair<string, float>("aerosolTintG", hazeG),
                new KeyValuePair<string, float>("aerosolTintB", hazeB),
            };

        // The sun's elevation where the option's key light does not set it (degrees): dawn's
        // golden sun a little up, dusk's just set (the afterglow and the blue hour), a night's
        // well under the horizon. NUMOS's clock moves the sun only while it runs, so the sun is
        // always placed.
        private const float DawnSunDegrees = 4f, DuskSunDegrees = -3f, NightSunDegrees = -30f;

        // The last TimeOfDayChanger.Activate (Harmony postfix): the changer, its lights and their
        // intensities before it faded them (its origIntensities, filled by Activate).
        private static MonoBehaviour changer;
        private static int changerGeneration;
        private static FieldInfo newLightsField, origIntensitiesField;

        public static void Apply(Harmony harmony, ManualLogSource logger)
        {
            var type = AccessTools.TypeByName("TimeOfDayChanger");
            var activate = type != null ? AccessTools.Method(type, "Activate") : null;
            newLightsField = type != null ? AccessTools.Field(type, "newLights") : null;
            origIntensitiesField = type != null ? AccessTools.Field(type, "origIntensities") : null;
            if (activate == null || newLightsField == null)
            {
                logger.LogWarning("[Sandbox] TimeOfDayChanger.Activate not found: the sandbox sky keeps the day");
                return;
            }
            harmony.Patch(activate, postfix: new HarmonyMethod(typeof(UltrakillSandboxSky), nameof(OnActivate)));
        }

        private static void OnActivate(MonoBehaviour __instance)
        {
            changer = __instance;
            changerGeneration++;
        }

        private readonly ManualLogSource logger;
        private int seenGeneration = -1;
        private int lookedFrame = -1000;
        private int readFrame = -1;
        private string option;
        private Vector3 toSun, toMoon;
        private float hours;

        public UltrakillSandboxSky(ManualLogSource logger) => this.logger = logger;

        public void Reset()
        {
            // A changer that ran as the scene loaded counts; a previous scene's is destroyed.
            seenGeneration = -1;
            lookedFrame = -1000;
            readFrame = -1;
            option = null;
        }

        // The active option, read once a frame (main thread). Null: not found.
        private string Read()
        {
            if (readFrame == Time.frameCount)
                return option;
            readFrame = Time.frameCount;
            if (seenGeneration != changerGeneration && changer != null)
            {
                seenGeneration = changerGeneration;
                var parent = changer.transform.parent;
                string name = parent != null ? parent.name : changer.name;
                const string suffix = " Activator";
                if (name.EndsWith(suffix, StringComparison.Ordinal))
                    Select(name.Substring(0, name.Length - suffix.Length), newLightsField.GetValue(changer) as Light[],
                           origIntensitiesField?.GetValue(changer) as IList);
            }
            else if (option == null && Time.frameCount - lookedFrame >= 60)
            {
                // The scene as it loads: the Day group lit, before any button.
                lookedFrame = Time.frameCount;
                var day = GameObject.Find("OutdoorsLighting")?.transform.Find("Day");
                if (day != null && day.gameObject.activeInHierarchy)
                    Select("Day", day.GetComponentsInChildren<Light>(), null);
            }
            return option;
        }

        private void Select(string name, Light[] lights, IList intensities)
        {
            option = name;
            Place(lights ?? new Light[0], intensities);
            logger?.LogInfo($"[Sandbox] time of day '{name}'");
        }

        private void Place(Light[] lights, IList intensities)
        {
            toSun = toMoon = Vector3.zero;
            bool night = option.StartsWith("Night", StringComparison.Ordinal);
            bool dawn = option == "Dawn", dusk = option == "Dusk";
            hours = night ? 0f : dawn ? 6f : dusk ? 18f : 12f;
            // The key light: the brightest at full intensity (the changer fades them in from 0);
            // by day the brightest that shines down (the others are fills from below and the side).
            Light key = null;
            float best = 0f;
            for (int i = 0; i < lights.Length; i++)
            {
                var light = lights[i];
                if (light == null || light.type != LightType.Directional || (!dawn && !dusk && light.transform.forward.y >= 0f))
                    continue;
                float intensity = intensities != null && i < intensities.Count && intensities[i] is float f ? f : light.intensity;
                float brightness = intensity * Mathf.Max(light.color.r, Mathf.Max(light.color.g, light.color.b));
                if (brightness > best)
                {
                    best = brightness;
                    key = light;
                }
            }
            Vector3 toward = key != null ? -key.transform.forward : Vector3.up;
            // Dawn's sun rises where its key light comes from; dusk's sets opposite it (the
            // scene's own dusk light comes from nearly the same side).
            if (dawn || dusk)
            {
                Vector3 rise = DawnBearing() ?? toward;
                toward = AtElevation(dawn ? rise : -rise, dawn ? DawnSunDegrees : DuskSunDegrees);
            }
            if (night)
            {
                // The sun under the horizon opposite the moon; Night Darker has no moonlight in
                // the scene: its moon is down too.
                toSun = AtElevation(-toward, NightSunDegrees);
                toMoon = option == "Night Darker" ? AtElevation(toward, NightSunDegrees) : toward;
            }
            else
                toSun = toward;
        }

        // Where the Dawn group's brightest light comes from, or null.
        private static Vector3? DawnBearing()
        {
            var group = GameObject.Find("OutdoorsLighting")?.transform.Find("Dawn");
            if (group == null)
                return null;
            Light key = null;
            foreach (var light in group.GetComponentsInChildren<Light>(true))
                if (light.type == LightType.Directional &&
                    (key == null || light.intensity * light.color.maxColorComponent > key.intensity * key.color.maxColorComponent))
                    key = light;
            return key != null ? -key.transform.forward : (Vector3?)null;
        }

        // A direction on the same bearing at the given elevation (degrees).
        private static Vector3 AtElevation(Vector3 direction, float degrees)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            flat = flat.sqrMagnitude > 1e-6f ? flat.normalized : Vector3.forward;
            float radians = degrees * Mathf.Deg2Rad;
            return flat * Mathf.Cos(radians) + Vector3.up * Mathf.Sin(radians);
        }

        public bool GetTime(out float hoursOut)
        {
            hoursOut = hours;
            return Read() != null;
        }

        public bool GetLights(out Vector3 sun, out Vector3 moon)
        {
            bool found = Read() != null;
            sun = found ? toSun : Vector3.zero;
            moon = found ? toMoon : Vector3.zero;
            return found;
        }

        public bool GetWeather(out string preset)
        {
            // A clear night: few clouds over the stars.
            string current = Read();
            preset = current == "Foggy" ? "Fog" : current == "Night" ? "Clear" : null;
            return preset != null;
        }

        public IList<KeyValuePair<string, float>> GetFields()
        {
            string current = Read();
            return current == "Lust" ? LustAir : current == "Greed" ? GreedAir : null;
        }

        public IList<SkySetting> GetSettings()
        {
            switch (Read())
            {
                case "Lust": return LustSettings;
                case "Greed": return GreedSettings;
                case "Night": return NightSettings;
                case "Night Darker": return DarkNightSettings;
                default: return null;
            }
        }
    }
}

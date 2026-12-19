using System;
using System.Runtime.InteropServices;
using BepInEx.Logging;
using UnityEngine;

namespace UnityRemix
{
    /// <summary>
    /// The game's time of day and weather, handed to OpenRemix's NUMOS sky
    /// (remix_sky_ext.h, looked up by name) when the game's profile reports them
    /// (GameProfile.GetSkyTime / GetSkyLights / GetSkyWeather / GetSkyWeatherFields). NUMOS runs the clock itself from the day's
    /// length; the time is sent again only when the game's drifts from it or jumps. The sky
    /// shows only with OpenRemix's sky on (rtx.native.sky.enabled); its sun is then the scene's.
    /// </summary>
    public sealed class RemixSkyControl
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct SkyTime
        {
            public uint structSize;
            public uint version;
            public float timeOfDayHours;
            public int dayOfYear;
            public float dayLengthMinutes;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SkyLights
        {
            public uint structSize;
            public uint version;
            public uint flags; // 1 sun, 2 moon
            public float sunX, sunY, sunZ;
            public float moonX, moonY, moonZ;
            public float moonPhase;
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate RemixAPI.remixapi_ErrorCode SetSkyTimeFn(IntPtr time);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate RemixAPI.remixapi_ErrorCode SetSkyLightsFn(IntPtr lights);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate RemixAPI.remixapi_ErrorCode SetSkyWeatherPresetFn([MarshalAs(UnmanagedType.LPStr)] string preset,
                                                                          float transitionSeconds, float precipitation);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate RemixAPI.remixapi_ErrorCode SetSkyWeatherFieldFn([MarshalAs(UnmanagedType.LPStr)] string field,
                                                                         float value, float transitionSeconds);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate RemixAPI.remixapi_ErrorCode ClearSkyWeatherFn(float transitionSeconds);

        private const float WeatherTransitionSeconds = 8f;
        // How far the game's clock may drift from NUMOS's before it is sent again (hours).
        private const float TimeTolerance = 0.05f;
        // How far the game's sun or moon may turn before it is sent again (cosine): about 0.05
        // degrees, a tenth of the sun's disc.
        private const float LightTolerance = 0.9999996f;

        private readonly ManualLogSource logger;
        private readonly object apiLock;
        private SetSkyTimeFn setTime;
        private SetSkyWeatherPresetFn setWeather;
        private ClearSkyWeatherFn clearWeather;
        // Optional: an OpenRemix without it keeps the clock's sun and Earth's Moon.
        private SetSkyLightsFn setLights;
        // Optional: an OpenRemix without it takes the preset alone.
        private SetSkyWeatherFieldFn setField;
        private bool resolved, available;

        private bool lightsSent;
        private Vector3 sentSun, sentMoon;

        private bool timeSent;
        private float sentHours, sentDayLength, sentAt;
        private bool weatherSent;
        private string sentPreset;
        private float sentPrecipitation;
        private readonly System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, float>> sentFields =
            new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string, float>>();

        private readonly RemixAPI.PFN_remixapi_SetConfigVariable setConfig;
        private bool? shownSent;

        // GetSkySettings: the list last applied, and the keys set with what each goes back to.
        private System.Collections.Generic.IList<Games.SkySetting> settingsSeen;
        private readonly System.Collections.Generic.Dictionary<string, Games.SkySetting> settingsSet =
            new System.Collections.Generic.Dictionary<string, Games.SkySetting>();
        private Vector3 loggedSun, loggedMoon;

        public RemixSkyControl(ManualLogSource logger, object apiLock, IntPtr setConfigVariable)
        {
            if (setConfigVariable != IntPtr.Zero)
                setConfig = Marshal.GetDelegateForFunctionPointer<RemixAPI.PFN_remixapi_SetConfigVariable>(setConfigVariable);
            this.logger = logger;
            this.apiLock = apiLock;
        }

        private bool Resolve()
        {
            if (resolved)
                return available;
            resolved = true;
            IntPtr t = RemixAPI.GetRemixProcAddress("remixapi_SetSkyTimeEXT");
            IntPtr w = RemixAPI.GetRemixProcAddress("remixapi_SetSkyWeatherPresetEXT");
            IntPtr c = RemixAPI.GetRemixProcAddress("remixapi_ClearSkyWeatherEXT");
            available = t != IntPtr.Zero && w != IntPtr.Zero && c != IntPtr.Zero;
            if (!available)
            {
                logger.LogInfo("[Sky] OpenRemix has no sky control (remixapi_SetSkyTimeEXT): the game's time and weather stay its own");
                return false;
            }
            setTime = Marshal.GetDelegateForFunctionPointer<SetSkyTimeFn>(t);
            setWeather = Marshal.GetDelegateForFunctionPointer<SetSkyWeatherPresetFn>(w);
            clearWeather = Marshal.GetDelegateForFunctionPointer<ClearSkyWeatherFn>(c);
            IntPtr l = RemixAPI.GetRemixProcAddress("remixapi_SetSkyLightsEXT");
            if (l != IntPtr.Zero)
                setLights = Marshal.GetDelegateForFunctionPointer<SetSkyLightsFn>(l);
            else
                logger.LogInfo("[Sky] OpenRemix has no remixapi_SetSkyLightsEXT: the sun and moon follow its clock");
            IntPtr f = RemixAPI.GetRemixProcAddress("remixapi_SetSkyWeatherFieldEXT");
            if (f != IntPtr.Zero)
                setField = Marshal.GetDelegateForFunctionPointer<SetSkyWeatherFieldFn>(f);
            return true;
        }

        // The sky on or off as the game's profile wants it, sent only when that changes: what the
        // user sets in OpenRemix's panel in between stays.
        private void UpdateShown()
        {
            bool? shown = Games.GameProfiles.ShowsNumosSky();
            if (shown == shownSent || setConfig == null)
                return;
            if (shown.HasValue)
            {
                RemixAPI.remixapi_ErrorCode result;
                lock (apiLock) result = setConfig("rtx.native.sky.enabled", shown.Value ? "1" : "0");
                if (result == RemixAPI.remixapi_ErrorCode.REMIXAPI_ERROR_CODE_NOT_INITIALIZED)
                    return; // not started yet: again next frame
                logger.LogInfo($"[Sky] NUMOS sky {(shown.Value ? "on" : "off")}: {result}");
            }
            shownSent = shown;
        }

        // The profile's sky settings over the saved profile, sent when its list changes; a key
        // that leaves it goes back to the saved profile's value (else the profile's fallback).
        private void UpdateSettings()
        {
            var wanted = Games.GameProfiles.GetSkySettings();
            if (ReferenceEquals(wanted, settingsSeen) || setConfig == null)
                return;
            settingsSeen = wanted;
            var leaving = new System.Collections.Generic.List<string>();
            foreach (var key in settingsSet.Keys)
            {
                bool kept = false;
                if (wanted != null)
                    foreach (var s in wanted)
                        kept |= s.Key == key;
                if (!kept)
                    leaving.Add(key);
            }
            foreach (var key in leaving)
            {
                string value = SavedProfileValue(key) ?? settingsSet[key].Fallback;
                Send(key, value);
                settingsSet.Remove(key);
            }
            if (wanted != null)
                foreach (var s in wanted)
                    if (!settingsSet.TryGetValue(s.Key, out var set) || set.Value != s.Value)
                    {
                        Send(s.Key, s.Value);
                        settingsSet[s.Key] = s;
                    }
        }

        private void Send(string key, string value)
        {
            RemixAPI.remixapi_ErrorCode result;
            lock (apiLock) result = setConfig(key, value);
            logger.LogInfo($"[Sky] {key} = {value}: {result}");
        }

        // A key's value in the OpenRemix profile in use (openremix/state.conf's lastProfile, in
        // openremix/profiles), or null: the runtime has no call to read a setting back.
        private static string SavedProfileValue(string key)
        {
            try
            {
                string folder = System.IO.Path.Combine(Environment.CurrentDirectory, "openremix");
                string profile = "Default";
                string statePath = System.IO.Path.Combine(folder, "state.conf");
                if (System.IO.File.Exists(statePath))
                    foreach (var line in System.IO.File.ReadAllLines(statePath))
                        if (TryEntry(line, "lastProfile", out string name) && name.Length > 0)
                            profile = name;
                string path = System.IO.Path.Combine(folder, "profiles", profile + ".conf");
                if (System.IO.File.Exists(path))
                    foreach (var line in System.IO.File.ReadAllLines(path))
                        if (TryEntry(line, key, out string value))
                            return value;
            }
            catch (Exception)
            {
            }
            return null;
        }

        private static bool TryEntry(string line, string key, out string value)
        {
            value = null;
            int equals = line.IndexOf('=');
            if (equals <= 0 || line.TrimStart().StartsWith("#", StringComparison.Ordinal) ||
                line.Substring(0, equals).Trim() != key)
                return false;
            value = line.Substring(equals + 1).Trim();
            return true;
        }

        // Main thread, each frame once the device is ready.
        public void Update()
        {
            UpdateShown();
            UpdateSettings();
            bool hasTime = Games.GameProfiles.GetSkyTime(out float hours, out float dayLength);
            bool hasWeather = Games.GameProfiles.GetSkyWeather(out string preset, out float precipitation);
            bool hasLights = Games.GameProfiles.GetSkyLights(out Vector3 toSun, out Vector3 toMoon);
            var fields = Games.GameProfiles.GetSkyWeatherFields();
            if (!hasTime && !hasWeather && !hasLights && fields == null && !timeSent && !weatherSent && !lightsSent)
                return;
            if (!Resolve())
                return;
            float now = Time.unscaledTime;

            if (hasTime)
            {
                // Where NUMOS's clock is now, from what was sent.
                float expected = sentDayLength > 0f ? sentHours + (now - sentAt) / (sentDayLength * 60f) * 24f : sentHours;
                float drift = Mathf.Abs(Mathf.DeltaAngle(expected * 15f, hours * 15f)) / 15f;
                if (!timeSent || drift > TimeTolerance || Mathf.Abs(dayLength - sentDayLength) > 0.01f)
                    SendTime(hours, dayLength, now);
            }
            else if (timeSent)
            {
                lock (apiLock) setTime(IntPtr.Zero);
                timeSent = false;
            }

            if (setLights != null)
            {
                if (hasLights)
                {
                    toSun = toSun.normalized;
                    toMoon = toMoon.normalized;
                    if (!lightsSent || Turned(toSun, sentSun) || Turned(toMoon, sentMoon))
                        SendLights(toSun, toMoon);
                }
                else if (lightsSent)
                {
                    lock (apiLock) setLights(IntPtr.Zero);
                    lightsSent = false;
                }
            }

            if (setField == null)
                fields = null;
            if (hasWeather || fields != null)
            {
                // Fields alone: over the profile's weather (an empty preset), its own precipitation.
                if (!hasWeather)
                    preset = "";
                float q = hasWeather ? Mathf.Round(Mathf.Clamp01(precipitation) * 10f) / 10f : -1f;
                if (!weatherSent || preset != sentPreset || q != sentPrecipitation || !SameFields(fields))
                {
                    // A preset clears the fields set before it: they follow it, every time.
                    RemixAPI.remixapi_ErrorCode result;
                    lock (apiLock) result = setWeather(preset, WeatherTransitionSeconds, q);
                    sentFields.Clear();
                    if (fields != null)
                        foreach (var field in fields)
                        {
                            RemixAPI.remixapi_ErrorCode fieldResult;
                            lock (apiLock) fieldResult = setField(field.Key, field.Value, WeatherTransitionSeconds);
                            if (fieldResult != RemixAPI.remixapi_ErrorCode.REMIXAPI_ERROR_CODE_SUCCESS)
                                logger.LogWarning($"[Sky] weather field '{field.Key}' = {field.Value}: {fieldResult}");
                            sentFields.Add(field);
                        }
                    weatherSent = true;
                    sentPreset = preset;
                    sentPrecipitation = q;
                    if (VerboseLog.On)
                        logger.LogInfo($"[Sky] weather '{preset}', precipitation {q:0.0}, {sentFields.Count} fields: {result}");
                }
            }
            else if (weatherSent)
            {
                lock (apiLock) clearWeather(WeatherTransitionSeconds);
                weatherSent = false;
                sentPreset = null;
                sentFields.Clear();
            }
        }

        private bool SameFields(System.Collections.Generic.IList<System.Collections.Generic.KeyValuePair<string, float>> fields)
        {
            int count = fields?.Count ?? 0;
            if (count != sentFields.Count)
                return false;
            for (int i = 0; i < count; i++)
                if (fields[i].Key != sentFields[i].Key || fields[i].Value != sentFields[i].Value)
                    return false;
            return true;
        }

        private static bool Moved(Vector3 now, Vector3 logged) =>
            (now == Vector3.zero) != (logged == Vector3.zero) || (now != Vector3.zero && Vector3.Dot(now, logged) < 0.99985f);

        private static bool Turned(Vector3 now, Vector3 sent) =>
            (now == Vector3.zero) != (sent == Vector3.zero) || Vector3.Dot(now, sent) < LightTolerance;

        private void SendLights(Vector3 toSun, Vector3 toMoon)
        {
            // Remix's world is Z up: (x, y, z) -> (x, z, y), as the lights.
            var lights = new SkyLights
            {
                structSize = (uint)Marshal.SizeOf<SkyLights>(),
                version = 1,
                flags = (toSun != Vector3.zero ? 1u : 0u) | (toMoon != Vector3.zero ? 2u : 0u),
                sunX = toSun.x, sunY = toSun.z, sunZ = toSun.y,
                moonX = toMoon.x, moonY = toMoon.z, moonZ = toMoon.y,
                moonPhase = -1f
            };
            var handle = GCHandle.Alloc(lights, GCHandleType.Pinned);
            RemixAPI.remixapi_ErrorCode result;
            try
            {
                lock (apiLock) result = setLights(handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }
            // Logged when first sent and when either moves more than a degree.
            if (!lightsSent || Moved(toSun, loggedSun) || Moved(toMoon, loggedMoon))
            {
                loggedSun = toSun;
                loggedMoon = toMoon;
                logger.LogInfo($"[Sky] sun elevation {Mathf.Asin(Mathf.Clamp(toSun.y, -1f, 1f)) * Mathf.Rad2Deg:0.0}, " +
                               $"moon elevation {Mathf.Asin(Mathf.Clamp(toMoon.y, -1f, 1f)) * Mathf.Rad2Deg:0.0}: {result}");
            }
            lightsSent = true;
            sentSun = toSun;
            sentMoon = toMoon;
        }

        private void SendTime(float hours, float dayLength, float now)
        {
            var time = new SkyTime
            {
                structSize = (uint)Marshal.SizeOf<SkyTime>(),
                version = 1,
                timeOfDayHours = Mathf.Repeat(hours, 24f),
                dayOfYear = 0,
                dayLengthMinutes = Mathf.Max(0f, dayLength)
            };
            var handle = GCHandle.Alloc(time, GCHandleType.Pinned);
            RemixAPI.remixapi_ErrorCode result;
            try
            {
                lock (apiLock) result = setTime(handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }
            if (VerboseLog.On || !timeSent)
                logger.LogInfo($"[Sky] time {time.timeOfDayHours:0.00} h, day {time.dayLengthMinutes:0.#} min: {result}");
            timeSent = true;
            sentHours = time.timeOfDayHours;
            sentDayLength = time.dayLengthMinutes;
            sentAt = now;
        }
    }
}

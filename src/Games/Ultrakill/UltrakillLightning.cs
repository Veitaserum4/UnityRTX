using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace UnityRemix.Games.Ultrakill
{
    /// <summary>
    /// The storm's decorative lightning (LightningStrikeDecorative_Animated, 5-2 and 5-3): its
    /// bolt is a quad whose AnimatedTexture copies the strike's frames on the GPU
    /// (Graphics.CopyTexture into a texture set through the property block), blank between
    /// strikes. Path-traced, the quad shows its material's still bolt all the time; it is drawn
    /// only while the game shows a strike (its buildup and strike).
    /// </summary>
    internal sealed class UltrakillLightning
    {
        private struct Strike
        {
            public Component component;
            public Renderer bolt;
        }

        // Filled as strikes start (their Start is hooked): searching the scene for them costs over
        // 10 ms in a large level.
        private static readonly List<Strike> strikes = new List<Strike>();
        private static FieldInfo flashing, lightningAnim;

        public static void Apply(Harmony harmony, ManualLogSource logger)
        {
            var type = AccessTools.TypeByName("LightningStrikeDecorative_Animated");
            flashing = type != null ? AccessTools.Field(type, "flashing") : null;
            lightningAnim = type != null ? AccessTools.Field(type, "lightningAnim") : null;
            var start = type != null ? AccessTools.Method(type, "Start") : null;
            if (flashing == null || lightningAnim == null || start == null)
            {
                logger?.LogInfo("[UltrakillLightning] LightningStrikeDecorative_Animated.flashing/lightningAnim/Start not found: lightning left as drawn");
                return;
            }
            try
            {
                harmony.Patch(start, postfix: new HarmonyMethod(typeof(UltrakillLightning), nameof(OnStrikeStarted)));
            }
            catch (Exception ex)
            {
                logger?.LogWarning($"[UltrakillLightning] LightningStrikeDecorative_Animated.Start: {ex.Message}");
            }
        }

        private static void OnStrikeStarted(Component __instance)
        {
            var anim = lightningAnim.GetValue(__instance) as Component;
            var bolt = anim != null ? anim.GetComponent<Renderer>() : null;
            if (bolt != null)
                strikes.Add(new Strike { component = __instance, bolt = bolt });
        }

        public void Update()
        {
            for (int i = strikes.Count - 1; i >= 0; i--)
            {
                var strike = strikes[i];
                if (strike.component == null || strike.bolt == null)
                {
                    strikes.RemoveAt(i);
                    continue;
                }
                bool shown = (bool)flashing.GetValue(strike.component);
                if (strike.bolt.forceRenderingOff == shown)
                    strike.bolt.forceRenderingOff = !shown;
            }
        }
    }
}

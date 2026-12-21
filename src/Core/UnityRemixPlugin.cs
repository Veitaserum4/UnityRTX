using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace UnityRemix
{
    /// <summary>
    /// Main BepInEx plugin - orchestrates all Remix components
    /// Refactored from 3309 lines to ~350 lines of orchestration code
    /// </summary>
    [BepInPlugin(PluginGUID, PluginName, PluginVersion)]
    public class UnityRemixPlugin : BaseUnityPlugin
    {
        public const string PluginGUID = "com.Unity.remix";
        public const string PluginName = "Unity RTX Remix";
        public const string PluginVersion = "1.0.0";

        // Configuration entries
        private ConfigEntry<string> configGameProfile;
        private ConfigEntry<string> configCameraName;
        private ConfigEntry<string> configCameraTag;
        private ConfigEntry<bool> configListCameras;
        private ConfigEntry<bool> configUseGameGeometry;
        private ConfigEntry<bool> configUseDistanceCulling;
        private ConfigEntry<float> configMaxRenderDistance;
        private ConfigEntry<float> configParticleMaxDistance;
        private ConfigEntry<bool> configEnableParticleDistanceCulling;
        private ConfigEntry<bool> configRasterParticles;
        private ConfigEntry<bool> configLitParticles;
        private ConfigEntry<bool> configEnableSkybox;
        private ConfigEntry<SkyboxFiltering> configSkyboxFiltering;
        private ConfigEntry<bool> configUseVisibilityCulling;
        private ConfigEntry<bool> configDetectScrollingTextures;
        private ConfigEntry<int> configRendererCacheDuration;
        private ConfigEntry<int> configDebugLogInterval;
        private ConfigEntry<bool> configEnableLights;
        private ConfigEntry<float> configLightIntensityMultiplier;
        private ConfigEntry<float> configDistantLightIntensityMultiplier;
        private ConfigEntry<int> configTargetFPS;
        private ConfigEntry<string> configNativeBackend;
        private ConfigEntry<bool> configOpenRemixAsyncPresent;
        private ConfigEntry<bool> configBakeLighting;
        private ConfigEntry<bool> configOpenRemixShadowEarlyOut;
        private ConfigEntry<bool> configOpenRemixKeepCompressed;
        private ConfigEntry<bool> configOpenRemixRefreshInPlace;
        private ConfigEntry<int> configOpenRemixBounces;
        private ConfigEntry<int> configOpenRemixSamples;

        // Debug Toggles
        private ConfigEntry<bool> configCaptureStaticMeshes;
        private ConfigEntry<bool> configCaptureSkinnedMeshes;
        private ConfigEntry<bool> configCaptureParticles;
        private ConfigEntry<bool> configHardwareSkinning;
        private ConfigEntry<bool> configCaptureTextures;
        private ConfigEntry<bool> configCaptureMaterials;
        private ConfigEntry<bool> configVerboseTextureLogging;
        
        // Scene mesh scanner settings
        private ConfigEntry<bool> configEnableSceneScan;
        private ConfigEntry<bool> configSceneScanActiveOnly;
        private ConfigEntry<string> configDisabledLayers;
        private ConfigEntry<bool> configPersistDisabledRenderers;
        
        // Single Window settings
        private ConfigEntry<bool> configSingleWindow;
        private ConfigEntry<bool> configDisableInEngineRendering;
        private ConfigEntry<bool> configAutoDetectUI;
        private ConfigEntry<string> configUICameraNames;
        private ConfigEntry<bool> configSingleWindowUIOverlay;
        private ConfigEntry<bool> configHideUIOnRemixMenu;
        private ConfigEntry<bool> configUIOverlayClearBlack;

        // Performance & Throttling
        private ConfigEntry<int> configEngineFPSLimit;
        private ConfigEntry<bool> configPreventSlowMotion;
        private ConfigEntry<int> configStaticMeshFrameSkip;
        private ConfigEntry<bool> configEnableTerrain;
        private ConfigEntry<int> configTerrainChunkSize;
        private ConfigEntry<int> configTerrainBakeResolution;
        private int lastAppliedEngineFPSLimit = -1;
        private bool initialSingleWindowEnabled = false;
        
        public static ManualLogSource LogSource { get; private set; }
        private RemixAPI.remixapi_Interface remixInterface;
        private IntPtr remixDll = IntPtr.Zero;
        private bool remixInitialized = false;
        private bool deviceRegistered = false;
        
        // COMPONENTS - All functionality delegated to these
        private RemixWindowManager windowManager;
        private RemixFramebufferPresenter framebufferPresenter;
        private RemixCameraHandler cameraHandler;
        private RemixLightConverter lightConverter;
        private RemixMaterialManager materialManager;
        private RemixMeshConverter meshConverter;
        private RemixFrameCapture frameCapture;
        private RemixRenderThread renderThread;
        private TextureCategoryManager textureCategoryManager;
        private SceneMeshScanner sceneMeshScanner;
        private RemixTerrainManager terrainManager;
        private RemixSkyControl skyControl;
        private RemixSettingsUI settingsUI;
        private RemixDebugHUD debugHUD;
        private LookAtDiagnostics lookAt;
        private RemixSkyboxManager skyboxManager;
        private RemixFogManager fogManager;
        private RemixWaterManager waterManager;
        
        private int frameCount = 0;
        private static bool isQuitting = false;
        
        // Shared lock for all Remix API calls to prevent deadlocks
        private static readonly object remixApiLock = new object();
        
        void Awake()
        {
            LogSource = Logger;
            LogSource.LogInfo($"Plugin {PluginName} v{PluginVersion} is loading!");
            RemixWatchdog.Start(LogSource);
            RemixProfiler.Logger = LogSource;
            PrimitiveDiagnostics.Logger = LogSource;
            // Before the game creates the shaders that pass through (they are created on first use).
            ShaderPassThrough.Install(LogSource);
            // Awake, not Start: some games destroy the plugin's GameObject before it starts.
            if (!beforeRenderHooked)
            {
                beforeRenderHooked = true;
                Application.onBeforeRender += CaptureBeforeRender;
            }

            // Suppress conflicting Vulkan implicit layer (Steam overlay) for DXVK/Remix
            try
            {
                Environment.SetEnvironmentVariable("DISABLE_VK_LAYER_VALVE_steam_overlay_1", "1");
            }
            catch { }

            // Initialize configuration
            InitializeConfig();
            
            // Persist across scenes
            DontDestroyOnLoad(this.gameObject);
            hideFlags = HideFlags.HideAndDontSave;
            
            LogSource.LogInfo($"GameObject: {gameObject.name}, Active: {gameObject.activeSelf}, Enabled: {enabled}");
            
            // Apply Harmony patches, then the game's own (Games/)
            Games.GameProfiles.Detect(configGameProfile.Value, LogSource);
            if (Games.GameProfiles.Active?.UsesShaderPassThrough == true)
                ShaderPassThrough.RequireImmediateRendering(LogSource);
            try
            {
                var harmony = new Harmony(PluginGUID);
                MeshAccessPatch.Apply(harmony);
                RemixCameraViewportPatch.Apply(harmony, LogSource);
                Games.GameProfiles.Apply(harmony);
            }
            catch (Exception ex)
            {
                LogSource.LogError($"Failed to apply Harmony patches: {ex}");
            }

            // Subscribe to scene events
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded += OnSceneUnloaded;
            
            // Load Remix API
            try
            {
                LogSource.LogInfo("Loading Remix API interface...");
                LoadRemixInterface();
            }
            catch (Exception ex)
            {
                LogSource.LogError($"Failed to load Remix interface: {ex}");
            }
        }
        
        private void InitializeConfig()
        {
            // The game's own defaults first: they become the starting values of unsaved keys.
            Games.GameDefaults.ApplyConfigDefaults(Config, LogSource);
            var profiles = new List<string> { Games.GameProfiles.Auto, Games.GameProfiles.None };
            profiles.AddRange(Games.GameProfiles.Names);
            configGameProfile = Config.Bind("Game", "GameProfile", Games.GameProfiles.Auto,
                new ConfigDescription("Game-specific patches: Auto picks them by the game's executable name; None turns them off. Restart the game after changing this setting.",
                    new AcceptableValueList<string>(profiles.ToArray())));

            configNativeBackend = Config.Bind("Native", "Backend", "pathtrace",
                new ConfigDescription("openremix rendering backend. Restart the game after changing this setting.",
                    new AcceptableValueList<string>("raster", "pathtrace", "forwardplus")));

            configBakeLighting = Config.Bind("Native", "BakeLighting", true,
                "Forward+ only: publish the level's static geometry, settled lights and sky so Forward+ bakes lightmaps, probes and reflection captures. Off: live lighting only.");

            configOpenRemixAsyncPresent = Config.Bind("Native", "AsyncPresent", true,
                "Decouple frame recording from GPU presentation (massive frame rate and pacing improvement).");

            configOpenRemixShadowEarlyOut = Config.Bind("Native", "ShadowEarlyOut", true,
                "Early-out path tracer visibility rays at the first occluder.");

            configOpenRemixKeepCompressed = Config.Bind("Native", "KeepCompressedTextures", true,
                "Upload and keep BC1/BC3/BC7 compressed textures on GPU (saves ~4x VRAM and PCIe bandwidth).");

            configOpenRemixRefreshInPlace = Config.Bind("Native", "RefreshMeshesInPlace", true,
                "Refit BLAS in-place for dynamic/animated meshes instead of full BVH rebuild from scratch.");

            VerboseLog.Enabled = Config.Bind("Debug", "VerboseLogging", false,
                "Repeated diagnostics in the log: capture and scan statistics, UI state, first-seen particle systems, " +
                "primitives and screens, what the camera looks at. Off: events, warnings and errors only.");

            ShaderPassThrough.LayersView = Config.Bind("Debug", "PassThroughLayersView", 0,
                new BepInEx.Configuration.ConfigDescription(
                    "Shows what replayed opaque effects (Limbo's walls) read behind path-traced glass, over the " +
                    "frame where such effects are on screen: 0 off; 1 the glass's transmittance (white: nothing in " +
                    "front); 2 the effect's pixels (red); 3 depths (red: a solid surface, green: glass is the view " +
                    "depth, blue: the view depth is the solid one).",
                    new BepInEx.Configuration.AcceptableValueRange<int>(0, 3)));

            Games.Ultrakill.UltrakillProfile.MuseumSky = Config.Bind("Ultrakill", "MuseumSky", true,
                "OpenRemix's NUMOS sky (its Sky tab) over the developer museum and the sandbox, switched on when either loads and " +
                "off in every other level; in the sandbox it follows the Time of Day panel (night, dusk, fog, Lust's and " +
                "Greed's skies). Off: the sky is left as OpenRemix's settings have it.");
            Games.Ultrakill.UltrakillBloodStains.Overlay = Config.Bind("Ultrakill", "BloodStainOverlay", false,
                "ULTRAKILL's blood stains multiplied onto the surfaces as the game composites them (its look, cheaper, " +
                "in no reflection) instead of path-traced as wet paint (in reflections, glossy).");
            Games.Ultrakill.UltrakillBloodStains.Prune = Config.Bind("Ultrakill", "BloodStainPruning", true,
                "Path-traced blood stains that other stains wholly cover are left out (the game shows the union " +
                "of its stains, so nothing changes). Deep piles of stains otherwise cost every ray that meets them.");

            Games.Ultrakill.UltrakillOilStains.Film = Config.Bind("Ultrakill", "OilStainFilm", true,
                "Firestarter oil on walls and floors as a real thin film over the surface (its rainbow in the " +
                "reflection, swirling). Needs an OpenRemix runtime whose paint carries its film; off: the game's " +
                "rainbow baked into the stain.");

            Games.Ultrakill.UltrakillProfile.EmissiveExplosions = Config.Bind("Ultrakill", "EmissiveExplosions", true,
                "An explosion's fireball casts its own light (OpenRemix lights the scene with its emissive surface, " +
                "at the coverage it shows and fading with it), instead of the game's point light at its centre. " +
                "Needs an OpenRemix runtime that weighs blended emission by its coverage.");
            Games.Ultrakill.UltrakillProfile.ExplosionBrightness = Config.Bind("Ultrakill", "ExplosionBrightness", 5f,
                "With EmissiveExplosions: how many times brighter than the game draws it a fireball shows and lights " +
                "(0.1 to 20), its first white flash included.");

            Games.Ultrakill.UltrakillProfile.GamePostProcess = Config.Bind("Ultrakill", "GamePostProcess", true,
                "ULTRAKILL's own screen post-process over the path-traced frame, as its graphics menu sets it " +
                "(dithering, colour compression, custom palette, gamma, downsampling). Off: only while it shows " +
                "the death sequence or Greed's distortion.");

            Games.Repo.RepoProfile.GamePostProcess = Config.Bind("Repo", "GamePostProcess", true,
                "R.E.P.O.'s own screen post-process over the path-traced frame (its camcorder look): grain, vignette, " +
                "lens distortion, chromatic aberration and colour grading, at the game's render size.");

            configOpenRemixBounces = Config.Bind("Native", "PathTraceBounces", 2,
                new ConfigDescription("Number of ray bounces for path tracing.",
                    new AcceptableValueRange<int>(1, 8)));

            configOpenRemixSamples = Config.Bind("Native", "PathTraceSamples", 1,
                new ConfigDescription("Number of samples per pixel per frame.",
                    new AcceptableValueRange<int>(1, 4)));

            // Camera Settings
            configCameraName = Config.Bind("Camera", "CameraName", "",
                "Specific camera name to use for RTX Remix rendering. Leave empty to use auto-detection.");
            
            configCameraTag = Config.Bind("Camera", "CameraTag", "MainCamera",
                "Camera tag to search for if CameraName is not set.");
            
            configListCameras = Config.Bind("Camera", "ListCamerasOnSceneLoad", true,
                "Log all available cameras when a scene loads to help identify the correct camera name.");
            
            // Rendering Settings
            configUseGameGeometry = Config.Bind("Rendering", "EnableGameGeometry", true,
                "Enable rendering of game geometry through RTX Remix.");
            
            configUseDistanceCulling = Config.Bind("Rendering", "EnableDistanceCulling", false,
                "Enable distance-based culling of objects.");
            
            configMaxRenderDistance = Config.Bind("Rendering", "MaxRenderDistance", 500f,
                new ConfigDescription("Maximum render distance in Unity units.",
                    new AcceptableValueRange<float>(10f, 10000f)));

            configParticleMaxDistance = Config.Bind("Rendering", "ParticleMaxDistance", 60f,
                new ConfigDescription("Maximum distance to capture and render particle systems (Unity units).",
                    new AcceptableValueRange<float>(5f, 500f)));

            configEnableParticleDistanceCulling = Config.Bind("Rendering", "EnableParticleDistanceCulling", false,
                "Enable distance-based culling for particle systems. When enabled, particle systems beyond ParticleMaxDistance are not rendered.");

            configRasterParticles = Config.Bind("Rendering", "RasterParticles", true,
                "Draw particle systems and trails with OpenRemix's raster backend over the path-traced image instead of path tracing them. " +
                "Cheaper with many particles; they are not lit, reflected, refracted or shadowed by the path tracer.");
            configLitParticles = Config.Bind("Rendering", "LitParticles", true,
                "Raster particles that are blended over the scene (smoke, dust, blood) take the path-traced scene's light where " +
                "they are: dark in a dark room, bright in the sun. Additive ones (fire, sparks, glows) give light and stay as they are. " +
                "Needs a remix.dll with lit sprites.");
            
            configEnableSkybox = Config.Bind("Rendering", "EnableSkybox", true,
                "Automatically detect and render skyboxes in RTX Remix as a native Dome Light environment.");
            
            configSkyboxFiltering = Config.Bind("Rendering", "SkyboxFiltering", SkyboxFiltering.Linear,
                "Skybox texture filtering: Linear (smooth, default) or Closest (pixelated retro aesthetic, recommended for ULTRAKILL).");
            
            configUseVisibilityCulling = Config.Bind("Rendering", "UseVisibilityCulling", false,
                "Use Unity's renderer.isVisible check to filter out invisible renderers. May cause visual issues in some games - disable if you see missing geometry.");
            
            configDetectScrollingTextures = Config.Bind("Rendering", "DetectScrollingTextures", true,
                "Automatically detect renderers with animated or scrolling UV textures (e.g. water, conveyors, lava) and capture them dynamically with live UV offsets every frame. When disabled, treated as standard static geometry.");
            RemixScrollingTextureDetector.Enabled = configDetectScrollingTextures.Value;
            
            configRendererCacheDuration = Config.Bind("Performance", "RendererCacheDuration", 300,
                new ConfigDescription("Number of frames to cache renderer list before refreshing.",
                    new AcceptableValueRange<int>(60, 3600)));
            
            configDebugLogInterval = Config.Bind("Debug", "DetailedLogInterval", 0,
                new ConfigDescription("Number of frames between detailed diagnostic logs (skinned dumps, prune reasons, mesh failures). 0 = disabled.",
                    new AcceptableValueRange<int>(0, 10800)));
            
            // Lighting Settings
            configEnableLights = Config.Bind("Lighting", "EnableLights", true,
                "Convert Unity lights to RTX Remix lights.");
            
            RemixFrameCapture.ParticleLights = Config.Bind("Lighting", "ParticleLights", false,
                "With raster particles, give each additive particle system (flames, glows) a point light, so it lights the scene as its glow suggests.");
            RemixFrameCapture.ParticleLightIntensity = Config.Bind("Lighting", "ParticleLightIntensity", 1f,
                new ConfigDescription("Multiplier for the particle lights' intensity.", new AcceptableValueRange<float>(0f, 20f)));
            RemixFrameCapture.ParticleLightPerParticle = Config.Bind("Lighting", "ParticleLightPerParticle", true,
                "A light for each additive particle (the strongest MaxParticleLights of them), rather than one for each particle system.");
            RemixFrameCapture.MaxParticleLightCount = Config.Bind("Lighting", "MaxParticleLights", 128,
                new ConfigDescription("Most particle lights drawn a frame (the strongest by intensity over squared distance).",
                    new AcceptableValueRange<int>(1, 1024)));

            configLightIntensityMultiplier = Config.Bind("Lighting", "IntensityMultiplier", 1f,
                new ConfigDescription("Global multiplier for all light intensities.",
                    new AcceptableValueRange<float>(0.01f, 100f)));
            RemixMaterialManager.LightIntensityMultiplier = configLightIntensityMultiplier;
            configDistantLightIntensityMultiplier = Config.Bind("Lighting", "DistantIntensityMultiplier", 1f,
                new ConfigDescription("Multiplier for directional (distant) light intensities, such as the sun and moon, in place of IntensityMultiplier.",
                    new AcceptableValueRange<float>(0.01f, 100f)));
            
            // Performance Settings
            configTargetFPS = Config.Bind("Performance", "TargetFPS", 0,
                new ConfigDescription("Target FPS for the Remix render thread. Set to 0 for uncapped.",
                    new AcceptableValueRange<int>(0, 500)));

            // Debug Toggles
            configCaptureStaticMeshes = Config.Bind("Debug", "CaptureStaticMeshes", true,
                "Enable capturing and rendering of static meshes.");
            
            configCaptureSkinnedMeshes = Config.Bind("Debug", "CaptureSkinnedMeshes", true,
                "Enable capturing and rendering of skinned meshes.");
            
            configCaptureParticles = Config.Bind("Debug", "CaptureParticles", true,
                "Enable capturing and rendering of particle systems.");
            
            configHardwareSkinning = Config.Bind("Performance", "HardwareSkinning", true,
                "Use GPU hardware skinning for animated meshes. When off, uses CPU BakeMesh fallback.");
            
            configCaptureTextures = Config.Bind("Debug", "CaptureTextures", true,
                "Enable texture capturing and uploading.");
            
            configCaptureMaterials = Config.Bind("Debug", "CaptureMaterials", true,
                "Enable material capturing and creation.");
            
            configVerboseTextureLogging = Config.Bind("Debug", "VerboseTextureLogging", false,
                "Log detailed texture/material diagnostics (hashes, shader props, emission details). Disable to reduce log spam.");
            
            // Scene scan settings
            configEnableSceneScan = Config.Bind("SceneScan", "EnableSceneScan", true,
                "Enable runtime scene scanning to find all static level geometry (including inactive objects). No external bake tool needed.");

            configSceneScanActiveOnly = Config.Bind("SceneScan", "ActiveRenderersOnly", false,
                "Only scan and draw renderers that are currently active. Prevents ghost geometry from inactive scene variants (e.g. The Stanley Parable). Disable for games where inactive geometry should remain visible.");

            configPersistDisabledRenderers = Config.Bind("Rendering", "PersistDisabledRenderers", false,
                "Keep drawing static meshes after their renderer is deactivated by the game. Enable for games that temporarily deactivate visible geometry (e.g. ULTRAKILL CyberGrind).");

            configDisabledLayers = Config.Bind("Rendering", "DisabledLayers", "",
                "Comma-separated list of Unity layer indices to disable (e.g. '8,13,21'). Managed by the in-game UI.");
            
            // Single Window Settings
            configSingleWindow = Config.Bind("Window", "SingleWindow", true,
                "Render RTX Remix inside a single window instead of separate game and Remix windows.");

            try
            {
                var orphanedSingleWindowMethod = new ConfigDefinition("Window", "SingleWindowMethod");
                if (Config.ContainsKey(orphanedSingleWindowMethod))
                {
                    Config.Remove(orphanedSingleWindowMethod);
                }
                var orphanedEntriesProp = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.NonPublic | BindingFlags.Instance);
                if (orphanedEntriesProp?.GetValue(Config) is Dictionary<ConfigDefinition, string> orphanedEntries && orphanedEntries.ContainsKey(orphanedSingleWindowMethod))
                {
                    orphanedEntries.Remove(orphanedSingleWindowMethod);
                    Config.Save();
                }
            }
            catch { }

            configDisableInEngineRendering = Config.Bind("Window", "DisableInEngineRendering", true,
                "Suppresses Unity's 3D scene rasterization passes when single window mode is enabled, eliminating duplicate rendering work.");

            configAutoDetectUI = Config.Bind("Window", "AutoDetectUI", true,
                "Automatically detect UI/HUD cameras and Canvases, keeping them active while suppressing 3D scene rendering.");

            configUICameraNames = Config.Bind("Window", "UICameraNames", "",
                "Comma-separated list of camera names to treat as UI cameras (e.g. 'HUD Camera, Virtual Camera'). Extends auto-detection.");

            configSingleWindowUIOverlay = Config.Bind("Window", "SingleWindowUIOverlay", true,
                "For Embedded mode, renders autodetected UI directly into the RTX Remix viewport using native OpenRemix screen overlay.");

            configHideUIOnRemixMenu = Config.Bind("Window", "HideUIOnRemixMenu", true,
                "Hides the game UI overlay when the Remix Alt+X menu is opened in Single Window mode, preventing HUD/crosshair from obstructing the Remix menu.");

            configUIOverlayClearBlack = Config.Bind("Window", "UIOverlayClearBlack", false,
                "When enabled, treats pure opaque black pixels (RGB=0, A=255) as transparent. Required for games where the camera clear or render pipeline fills the alpha channel with 1.0.");

            // Performance & Frame Throttling
            configEngineFPSLimit = Config.Bind("Performance", "EngineFPSLimit", 60,
                "Target frame rate for the Unity engine main loop in Single Window mode. 0 = Uncapped. Presets: 30 (heavy scenes), 60 (recommended/balanced), 90, 120, 0 (uncapped). Remix continues rendering at full speed.");

            configPreventSlowMotion = Config.Bind("Performance", "PreventSlowMotion", true,
                "Prevents physics and game logic from slowing down when frame times spike by raising Time.maximumDeltaTime.");

            configStaticMeshFrameSkip = Config.Bind("Performance", "StaticMeshFrameSkip", 1,
                new ConfigDescription("Reuses cached static mesh instances across N frames instead of iterating thousands of renderers every frame. 1 = every frame (no skip), 2 = skip every other frame (50% CPU savings), etc.",
                    new AcceptableValueRange<int>(1, 4)));

            // Terrain Settings
            configEnableTerrain = Config.Bind("Terrain", "EnableTerrain", true,
                "Extract and render UnityEngine.Terrain heightmaps and baked splatmap textures in RTX Remix.");

            configTerrainChunkSize = Config.Bind("Terrain", "ChunkSize", 64,
                new ConfigDescription("Number of quads per terrain chunk (e.g. 32, 64, 128).",
                    new AcceptableValueRange<int>(16, 128)));

            configTerrainBakeResolution = Config.Bind("Terrain", "BakeResolution", 2048,
                new ConfigDescription("Resolution of baked terrain composite textures (e.g. 1024, 2048, 4096).",
                    new AcceptableValueRange<int>(512, 4096)));

            initialSingleWindowEnabled = configSingleWindow.Value;
            LogSource.LogInfo("Configuration loaded:");
            LogSource.LogInfo($"  Camera Name: '{configCameraName.Value}' (empty = auto-detect)");
            LogSource.LogInfo($"  Camera Tag: '{configCameraTag.Value}'");
            LogSource.LogInfo($"  Game Geometry: {configUseGameGeometry.Value}");
            LogSource.LogInfo($"  Target FPS: {(configTargetFPS.Value == 0 ? "Uncapped" : configTargetFPS.Value.ToString())}");
            LogSource.LogInfo($"  Single Window: {configSingleWindow.Value} (SuppressInEngine: {configDisableInEngineRendering.Value}, AutoDetectUI: {configAutoDetectUI.Value}, EngineFPSLimit: {configEngineFPSLimit.Value})");
        }
        
        // An additively loaded area unloading (a Single load unloads too, then clears all).
        private void OnSceneUnloaded(UnityEngine.SceneManagement.Scene scene)
        {
            renderThread?.RequestRebake();
            fogManager?.MarkDirty();
            lightConverter?.RefreshLightCache();
        }

        private void OnSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            LogSource.LogInfo($"Scene loaded: {scene.name}, mode: {mode}");
            
            framebufferPresenter?.OnSceneLoaded(scene);
            skyboxManager?.OnSceneLoaded(scene);

            // Reset camera tracking
            cameraHandler?.ResetTracking();
            
            // List cameras if enabled
            if (configListCameras.Value && cameraHandler != null)
            {
                cameraHandler.ListAvailableCameras();
            }
            
            // Invalidate caches on single scene load (preserve existing data on additive load)
            if (mode == UnityEngine.SceneManagement.LoadSceneMode.Single)
            {
                frameCapture?.InvalidateCaches();
                lightConverter?.ClearCache();
                sceneMeshScanner?.ClearData();
                renderThread?.SetBakeSceneName(scene.name);
                renderThread?.RequestClearRetainedSceneInstances();
                Games.GameProfiles.OnSceneLoaded();
                LightShafts.Reset();
                PrimitiveDiagnostics.Clear();
            }
            else
            {
                renderThread?.RequestRebake();
            }
            
            // Trigger scene scan
            if (configEnableSceneScan.Value)
                sceneMeshScanner?.OnSceneLoaded(scene);
            
            terrainManager?.OnSceneLoaded(scene, mode);
            fogManager?.MarkDirty();
            
            // Refresh light cache on scene load
            lightConverter?.RefreshLightCache();
            
            // Refresh camera snapshots for UI
            cameraHandler?.RefreshCameraSnapshots();
            
            // Keep device registration progressing across scene transitions.
            AdvanceDeviceRegistration();
            
            // Capture initial data
            if (configUseGameGeometry.Value && deviceRegistered && frameCapture != null)
            {
                var initialState = new RemixFrameCapture.FrameState();
                frameCapture.CaptureStaticMeshes(initialState, frameCount);
                renderThread?.UpdateFrameState(initialState);
            }
        }
        
        private void LoadRemixInterface()
        {
            LogSource.LogInfo("Loading Remix API interface...");
            
            string dllPath = InstallLayout.RemixDll;
            if (dllPath == null)
            {
                LogSource.LogError($"OpenRemix's remix.dll not found: install its runtime in {InstallLayout.RuntimeDirectory}");
                return;
            }
            LogSource.LogInfo($"Loading OpenRemix from {dllPath}" +
                              (InstallLayout.IsLegacyRuntime ? " (the game folder: the old layout; UnityRTX now keeps it in " + InstallLayout.RuntimeDirectory + ")" : ""));
            
            // Load API
            var result = RemixAPI.InitializeRemixAPI(dllPath, out remixInterface, out remixDll);
            if (result != RemixAPI.remixapi_ErrorCode.REMIXAPI_ERROR_CODE_SUCCESS)
            {
                LogSource.LogError($"Failed to load Remix API: {result}");
                if (result == RemixAPI.remixapi_ErrorCode.REMIXAPI_ERROR_CODE_INCOMPATIBLE_VERSION)
                    LogSource.LogError("UnityRTX needs OpenRemix (API 0.1003.0).");
                else if (result == RemixAPI.remixapi_ErrorCode.REMIXAPI_ERROR_CODE_GET_PROC_ADDRESS_FAILURE)
                    LogSource.LogError("This remix.dll lacks exports UnityRTX needs (retained scene instances); update OpenRemix.");
                return;
            }
            
            LogSource.LogInfo($"Remix API loaded successfully! API: {RemixAPI.LoadedApiVersion}");
            LogSource.LogInfo($"Interface pointers - CreateMesh: {remixInterface.CreateMesh}, DrawInstance: {remixInterface.DrawInstance}");
            
            remixInitialized = true;
            
            // Initialize components
            InitializeComponents();
            
            // Device registration is advanced from Update/UpdateFromPersistent so it survives
            // plugin recreation during scene transitions.
        }
        
        private void InitializeComponents()
        {
            LogSource.LogInfo("Initializing components...");
            
            // Create all components with dependencies
            textureCategoryManager = new TextureCategoryManager();
            
            windowManager = new RemixWindowManager(
                LogSource, 
                remixInterface, 
                configSingleWindow, 
                configNativeBackend,
                configOpenRemixAsyncPresent,
                configOpenRemixShadowEarlyOut,
                configOpenRemixKeepCompressed,
                configOpenRemixRefreshInPlace,
                configOpenRemixBounces,
                configOpenRemixSamples);
            
            cameraHandler = new RemixCameraHandler(
                LogSource,
                configCameraName,
                configCameraTag,
                configListCameras,
                remixInterface
            );

            framebufferPresenter = new RemixFramebufferPresenter();
            framebufferPresenter.Initialize(
                LogSource,
                windowManager,
                cameraHandler,
                configSingleWindow,
                configDisableInEngineRendering,
                configAutoDetectUI,
                configUICameraNames,
                configSingleWindowUIOverlay,
                configHideUIOnRemixMenu,
                configUIOverlayClearBlack
            );
            
            lightConverter = new RemixLightConverter(
                LogSource,
                configEnableLights,
                configLightIntensityMultiplier,
                configDistantLightIntensityMultiplier,
                configDebugLogInterval,
                remixInterface,
                remixApiLock
            );
            
            materialManager = new RemixMaterialManager(
                LogSource,
                textureCategoryManager,
                configCaptureTextures,
                configCaptureMaterials,
                configVerboseTextureLogging,
                remixInterface,
                remixApiLock,
                Config
            );
            
            meshConverter = new RemixMeshConverter(
                LogSource,
                materialManager,
                configDebugLogInterval,
                remixInterface,
                remixApiLock
            );
            meshConverter.RasterParticles = configRasterParticles;
            meshConverter.LitParticles = configLitParticles;
            
            frameCapture = new RemixFrameCapture(
                LogSource,
                cameraHandler,
                meshConverter,
                materialManager,
                configUseDistanceCulling,
                configMaxRenderDistance,
                configUseVisibilityCulling,
                configRendererCacheDuration,
                configDebugLogInterval,
                configCaptureStaticMeshes,
                configCaptureSkinnedMeshes,
                configHardwareSkinning,
                configPersistDisabledRenderers,
                configStaticMeshFrameSkip,
                configCaptureParticles,
                configEnableParticleDistanceCulling,
                configParticleMaxDistance
            );
            frameCapture.LoadDisabledLayersString(configDisabledLayers.Value);
            
            skyboxManager = new RemixSkyboxManager(
                LogSource,
                materialManager,
                meshConverter,
                cameraHandler,
                configEnableSkybox,
                configSkyboxFiltering
            );
            skyboxManager.InitializeRemix(remixInterface, remixApiLock);
            skyboxManager.SetFrameCapture(frameCapture);
            skyboxManager.SetFramebufferPresenter(framebufferPresenter);
            frameCapture.SetSkyboxManager(skyboxManager);
            
            renderThread = new RemixRenderThread(
                LogSource,
                windowManager,
                cameraHandler,
                meshConverter,
                lightConverter,
                frameCapture,
                configTargetFPS,
                configDebugLogInterval,
                configEnableLights,
                configUseGameGeometry,
                remixInterface
            );
            
            sceneMeshScanner = new SceneMeshScanner(
                LogSource,
                meshConverter,
                materialManager,
                remixApiLock,
                frameCapture.IsLayerDisabled,
                configSceneScanActiveOnly.Value
            );
            
            // Give render thread access to scene mesh scanner and skybox manager
            renderThread.SetSceneMeshScanner(sceneMeshScanner);
            renderThread.SetSkyboxManager(skyboxManager);
            renderThread.SetBakeLighting(configBakeLighting);
            renderThread.SetBakeSceneName(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);

            terrainManager = new RemixTerrainManager(
                LogSource,
                meshConverter,
                materialManager,
                remixApiLock,
                frameCapture.IsLayerDisabled,
                configTerrainChunkSize,
                configTerrainBakeResolution,
                configEnableTerrain
            );
            renderThread.SetTerrainManager(terrainManager);
            skyControl = new RemixSkyControl(LogSource, remixApiLock, remixInterface.SetConfigVariable);
            
            fogManager = new RemixFogManager(LogSource, Config);
            waterManager = new RemixWaterManager(LogSource, Config);
            materialManager.SetWaterManager(waterManager);
            cameraHandler.SetWaterManager(waterManager);
            
            // Initialize ImGui overlay
            if (RemixImGui.Initialize(LogSource))
            {
                settingsUI = new RemixSettingsUI(LogSource, this);
                RemixImGui.RegisterDrawCallback(new RemixImGui.DrawCallback(settingsUI.Draw));
                LogSource.LogInfo("ImGui settings overlay registered");

                // Register always-on debug HUD overlay
                debugHUD = new RemixDebugHUD(LogSource, this);
                if (RemixImGui.RegisterOverlayCallback(new RemixImGui.DrawCallback(debugHUD.Draw)))
                    LogSource.LogInfo("Debug HUD overlay registered (toggle with F3)");
                else
                    LogSource.LogWarning("Remix build does not support overlay callbacks — debug HUD unavailable");
            }
            
            LogSource.LogInfo("All components initialized");
        }
        
        private bool renderThreadStarted = false;

        private void AdvanceDeviceRegistration()
        {
            if (!remixInitialized || deviceRegistered)
                return;

            // Phase 1: start the render thread (once)
            if (!renderThreadStarted)
            {
                LogSource.LogInfo("Device registration: starting render thread...");
                try
                {
                    InitializeRemixDevice();
                    renderThreadStarted = true;
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"Failed while starting render thread: {ex}");
                }
                return;
            }
            
            // Phase 2: wait for the render thread to confirm device is ready
            if (renderThread != null && renderThread.DeviceReady)
            {
                deviceRegistered = true;
                LogSource.LogInfo("Device registered — render thread confirmed ready");
            }
        }
        
        private void InitializeRemixDevice()
        {
            // Set window dimensions
            int width = Screen.width > 0 ? Screen.width : 1920;
            int height = Screen.height > 0 ? Screen.height : 1080;
            
            if (windowManager != null)
            {
                windowManager.SetWindowDimensions(width, height);
                // Create remixWindow on Unity's main thread so both gameWindow and remixWindow
                // belong to the same thread message queue, enabling native Win32 HTTRANSPARENT hit-testing!
                if (!windowManager.CreateRemixWindow())
                {
                    LogSource.LogError("Failed to create Remix window on main thread");
                    return;
                }
            }
            
            // Start render thread — it will initialize Remix API and run the render loop.
            // deviceRegistered stays false until the render thread confirms DeviceReady.
            LogSource.LogInfo("Starting render thread...");
            renderThread?.Start();
        }
        
        private readonly System.Diagnostics.Stopwatch mainTotalSw = new System.Diagnostics.Stopwatch();
        private readonly System.Diagnostics.Stopwatch mainPhaseSw = new System.Diagnostics.Stopwatch();
        private readonly System.Diagnostics.Stopwatch engineFrameSw = new System.Diagnostics.Stopwatch();
        private readonly System.Diagnostics.Stopwatch eofSw = new System.Diagnostics.Stopwatch();
        private int lastUpdateUnityFrame = -1;

        void Update()
        {
            OnUpdateFromPersistent();
        }

        public void OnUpdateFromPersistent()
        {
            int curUnityFrame = Time.frameCount;
            if (lastUpdateUnityFrame == curUnityFrame) return;
            lastUpdateUnityFrame = curUnityFrame;

            ApplyAutoPbrSettingChange();
            materialManager?.UpdateWetness(Time.unscaledDeltaTime);
            // Not before the device is ready: Startup holds OpenRemix's API lock while it waits on this
            // thread's window messages, so a call made meanwhile hangs both.
            if (renderThread != null && renderThread.DeviceReady)
                skyControl?.Update();

            // Engine frame throttling and DeltaTime slow-motion prevention
            if (initialSingleWindowEnabled)
            {
                if (configEngineFPSLimit.Value > 0)
                {
                    if (Application.targetFrameRate != configEngineFPSLimit.Value)
                        Application.targetFrameRate = configEngineFPSLimit.Value;
                    if (QualitySettings.vSyncCount != 0)
                        QualitySettings.vSyncCount = 0;
                    lastAppliedEngineFPSLimit = configEngineFPSLimit.Value;
                }
                else if (lastAppliedEngineFPSLimit > 0)
                {
                    Application.targetFrameRate = -1;
                    lastAppliedEngineFPSLimit = 0;
                }

                if (configPreventSlowMotion.Value && Time.maximumDeltaTime < 0.15f)
                {
                    Time.maximumDeltaTime = 0.15f;
                }
            }

            AdvanceDeviceRegistration();
            
            // Rescan for async-loaded meshes (Addressables, etc.)
            if (configEnableSceneScan.Value)
                sceneMeshScanner?.Update(Time.unscaledDeltaTime);

            terrainManager?.Update(Time.unscaledDeltaTime);

            // Visibility filtering for scanned instances is done in UpdateFromPersistent()
            // after the camera has been resolved by CaptureStaticMeshes
        }
        
        void LateUpdate()
        {
            // Frame data is captured in Application.onBeforeRender (CaptureBeforeRender), after
            // every LateUpdate: capturing here could run before the game's own LateUpdate (a
            // follow camera) and pair this frame's characters with last frame's camera.
        }

        private static bool beforeRenderHooked;
        private int lastCaptureUnityFrame = -1;

        // After all of the frame's LateUpdates and before it renders: the camera, characters and
        // effects are where this frame shows them.
        private void CaptureBeforeRender()
        {
            UpdateFromPersistent();
        }
        
        void OnApplicationQuit()
        {
            QuitCleanup();
        }

        // Unity's main thread, before it destroys its window. OnDestroy is too late or never
        // comes (the plugin's GameObject may already be gone, with RemixPersistentBehaviour in
        // its place), and the Remix window must be gone before Unity's window goes.
        public void QuitCleanup()
        {
            if (!isQuitting)
                LogSource.LogInfo("Application quitting...");
            RemixWindowManager.UpdateCursorVisibility(false);
            isQuitting = true;
            CleanupRemix();
        }
        
        public void UpdateFromPersistent()
        {
            int unityFrame = Time.frameCount;
            if (lastCaptureUnityFrame == unityFrame)
                return; // once per Unity frame
            if (!remixInitialized)
                return;

            AdvanceDeviceRegistration();
            if (!deviceRegistered)
                return;
            lastCaptureUnityFrame = unityFrame;

            double engineMs = engineFrameSw.IsRunning ? engineFrameSw.Elapsed.TotalMilliseconds : (Time.unscaledDeltaTime * 1000.0);
            mainTotalSw.Restart();

            double lightsMs = 0;
            double staticMs = 0;
            double skinnedMs = 0;
            double dynamicMs = 0;
            double scannerMs = 0;
            double overlayMs = 0;
            double hudMs = 0;
            
            frameCount++;
            
            if (configUseGameGeometry.Value && frameCapture != null && renderThread != null)
            {
                var nextState = new RemixFrameCapture.FrameState();
                nextState.frameCount = frameCount;
                
                // Refresh light cache every frame to capture transient lights (explosions, muzzle flashes)
                if (configEnableLights.Value && lightConverter != null)
                {
                    mainPhaseSw.Restart();
                    lightConverter.RefreshLightCache();
                    lightsMs = mainPhaseSw.Elapsed.TotalMilliseconds;
                }
                
                // Refresh camera snapshot for the UI
                if (frameCount % configRendererCacheDuration.Value == 0 && cameraHandler != null)
                {
                    cameraHandler.RefreshCameraSnapshots();
                }
                
                // Capture static meshes and camera
                mainPhaseSw.Restart();
                if (frameCount % 30 == 1)
                    frameCapture.SetGameLayerMask(GameCameraMasks.DrawnLayers());
                try
                {
                    frameCapture.CaptureStaticMeshes(nextState, frameCount);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"CaptureStaticMeshes exception: {ex}");
                }
                staticMs = mainPhaseSw.Elapsed.TotalMilliseconds;
                
                // Capture skinned meshes
                mainPhaseSw.Restart();
                try
                {
                    frameCapture.CaptureSkinnedMeshes(nextState, frameCount);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"CaptureSkinnedMeshes exception: {ex}");
                }
                skinnedMs = mainPhaseSw.Elapsed.TotalMilliseconds;

                // Capture particle systems and trail renderers
                mainPhaseSw.Restart();
                long particlesStart = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    frameCapture.CaptureParticleSystems(nextState, frameCount);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"CaptureParticleSystems exception: {ex}");
                }

                long partStart = particlesStart;
                RemixProfiler.NotePart("particles", ref partStart);
                long trailsStart = System.Diagnostics.Stopwatch.GetTimestamp();
                try
                {
                    frameCapture.CaptureTrailRenderers(nextState, frameCount);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"CaptureTrailRenderers exception: {ex}");
                }
                RemixProfiler.NotePart("trails", ref partStart);
                try
                {
                    frameCapture.CaptureLineRenderers(nextState, frameCount);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"CaptureLineRenderers exception: {ex}");
                }
                RemixProfiler.NotePart("lines", ref partStart);
                try
                {
                    frameCapture.CaptureSpriteRenderers(nextState, frameCount);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"CaptureSpriteRenderers exception: {ex}");
                }
                RemixProfiler.NotePart("sprites", ref partStart);
                RemixProfiler.AddDetail(RemixProfiler.Detail.Trails, RemixProfiler.ElapsedMs(trailsStart));
                Games.GameProfiles.CaptureFrame(materialManager, nextState, frameCount);
                RemixProfiler.NotePart("game profile", ref partStart);
                try
                {
                    LightShafts.Capture(nextState);
                }
                catch (Exception ex)
                {
                    LogSource.LogError($"LightShafts.Capture exception: {ex}");
                }
                RemixProfiler.NotePart("light shafts", ref partStart);
                ShaderPassThrough.Capture(cameraHandler?.CurrentCamera ?? Camera.main, frameCount);
                RemixProfiler.NotePart("pass-through", ref partStart);
                dynamicMs += mainPhaseSw.Elapsed.TotalMilliseconds;
                
                // Update scene scan visibility with the camera position resolved by CaptureStaticMeshes
                mainPhaseSw.Restart();
                if (sceneMeshScanner != null)
                {
                    try
                    {
                        Vector3 camPos = nextState.camera.valid ? nextState.camera.position : Vector3.zero;
                        sceneMeshScanner.UpdateVisibility(
                            camPos,
                            configUseDistanceCulling.Value,
                            configMaxRenderDistance.Value,
                            configUseVisibilityCulling.Value
                        );
                    }
                    catch (Exception ex)
                    {
                        LogSource.LogError($"sceneMeshScanner UpdateVisibility exception: {ex}");
                    }
                }

                if (terrainManager != null)
                {
                    try
                    {
                        Vector3 camPos = nextState.camera.valid ? nextState.camera.position : Vector3.zero;
                        terrainManager.UpdateVisibility(
                            camPos,
                            configUseDistanceCulling.Value,
                            configMaxRenderDistance.Value
                        );
                    }
                    catch (Exception ex)
                    {
                        LogSource.LogError($"terrainManager UpdateVisibility exception: {ex}");
                    }
                }
                scannerMs = mainPhaseSw.Elapsed.TotalMilliseconds;

                // Send to render thread (mesh creation moved to render thread to avoid deadlocks)
                renderThread.UpdateFrameState(nextState);

                // Update water & underwater camera medium detection on the main thread
                mainPhaseSw.Restart();
                if (waterManager != null)
                {
                    try
                    {
                        Camera cam = cameraHandler != null ? cameraHandler.GetPreferredCamera() : Camera.main;
                        Vector3 camPos = cam != null ? cam.transform.position : (nextState.camera.valid ? nextState.camera.position : Vector3.zero);
                        waterManager.UpdateMainThread(cam, camPos);
                    }
                    catch (Exception ex)
                    {
                        LogSource.LogError($"waterManager UpdateMainThread exception: {ex}");
                    }
                }
                dynamicMs += mainPhaseSw.Elapsed.TotalMilliseconds;
                RemixProfiler.AddDetail(RemixProfiler.Detail.DynamicOther, mainPhaseSw.Elapsed.TotalMilliseconds);
                RemixProfiler.NotePart("water", mainPhaseSw.Elapsed.TotalMilliseconds);
            }

            mainPhaseSw.Restart();
            fogManager?.Update();
            dynamicMs += mainPhaseSw.Elapsed.TotalMilliseconds;
            RemixProfiler.AddDetail(RemixProfiler.Detail.DynamicOther, mainPhaseSw.Elapsed.TotalMilliseconds);
            RemixProfiler.NotePart("fog", mainPhaseSw.Elapsed.TotalMilliseconds);

            // Update SingleWindow framebuffer presenter & UI overlay
            mainPhaseSw.Restart();
            framebufferPresenter?.Update(frameCount);
            overlayMs = mainPhaseSw.Elapsed.TotalMilliseconds;

            // Update debug HUD snapshot after all frame data is captured
            mainPhaseSw.Restart();
            debugHUD?.UpdateSnapshot();
            if (lookAt == null) lookAt = new LookAtDiagnostics(LogSource);
            lookAt.Update(cameraHandler != null ? cameraHandler.GetPreferredCamera() : Camera.main, frameCapture, sceneMeshScanner, materialManager, frameCount);
            hudMs = mainPhaseSw.Elapsed.TotalMilliseconds;

            double totalMs = mainTotalSw.Elapsed.TotalMilliseconds;
            RemixProfiler.RecordMainThread(totalMs, engineMs, lightsMs, staticMs, scannerMs, skinnedMs, dynamicMs, overlayMs, hudMs);
            engineFrameSw.Restart();
        }

        void Start()
        {
            StartCoroutine(EndOfFrameLoop());
            LogSource.LogInfo("UnityRemixPlugin Start: EndOfFrameLoop started");
        }

        private System.Collections.IEnumerator EndOfFrameLoop()
        {
            var wait = new WaitForEndOfFrame();
            while (true)
            {
                yield return wait;
                OnEndOfFrame();
            }
        }

        private int lastEndOfFrameNumber = -1;

        public void OnEndOfFrame()
        {
            // A frame that rendered nothing has no onBeforeRender: capture it now.
            if (lastCaptureUnityFrame != Time.frameCount)
                UpdateFromPersistent();
            if (lastEndOfFrameNumber == frameCount) return;
            lastEndOfFrameNumber = frameCount;
            eofSw.Restart();
            framebufferPresenter?.OnEndOfFrame();
            RemixProfiler.RecordEndOfFrame(eofSw.Elapsed.TotalMilliseconds);
        }
        
        void OnDestroy()
        {
            if (!isQuitting)
            {
                LogSource.LogWarning("OnDestroy called but app not quitting - recreating plugin...");
                
                var newGo = new GameObject("UnityRemix_Persistent");
                GameObject.DontDestroyOnLoad(newGo);
                newGo.hideFlags = HideFlags.HideAndDontSave;
                var newBehaviour = newGo.AddComponent<RemixPersistentBehaviour>();
                newBehaviour.Initialize(this);
                
                return;
            }
            
            LogSource.LogInfo("OnDestroy called during quit - cleaning up...");
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneUnloaded -= OnSceneUnloaded;
            CleanupRemix();
        }
        
        public static void SetQuitting()
        {
            isQuitting = true;
        }
        
        private void CleanupRemix()
        {
            if (!remixInitialized) return;
            
            LogSource.LogInfo("Cleaning up Remix...");
            
            // Unregister ImGui callback
            RemixImGui.UnregisterDrawCallback();
            RemixImGui.UnregisterOverlayCallback();
            
            // Stop render thread
            if (renderThread != null && !renderThread.Stop())
            {
                LogSource.LogWarning("Render thread is still stopping; keeping the runtime loaded until process exit.");
                return;
            }
            
            // Cleanup all components
            framebufferPresenter?.Cleanup();
            materialManager?.Cleanup();
            meshConverter?.Cleanup();
            skyboxManager?.Cleanup();
            fogManager?.Cleanup();
            frameCapture?.Cleanup();
            lightConverter?.ClearCache();
            windowManager?.DestroyRemixWindow();
            
            // Shutdown Remix API
            RemixAPI.ShutdownAndUnloadRemixDll(ref remixInterface, remixDll);
            remixDll = IntPtr.Zero;
            remixInitialized = false;
            
            LogSource.LogInfo("Remix cleanup complete");
        }

        #region Config Accessors (for ImGui settings UI)

        public bool GetConfigBool(string key)
        {
            switch (key)
            {
                case "EnableGameGeometry": return configUseGameGeometry.Value;
                case "EnableDistanceCulling": return configUseDistanceCulling.Value;
                case "EnableSkybox": return configEnableSkybox.Value;
                case "UseVisibilityCulling": return configUseVisibilityCulling.Value;
                case "DetectScrollingTextures": return configDetectScrollingTextures.Value;
                case "EnableLights": return configEnableLights.Value;
                case "CaptureStaticMeshes": return configCaptureStaticMeshes.Value;
                case "CaptureSkinnedMeshes": return configCaptureSkinnedMeshes.Value;
                case "CaptureParticles": return configCaptureParticles.Value;
                case "EnableParticleDistanceCulling": return configEnableParticleDistanceCulling.Value;
                case "RasterParticles": return configRasterParticles.Value;
                case "LitParticles": return configLitParticles.Value;
                case "ParticleLights": return RemixFrameCapture.ParticleLights.Value;
                case "ParticleLightPerParticle": return RemixFrameCapture.ParticleLightPerParticle.Value;
                case "HardwareSkinning": return configHardwareSkinning.Value;
                case "CaptureTextures": return configCaptureTextures.Value;
                case "CaptureMaterials": return configCaptureMaterials.Value;
                case "EnableSceneScan": return configEnableSceneScan.Value;
                case "ActiveRenderersOnly": return configSceneScanActiveOnly.Value;
                case "PersistDisabledRenderers": return configPersistDisabledRenderers.Value;
                case "SingleWindow": return configSingleWindow.Value;
                case "DisableInEngineRendering": return configDisableInEngineRendering.Value;
                case "AutoDetectUI": return configAutoDetectUI.Value;
                case "SingleWindowUIOverlay": return configSingleWindowUIOverlay.Value;
                case "PreventSlowMotion": return configPreventSlowMotion.Value;
                case "HideUIOnRemixMenu": return configHideUIOnRemixMenu.Value;
                case "UIOverlayClearBlack": return configUIOverlayClearBlack.Value;
                default: return false;
            }
        }

        public float GetConfigFloat(string key)
        {
            switch (key)
            {
                case "MaxRenderDistance": return configMaxRenderDistance.Value;
                case "ParticleMaxDistance": return configParticleMaxDistance.Value;
                case "IntensityMultiplier": return configLightIntensityMultiplier.Value;
                case "DistantIntensityMultiplier": return configDistantLightIntensityMultiplier.Value;
                case "ParticleLightIntensity": return RemixFrameCapture.ParticleLightIntensity.Value;
                default: return 0f;
            }
        }

        public string GetConfigString(string key)
        {
            switch (key)
            {
                case "CameraName": return configCameraName.Value;
                case "DisabledLayers": return configDisabledLayers.Value;
                case "UICameraNames": return configUICameraNames.Value;
                default: return "";
            }
        }

        public void SetConfig(string key, string value)
        {
            switch (key)
            {
                case "CameraName": configCameraName.Value = value; break;
                case "DisabledLayers": configDisabledLayers.Value = value; break;
                case "UICameraNames": configUICameraNames.Value = value; break;
            }
        }

        public int GetConfigInt(string key)
        {
            switch (key)
            {
                case "TargetFPS": return configTargetFPS.Value;
                case "EngineFPSLimit": return configEngineFPSLimit.Value;
                case "StaticMeshFrameSkip": return configStaticMeshFrameSkip.Value;
                case "MaxParticleLights": return RemixFrameCapture.MaxParticleLightCount.Value;
                case "SkyboxFiltering": return configSkyboxFiltering != null ? (int)configSkyboxFiltering.Value : 0;
                default: return 0;
            }
        }

        public void SetConfig(string key, bool value)
        {
            switch (key)
            {
                case "EnableGameGeometry": configUseGameGeometry.Value = value; break;
                case "EnableDistanceCulling": configUseDistanceCulling.Value = value; break;
                case "EnableSkybox": configEnableSkybox.Value = value; break;
                case "UseVisibilityCulling": configUseVisibilityCulling.Value = value; break;
                case "DetectScrollingTextures":
                    configDetectScrollingTextures.Value = value;
                    RemixScrollingTextureDetector.Enabled = value;
                    frameCapture?.RequestInvalidateCaches();
                    break;
                case "EnableLights": configEnableLights.Value = value; break;
                case "CaptureStaticMeshes": configCaptureStaticMeshes.Value = value; break;
                case "CaptureSkinnedMeshes": configCaptureSkinnedMeshes.Value = value; break;
                case "CaptureParticles": configCaptureParticles.Value = value; break;
                case "EnableParticleDistanceCulling": configEnableParticleDistanceCulling.Value = value; break;
                case "RasterParticles": configRasterParticles.Value = value; break;
                case "LitParticles": configLitParticles.Value = value; break;
                case "ParticleLights": RemixFrameCapture.ParticleLights.Value = value; break;
                case "ParticleLightPerParticle": RemixFrameCapture.ParticleLightPerParticle.Value = value; break;
                case "HardwareSkinning": configHardwareSkinning.Value = value; break;
                case "CaptureTextures": configCaptureTextures.Value = value; break;
                case "CaptureMaterials": configCaptureMaterials.Value = value; break;
                case "EnableSceneScan": configEnableSceneScan.Value = value; break;
                case "ActiveRenderersOnly":
                    configSceneScanActiveOnly.Value = value;
                    if (sceneMeshScanner != null) sceneMeshScanner.ScanActiveOnly = value;
                    break;
                case "PersistDisabledRenderers": configPersistDisabledRenderers.Value = value; break;
                case "SingleWindow": configSingleWindow.Value = value; break;
                case "DisableInEngineRendering": configDisableInEngineRendering.Value = value; break;
                case "AutoDetectUI": configAutoDetectUI.Value = value; break;
                case "SingleWindowUIOverlay": configSingleWindowUIOverlay.Value = value; break;
                case "PreventSlowMotion": configPreventSlowMotion.Value = value; break;
                case "HideUIOnRemixMenu": configHideUIOnRemixMenu.Value = value; break;
                case "UIOverlayClearBlack": configUIOverlayClearBlack.Value = value; break;
                case "EnableTerrain": configEnableTerrain.Value = value; break;
            }
        }

        public void SetConfig(string key, float value)
        {
            switch (key)
            {
                case "MaxRenderDistance": configMaxRenderDistance.Value = value; break;
                case "ParticleMaxDistance": configParticleMaxDistance.Value = value; break;
                case "IntensityMultiplier": configLightIntensityMultiplier.Value = value; break;
                case "DistantIntensityMultiplier": configDistantLightIntensityMultiplier.Value = value; break;
                case "ParticleLightIntensity": RemixFrameCapture.ParticleLightIntensity.Value = value; break;
            }
        }

        public void SetConfig(string key, int value)
        {
            switch (key)
            {
                case "TargetFPS": configTargetFPS.Value = value; break;
                case "EngineFPSLimit": configEngineFPSLimit.Value = value; break;
                case "StaticMeshFrameSkip": configStaticMeshFrameSkip.Value = value; break;
                case "MaxParticleLights": RemixFrameCapture.MaxParticleLightCount.Value = value; break;
                case "SkyboxFiltering":
                    if (configSkyboxFiltering != null)
                    {
                        configSkyboxFiltering.Value = (SkyboxFiltering)value;
                        skyboxManager?.ForceRecapture();
                    }
                    break;
                case "TerrainChunkSize": configTerrainChunkSize.Value = value; break;
                case "TerrainBakeResolution": configTerrainBakeResolution.Value = value; break;
            }
        }

        public void SaveConfig() => Config.Save();

        /// <summary>
        /// Called when Auto PBR or Auto Normal Map settings are changed in the UI.
        /// Immediately updates all captured materials, clears mesh caches, and invalidates frame renderers
        /// so changes reflect on screen live without scene reload or restart.
        /// </summary>
        // Set by OnAutoPbrSettingChanged, applied on Unity's main thread (ApplyAutoPbrSettingChange).
        private int autoPbrChangeRequested;

        /// <summary>
        /// AutoPBR or auto normal settings changed. The settings UI draws on the render thread
        /// (inside Present), but applying the change uses Unity (texture reads, a scene rescan),
        /// so it runs on the main thread's next Update.
        /// </summary>
        public void OnAutoPbrSettingChanged()
        {
            System.Threading.Interlocked.Exchange(ref autoPbrChangeRequested, 1);
        }

        private void ApplyAutoPbrSettingChange()
        {
            bool requested = System.Threading.Interlocked.Exchange(ref autoPbrChangeRequested, 0) != 0;
            if (!requested && (materialManager == null || !materialManager.AutoPbrSettingsChanged()))
                return;
            // Materials are replaced in place (UpdateAllAutoPbrMaterials); meshes keep their handles.
            materialManager?.UpdateAllAutoPbrMaterials();
        }

        public RemixCameraHandler CameraHandler => cameraHandler;

        public RemixFrameCapture FrameCapture => frameCapture;

        public SceneMeshScanner SceneMeshScanner => sceneMeshScanner;

        public RemixTerrainManager TerrainManager => terrainManager;

        public RemixMeshConverter MeshConverter => meshConverter;

        public RemixMaterialManager MaterialManager => materialManager;

        public RemixLightConverter LightConverter => lightConverter;

        public RemixFramebufferPresenter FramebufferPresenter => framebufferPresenter;

        public RemixSkyboxManager SkyboxManager => skyboxManager;
 
        public RemixFogManager FogManager => fogManager;

        public RemixWaterManager WaterManager => waterManager;

        #endregion
    }
}

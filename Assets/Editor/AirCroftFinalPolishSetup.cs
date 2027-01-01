using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace AirCroft.Editor
{
    /// <summary>
    /// Phase 16E — Final Color Grading Calibration (SplitToning + Thin1 FilmGrain anti-banding +
    /// ChromaticAberration baseline), Camera Blue-Noise Dithering, Baked Sky IBL Rollout across all
    /// 3 Victoria Bay Arenas (SampleScene, SampleScene_Day, SampleScene_Sunset), and Playable Jet
    /// Prefab Socket Baking + AlwaysIncludedShaders verification.
    /// </summary>
    [InitializeOnLoad]
    public static class AirCroftFinalPolishSetup
    {
        private const string NightProfilePath  = "Assets/Settings/SampleSceneProfile.asset";
        private const string DayProfilePath    = "Assets/Settings/SampleSceneProfile_Day.asset";
        private const string SunsetProfilePath = "Assets/Settings/SampleSceneProfile_Sunset.asset";

        private static readonly string[] AllScenes =
        {
            "Assets/Scenes/PbrShowcase.unity",
            "Assets/Scenes/AssetShowcase.unity",
            "Assets/Scenes/SampleScene.unity",
            "Assets/Scenes/SampleScene_Day.unity",
            "Assets/Scenes/SampleScene_Sunset.unity"
        };

        static AirCroftFinalPolishSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;

                // Auto-run once if Night VolumeProfile does not yet have Phase 16E SplitToning or balanced Bloom calibrated
                VolumeProfile nightProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(NightProfilePath);
                if (nightProfile != null)
                {
                    if (!nightProfile.Has<SplitToning>())
                    {
                        RunPhase16EFinalPolishAndRollout(logSummary: true);
                    }
                    else if (nightProfile.TryGet(out Bloom b) && b.intensity.value > 1.0f)
                    {
                        ApplyBalancedEmissionPass(logSummary: true);
                    }
                }
            };
        }

        [MenuItem("AirCroft/Lighting/Phase 16E: Final Color Grading & Rollout To Victoria Bay Arenas")]
        public static void RunPhase16EFinalPolishAndRolloutMenu()
        {
            RunPhase16EFinalPolishAndRollout(logSummary: true);
        }

        [MenuItem("AirCroft/Lighting/Phase 16E.2: Dial Back Emissions & Bloom By A Notch")]
        public static void ApplyBalancedEmissionPassMenu()
        {
            ApplyBalancedEmissionPass(logSummary: true);
        }

        public static void ApplyBalancedEmissionPass(bool logSummary = true)
        {
            CalibrateProfile(NightProfilePath,  theme: 2);
            CalibrateProfile(DayProfilePath,    theme: 0);
            CalibrateProfile(SunsetProfilePath, theme: 1);

            int trims = AirCroftPbrTextureGenerator.UpgradeArchitecturalNeonTrims();
            int jetMats = DialBackJetAndOrdnanceEmissions();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
                Debug.Log($"[AirCroftFinalPolishSetup] Balanced emission pass complete: dialed back Bloom across 3 VolumeProfiles, {trims} NeonTrim mats, and {jetMats} jet/ordnance emissive mats.");
        }

        private static int DialBackJetAndOrdnanceEmissions()
        {
            (string matName, Color emission)[] targets =
            {
                ("Mat_CyberJet_NeonGold",          new Color(1.0f, 0.86f, 0.10f) * 2.2f),
                ("Mat_CyberJet_Afterburner",       new Color(1.0f, 0.35f, 0.08f) * 2.8f),
                ("Mat_CyberJet2_NeonTeal",         new Color(0.15f, 0.96f, 1.0f) * 2.4f),
                ("Mat_CyberJet2_NeonMagenta",      new Color(1.0f, 0.18f, 0.62f) * 2.7f),
                ("Mat_StealthWing_NeonBlue",       new Color(0.32f, 0.68f, 1.0f) * 2.6f),
                ("Mat_StealthWing_Exhaust",        new Color(0.25f, 0.85f, 1.0f) * 2.8f),
                ("Mat_Ordnance_EmissiveCrimson",   new Color(1.0f, 0.18f, 0.34f) * 2.6f),
                ("Mat_Ordnance_EmissiveCyan",      new Color(0.28f, 0.96f, 1.0f) * 2.5f),
                ("Mat_Ordnance_EmissiveAmber",     new Color(1.0f, 0.45f, 0.08f) * 2.6f),
                ("Mat_Ordnance_EmissiveMagenta",   new Color(0.96f, 0.20f, 1.0f) * 2.7f),
                ("Mat_Ordnance_EmissiveEmerald",   new Color(0.24f, 0.98f, 0.50f) * 2.5f)
            };

            int updated = 0;
            for (int i = 0; i < targets.Length; i++)
            {
                string path = $"Assets/Materials/CyberAssets/{targets[i].matName}.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || !mat.HasProperty("_EmissionColor")) continue;
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", targets[i].emission);
                EditorUtility.SetDirty(mat);
                updated++;
            }
            return updated;
        }

        public static void RunPhase16EFinalPolishAndRollout(bool logSummary = true)
        {
            // 1. Calibrate SplitToning, FilmGrain (Thin1), ChromaticAberration & Bloom on all 3 VolumeProfiles
            CalibrateProfile(NightProfilePath,  theme: 2);
            CalibrateProfile(DayProfilePath,    theme: 0);
            CalibrateProfile(SunsetProfilePath, theme: 1);

            // 2. Re-apply realistic concrete/puddle parameters cleanly to LandDecks & ShowcaseFloor
            AirCroftPbrTextureGenerator.RunPhase16B3GroundDeckUpgrade(logSummary: false);

            // 3. Roll out baked GGX HDR Volumetric-Cloud Sky IBL cubemaps to all 3 Victoria Bay Arenas
            AirCroftReflectionProbeSetup.ApplySkyCubemapsToVictoriaBayMenu();

            // 4. Enable 0ms URP blue-noise anti-banding dithering on Main Camera across all 5 scenes
            int camsUpdated = EnableCameraDitheringAcrossScenes();

            // 5. Bake Phase 16C wingtip vortex sockets onto all 3 playable jet prefabs
            AirCroftJetVariantsSetup.BuildAllPlayableJets(logSummary: false);

            // 6. Verify all new shaders (NeonTrim, WingVortex, HeatHaze, StylizedPBR) & Resources/VFX materials are build-safe
            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: false);
            BuildVfxShaderEnsurer.EnsureEnvironmentMeshesReadable(logSummary: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
            {
                Debug.Log($"[AirCroftFinalPolishSetup] Phase 16E complete: Calibrated 3 VolumeProfiles (SplitToning + FilmGrain + ChromaticAberration), rolled out Sky IBL to Victoria Bay (Night/Day/Sunset), enabled camera dithering on {camsUpdated} scenes, baked 3 jet prefabs, and verified build shaders.");
            }
        }

        private static void CalibrateProfile(string path, int theme)
        {
            // theme: 0 = Day, 1 = Sunset, 2 = Night
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            if (profile == null)
            {
                Debug.LogWarning($"[AirCroftFinalPolishSetup] Missing VolumeProfile: {path}");
                return;
            }

            profile.components.RemoveAll(c => c == null);

            // ACES Filmic Tonemapping
            Tonemapping tm = GetOrAdd<Tonemapping>(profile);
            tm.active = true;
            tm.mode.overrideState = true;
            tm.mode.value = TonemappingMode.ACES;

            // Final Bloom Calibration (selective crisp glow on NeonTrim / Mach Diamonds / Sun without glare wash)
            Bloom bloom = GetOrAdd<Bloom>(profile);
            bloom.active = true;
            bloom.threshold.overrideState = true;
            bloom.threshold.value = theme == 0 ? 1.12f : (theme == 1 ? 0.98f : 0.96f);
            bloom.intensity.overrideState = true;
            bloom.intensity.value = theme == 0 ? 0.30f : (theme == 1 ? 0.62f : 0.85f);
            bloom.scatter.overrideState = true;
            bloom.scatter.value = theme == 0 ? 0.58f : (theme == 1 ? 0.66f : 0.68f);
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = true;

            // Cohesive Color Adjustments
            ColorAdjustments ca = GetOrAdd<ColorAdjustments>(profile);
            ca.active = true;
            ca.postExposure.overrideState = true;
            ca.postExposure.value = theme == 0 ? 0.02f : (theme == 1 ? 0.06f : 0.12f);
            ca.contrast.overrideState = true;
            ca.contrast.value = theme == 0 ? 9f : (theme == 1 ? 12f : 11f);
            ca.saturation.overrideState = true;
            ca.saturation.value = theme == 0 ? 8f : (theme == 1 ? 13f : 12f);

            // Split Toning (cinematic shadow vs highlight temperature separation)
            SplitToning st = GetOrAdd<SplitToning>(profile);
            st.active = true;
            st.shadows.overrideState = true;
            st.highlights.overrideState = true;
            st.balance.overrideState = true;
            if (theme == 0)
            {
                // Coastal Noon Day: crisp cool coastal shadows + warm sunlit ivory highlights
                st.shadows.value    = new Color(0.52f, 0.64f, 0.78f, 1f);
                st.highlights.value = new Color(1.00f, 0.96f, 0.89f, 1f);
                st.balance.value    = 10f;
            }
            else if (theme == 1)
            {
                // Golden Hour Sunset: deep twilight violet shadows + molten apricot highlights
                st.shadows.value    = new Color(0.49f, 0.42f, 0.66f, 1f);
                st.highlights.value = new Color(1.00f, 0.82f, 0.62f, 1f);
                st.balance.value    = 8f;
            }
            else
            {
                // Neon Night: deep cyber-indigo shadows + crisp rose-ice highlights
                st.shadows.value    = new Color(0.42f, 0.48f, 0.66f, 1f);
                st.highlights.value = new Color(1.00f, 0.86f, 0.91f, 1f);
                st.balance.value    = -12f;
            }

            // Subtle Thin1 Film Grain (eliminates 8-bit gradient banding in volumetric clouds & night haze)
            FilmGrain fg = GetOrAdd<FilmGrain>(profile);
            fg.active = true;
            fg.type.overrideState = true;
            fg.type.value = FilmGrainLookup.Thin1;
            fg.intensity.overrideState = true;
            fg.intensity.value = theme == 0 ? 0.06f : (theme == 1 ? 0.08f : 0.10f);
            fg.response.overrideState = true;
            fg.response.value = 0.82f;

            // Chromatic Aberration (clean 0.0 resting baseline; AirCroftGraphicsQuality drives combat impulses on runtime profile!)
            ChromaticAberration chr = GetOrAdd<ChromaticAberration>(profile);
            chr.active = true;
            chr.intensity.overrideState = true;
            chr.intensity.value = 0.0f;

            // Subtle Vignette
            Vignette vig = GetOrAdd<Vignette>(profile);
            vig.active = true;
            vig.intensity.overrideState = true;
            vig.intensity.value = theme == 0 ? 0.11f : (theme == 1 ? 0.16f : 0.20f);
            vig.smoothness.overrideState = true;
            vig.smoothness.value = 0.36f;

            EditorUtility.SetDirty(profile);
        }

        private static int EnableCameraDitheringAcrossScenes()
        {
            Scene prevScene = EditorSceneManager.GetActiveScene();
            string prevPath = prevScene.path;
            int updated = 0;

            try
            {
                for (int i = 0; i < AllScenes.Length; i++)
                {
                    string scenePath = AllScenes[i];
                    if (!File.Exists(scenePath))
                        continue;

                    Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
                    Camera[] cams = Object.FindObjectsByType<Camera>(FindObjectsSortMode.None);
                    bool changed = false;
                    for (int c = 0; c < cams.Length; c++)
                    {
                        if (cams[c] == null) continue;
                        if (cams[c].TryGetComponent(out UniversalAdditionalCameraData camData))
                        {
                            if (!camData.dithering)
                            {
                                camData.dithering = true;
                                EditorUtility.SetDirty(camData);
                                changed = true;
                            }
                        }
                    }

                    if (changed)
                    {
                        EditorSceneManager.MarkSceneDirty(scene);
                        EditorSceneManager.SaveScene(scene, scenePath);
                        updated++;
                    }
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevPath) && File.Exists(prevPath))
                    EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);
            }

            return updated;
        }

        private static T GetOrAdd<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing) && existing != null)
                return existing;
            T comp = profile.Add<T>(true);
            comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(comp, profile);
            return comp;
        }
    }
}

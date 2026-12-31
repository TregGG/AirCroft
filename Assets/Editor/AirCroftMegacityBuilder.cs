using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using AirCroft.Combat;
using FishNet.Component.Spawning;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace AirCroft.Editor
{
    /// <summary>
    /// Phase 6B.4 — Builds "Victoria Bay — Natural Cyberpunk Metropolis" 1-to-1 directly from
    /// Assets/Settings/CityLayout.json using all 14 sculpted Blender building models,
    /// CyberBridge_SuspensionSpan, CyberHighway_Segment, CyberSkybridge_Truss, concave-safe
    /// 3D extruded landmass islands, reflective CyberWater bay, 3D asphalt avenue ribbons,
    /// 12 open-air bay SpawnPoints, and calibrated URP ACES + Bloom.
    /// Preserves NetworkManager, MatchFeed, and AirCroftUI completely intact.
    /// </summary>
    public static class AirCroftMegacityBuilder
    {
        private const string SampleScenePath    = "Assets/Scenes/SampleScene.unity";
        private const string CityLayoutJsonPath = "Assets/Settings/CityLayout.json";
        private const string ArenaMaterialsDir  = "Assets/Materials/CyberArena";
        private const string GeneratedMeshDir   = "Assets/Models/CityGenerated";
        private const string VolumeProfilePath  = "Assets/Settings/SampleSceneProfile.asset";
        private const string PcRpAssetPath      = "Assets/Settings/PC_RPAsset.asset";
        private const string ArenaMarkerName    = "VictoriaBay_v1";

        private const float LandDeckHeight = 6.0f;
        private const float SeawallBottomY = -8.0f;

        // Infrastructure FBXs
        private const string FbxBridge     = "Assets/Models/Buildings/CyberSkybridge_Truss.fbx";
        private const string FbxHighway    = "Assets/Models/Buildings/CyberHighway_Segment.fbx";
        private const string FbxSuspension = "Assets/Models/Buildings/CyberBridge_SuspensionSpan.fbx";

        [InitializeOnLoadMethod]
        private static void AutoBuildOnceIfNotPresent()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                if (Shader.Find("AirCroft/CyberWater") == null || Shader.Find("AirCroft/CyberLandDeck") == null)
                    return;
                if (!File.Exists(CityLayoutJsonPath) || !File.Exists(SampleScenePath))
                    return;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(FbxSuspension) == null)
                    return;
                if (File.ReadAllText(SampleScenePath).Contains(ArenaMarkerName))
                    return;

                Scene active = EditorSceneManager.GetActiveScene();
                if (active.isDirty && active.path != SampleScenePath)
                    return;

                BuildVictoriaBayFromJsonInternal(promptSaveIfDirty: false);
            };
        }

        [MenuItem("AirCroft/Arena/Build City From CityLayout.json (Victoria Bay)")]
        public static void BuildCyberpunkMegacityArena()
        {
            BuildVictoriaBayFromJsonInternal(promptSaveIfDirty: true);
        }

        private static void BuildVictoriaBayFromJsonInternal(bool promptSaveIfDirty)
        {
            if (!File.Exists(CityLayoutJsonPath))
            {
                Debug.LogError($"[AirCroftMegacityBuilder] Missing {CityLayoutJsonPath}!");
                return;
            }

            CityLayoutData layout = ParseCityLayoutJson(File.ReadAllText(CityLayoutJsonPath));
            if (layout == null)
            {
                Debug.LogError("[AirCroftMegacityBuilder] Failed to parse CityLayout.json.");
                return;
            }

            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: false);
            Dictionary<string, Material> mats = CreateOrUpdateArenaMaterials();
            CalibrateUrpPostProcessingAndShadows();

            Scene previousScene = EditorSceneManager.GetActiveScene();
            string prevPath = previousScene.path;
            bool openedSample = false;

            if (prevPath != SampleScenePath)
            {
                if (promptSaveIfDirty)
                    EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
                EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
                openedSample = true;
            }

            try
            {
                ConfigureSceneLightingAndCamera(mats["SKYBOX"]);
                RebuildCityFromLayout(layout, mats);
                UpdateAirborneSpawnPoints(layout);

                Scene active = EditorSceneManager.GetActiveScene();
                EditorSceneManager.MarkSceneDirty(active);
                EditorSceneManager.SaveScene(active, SampleScenePath);
            }
            finally
            {
                if (openedSample && !string.IsNullOrEmpty(prevPath) && File.Exists(prevPath))
                    EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[AirCroftMegacityBuilder] Built '{layout.Name}' 1-to-1 from CityLayout.json: {layout.Landmasses.Count} landmasses, {layout.Roads.Count} roads/bridges, {layout.Buildings.Count} buildings.");
        }

        private static void EnsureFolder(string path)
        {
            string[] parts = path.Split('/');
            string cur = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = cur + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                    AssetDatabase.CreateFolder(cur, parts[i]);
                cur = next;
            }
        }

        private readonly struct DistrictPalette
        {
            public readonly Material Concrete;
            public readonly Material Steel;
            public readonly Material Glass;
            public readonly Material NeonPrimary;
            public readonly Material NeonSecondary;
            public readonly Material Holo;
            public readonly Material LandDeck;
            public readonly Material RoadRibbon;

            public DistrictPalette(
                Material concrete, Material steel, Material glass,
                Material neon1, Material neon2, Material holo,
                Material landDeck, Material roadRibbon)
            {
                Concrete = concrete;
                Steel = steel;
                Glass = glass;
                NeonPrimary = neon1;
                NeonSecondary = neon2;
                Holo = holo;
                LandDeck = landDeck;
                RoadRibbon = roadRibbon;
            }
        }

        private static Dictionary<string, Material> CreateOrUpdateArenaMaterials()
        {
            EnsureFolder(ArenaMaterialsDir);
            EnsureFolder(GeneratedMeshDir);
            Dictionary<string, Material> m = new Dictionary<string, Material>();

            // 1. Skybox, Reflective CyberWater Bay & Subtle Harbor Mist
            m["SKYBOX"] = GetOrCreateShaderMat("Mat_CyberSkybox", "AirCroft/CyberSkybox");
            m["WATER"]  = GetOrCreateShaderMat("Mat_CyberWater",  "AirCroft/CyberWater");
            m["GROUND"] = GetOrCreateShaderMat("Mat_CyberGround", "AirCroft/CyberGround");

            Material mistLow = GetOrCreateShaderMat("Mat_CityMist_Low", "AirCroft/CityMist");
            mistLow.SetColor("_MistColorA", new Color(0.45f, 0.08f, 0.30f, 1f));
            mistLow.SetColor("_MistColorB", new Color(0.06f, 0.32f, 0.46f, 1f));
            mistLow.SetFloat("_Opacity", 0.14f);
            mistLow.SetFloat("_NoiseScale", 0.0014f);
            EditorUtility.SetDirty(mistLow);
            m["MIST_LOW"] = mistLow;

            // 2. Architectural Concrete & Titanium Exo-Frame Materials (rich Night City district colors)
            m["CONCRETE_COOL"]   = GetOrCreateUrpLit("Mat_Arch_ConcreteCool",   new Color(0.28f, 0.34f, 0.46f), 0.24f, 0.46f);
            m["CONCRETE_WARM"]   = GetOrCreateUrpLit("Mat_Arch_ConcreteWarm",   new Color(0.39f, 0.22f, 0.29f), 0.22f, 0.44f);
            m["CONCRETE_SAND"]   = GetOrCreateUrpLit("Mat_Arch_ConcreteDark",   new Color(0.40f, 0.38f, 0.35f), 0.18f, 0.40f);
            m["CONCRETE_INDIGO"] = GetOrCreateUrpLit("Mat_Arch_ConcreteIndigo", new Color(0.29f, 0.25f, 0.44f), 0.24f, 0.46f);
            m["STEEL_DARK"]      = GetOrCreateUrpLit("Mat_Arena_DarkSteel",     new Color(0.42f, 0.46f, 0.56f), 0.72f, 0.58f);
            m["STEEL_BRONZE"]    = GetOrCreateUrpLit("Mat_Arena_BronzeSteel",   new Color(0.44f, 0.36f, 0.38f), 0.70f, 0.56f);

            // 3. Reflective Curtain-Wall Glass Facade Materials
            m["GLASS_CYAN"]    = ConfigureGlassFacadeMat("Mat_Building_Cyan",    new Color(0.09f, 0.18f, 0.32f), new Color(0.20f, 0.25f, 0.34f), new Color(0.28f, 0.98f, 1.25f), 0.42f);
            m["GLASS_CRIMSON"] = ConfigureGlassFacadeMat("Mat_Building_Crimson", new Color(0.17f, 0.10f, 0.24f), new Color(0.24f, 0.17f, 0.23f), new Color(1.18f, 0.32f, 0.62f), 0.38f);
            m["GLASS_GOLD"]    = ConfigureGlassFacadeMat("Mat_Building_Gold",    new Color(0.11f, 0.17f, 0.26f), new Color(0.24f, 0.23f, 0.22f), new Color(1.25f, 0.90f, 0.26f), 0.44f);
            m["GLASS_VIOLET"]  = ConfigureGlassFacadeMat("Mat_Building_Violet",  new Color(0.13f, 0.11f, 0.30f), new Color(0.21f, 0.19f, 0.32f), new Color(0.85f, 0.36f, 1.35f), 0.40f);

            // 4. Sculpted Island Land-Deck Materials (per district seawall accent!)
            m["LAND_CYAN"]    = ConfigureLandDeckMat("Mat_LandDeck_Cyan",    new Color(0.13f, 0.15f, 0.21f), new Color(0.18f, 1.95f, 2.45f));
            m["LAND_CRIMSON"] = ConfigureLandDeckMat("Mat_LandDeck_Crimson", new Color(0.16f, 0.12f, 0.18f), new Color(2.35f, 0.22f, 0.58f));
            m["LAND_GOLD"]    = ConfigureLandDeckMat("Mat_LandDeck_Gold",    new Color(0.16f, 0.15f, 0.16f), new Color(2.25f, 1.75f, 0.20f));
            m["LAND_VIOLET"]  = ConfigureLandDeckMat("Mat_LandDeck_Violet",  new Color(0.14f, 0.13f, 0.22f), new Color(1.65f, 0.32f, 2.55f));

            // 5. Extruded 3D Ground Road Ribbon Materials (per district neon median/curb accents!)
            m["ROAD_CYAN"]    = ConfigureRoadRibbonMat("Mat_RoadRibbon_Cyan",    new Color(0.20f, 2.2f, 2.8f), new Color(2.4f, 0.22f, 0.55f));
            m["ROAD_CRIMSON"] = ConfigureRoadRibbonMat("Mat_RoadRibbon_Crimson", new Color(2.5f, 0.22f, 0.55f), new Color(2.4f, 1.8f, 0.22f));
            m["ROAD_GOLD"]    = ConfigureRoadRibbonMat("Mat_RoadRibbon_Gold",    new Color(2.4f, 1.85f, 0.22f), new Color(0.20f, 2.2f, 2.8f));
            m["ROAD_VIOLET"]  = ConfigureRoadRibbonMat("Mat_RoadRibbon_Violet",  new Color(1.8f, 0.32f, 2.6f), new Color(0.20f, 2.2f, 2.8f));

            // 6. HDR Emissive 3D Neon Trim & District Accent Materials
            m["TRIM_CYAN"]    = GetOrCreateUrpLit("Mat_Arena_TrimCyan",    new Color(0.20f, 0.96f, 1.0f), 0.05f, 0.85f, new Color(0.18f, 0.96f, 1.0f) * 5.6f);
            m["TRIM_CRIMSON"] = GetOrCreateUrpLit("Mat_Arena_TrimCrimson", new Color(1.0f, 0.16f, 0.42f), 0.05f, 0.85f, new Color(1.0f, 0.16f, 0.44f) * 5.8f);
            m["TRIM_GOLD"]    = GetOrCreateUrpLit("Mat_Arena_TrimGold",    new Color(1.0f, 0.86f, 0.10f), 0.05f, 0.85f, new Color(1.0f, 0.84f, 0.12f) * 5.2f);
            m["TRIM_VIOLET"]  = GetOrCreateUrpLit("Mat_Arena_TrimViolet",  new Color(0.78f, 0.20f, 1.0f), 0.05f, 0.85f, new Color(0.80f, 0.22f, 1.0f) * 5.6f);

            // 7. Holographic Billboards & Sky-Beams
            m["HOLO_CYAN"]    = ConfigureHoloMat("Mat_HoloBillboard_Cyan",    new Color(0.18f, 2.9f, 3.4f), new Color(3.2f, 0.22f, 0.68f), 0.78f, 1.3f, beamMode: 0f);
            m["HOLO_CRIMSON"] = ConfigureHoloMat("Mat_HoloBillboard_Crimson", new Color(3.3f, 0.22f, 0.58f), new Color(3.2f, 2.4f, 0.18f), 0.78f, 3.7f, beamMode: 0f);
            m["HOLO_GOLD"]    = ConfigureHoloMat("Mat_HoloBillboard_Gold",    new Color(3.2f, 2.3f, 0.15f), new Color(0.22f, 2.8f, 3.2f), 0.76f, 6.1f, beamMode: 0f);
            m["HOLO_VIOLET"]  = ConfigureHoloMat("Mat_HoloBillboard_Violet",  new Color(2.2f, 0.30f, 3.4f), new Color(0.20f, 2.9f, 3.3f), 0.78f, 8.4f, beamMode: 0f);

            m["BEAM_CYAN"]    = ConfigureHoloMat("Mat_SkyBeam_Cyan",    new Color(0.18f, 1.85f, 2.35f), new Color(0.55f, 0.25f, 1.6f), 0.20f, 2.1f, beamMode: 1f);
            m["BEAM_MAGENTA"] = ConfigureHoloMat("Mat_SkyBeam_Magenta", new Color(2.25f, 0.18f, 0.85f), new Color(0.95f, 0.20f, 1.8f), 0.18f, 5.4f, beamMode: 1f);

            return m;
        }

        private static Material GetOrCreateShaderMat(string name, string shaderName)
        {
            string path = $"{ArenaMaterialsDir}/{name}.mat";
            Shader sh = Shader.Find(shaderName);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh != null ? sh : Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (sh != null && mat.shader != sh)
            {
                mat.shader = sh;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material ConfigureGlassFacadeMat(string name, Color glassTint, Color mullionCol, Color accentCol, float occupancy)
        {
            Material mat = GetOrCreateShaderMat(name, "AirCroft/CyberBuilding");
            mat.SetColor("_GlassTint", glassTint);
            mat.SetColor("_MullionColor", mullionCol);
            mat.SetColor("_AccentColor", accentCol);
            mat.SetFloat("_Occupancy", occupancy);
            mat.SetFloat("_FloorHeight", 4.6f);
            mat.SetFloat("_BayWidth", 3.2f);
            mat.SetFloat("_ReflectStrength", 1.35f);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material ConfigureLandDeckMat(string name, Color concreteCol, Color seawallNeon)
        {
            Material mat = GetOrCreateShaderMat(name, "AirCroft/CyberLandDeck");
            mat.SetColor("_ConcreteColor", concreteCol);
            mat.SetColor("_TileColor", concreteCol * 1.28f);
            mat.SetColor("_DistrictTint", seawallNeon);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material ConfigureRoadRibbonMat(string name, Color centerGlow, Color edgeGlow)
        {
            Material mat = GetOrCreateShaderMat(name, "AirCroft/CyberRoadRibbon");
            mat.SetColor("_CenterGlow", centerGlow);
            mat.SetColor("_EdgeGlow", edgeGlow);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material ConfigureHoloMat(string name, Color mainCol, Color secondaryCol, float opacity, float seed, float beamMode)
        {
            Material mat = GetOrCreateShaderMat(name, "AirCroft/HoloBillboard");
            mat.SetColor("_MainColor", mainCol);
            mat.SetColor("_SecondaryColor", secondaryCol);
            mat.SetFloat("_Opacity", opacity);
            mat.SetFloat("_PatternSeed", seed);
            mat.SetFloat("_BeamMode", beamMode);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateUrpLit(string name, Color baseCol, float metallic, float smoothness, Color? emission = null)
        {
            string path = $"{ArenaMaterialsDir}/{name}.mat";
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != null && mat.shader.name == "AirCroft/StylizedPBR")
            {
                // Preserve Stylized PBR upgrade from Phase 15B
                return mat;
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            mat.SetColor("_BaseColor", baseCol);
            mat.color = baseCol;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);
            if (emission.HasValue)
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emission.Value);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
        {
            if (profile.TryGet(out T existing) && existing != null)
                return existing;

            T comp = profile.Add<T>(true);
            comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
            AssetDatabase.AddObjectToAsset(comp, profile);
            return comp;
        }

        private static void CalibrateUrpPostProcessingAndShadows()
        {
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                profile.components.RemoveAll(c => c == null);

                Tonemapping tonemapping = GetOrAddVolumeComponent<Tonemapping>(profile);
                tonemapping.active = true;
                tonemapping.mode.overrideState = true;
                tonemapping.mode.value = TonemappingMode.ACES;

                Bloom bloom = GetOrAddVolumeComponent<Bloom>(profile);
                bloom.active = true;
                bloom.threshold.overrideState = true;
                bloom.threshold.value = 0.78f;
                bloom.intensity.overrideState = true;
                bloom.intensity.value = 1.60f;
                bloom.scatter.overrideState = true;
                bloom.scatter.value = 0.76f;
                bloom.highQualityFiltering.overrideState = true;
                bloom.highQualityFiltering.value = true;

                ColorAdjustments colorAdj = GetOrAddVolumeComponent<ColorAdjustments>(profile);
                colorAdj.active = true;
                colorAdj.postExposure.overrideState = true;
                colorAdj.postExposure.value = 0.10f;
                colorAdj.contrast.overrideState = true;
                colorAdj.contrast.value = 10f;
                colorAdj.saturation.overrideState = true;
                colorAdj.saturation.value = 12f;

                Vignette vignette = GetOrAddVolumeComponent<Vignette>(profile);
                vignette.active = true;
                vignette.intensity.overrideState = true;
                vignette.intensity.value = 0.22f;
                vignette.smoothness.overrideState = true;
                vignette.smoothness.value = 0.35f;

                EditorUtility.SetDirty(profile);
            }

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PcRpAssetPath);
            if (urpAsset != null)
            {
                urpAsset.shadowDistance = 240f;
                EditorUtility.SetDirty(urpAsset);
            }
        }

        private static void ConfigureSceneLightingAndCamera(Material skyboxMat)
        {
            if (skyboxMat != null)
                RenderSettings.skybox = skyboxMat;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.24f, 0.32f, 0.50f);
            RenderSettings.ambientEquatorColor = new Color(0.40f, 0.18f, 0.36f);
            RenderSettings.ambientGroundColor = new Color(0.14f, 0.14f, 0.22f);

            // Tuned for Victoria Bay's 3.6 km harbor vista: crystal clear close combat, lush neon depth across the bay!
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.105f, 0.062f, 0.185f);
            RenderSettings.fogDensity = 0.00072f;

            GameObject lightGo = GameObject.Find("Directional Light");
            if (lightGo != null)
            {
                Light dirLight = lightGo.GetComponent<Light>();
                if (dirLight != null)
                {
                    dirLight.color = new Color(0.80f, 0.88f, 1.0f);
                    dirLight.intensity = 1.90f;
                    dirLight.shadows = LightShadows.Soft;
                }
                lightGo.transform.rotation = Quaternion.Euler(34f, -36f, 0f);
            }

            GameObject fillGo = GameObject.Find("CyberCity_FillLight");
            if (fillGo == null)
                fillGo = new GameObject("CyberCity_FillLight");
            Light fillLight = fillGo.GetComponent<Light>();
            if (fillLight == null)
                fillLight = fillGo.AddComponent<Light>();
            fillLight.type = LightType.Directional;
            fillLight.color = new Color(0.95f, 0.42f, 0.78f);
            fillLight.intensity = 0.65f;
            fillLight.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(22f, 148f, 0f);

            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                GameObject camGo = GameObject.Find("Main Camera");
                if (camGo != null) mainCam = camGo.GetComponent<Camera>();
            }
            if (mainCam != null)
            {
                mainCam.clearFlags = CameraClearFlags.Skybox;
                mainCam.farClipPlane = 6500f;
                mainCam.allowHDR = true;

                UniversalAdditionalCameraData urpCam = mainCam.GetComponent<UniversalAdditionalCameraData>();
                if (urpCam == null)
                    urpCam = mainCam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                urpCam.renderPostProcessing = true;
                urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
                urpCam.antialiasingQuality = AntialiasingQuality.High;
            }

            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                Volume vol = UnityEngine.Object.FindFirstObjectByType<Volume>();
                if (vol == null)
                {
                    GameObject volGo = new GameObject("Global Volume");
                    vol = volGo.AddComponent<Volume>();
                    vol.isGlobal = true;
                }
                vol.sharedProfile = profile;
            }
        }

        private readonly struct BuildingArchetype
        {
            public readonly GameObject Fbx;
            public readonly Vector3 ColliderCenter;
            public readonly Vector3 ColliderSize;
            public readonly float BillboardY;
            public readonly float BillboardOffsetZ;
            public readonly float BillboardWidth;
            public readonly bool IsPortalArch;

            public BuildingArchetype(GameObject fbx, Vector3 colCenter, Vector3 colSize, float billY, float billOffZ, float billW, bool isPortalArch = false)
            {
                Fbx = fbx;
                ColliderCenter = colCenter;
                ColliderSize = colSize;
                BillboardY = billY;
                BillboardOffsetZ = billOffZ;
                BillboardWidth = billW;
                IsPortalArch = isPortalArch;
            }
        }

        private static Dictionary<string, BuildingArchetype> LoadBuildingCatalog()
        {
            Dictionary<string, BuildingArchetype> map = new Dictionary<string, BuildingArchetype>(StringComparer.OrdinalIgnoreCase);

            void Add(string id, string fbxFile, Vector3 colC, Vector3 colS, float bY, float bZ, float bW, bool arch = false)
            {
                GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Models/Buildings/{fbxFile}");
                if (fbx == null)
                    Debug.LogWarning($"[AirCroftMegacityBuilder] Missing FBX: Assets/Models/Buildings/{fbxFile}");
                map[id] = new BuildingArchetype(fbx, colC, colS, bY, bZ, bW, arch);
            }

            // All 14 sculpted Blender architectural styles!
            Add("ArcologyPyramid",    "CyberArcology_Pyramid.fbx",      new Vector3(0, 148, 0), new Vector3(58, 296, 58), 192f, 27f, 44f);
            Add("BladeSpire",         "CyberSpire_Blade.fbx",           new Vector3(0, 140, 0), new Vector3(44, 280, 38), 132f, 22f, 34f);
            Add("BrutalistMegablock", "CyberMegablock_Brutalist.fbx",   new Vector3(0,  98, 0), new Vector3(58, 196, 54), 130f, 30f, 40f);
            Add("TwinCrown",          "CyberTower_TwinCrown.fbx",       new Vector3(0, 114, 0), new Vector3(56, 228, 38), 128f, 22f, 38f);
            Add("HexCore",            "CyberTower_HexCore.fbx",         new Vector3(0, 118, 0), new Vector3(44, 236, 44), 130f, 25f, 34f);
            Add("CurvedDrum",         "CyberTower_CurvedDrum.fbx",      new Vector3(0, 110, 0), new Vector3(56, 220, 56), 108f, 31f, 38f);
            Add("CantileverArch",     "CyberTower_CantileverArch.fbx",  new Vector3(0, 110, 0), new Vector3(110, 220, 44), 192f, 25f, 54f, arch: true);
            Add("SteppedZiggurat",    "CyberTower_SteppedZiggurat.fbx", new Vector3(0, 118, 0), new Vector3(74, 236, 68), 110f, 36f, 44f);
            Add("DiagridSail",        "CyberTower_DiagridSail.fbx",     new Vector3(0, 138, 0), new Vector3(44, 276, 42), 140f, 24f, 34f);
            Add("LowRisePlaza",       "CyberBlock_LowRisePlaza.fbx",    new Vector3(0,  34, 0), new Vector3(106, 68, 106),  0f,  0f,  0f);

            // 4 Brand-New Building Models!
            Add("ApexSupertall",      "CyberSpire_ApexSupertall.fbx",   new Vector3(0, 200, 0), new Vector3(62, 400, 62), 255f, 34f, 52f);
            Add("HarborTerminal",     "CyberBlock_HarborTerminal.fbx",  new Vector3(0,  28, 0), new Vector3(92,  56, 56),  34f, 30f, 36f);
            Add("StepResidential",    "CyberTower_StepResidential.fbx", new Vector3(0,  90, 0), new Vector3(48, 180, 48), 112f, 26f, 30f);
            Add("MidRiseOffice",      "CyberTower_MidRiseOffice.fbx",   new Vector3(0,  74, 0), new Vector3(56, 148, 42),  92f, 23f, 32f);

            return map;
        }

        private static void RebuildCityFromLayout(CityLayoutData layout, Dictionary<string, Material> mats)
        {
            foreach (string oldName in new[] { "TestArena", "MegacityArena_v1", "MegacityArena_v2", "MegacityArena_v3", "MegacityArena_v4", "MegacityArena_v5", ArenaMarkerName })
            {
                GameObject oldObj = GameObject.Find(oldName);
                if (oldObj != null) UnityEngine.Object.DestroyImmediate(oldObj);
            }

            Dictionary<string, BuildingArchetype> catalog = LoadBuildingCatalog();
            GameObject fbxBridge     = AssetDatabase.LoadAssetAtPath<GameObject>(FbxBridge);
            GameObject fbxHighway    = AssetDatabase.LoadAssetAtPath<GameObject>(FbxHighway);
            GameObject fbxSuspension = AssetDatabase.LoadAssetAtPath<GameObject>(FbxSuspension);

            DistrictPalette[] districts =
            {
                new DistrictPalette(mats["CONCRETE_COOL"],   mats["STEEL_DARK"],   mats["GLASS_CYAN"],    mats["TRIM_CYAN"],    mats["TRIM_CRIMSON"], mats["HOLO_CYAN"],    mats["LAND_CYAN"],    mats["ROAD_CYAN"]),
                new DistrictPalette(mats["CONCRETE_WARM"],   mats["STEEL_BRONZE"], mats["GLASS_CRIMSON"], mats["TRIM_CRIMSON"], mats["TRIM_GOLD"],    mats["HOLO_CRIMSON"], mats["LAND_CRIMSON"], mats["ROAD_CRIMSON"]),
                new DistrictPalette(mats["CONCRETE_SAND"],   mats["STEEL_DARK"],   mats["GLASS_GOLD"],    mats["TRIM_GOLD"],    mats["TRIM_CYAN"],    mats["HOLO_GOLD"],    mats["LAND_GOLD"],    mats["ROAD_GOLD"]),
                new DistrictPalette(mats["CONCRETE_INDIGO"], mats["STEEL_DARK"],   mats["GLASS_VIOLET"],  mats["TRIM_VIOLET"],  mats["TRIM_CYAN"],    mats["HOLO_VIOLET"],  mats["LAND_VIOLET"],  mats["ROAD_VIOLET"]),
            };

            GameObject root = new GameObject(ArenaMarkerName);
            int envLayer = EnsureEnvironmentLayer();

            // --- 1. BASE OCEAN BAY (CyberWater) OR FLAT LAND ---
            Material baseMat = layout.BaseWater ? mats["WATER"] : mats["GROUND"];
            GameObject seaFloor = CreateSolidBlock(layout.BaseWater ? "VictoriaBay_Ocean" : "Ground",
                root.transform, new Vector3(0f, -1f, 0f), new Vector3(18000f, 2f, 18000f), baseMat, withCollider: true);
            seaFloor.isStatic = true;
            seaFloor.layer = envLayer;

            // Subtle atmospheric harbor haze layer drifting above Victoria Bay
            CreateHoloQuad("HarborMist_Low", root.transform, new Vector3(0f, 15f, 150f), Quaternion.Euler(90f, 0f, 0f), new Vector3(5400f, 5400f, 1f), mats["MIST_LOW"]);

            // --- 2. SCULPTED 3D LANDMASS ISLANDS & PENINSULAS (Ear-Clipped Extruded Meshes!) ---
            Transform landGroup = new GameObject("Landmasses").transform;
            landGroup.SetParent(root.transform, false);

            for (int i = 0; i < layout.Landmasses.Count; i++)
            {
                LandmassData lm = layout.Landmasses[i];
                if (lm.Pts == null || lm.Pts.Count < 3) continue;

                int distIdx = Mathf.Clamp(lm.District, 0, districts.Length - 1);
                string safeName = SanitizeFileName(string.IsNullOrEmpty(lm.Name) ? $"Landmass_{i}" : lm.Name);
                Mesh mesh = BuildExtrudedLandmassMesh(lm.Pts, LandDeckHeight, SeawallBottomY, $"Mesh_Land_{safeName}");
                mesh = SaveMeshAsset(mesh, $"{GeneratedMeshDir}/Mesh_Land_{safeName}.asset");

                GameObject go = new GameObject(safeName);
                go.transform.SetParent(landGroup, false);
                go.isStatic = true;
                go.layer = envLayer;
                MeshFilter mf = go.AddComponent<MeshFilter>();
                mf.sharedMesh = mesh;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = districts[distIdx].LandDeck;
                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }

            // --- 3. ALL ROADS, ELEVATED HIGHWAYS, 5 SUSPENSION BRIDGES & 6 SKYBRIDGES ---
            Transform avenueGroup    = new GameObject("GroundAvenues").transform;
            Transform highwayGroup   = new GameObject("ElevatedHighways").transform;
            Transform bridgeGroup    = new GameObject("SuspensionBridges").transform;
            Transform skybridgeGroup = new GameObject("Skybridges").transform;
            avenueGroup.SetParent(root.transform, false);
            highwayGroup.SetParent(root.transform, false);
            bridgeGroup.SetParent(root.transform, false);
            skybridgeGroup.SetParent(root.transform, false);

            int avenueIdx = 0, highwaySegCount = 0, bridgeCount = 0, skybridgeCount = 0;

            for (int r = 0; r < layout.Roads.Count; r++)
            {
                RoadData road = layout.Roads[r];
                if (road.Pts == null || road.Pts.Count < 2) continue;
                int distIdx = Mathf.Clamp(road.District, 0, districts.Length - 1);
                DistrictPalette pal = districts[distIdx];

                if (road.Kind == "avenue")
                {
                    float yElev = (layout.BaseWater ? LandDeckHeight : 0f) + 0.28f + (avenueIdx % 5) * 0.015f;
                    Mesh ribbon = BuildRoadRibbonMesh(road.Pts, Mathf.Max(10f, road.Width), yElev, $"Mesh_Avenue_{avenueIdx:00}");
                    ribbon = SaveMeshAsset(ribbon, $"{GeneratedMeshDir}/Mesh_Avenue_{avenueIdx:00}.asset");

                    GameObject go = new GameObject($"Avenue_{avenueIdx:00}");
                    go.transform.SetParent(avenueGroup, false);
                    go.isStatic = true;
                    go.AddComponent<MeshFilter>().sharedMesh = ribbon;
                    MeshRenderer mr = go.AddComponent<MeshRenderer>();
                    mr.sharedMaterial = pal.RoadRibbon;
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    avenueIdx++;
                }
                else if (road.Kind == "bridge")
                {
                    for (int s = 0; s < road.Pts.Count - 1; s++)
                    {
                        Vector3 p0 = new Vector3(road.Pts[s].x, 0f, road.Pts[s].y);
                        Vector3 p1 = new Vector3(road.Pts[s + 1].x, 0f, road.Pts[s + 1].y);
                        PlaceSuspensionBridge(bridgeGroup, $"SuspensionBridge_{bridgeCount:00}", fbxSuspension, p0, p1, road.Width, pal);
                        bridgeCount++;
                    }
                }
                else if (road.Kind == "highway")
                {
                    float baseY = layout.BaseWater ? LandDeckHeight : 0f;
                    for (int s = 0; s < road.Pts.Count - 1; s++)
                    {
                        Vector3 p0 = new Vector3(road.Pts[s].x, baseY, road.Pts[s].y);
                        Vector3 p1 = new Vector3(road.Pts[s + 1].x, baseY, road.Pts[s + 1].y);
                        highwaySegCount += PlaceChainedHighway(highwayGroup, $"Highway_{r:00}_{s}", fbxHighway, p0, p1, road.Width, pal);
                    }
                }
                else if (road.Kind == "skybridge")
                {
                    for (int s = 0; s < road.Pts.Count - 1; s++)
                    {
                        Vector3 p0 = new Vector3(road.Pts[s].x, 138f, road.Pts[s].y);
                        Vector3 p1 = new Vector3(road.Pts[s + 1].x, 138f, road.Pts[s + 1].y);
                        PlaceSculptedSkybridge(skybridgeGroup, $"Skybridge_{skybridgeCount:00}", fbxBridge, p0, p1, Mathf.Max(0.85f, road.Width / 20f), pal);
                        skybridgeCount++;
                    }
                }
            }

            // --- 4. ALL 287 HAND-PLACED BUILDINGS AT EXACT (X, Z, ROT, SX, SY, DISTRICT, BILLBOARD) ---
            Transform bldgGroup = new GameObject("HandPlacedBuildings").transform;
            bldgGroup.SetParent(root.transform, false);

            int placedBldgs = 0;
            for (int i = 0; i < layout.Buildings.Count; i++)
            {
                BuildingData b = layout.Buildings[i];
                if (!catalog.TryGetValue(b.Model ?? string.Empty, out BuildingArchetype arch) || arch.Fbx == null)
                {
                    Debug.LogWarning($"[AirCroftMegacityBuilder] Unknown or missing model '{b.Model}' at index {i}");
                    continue;
                }

                int distIdx = Mathf.Clamp(b.District, 0, districts.Length - 1);
                bool onLand = !layout.BaseWater || IsPointInAnyLandmass(b.X, b.Z, layout.Landmasses);
                float baseY = onLand && layout.BaseWater ? LandDeckHeight : 0f;

                // Canvas CCW rotation -> Unity left-handed CW yaw = -b.Rot!
                float unityYaw = -b.Rot;
                Vector3 scale = new Vector3(Mathf.Max(0.25f, b.Sx), Mathf.Max(0.25f, b.Sy), Mathf.Max(0.25f, b.Sx));

                PlaceSculptedBuilding(
                    bldgGroup,
                    $"{b.Model}_{i:000}",
                    arch,
                    new Vector3(b.X, baseY, b.Z),
                    unityYaw,
                    scale,
                    districts[distIdx],
                    withCollider: true,
                    addHeroBillboards: b.Billboard);
                placedBldgs++;
            }

            // --- 5. SUBTLE ATMOSPHERIC SKY-BEAMS FRAMING VICTORIA BAY PERIMETER ---
            Transform beamGroup = new GameObject("BaySkyBeams").transform;
            beamGroup.SetParent(root.transform, false);
            for (int i = 0; i < 12; i++)
            {
                float angle = (i / 12f) * Mathf.PI * 2f + 0.25f;
                float radius = (i % 2 == 0) ? 1680f : 1960f;
                Vector3 basePos = new Vector3(Mathf.Cos(angle) * radius, 25f, 80f + Mathf.Sin(angle) * radius);
                Material beamMat = (i % 2 == 0) ? mats["BEAM_CYAN"] : mats["BEAM_MAGENTA"];
                BuildSkyBeam(beamGroup, $"SkyBeam_{i:00}", basePos, 28f, 820f, beamMat, tiltDeg: (i % 3 - 1) * 7f);
            }

            Debug.Log($"[AirCroftMegacityBuilder] Victoria Bay constructed: {layout.Landmasses.Count} islands, {avenueIdx} avenues, {highwaySegCount} highway segments, {bridgeCount} suspension bridges, {skybridgeCount} skybridges, {placedBldgs} buildings.");
        }

        private static void UpdateAirborneSpawnPoints(CityLayoutData layout)
        {
            GameObject spawnsRoot = GameObject.Find("SpawnPoints");
            if (spawnsRoot == null)
                spawnsRoot = new GameObject("SpawnPoints");

            List<GameObject> oldSpawns = new List<GameObject>();
            for (int i = 0; i < spawnsRoot.transform.childCount; i++)
                oldSpawns.Add(spawnsRoot.transform.GetChild(i).gameObject);
            for (int i = 0; i < oldSpawns.Count; i++)
                UnityEngine.Object.DestroyImmediate(oldSpawns[i]);

            float baseAlt = Mathf.Clamp(layout.SpawnY > 40f ? layout.SpawnY : 165f, 120f, 220f);
            Vector3 bayFocal = new Vector3(layout.SpawnX, baseAlt - 15f, layout.SpawnZ + 180f);

            // Candidate scenic airborne spawn points across Victoria Bay's harbor channels & outer ring
            Vector3[] candidates =
            {
                new Vector3(    0f, baseAlt,       -620f),
                new Vector3( -520f, baseAlt + 10f, -460f),
                new Vector3(  520f, baseAlt + 10f, -460f),
                new Vector3( -980f, baseAlt + 15f,  120f),
                new Vector3(  980f, baseAlt + 15f,  120f),
                new Vector3( -760f, baseAlt + 20f,  860f),
                new Vector3(  760f, baseAlt + 20f,  860f),
                new Vector3(    0f, baseAlt + 25f, 1280f),
                new Vector3( -360f, baseAlt,        420f),
                new Vector3(  380f, baseAlt,        420f),
                new Vector3(-1240f, baseAlt + 20f, -260f),
                new Vector3( 1240f, baseAlt + 20f, -260f),
                new Vector3(    0f, baseAlt + 30f, -980f),
                new Vector3( -560f, baseAlt + 25f, 1340f),
                new Vector3(  560f, baseAlt + 25f, 1340f),
            };

            List<Transform> spawnList = new List<Transform>();
            for (int i = 0; i < candidates.Length && spawnList.Count < 12; i++)
            {
                Vector3 pt = candidates[i];
                // Verify horizontal clearance from tall buildings (or bump altitude safely above!)
                float highestNearby = 0f;
                for (int b = 0; b < layout.Buildings.Count; b++)
                {
                    BuildingData bd = layout.Buildings[b];
                    float d = Vector2.Distance(new Vector2(pt.x, pt.z), new Vector2(bd.X, bd.Z));
                    if (d < 165f)
                        highestNearby = Mathf.Max(highestNearby, EstimateBuildingHeight(bd.Model) * bd.Sy + 55f);
                }

                if (highestNearby > pt.y)
                    pt.y = Mathf.Min(340f, highestNearby);

                Vector3 lookDir = (bayFocal - pt);
                lookDir.y = 0f;
                Quaternion rot = lookDir.sqrMagnitude > 1f
                    ? Quaternion.LookRotation(lookDir.normalized, Vector3.up)
                    : Quaternion.Euler(0f, -layout.SpawnYaw, 0f);

                GameObject sp = new GameObject($"SpawnPoint_{spawnList.Count + 1}");
                sp.transform.SetParent(spawnsRoot.transform, false);
                sp.transform.SetPositionAndRotation(pt, rot);
                spawnList.Add(sp.transform);
            }

            PlayerSpawner spawner = UnityEngine.Object.FindFirstObjectByType<PlayerSpawner>();
            if (spawner != null && spawnList.Count > 0)
            {
                spawner.Spawns = spawnList.ToArray();
                EditorUtility.SetDirty(spawner);
            }
        }

        private static float EstimateBuildingHeight(string model)
        {
            switch (model)
            {
                case "ApexSupertall": return 438f;
                case "ArcologyPyramid": return 377f;
                case "BladeSpire": return 354f;
                case "DiagridSail": return 354f;
                case "CantileverArch": return 311f;
                case "SteppedZiggurat": return 300f;
                case "TwinCrown": return 289f;
                case "HexCore": return 287f;
                case "CurvedDrum": return 269f;
                case "BrutalistMegablock": return 243f;
                case "StepResidential": return 182f;
                case "MidRiseOffice": return 148f;
                case "LowRisePlaza": return 86f;
                case "HarborTerminal": return 58f;
                default: return 180f;
            }
        }

        // =========================================================================
        // 3D PLACEMENT HELPERS (Buildings, Suspension Bridges, Highways, Skybridges)
        // =========================================================================
        private static void PlaceSculptedBuilding(
            Transform parent,
            string name,
            BuildingArchetype arch,
            Vector3 pos,
            float yawDeg,
            Vector3 scale,
            DistrictPalette palette,
            bool withCollider,
            bool addHeroBillboards)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(arch.Fbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = pos;
            inst.transform.rotation = Quaternion.Euler(0f, yawDeg, 0f);
            inst.transform.localScale = scale;

            RemapBuildingMaterials(inst, palette, castShadows: withCollider);
            MarkHierarchyStatic(inst);

            if (withCollider)
            {
                int envLayer = EnsureEnvironmentLayer();
                int meshCols = AttachExactMeshColliders(inst, envLayer);
                if (meshCols == 0)
                {
                    // Defensive fallback if an FBX ever lacks valid MeshFilters.
                    inst.layer = envLayer;
                    BoxCollider fallback = inst.AddComponent<BoxCollider>();
                    fallback.center = arch.ColliderCenter;
                    fallback.size = arch.ColliderSize;
                }
            }

            if (addHeroBillboards && palette.Holo != null && arch.BillboardWidth > 1f)
            {
                float bw = arch.BillboardWidth;
                float bh = bw * 0.56f;
                CreateHoloQuad("HoloAd_Front", inst.transform,
                    new Vector3(0f, arch.BillboardY, -arch.BillboardOffsetZ), Quaternion.identity, new Vector3(bw, bh, 1f), palette.Holo);
                CreateHoloQuad("HoloAd_Back", inst.transform,
                    new Vector3(0f, arch.BillboardY, arch.BillboardOffsetZ), Quaternion.Euler(0f, 180f, 0f), new Vector3(bw, bh, 1f), palette.Holo);
            }
        }

        private static void PlaceSuspensionBridge(
            Transform parent,
            string name,
            GameObject bridgeFbx,
            Vector3 p0,
            Vector3 p1,
            float width,
            DistrictPalette palette)
        {
            Vector3 delta = p1 - p0;
            float len = delta.magnitude;
            if (bridgeFbx == null || len < 10f) return;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(bridgeFbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = (p0 + p1) * 0.5f;
            inst.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);

            // Native CyberBridge_SuspensionSpan.fbx is 200m along Z, 38m wide, 132m tall
            float xScale = Mathf.Clamp(width / 30f, 0.78f, 1.25f);
            float zScale = len / 200f;
            float yScale = Mathf.Clamp(Mathf.Lerp(0.85f, 1.25f, len / 420f), 0.85f, 1.25f);
            inst.transform.localScale = new Vector3(xScale, yScale, zScale);

            RemapBuildingMaterials(inst, palette, castShadows: true);
            MarkHierarchyStatic(inst);

            // Exact mesh colliders matching deck, pylons & structure (leaves bay fly-under arch 100% open!)
            AttachExactMeshColliders(inst, EnsureEnvironmentLayer());
        }

        private static int PlaceChainedHighway(
            Transform parent,
            string prefix,
            GameObject highwayFbx,
            Vector3 p0,
            Vector3 p1,
            float width,
            DistrictPalette palette)
        {
            Vector3 delta = p1 - p0;
            float len = delta.magnitude;
            if (highwayFbx == null || len < 10f) return 0;

            int count = Mathf.Max(1, Mathf.RoundToInt(len / 180f));
            float segLen = len / count;
            Quaternion rot = Quaternion.LookRotation(delta.normalized, Vector3.up);
            float xScale = Mathf.Clamp(width / 26f, 0.75f, 1.35f);
            float zScale = segLen / 180f;

            for (int i = 0; i < count; i++)
            {
                float tMid = (i + 0.5f) / count;
                Vector3 pos = Vector3.Lerp(p0, p1, tMid);

                GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(highwayFbx);
                PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                inst.name = $"{prefix}_{i}";
                inst.transform.SetParent(parent, false);
                inst.transform.position = pos;
                inst.transform.rotation = rot;
                inst.transform.localScale = new Vector3(xScale, 1f, zScale);

                RemapBuildingMaterials(inst, palette, castShadows: true);
                MarkHierarchyStatic(inst);

                AttachExactMeshColliders(inst, EnsureEnvironmentLayer());
            }
            return count;
        }

        private static void PlaceSculptedSkybridge(
            Transform parent,
            string name,
            GameObject bridgeFbx,
            Vector3 startPos,
            Vector3 endPos,
            float crossScale,
            DistrictPalette palette)
        {
            Vector3 delta = endPos - startPos;
            float length = delta.magnitude;
            if (bridgeFbx == null || length < 5f) return;

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(bridgeFbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.position = (startPos + endPos) * 0.5f;
            inst.transform.rotation = Quaternion.LookRotation(delta.normalized, Vector3.up);
            inst.transform.localScale = new Vector3(crossScale, crossScale, length / 100f);

            RemapBuildingMaterials(inst, palette, castShadows: true);
            MarkHierarchyStatic(inst);

            AttachExactMeshColliders(inst, EnsureEnvironmentLayer());
        }

        private static void RemapBuildingMaterials(GameObject target, DistrictPalette palette, bool castShadows)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                rend.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                Material[] src = rend.sharedMaterials;
                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string key = src[i] != null ? src[i].name.Replace(" (Instance)", "").Trim() : string.Empty;
                    if (key.StartsWith("Mat_Bldg_Concrete"))
                        dst[i] = palette.Concrete;
                    else if (key.StartsWith("Mat_Bldg_SteelFrame"))
                        dst[i] = palette.Steel;
                    else if (key.StartsWith("Mat_Bldg_GlassFacade"))
                        dst[i] = palette.Glass;
                    else if (key.StartsWith("Mat_Bldg_NeonPrimary"))
                        dst[i] = palette.NeonPrimary;
                    else if (key.StartsWith("Mat_Bldg_NeonSecondary"))
                        dst[i] = palette.NeonSecondary;
                    else
                        dst[i] = palette.Concrete;
                }
                rend.sharedMaterials = dst;
            }
        }

        // =========================================================================
        // CONCAVE-SAFE EAR-CLIPPING 3D LANDMASS & ROAD RIBBON MESH BUILDERS
        // =========================================================================
        private static Mesh BuildExtrudedLandmassMesh(List<Vector2> rawPts, float topY, float botY, string meshName)
        {
            List<Vector2> poly = new List<Vector2>(rawPts);
            // Remove duplicate closing point if present
            if (poly.Count > 2 && Vector2.Distance(poly[0], poly[poly.Count - 1]) < 0.01f)
                poly.RemoveAt(poly.Count - 1);

            // Ensure CCW winding in XZ (positive signed area in X-Z -> wait: in Unity left-handed coords,
            // Cross(v1-v0, v2-v0) points +Y when polygon is CLOCKWISE when viewed from +Y looking down!)
            if (SignedAreaXZ(poly) > 0f)
                poly.Reverse();

            List<int> topTris = EarClipTriangulateCW(poly);

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> norms = new List<Vector3>();
            List<int> tris = new List<int>();

            // 1. Top Deck Surface (flat +Y normal)
            for (int i = 0; i < poly.Count; i++)
            {
                verts.Add(new Vector3(poly[i].x, topY, poly[i].y));
                norms.Add(Vector3.up);
            }
            for (int i = 0; i < topTris.Count; i++)
                tris.Add(topTris[i]);

            // 2. Extruded Coastal Seawalls (flat outward normals per perimeter edge!)
            int n = poly.Count;
            for (int i = 0; i < n; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % n];
                Vector3 vaTop = new Vector3(a.x, topY, a.y);
                Vector3 vbTop = new Vector3(b.x, topY, b.y);
                Vector3 vbBot = new Vector3(b.x, botY, b.y);
                Vector3 vaBot = new Vector3(a.x, botY, a.y);

                Vector3 edge = vbTop - vaTop;
                // Since polygon is CW from above, outward normal is Cross(edge, Vector3.up) = (edge.z, 0, -edge.x)?
                // Check: edge along +X (1,0,0), CW interior is -Z, outward is +Z -> Cross((1,0,0), (0,1,0)) = (0,0,1)!
                Vector3 outN = Vector3.Cross(edge, Vector3.up).normalized;
                if (outN.sqrMagnitude < 0.01f) outN = Vector3.forward;

                int baseIdx = verts.Count;
                verts.Add(vaTop); norms.Add(outN);
                verts.Add(vbTop); norms.Add(outN);
                verts.Add(vbBot); norms.Add(outN);
                verts.Add(vaBot); norms.Add(outN);

                // Left-handed CW outward face: vaTop -> vaBot -> vbBot -> vbTop
                tris.Add(baseIdx + 0); tris.Add(baseIdx + 3); tris.Add(baseIdx + 2);
                tris.Add(baseIdx + 0); tris.Add(baseIdx + 2); tris.Add(baseIdx + 1);
            }

            SubdivideLargeTriangles(verts, norms, tris, maxEdgeLength: 220f);

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// Splits any triangle whose longest edge exceeds maxEdgeLength (PhysX warns above 500u)
        /// so high-speed aircraft/missile SphereCasts on large islands stay numerically rock-solid.
        /// </summary>
        private static void SubdivideLargeTriangles(List<Vector3> verts, List<Vector3> norms, List<int> tris, float maxEdgeLength)
        {
            float maxEdgeSqr = maxEdgeLength * maxEdgeLength;
            for (int pass = 0; pass < 10 && tris.Count < 36000; pass++)
            {
                bool anySplit = false;
                List<int> nextTris = new List<int>(tris.Count);

                for (int t = 0; t < tris.Count; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];

                    Vector3 v0 = verts[i0], v1 = verts[i1], v2 = verts[i2];
                    float d01 = (v1 - v0).sqrMagnitude;
                    float d12 = (v2 - v1).sqrMagnitude;
                    float d20 = (v0 - v2).sqrMagnitude;
                    float longest = Mathf.Max(d01, Mathf.Max(d12, d20));

                    if (longest <= maxEdgeSqr)
                    {
                        nextTris.Add(i0); nextTris.Add(i1); nextTris.Add(i2);
                        continue;
                    }

                    anySplit = true;
                    if (d01 >= d12 && d01 >= d20)
                    {
                        int m = verts.Count;
                        verts.Add((v0 + v1) * 0.5f);
                        norms.Add((norms[i0] + norms[i1]).normalized);
                        nextTris.Add(i0); nextTris.Add(m); nextTris.Add(i2);
                        nextTris.Add(m); nextTris.Add(i1); nextTris.Add(i2);
                    }
                    else if (d12 >= d01 && d12 >= d20)
                    {
                        int m = verts.Count;
                        verts.Add((v1 + v2) * 0.5f);
                        norms.Add((norms[i1] + norms[i2]).normalized);
                        nextTris.Add(i0); nextTris.Add(i1); nextTris.Add(m);
                        nextTris.Add(i0); nextTris.Add(m); nextTris.Add(i2);
                    }
                    else
                    {
                        int m = verts.Count;
                        verts.Add((v2 + v0) * 0.5f);
                        norms.Add((norms[i2] + norms[i0]).normalized);
                        nextTris.Add(i0); nextTris.Add(i1); nextTris.Add(m);
                        nextTris.Add(m); nextTris.Add(i1); nextTris.Add(i2);
                    }
                }

                tris.Clear();
                tris.AddRange(nextTris);
                if (!anySplit)
                    break;
            }
        }

        private static float SignedAreaXZ(List<Vector2> poly)
        {
            float area = 0f;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i];
                Vector2 b = poly[(i + 1) % poly.Count];
                area += (a.x * b.y - b.x * a.y);
            }
            return area * 0.5f;
        }

        private static List<int> EarClipTriangulateCW(List<Vector2> poly)
        {
            List<int> result = new List<int>();
            List<int> idx = new List<int>();
            for (int i = 0; i < poly.Count; i++) idx.Add(i);

            int guard = poly.Count * poly.Count + 20;
            while (idx.Count > 3 && guard-- > 0)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int iPrev = idx[(i + idx.Count - 1) % idx.Count];
                    int iCurr = idx[i];
                    int iNext = idx[(i + 1) % idx.Count];

                    Vector2 a = poly[iPrev], b = poly[iCurr], c = poly[iNext];
                    // For CW winding in (X,Z), convex corner has cross2D(b-a, c-b) < 0
                    float cross = (b.x - a.x) * (c.y - b.y) - (b.y - a.y) * (c.x - b.x);
                    if (cross >= -1e-4f) continue;

                    bool containsOther = false;
                    for (int k = 0; k < idx.Count; k++)
                    {
                        int ik = idx[k];
                        if (ik == iPrev || ik == iCurr || ik == iNext) continue;
                        if (PointInTriangle2D(poly[ik], a, b, c))
                        {
                            containsOther = true;
                            break;
                        }
                    }
                    if (containsOther) continue;

                    result.Add(iPrev);
                    result.Add(iCurr);
                    result.Add(iNext);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3)
            {
                result.Add(idx[0]);
                result.Add(idx[1]);
                result.Add(idx[2]);
            }
            return result;
        }

        private static bool PointInTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool hasNeg = (d1 < 0f) || (d2 < 0f) || (d3 < 0f);
            bool hasPos = (d1 > 0f) || (d2 > 0f) || (d3 > 0f);
            return !(hasNeg && hasPos);
        }

        private static Mesh BuildRoadRibbonMesh(List<Vector2> pts, float width, float yElev, string meshName)
        {
            float halfW = width * 0.5f;
            List<Vector3> verts = new List<Vector3>();
            List<Vector3> norms = new List<Vector3>();
            List<Vector2> uvs   = new List<Vector2>();
            List<int> tris      = new List<int>();

            float dist = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0)
                    dist += Vector2.Distance(pts[i - 1], pts[i]);

                Vector2 dir;
                if (i == 0)
                    dir = (pts[1] - pts[0]).normalized;
                else if (i == pts.Count - 1)
                    dir = (pts[i] - pts[i - 1]).normalized;
                else
                {
                    Vector2 dPrev = (pts[i] - pts[i - 1]).normalized;
                    Vector2 dNext = (pts[i + 1] - pts[i]).normalized;
                    dir = (dPrev + dNext).normalized;
                    if (dir.sqrMagnitude < 0.01f) dir = dNext;
                }

                // Right-hand perpendicular in XZ plane
                Vector2 right = new Vector2(dir.y, -dir.x);
                Vector2 leftPt  = pts[i] - right * halfW;
                Vector2 rightPt = pts[i] + right * halfW;

                verts.Add(new Vector3(leftPt.x,  yElev, leftPt.y));
                verts.Add(new Vector3(rightPt.x, yElev, rightPt.y));
                norms.Add(Vector3.up);
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(0f, dist));
                uvs.Add(new Vector2(1f, dist));

                if (i > 0)
                {
                    int b = (i - 1) * 2;
                    tris.Add(b + 0); tris.Add(b + 2); tris.Add(b + 3);
                    tris.Add(b + 0); tris.Add(b + 3); tris.Add(b + 1);
                }
            }

            Mesh mesh = new Mesh { name = meshName };
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Mesh SaveMeshAsset(Mesh mesh, string assetPath)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(mesh, existing);
                EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);
                return existing;
            }
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static bool IsPointInAnyLandmass(float x, float z, List<LandmassData> landmasses)
        {
            for (int l = 0; l < landmasses.Count; l++)
            {
                List<Vector2> pts = landmasses[l].Pts;
                if (pts == null || pts.Count < 3) continue;
                bool inside = false;
                for (int i = 0, j = pts.Count - 1; i < pts.Count; j = i++)
                {
                    if (((pts[i].y > z) != (pts[j].y > z)) &&
                        (x < (pts[j].x - pts[i].x) * (z - pts[i].y) / ((pts[j].y - pts[i].y) + 1e-6f) + pts[i].x))
                    {
                        inside = !inside;
                    }
                }
                if (inside) return true;
            }
            return false;
        }

        private static string SanitizeFileName(string raw)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            for (int i = 0; i < invalid.Length; i++)
                raw = raw.Replace(invalid[i], '_');
            return raw.Replace(' ', '_');
        }

        private static void MarkHierarchyStatic(GameObject root)
        {
            root.isStatic = true;
            for (int i = 0; i < root.transform.childCount; i++)
                MarkHierarchyStatic(root.transform.GetChild(i).gameObject);
        }

        private static int EnsureEnvironmentLayer()
        {
            int existing = LayerMask.NameToLayer(AirCroftLayers.EnvironmentLayerName);
            if (existing >= 0)
                return existing;

            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets != null && assets.Length > 0)
            {
                SerializedObject tagManager = new SerializedObject(assets[0]);
                SerializedProperty layersProp = tagManager.FindProperty("layers");
                if (layersProp != null && layersProp.arraySize > AirCroftLayers.FallbackEnvironmentLayer)
                {
                    SerializedProperty slot = layersProp.GetArrayElementAtIndex(AirCroftLayers.FallbackEnvironmentLayer);
                    if (slot != null && string.IsNullOrEmpty(slot.stringValue))
                    {
                        slot.stringValue = AirCroftLayers.EnvironmentLayerName;
                        tagManager.ApplyModifiedPropertiesWithoutUndo();
                        return AirCroftLayers.FallbackEnvironmentLayer;
                    }
                }
            }

            return AirCroftLayers.FallbackEnvironmentLayer;
        }

        private static int AttachExactMeshColliders(GameObject root, int envLayer)
        {
            if (root == null)
                return 0;

            root.layer = envLayer;
            Collider[] stale = root.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < stale.Length; i++)
            {
                if (stale[i] != null)
                    UnityEngine.Object.DestroyImmediate(stale[i]);
            }

            int added = 0;
            MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                MeshFilter mf = filters[i];
                if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount < 3)
                    continue;

                GameObject go = mf.gameObject;
                go.layer = envLayer;
                go.isStatic = true;

                MeshCollider mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                mc.convex = false;
                mc.cookingOptions = MeshColliderCookingOptions.EnableMeshCleaning
                    | MeshColliderCookingOptions.WeldColocatedVertices
                    | MeshColliderCookingOptions.CookForFasterSimulation
                    | MeshColliderCookingOptions.UseFastMidphase;
                added++;
            }

            return added;
        }

        private static void BuildSkyBeam(Transform parent, string name, Vector3 basePos, float width, float height, Material beamMat, float tiltDeg)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = basePos;
            go.transform.rotation = Quaternion.Euler(tiltDeg, 0f, tiltDeg * 0.6f);

            CreateHoloQuad("BeamPlaneA", go.transform, new Vector3(0f, height * 0.5f, 0f), Quaternion.identity, new Vector3(width, height, 1f), beamMat);
            CreateHoloQuad("BeamPlaneB", go.transform, new Vector3(0f, height * 0.5f, 0f), Quaternion.Euler(0f, 90f, 0f), new Vector3(width, height, 1f), beamMat);
        }

        private static GameObject CreateSolidBlock(string name, Transform parent, Vector3 localPos, Vector3 localScale, Material mat, bool withCollider)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = localScale;

            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
            {
                r.sharedMaterial = mat;
                if (!withCollider)
                    r.shadowCastingMode = ShadowCastingMode.Off;
            }
            if (!withCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) UnityEngine.Object.DestroyImmediate(col);
            }
            return go;
        }

        private static void CreateHoloQuad(string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = localScale;

            Collider col = go.GetComponent<Collider>();
            if (col != null) UnityEngine.Object.DestroyImmediate(col);
            go.layer = 2; // Ignore Raycast — purely decorative hologram/mist/sky-beam

            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (mat != null) r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            go.isStatic = true;
        }

        // =========================================================================
        // ZERO-DEPENDENCY CITYLAYOUT.JSON DATA & RECURSIVE-DESCENT PARSER
        // =========================================================================
        private sealed class CityLayoutData
        {
            public string Name = "Victoria Bay";
            public bool BaseWater = true;
            public bool RandomAirSpawn = true;
            public float SpawnX, SpawnY = 160f, SpawnZ, SpawnYaw;
            public readonly List<LandmassData> Landmasses = new List<LandmassData>();
            public readonly List<RoadData> Roads = new List<RoadData>();
            public readonly List<BuildingData> Buildings = new List<BuildingData>();
        }

        private sealed class LandmassData
        {
            public string Name;
            public int District;
            public readonly List<Vector2> Pts = new List<Vector2>();
        }

        private sealed class RoadData
        {
            public string Kind;
            public float Width = 24f;
            public int District;
            public readonly List<Vector2> Pts = new List<Vector2>();
        }

        private sealed class BuildingData
        {
            public string Model;
            public float X, Z, Rot, Sx = 1f, Sy = 1f;
            public int District;
            public bool Billboard;
        }

        private static CityLayoutData ParseCityLayoutJson(string jsonText)
        {
            object rootObj = MiniJson.Parse(jsonText);
            if (!(rootObj is Dictionary<string, object> root))
                return null;

            CityLayoutData data = new CityLayoutData
            {
                Name = GetStr(root, "name", "Victoria Bay"),
                BaseWater = GetBool(root, "baseWater", true),
                RandomAirSpawn = GetBool(root, "randomAirSpawn", true)
            };

            if (root.TryGetValue("spawn", out object spObj) && spObj is Dictionary<string, object> sp)
            {
                data.SpawnX   = GetFloat(sp, "x", 0f);
                data.SpawnY   = GetFloat(sp, "y", 160f);
                data.SpawnZ   = GetFloat(sp, "z", 0f);
                data.SpawnYaw = GetFloat(sp, "yaw", 0f);
            }

            if (root.TryGetValue("landmasses", out object lmObj) && lmObj is List<object> lmList)
            {
                for (int i = 0; i < lmList.Count; i++)
                {
                    if (!(lmList[i] is Dictionary<string, object> d)) continue;
                    LandmassData lm = new LandmassData
                    {
                        Name = GetStr(d, "name", $"Land_{i}"),
                        District = GetInt(d, "district", 0)
                    };
                    ReadPointList(d, "pts", lm.Pts);
                    data.Landmasses.Add(lm);
                }
            }

            if (root.TryGetValue("roads", out object rdObj) && rdObj is List<object> rdList)
            {
                for (int i = 0; i < rdList.Count; i++)
                {
                    if (!(rdList[i] is Dictionary<string, object> d)) continue;
                    RoadData rd = new RoadData
                    {
                        Kind = GetStr(d, "kind", "avenue"),
                        Width = GetFloat(d, "width", 24f),
                        District = GetInt(d, "district", 0)
                    };
                    ReadPointList(d, "pts", rd.Pts);
                    data.Roads.Add(rd);
                }
            }

            if (root.TryGetValue("buildings", out object bObj) && bObj is List<object> bList)
            {
                for (int i = 0; i < bList.Count; i++)
                {
                    if (!(bList[i] is Dictionary<string, object> d)) continue;
                    data.Buildings.Add(new BuildingData
                    {
                        Model     = GetStr(d, "model", "MidRiseOffice"),
                        X         = GetFloat(d, "x", 0f),
                        Z         = GetFloat(d, "z", 0f),
                        Rot       = GetFloat(d, "rot", 0f),
                        Sx        = GetFloat(d, "sx", 1f),
                        Sy        = GetFloat(d, "sy", 1f),
                        District  = GetInt(d, "district", 0),
                        Billboard = GetBool(d, "billboard", false)
                    });
                }
            }

            return data;
        }

        private static void ReadPointList(Dictionary<string, object> dict, string key, List<Vector2> dst)
        {
            if (!dict.TryGetValue(key, out object pObj) || !(pObj is List<object> list)) return;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is List<object> pair && pair.Count >= 2)
                    dst.Add(new Vector2(ToFloat(pair[0]), ToFloat(pair[1])));
            }
        }

        private static string GetStr(Dictionary<string, object> d, string k, string def) =>
            d.TryGetValue(k, out object v) && v != null ? v.ToString() : def;
        private static bool GetBool(Dictionary<string, object> d, string k, bool def) =>
            d.TryGetValue(k, out object v) && v is bool b ? b : def;
        private static int GetInt(Dictionary<string, object> d, string k, int def) =>
            d.TryGetValue(k, out object v) ? Mathf.RoundToInt(ToFloat(v, def)) : def;
        private static float GetFloat(Dictionary<string, object> d, string k, float def) =>
            d.TryGetValue(k, out object v) ? ToFloat(v, def) : def;
        private static float ToFloat(object v, float def = 0f)
        {
            if (v is double db) return (float)db;
            if (v is float f) return f;
            if (v is long l) return l;
            if (v is int i) return i;
            return def;
        }

        private sealed class MiniJson
        {
            private readonly string _s;
            private int _i;
            private MiniJson(string s) { _s = s; }

            public static object Parse(string s) => string.IsNullOrEmpty(s) ? null : new MiniJson(s).ReadValue();

            private void SkipWs() { while (_i < _s.Length && char.IsWhiteSpace(_s[_i])) _i++; }

            private object ReadValue()
            {
                SkipWs();
                if (_i >= _s.Length) return null;
                char c = _s[_i];
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == '"') return ReadString();
                if (c == 't') { _i += 4; return true; }
                if (c == 'f') { _i += 5; return false; }
                if (c == 'n') { _i += 4; return null; }
                return ReadNumber();
            }

            private Dictionary<string, object> ReadObject()
            {
                var d = new Dictionary<string, object>();
                _i++; // '{'
                while (true)
                {
                    SkipWs();
                    if (_i >= _s.Length || _s[_i] == '}') { _i++; break; }
                    string key = ReadString();
                    SkipWs();
                    if (_i < _s.Length && _s[_i] == ':') _i++;
                    d[key] = ReadValue();
                    SkipWs();
                    if (_i < _s.Length && _s[_i] == ',') _i++;
                }
                return d;
            }

            private List<object> ReadArray()
            {
                var list = new List<object>();
                _i++; // '['
                while (true)
                {
                    SkipWs();
                    if (_i >= _s.Length || _s[_i] == ']') { _i++; break; }
                    list.Add(ReadValue());
                    SkipWs();
                    if (_i < _s.Length && _s[_i] == ',') _i++;
                }
                return list;
            }

            private string ReadString()
            {
                _i++; // '"'
                var sb = new System.Text.StringBuilder();
                while (_i < _s.Length && _s[_i] != '"')
                {
                    if (_s[_i] == '\\' && _i + 1 < _s.Length)
                    {
                        _i++;
                        char esc = _s[_i++];
                        if (esc == 'n') sb.Append('\n');
                        else if (esc == 'r') sb.Append('\r');
                        else if (esc == 't') sb.Append('\t');
                        else if (esc == 'u' && _i + 4 <= _s.Length)
                        {
                            if (int.TryParse(_s.Substring(_i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
                                sb.Append((char)code);
                            _i += 4;
                        }
                        else sb.Append(esc);
                    }
                    else sb.Append(_s[_i++]);
                }
                if (_i < _s.Length) _i++; // '"'
                return sb.ToString();
            }

            private double ReadNumber()
            {
                int start = _i;
                while (_i < _s.Length && ("-0123456789.eE+".IndexOf(_s[_i]) >= 0)) _i++;
                string sub = _s.Substring(start, _i - start);
                return double.TryParse(sub, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) ? val : 0.0;
            }
        }
    }
}

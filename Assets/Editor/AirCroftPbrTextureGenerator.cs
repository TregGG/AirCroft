using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace AirCroft.Editor
{
    /// <summary>
    /// Phase 15A — Procedural Stylized PBR Texture Generator & Jet Material Upgrader.
    /// Synthesizes seamless 1024x1024 PBR texture sets (Albedo variation, Normal, PBR Mask R=Met/G=AO/B=Edge/A=Smooth)
    /// into Assets/Textures/PBR/Jets/ and upgrades all 3 playable fighter jets' materials to AirCroft/StylizedPBR.
    /// </summary>
    [InitializeOnLoad]
    public static class AirCroftPbrTextureGenerator
    {
        private const string JetTexDir  = "Assets/Textures/PBR/Jets";
        private const string CityTexDir = "Assets/Textures/PBR/City";
        private const string MatDir     = "Assets/Materials/CyberAssets";
        private const string StylizedPbrShaderName = "AirCroft/StylizedPBR";
        private const string NeonTrimShaderName    = "AirCroft/NeonTrim";
        private const string LandDeckShaderName    = "AirCroft/CyberLandDeck";
        private const string Phase15CMarkerPath    = "Assets/Textures/PBR/Jets/Tex_JetAero_Normal.png";
        private const string Phase16B2MarkerPath   = "Assets/Textures/PBR/City/Tex_CityAsphalt_Normal.png";
        private const int TexSize = 1024;

        static AirCroftPbrTextureGenerator()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                if (!File.Exists(Phase15CMarkerPath))
                {
                    GenerateAndApplyJetPbr(logSummary: true);
                    GenerateAndApplyCityPbr(logSummary: true);
                    ApplyBuildingCurtainWallPbr(logSummary: true);
                    AirCroftAssetIntegration.BuildShowcaseMenu();
                    AirCroftPbrShowcaseBuilder.BuildPbrShowcaseScene(logSummary: true);
                }
                if (!File.Exists(Phase16B2MarkerPath))
                {
                    RunPhase16B2Upgrade(logSummary: true);
                }
                Material floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_Showcase_Floor.mat");
                if (floorMat != null && (floorMat.shader == null || floorMat.shader.name != LandDeckShaderName))
                {
                    RunPhase16B3GroundDeckUpgrade(logSummary: true);
                }
            };
        }

        private struct PbrTexSet
        {
            public Texture2D Albedo;
            public Texture2D Normal;
            public Texture2D Mask;
        }

        [MenuItem("AirCroft/Assets/Phase 15A: Generate & Apply Stylized Jet PBR")]
        public static void GenerateAndApplyJetPbrMenu()
        {
            GenerateAndApplyJetPbr(logSummary: true);
            AirCroftAssetIntegration.BuildShowcaseMenu();
        }

        [MenuItem("AirCroft/Assets/Phase 15B: Generate & Apply Megacity Architecture PBR")]
        public static void GenerateAndApplyCityPbrMenu()
        {
            GenerateAndApplyCityPbr(logSummary: true);
        }

        public static void GenerateAndApplyCityPbr(bool logSummary = true)
        {
            Shader pbrShader = Shader.Find(StylizedPbrShaderName);
            if (pbrShader == null)
            {
                Debug.LogError($"[AirCroftPbrTextureGenerator] Shader '{StylizedPbrShaderName}' not found.");
                return;
            }

            Directory.CreateDirectory(CityTexDir);

            GenerateArchitecturalConcreteSet();
            GenerateStructuralSteelSet();
            AssetDatabase.Refresh();

            PbrTexSet concreteSet = ReloadSetFrom(CityTexDir, "Tex_CityConcrete");
            PbrTexSet steelSet    = ReloadSetFrom(CityTexDir, "Tex_CitySteel");

            string[] themeFolders =
            {
                "Assets/Materials/CyberArena",
                "Assets/Materials/CyberArena_Day",
                "Assets/Materials/CyberArena_Sunset"
            };

            int upgraded = 0;
            for (int t = 0; t < themeFolders.Length; t++)
            {
                string folder = themeFolders[t];
                bool isDay    = t == 1;
                bool isSunset = t == 2;

                Color coolRim = isDay ? new Color(0.76f, 0.88f, 1.0f, 1f) : (isSunset ? new Color(1.0f, 0.72f, 0.48f, 1f) : new Color(0.32f, 0.82f, 1.0f, 1f));
                Color warmRim = isDay ? new Color(1.0f, 0.92f, 0.82f, 1f) : (isSunset ? new Color(1.0f, 0.56f, 0.34f, 1f) : new Color(1.0f, 0.32f, 0.56f, 1f));
                float concreteRimStr = isDay ? 0.06f : (isSunset ? 0.11f : 0.14f);
                float steelRimStr    = isDay ? 0.12f : (isSunset ? 0.18f : 0.22f);

                upgraded += ApplyWorldPbrMaterial($"{folder}/Mat_Arch_ConcreteCool.mat", pbrShader, concreteSet,
                    triplanarScale: 0.085f, bumpScale: 1.25f, metMul: 0.22f, smoothMul: 0.48f, aoStrength: 0.85f,
                    albedoVar: 0.88f, rimColor: coolRim, rimStrength: concreteRimStr);

                upgraded += ApplyWorldPbrMaterial($"{folder}/Mat_Arch_ConcreteDark.mat", pbrShader, concreteSet,
                    triplanarScale: 0.085f, bumpScale: 1.30f, metMul: 0.16f, smoothMul: 0.42f, aoStrength: 0.88f,
                    albedoVar: 0.90f, rimColor: warmRim, rimStrength: concreteRimStr);

                upgraded += ApplyWorldPbrMaterial($"{folder}/Mat_Arch_ConcreteIndigo.mat", pbrShader, concreteSet,
                    triplanarScale: 0.085f, bumpScale: 1.25f, metMul: 0.22f, smoothMul: 0.48f, aoStrength: 0.85f,
                    albedoVar: 0.88f, rimColor: coolRim, rimStrength: concreteRimStr);

                upgraded += ApplyWorldPbrMaterial($"{folder}/Mat_Arch_ConcreteWarm.mat", pbrShader, concreteSet,
                    triplanarScale: 0.085f, bumpScale: 1.25f, metMul: 0.20f, smoothMul: 0.45f, aoStrength: 0.85f,
                    albedoVar: 0.88f, rimColor: warmRim, rimStrength: concreteRimStr);

                upgraded += ApplyWorldPbrMaterial($"{folder}/Mat_Arena_DarkSteel.mat", pbrShader, steelSet,
                    triplanarScale: 0.14f, bumpScale: 1.30f, metMul: 0.78f, smoothMul: 0.64f, aoStrength: 0.85f,
                    albedoVar: 0.85f, rimColor: coolRim, rimStrength: steelRimStr);

                upgraded += ApplyWorldPbrMaterial($"{folder}/Mat_Arena_BronzeSteel.mat", pbrShader, steelSet,
                    triplanarScale: 0.14f, bumpScale: 1.30f, metMul: 0.76f, smoothMul: 0.62f, aoStrength: 0.85f,
                    albedoVar: 0.85f, rimColor: warmRim, rimStrength: steelRimStr);
            }

            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
            {
                Debug.Log($"[AirCroftPbrTextureGenerator] Phase 15B complete: generated 2 seamless 1024x1024 city PBR sets in '{CityTexDir}' and upgraded {upgraded} architectural materials across Night, Day, and Sunset.");
            }
        }

        private static int ApplyWorldPbrMaterial(
            string matPath,
            Shader pbrShader,
            PbrTexSet set,
            float triplanarScale,
            float bumpScale,
            float metMul,
            float smoothMul,
            float aoStrength,
            float albedoVar,
            Color rimColor,
            float rimStrength)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null)
            {
                Debug.LogWarning($"[AirCroftPbrTextureGenerator] City material not found: {matPath}");
                return 0;
            }

            Color baseCol = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.gray;
            Color emisCol = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;

            mat.shader = pbrShader;
            mat.SetColor("_BaseColor", baseCol);
            mat.SetColor("_EmissionColor", emisCol);
            mat.SetTexture("_BaseMap", set.Albedo);
            mat.SetTexture("_BumpMap", set.Normal);
            mat.SetTexture("_MaskMap", set.Mask);

            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_Metallic", metMul);
            mat.SetFloat("_Smoothness", smoothMul);
            mat.SetFloat("_OcclusionStrength", aoStrength);
            mat.SetFloat("_AlbedoVariation", albedoVar);
            mat.SetColor("_EdgeWearColor", rimColor);
            mat.SetFloat("_EdgeWearStrength", rimStrength);
            mat.SetFloat("_CoordSpace", 1f); // World Space so 20m plazas and 300m supertalls share exact architectural panel scale!
            mat.SetFloat("_TriplanarScale", triplanarScale);
            mat.SetFloat("_TriplanarSharpness", 6.0f);
            mat.SetFloat("_AeroSeamStrength", 0f);
            mat.enableInstancing = true;

            EditorUtility.SetDirty(mat);
            return 1;
        }

        [MenuItem("AirCroft/Assets/Phase 15C: Apply Jet Aero Finish + Building Wall PBR")]
        public static void RunPhase15CMenu()
        {
            GenerateAndApplyJetPbr(logSummary: true);
            GenerateAndApplyCityPbr(logSummary: true);
            ApplyBuildingCurtainWallPbr(logSummary: true);
            AirCroftAssetIntegration.BuildShowcaseMenu();
            AirCroftPbrShowcaseBuilder.BuildPbrShowcaseScene(logSummary: true);
        }

        public static void ApplyBuildingCurtainWallPbr(bool logSummary = true)
        {
            PbrTexSet concreteSet = ReloadSetFrom(CityTexDir, "Tex_CityConcrete");
            PbrTexSet steelSet    = ReloadSetFrom(CityTexDir, "Tex_CitySteel");
            if (concreteSet.Albedo == null || steelSet.Albedo == null)
            {
                GenerateAndApplyCityPbr(logSummary: false);
                concreteSet = ReloadSetFrom(CityTexDir, "Tex_CityConcrete");
                steelSet    = ReloadSetFrom(CityTexDir, "Tex_CitySteel");
            }

            string[] themeFolders =
            {
                "Assets/Materials/CyberArena",
                "Assets/Materials/CyberArena_Day",
                "Assets/Materials/CyberArena_Sunset"
            };

            int wired = 0;
            for (int t = 0; t < themeFolders.Length; t++)
            {
                string folder = themeFolders[t];
                // Concrete piers/spandrels on Crimson & Gold towers; ribbed metal piers/spandrels on Cyan & Violet tech towers
                wired += WireBuildingFacadeMat($"{folder}/Mat_Building_Crimson.mat", concreteSet, tileScale: 0.095f, bumpScale: 1.45f, texStrength: 0.92f);
                wired += WireBuildingFacadeMat($"{folder}/Mat_Building_Gold.mat",    concreteSet, tileScale: 0.095f, bumpScale: 1.45f, texStrength: 0.92f);
                wired += WireBuildingFacadeMat($"{folder}/Mat_Building_Cyan.mat",    steelSet,    tileScale: 0.135f, bumpScale: 1.35f, texStrength: 0.88f);
                wired += WireBuildingFacadeMat($"{folder}/Mat_Building_Violet.mat",  steelSet,    tileScale: 0.135f, bumpScale: 1.35f, texStrength: 0.88f);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
                Debug.Log($"[AirCroftPbrTextureGenerator] Phase 15C: wired Concrete & Steel PBR wall maps into {wired} CyberBuilding curtain-wall materials across Night, Day, and Sunset.");
        }

        private static int WireBuildingFacadeMat(string matPath, PbrTexSet set, float tileScale, float bumpScale, float texStrength)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat == null) return 0;

            if (mat.HasProperty("_WallBaseMap"))     mat.SetTexture("_WallBaseMap", set.Albedo);
            if (mat.HasProperty("_WallBumpMap"))     mat.SetTexture("_WallBumpMap", set.Normal);
            if (mat.HasProperty("_WallMaskMap"))     mat.SetTexture("_WallMaskMap", set.Mask);
            if (mat.HasProperty("_WallTileScale"))   mat.SetFloat("_WallTileScale", tileScale);
            if (mat.HasProperty("_WallBumpScale"))   mat.SetFloat("_WallBumpScale", bumpScale);
            if (mat.HasProperty("_WallTexStrength")) mat.SetFloat("_WallTexStrength", texStrength);
            EditorUtility.SetDirty(mat);
            return 1;
        }

        public static void GenerateAndApplyJetPbr(bool logSummary = true)
        {
            Shader pbrShader = Shader.Find(StylizedPbrShaderName);
            if (pbrShader == null)
            {
                Debug.LogError($"[AirCroftPbrTextureGenerator] Shader '{StylizedPbrShaderName}' not found. Ensure Assets/Shaders/AirCroft_StylizedPBR.shader compiled cleanly.");
                return;
            }

            Directory.CreateDirectory(JetTexDir);

            // 1. Generate 4 jet-specific seamless PBR sets (NO brick grids — sleek aerospace brushed composite!)
            GenerateAerospaceCompositeSet();
            GenerateCarbonWeaveSet();
            GenerateCanopyGlassSet();
            GenerateBrushedNozzleSet();

            AssetDatabase.Refresh();

            PbrTexSet aeroSet   = ReloadSet("Tex_JetAero");
            PbrTexSet carbonSet = ReloadSet("Tex_JetCarbon");
            PbrTexSet canopySet = ReloadSet("Tex_JetCanopy");
            PbrTexSet nozzleSet = ReloadSet("Tex_JetNozzle");

            // 2. Apply sleek aerospace PBR + subtle symmetric aircraft seams to all 3 playable jets
            int upgraded = 0;

            // --- CyberJet Mk.I (Crimson / Dark Titanium / Gold Canopy / Copper Nozzles) ---
            upgraded += ApplyJetPbrMaterial("Mat_CyberJet_ArmorDark", pbrShader, aeroSet,
                triplanarScale: 0.72f, bumpScale: 0.55f, metMul: 0.76f, smoothMul: 0.80f, aoStrength: 0.45f,
                albedoVar: 0.42f, rimColor: new Color(1.0f, 0.46f, 0.32f, 1f), rimStrength: 0.24f, aeroSeamStrength: 0.34f);

            upgraded += ApplyJetPbrMaterial("Mat_CyberJet_Titanium", pbrShader, carbonSet,
                triplanarScale: 2.2f, bumpScale: 0.65f, metMul: 0.88f, smoothMul: 0.66f, aoStrength: 0.65f,
                albedoVar: 0.50f, rimColor: new Color(0.65f, 0.78f, 0.92f, 1f), rimStrength: 0.16f, aeroSeamStrength: 0.0f);

            upgraded += ApplyJetPbrMaterial("Mat_CyberJet_CanopyGold", pbrShader, canopySet,
                triplanarScale: 1.4f, bumpScale: 0.12f, metMul: 0.94f, smoothMul: 0.96f, aoStrength: 0.15f,
                albedoVar: 0.20f, rimColor: new Color(1.0f, 0.88f, 0.42f, 1f), rimStrength: 0.35f, aeroSeamStrength: 0.0f);

            upgraded += ApplyJetPbrMaterial("Mat_CyberJet_NozzleCopper", pbrShader, nozzleSet,
                triplanarScale: 1.85f, bumpScale: 1.15f, metMul: 0.95f, smoothMul: 0.56f, aoStrength: 0.78f,
                albedoVar: 0.75f, rimColor: new Color(1.0f, 0.55f, 0.22f, 1f), rimStrength: 0.20f, aeroSeamStrength: 0.0f);

            // --- CyberJet Mk-II (Pearl Ceramic White / Graphite / Teal Canopy) ---
            upgraded += ApplyJetPbrMaterial("Mat_CyberJet2_ArmorWhite", pbrShader, aeroSet,
                triplanarScale: 0.72f, bumpScale: 0.48f, metMul: 0.28f, smoothMul: 0.84f, aoStrength: 0.38f,
                albedoVar: 0.34f, rimColor: new Color(0.45f, 0.96f, 1.0f, 1f), rimStrength: 0.20f, aeroSeamStrength: 0.32f);

            upgraded += ApplyJetPbrMaterial("Mat_CyberJet2_Graphite", pbrShader, carbonSet,
                triplanarScale: 2.3f, bumpScale: 0.65f, metMul: 0.84f, smoothMul: 0.64f, aoStrength: 0.68f,
                albedoVar: 0.50f, rimColor: new Color(0.35f, 0.88f, 1.0f, 1f), rimStrength: 0.18f, aeroSeamStrength: 0.0f);

            upgraded += ApplyJetPbrMaterial("Mat_CyberJet2_CanopyTeal", pbrShader, canopySet,
                triplanarScale: 1.4f, bumpScale: 0.12f, metMul: 0.88f, smoothMul: 0.96f, aoStrength: 0.15f,
                albedoVar: 0.20f, rimColor: new Color(0.28f, 0.96f, 1.0f, 1f), rimStrength: 0.36f, aeroSeamStrength: 0.0f);

            // --- Stealth Wing (Obsidian Matte-Satin Stealth Composite / Cobalt Trim) ---
            upgraded += ApplyJetPbrMaterial("Mat_StealthWing_Hull", pbrShader, aeroSet,
                triplanarScale: 0.85f, bumpScale: 0.52f, metMul: 0.62f, smoothMul: 0.56f, aoStrength: 0.48f,
                albedoVar: 0.45f, rimColor: new Color(0.36f, 0.72f, 1.0f, 1f), rimStrength: 0.28f, aeroSeamStrength: 0.36f);

            upgraded += ApplyJetPbrMaterial("Mat_StealthWing_Trim", pbrShader, carbonSet,
                triplanarScale: 2.3f, bumpScale: 0.68f, metMul: 0.84f, smoothMul: 0.64f, aoStrength: 0.68f,
                albedoVar: 0.50f, rimColor: new Color(0.35f, 0.78f, 1.0f, 1f), rimStrength: 0.24f, aeroSeamStrength: 0.0f);

            AirCroftJetVariantsSetup.BuildAllPlayableJets(logSummary: false);
            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: false);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
                Debug.Log($"[AirCroftPbrTextureGenerator] Phase 15C: generated sleek aerospace composite PBR ('Tex_JetAero') and upgraded {upgraded} jet materials.");
        }

        private static int ApplyJetPbrMaterial(
            string matName,
            Shader pbrShader,
            PbrTexSet set,
            float triplanarScale,
            float bumpScale,
            float metMul,
            float smoothMul,
            float aoStrength,
            float albedoVar,
            Color rimColor,
            float rimStrength,
            float aeroSeamStrength)
        {
            string path = $"{MatDir}/{matName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Debug.LogWarning($"[AirCroftPbrTextureGenerator] Material not found: {path}");
                return 0;
            }

            // Preserve existing BaseColor and EmissionColor before switching shaders
            Color baseCol = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
            Color emisCol = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;

            mat.shader = pbrShader;
            mat.SetColor("_BaseColor", baseCol);
            mat.SetColor("_EmissionColor", emisCol);
            mat.SetTexture("_BaseMap", set.Albedo);
            mat.SetTexture("_BumpMap", set.Normal);
            mat.SetTexture("_MaskMap", set.Mask);

            mat.SetFloat("_BumpScale", bumpScale);
            mat.SetFloat("_Metallic", metMul);
            mat.SetFloat("_Smoothness", smoothMul);
            mat.SetFloat("_OcclusionStrength", aoStrength);
            mat.SetFloat("_AlbedoVariation", albedoVar);
            mat.SetColor("_EdgeWearColor", rimColor);
            mat.SetFloat("_EdgeWearStrength", rimStrength);
            mat.SetFloat("_CoordSpace", 0f); // Object Space so grain & symmetric seams stay locked to the jet
            mat.SetFloat("_TriplanarScale", triplanarScale);
            mat.SetFloat("_TriplanarSharpness", 5.5f);
            mat.SetFloat("_AeroSeamStrength", aeroSeamStrength);
            mat.enableInstancing = true;

            EditorUtility.SetDirty(mat);
            return 1;
        }

        // =========================================================================
        // 1. SLEEK AEROSPACE BRUSHED COMPOSITE (NO brick grid — directional micro-grain + satin RAM sheen)
        // =========================================================================
        private static PbrTexSet GenerateAerospaceCompositeSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;

                    // Fine aerospace brushed aluminum/titanium streaks + subtle broad stealth-coating sheen clouds
                    float fineBrush  = TileableBrushNoise(u, v, 8, 96) * 0.055f;
                    float microGrain = TileableValueNoise(u, v, 48) * 0.022f;
                    float broadSheen = TileableValueNoise(u, v, 6) * 0.065f;
                    float midSheen   = TileableValueNoise(u, v, 14) * 0.032f;

                    int idx = y * TexSize + x;
                    height[idx] = Mathf.Clamp01(0.55f + fineBrush + microGrain + midSheen * 0.5f);

                    float tone = Mathf.Clamp(0.98f + broadSheen * 0.65f + fineBrush * 0.45f, 0.86f, 1.06f);
                    albedo[idx] = new Color(tone, tone, tone, 1f);

                    // Mask: smooth satin composite with subtle roughness variation so light rolls organically across wings
                    float met    = Mathf.Clamp01(0.92f + broadSheen * 0.45f);
                    float ao     = Mathf.Clamp01(0.94f + microGrain * 0.8f);
                    float wear   = Mathf.Clamp01(0.50f + broadSheen * 0.55f);
                    float smooth = Mathf.Clamp01(0.86f + broadSheen * 1.15f + fineBrush * 0.8f);
                    mask[idx] = new Color(met, ao, wear, smooth);
                }
            }

            return SavePbrSet(JetTexDir, "Tex_JetAero", albedo, height, mask, normalStrength: 2.2f);
        }

        // =========================================================================
        // 2. CARBON WEAVE / GRAPHITE TRIM (Micro diagonal carbon weave + structural ribs)
        // =========================================================================
        private static PbrTexSet GenerateCarbonWeaveSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            const float cells = 64f;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;

                    // 2x2 twill carbon fiber weave
                    float gx = u * cells;
                    float gy = v * cells;
                    int ix = Mathf.FloorToInt(gx);
                    int iy = Mathf.FloorToInt(gy);
                    float fx = gx - ix;
                    float fy = gy - iy;

                    int twill = (ix + iy) % 4;
                    bool warp = twill < 2;
                    float fiberProfile = warp
                        ? Mathf.Sin(fx * Mathf.PI) * (0.78f + 0.22f * Mathf.Sin(fy * Mathf.PI))
                        : Mathf.Sin(fy * Mathf.PI) * (0.78f + 0.22f * Mathf.Sin(fx * Mathf.PI));

                    // Structural maintenance rib seam every 0.5 tile
                    float ribU = Mathf.Min(Mathf.Abs(u - 0.5f), Mathf.Min(u, 1f - u));
                    float ribSeam = 1.0f - SmoothStep(0.003f, 0.008f, ribU);

                    int idx = y * TexSize + x;
                    float h = 0.45f + fiberProfile * 0.32f - ribSeam * 0.38f;
                    height[idx] = Mathf.Clamp01(h);

                    float tone = Mathf.Clamp(0.84f + fiberProfile * 0.22f - ribSeam * 0.24f, 0.55f, 1.08f);
                    albedo[idx] = new Color(tone, tone, tone, 1f);

                    float met = Mathf.Clamp01(0.86f + (warp ? 0.08f : -0.06f) - ribSeam * 0.4f);
                    float ao = Mathf.Clamp01(0.76f + fiberProfile * 0.24f - ribSeam * 0.55f);
                    float wear = Mathf.Clamp01(0.50f + (warp ? 0.12f : 0f));
                    float smooth = Mathf.Clamp01(0.72f + (warp ? 0.18f : -0.10f) - ribSeam * 0.45f);
                    mask[idx] = new Color(met, ao, wear, smooth);
                }
            }

            return SavePbrSet("Tex_JetCarbon", albedo, height, mask, normalStrength: 3.0f);
        }

        // =========================================================================
        // 3. POLARIZED CANOPY GLASS (Ultra-smooth radar-reflective micro-hex tint)
        // =========================================================================
        private static PbrTexSet GenerateCanopyGlassSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            const float freq = 28f;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;

                    // Subtle geometric cockpit frame micro-mesh
                    float g1 = Mathf.Abs(Mathf.Sin((u + v) * freq * Mathf.PI));
                    float g2 = Mathf.Abs(Mathf.Sin((u - v) * freq * Mathf.PI));
                    float gridLine = 1.0f - SmoothStep(0.03f, 0.10f, Mathf.Min(g1, g2));

                    // Faint canopy curvature wave
                    float sheenWave = 0.5f + 0.5f * Mathf.Sin(u * Mathf.PI * 2f) * Mathf.Cos(v * Mathf.PI * 2f);

                    int idx = y * TexSize + x;
                    height[idx] = Mathf.Clamp01(0.55f - gridLine * 0.14f);

                    float tone = Mathf.Clamp(0.95f + sheenWave * 0.08f - gridLine * 0.08f, 0.80f, 1.05f);
                    albedo[idx] = new Color(tone, tone, tone, 1f);

                    float met = 0.96f;
                    float ao = 1.0f - gridLine * 0.18f;
                    float wear = 0.55f + sheenWave * 0.15f;
                    float smooth = Mathf.Clamp01(0.96f - gridLine * 0.16f);
                    mask[idx] = new Color(met, ao, wear, smooth);
                }
            }

            return SavePbrSet("Tex_JetCanopy", albedo, height, mask, normalStrength: 1.4f);
        }

        // =========================================================================
        // 4. BRUSHED TURBINE NOZZLE (Anisotropic heat-blued metal slats & scorch bands)
        // =========================================================================
        private static PbrTexSet GenerateBrushedNozzleSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            const int slats = 16;
            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;

                    float slatPos = (u * slats) % 1f;
                    float slatEdge = Mathf.Min(slatPos, 1f - slatPos);
                    float groove = 1.0f - SmoothStep(0.02f, 0.08f, slatEdge);

                    float bandPos = (v * 4f) % 1f;
                    float bandEdge = Mathf.Min(bandPos, 1f - bandPos);
                    float ringGroove = 1.0f - SmoothStep(0.015f, 0.05f, bandEdge);

                    float brushed = TileableBrushNoise(v, u, 48, 8) * 0.12f;
                    float scorch = 0.85f + 0.15f * Mathf.Sin(v * Mathf.PI * 2f);

                    int idx = y * TexSize + x;
                    float h = 0.60f + brushed - groove * 0.42f - ringGroove * 0.25f;
                    height[idx] = Mathf.Clamp01(h);

                    float tone = Mathf.Clamp(scorch * (0.94f + brushed * 0.7f - groove * 0.30f), 0.45f, 1.08f);
                    albedo[idx] = new Color(tone, tone, tone, 1f);

                    float met = Mathf.Clamp01(0.98f - groove * 0.35f);
                    float ao = Mathf.Clamp01(1.0f - groove * 0.65f - ringGroove * 0.45f);
                    float wear = Mathf.Clamp01(0.55f + (1f - groove) * 0.22f);
                    float smooth = Mathf.Clamp01(0.75f + brushed * 1.2f - groove * 0.45f);
                    mask[idx] = new Color(met, ao, wear, smooth);
                }
            }

            return SavePbrSet(JetTexDir, "Tex_JetNozzle", albedo, height, mask, normalStrength: 4.0f);
        }

        // =========================================================================
        // 5. BRUTALIST ARCHITECTURAL CONCRETE PANELS (Precast slabs, formwork tie-rods, subtle aggregate)
        // =========================================================================
        private static PbrTexSet GenerateArchitecturalConcreteSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            // Clean precast architectural panel grid (4 horizontal x 3 vertical slabs per tile)
            float[] vCuts = { 0.0f, 0.25f, 0.50f, 0.75f, 1.0f };
            float[] hCuts = { 0.0f, 0.3333f, 0.6667f, 1.0f };

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                int row = FindBand(v, hCuts, out float vLocal, out float vDistEdge);

                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float uStagger = (u + (row % 2 == 1 ? 0.125f : 0f)) % 1f;
                    int col = FindBand(uStagger, vCuts, out float uLocal, out float uDistEdge);

                    float slabHash = Hash(col * 43 + row * 19 + 101);
                    float edgeDist = Mathf.Min(uDistEdge, vDistEdge);

                    // Deep architectural expansion joint + crisp chamfered concrete edge
                    float seamWidth = 0.0055f;
                    float bevelWidth = 0.015f;
                    float seamDepth = 1.0f - SmoothStep(seamWidth * 0.4f, seamWidth, edgeDist);
                    float bevelEdge = (1.0f - SmoothStep(seamWidth, bevelWidth, edgeDist)) * (1.0f - seamDepth);

                    // Formwork tie-rod cone holes (2x2 symmetrically placed inside each slab)
                    float tieHole = 0f;
                    float dTieU = Mathf.Min(Mathf.Abs(uLocal - 0.18f), Mathf.Abs(uLocal - 0.82f));
                    float dTieV = Mathf.Min(Mathf.Abs(vLocal - 0.24f), Mathf.Abs(vLocal - 0.76f));
                    float tieDist = Mathf.Sqrt(dTieU * dTieU + dTieV * dTieV);
                    if (tieDist < 0.022f)
                        tieHole = (1.0f - SmoothStep(0.007f, 0.018f, tieDist)) * 0.55f;

                    // Multi-octave seamless mineral concrete grain + subtle vertical rain-streak weathering
                    float broadNoise = TileableValueNoise(u, v, 8) * 0.075f;
                    float medNoise   = TileableValueNoise(u, v, 24) * 0.045f;
                    float fineGrain  = TileableValueNoise(u, v, 64) * 0.022f;
                    float rainStreak = TileableBrushNoise(v, u, 4, 28) * 0.040f * (1f - vLocal * 0.45f);

                    int idx = y * TexSize + x;
                    float h = 0.62f + (slabHash - 0.5f) * 0.05f + broadNoise + medNoise + fineGrain - seamDepth * 0.50f - tieHole * 0.34f;
                    height[idx] = Mathf.Clamp01(h);

                    float tone = 0.96f + (slabHash - 0.5f) * 0.14f + broadNoise * 0.9f + medNoise * 0.6f + rainStreak - seamDepth * 0.34f - tieHole * 0.22f;
                    tone = Mathf.Clamp(tone, 0.45f, 1.08f);
                    albedo[idx] = new Color(tone, tone, tone, 1f);

                    // Mask: matte concrete with subtle satin/damp patches + strong seam AO
                    float met = Mathf.Clamp01(0.28f - seamDepth * 0.25f);
                    float ao  = Mathf.Clamp01(1.0f - seamDepth * 0.75f - tieHole * 0.50f - bevelEdge * 0.15f);
                    float wear = Mathf.Clamp01(0.50f + bevelEdge * 0.36f - seamDepth * 0.30f);
                    float smooth = Mathf.Clamp01(0.66f + broadNoise * 1.4f + (slabHash - 0.5f) * 0.18f - seamDepth * 0.45f);
                    mask[idx] = new Color(met, ao, wear, smooth);
                }
            }

            return SavePbrSet(CityTexDir, "Tex_CityConcrete", albedo, height, mask, normalStrength: 5.2f);
        }

        // =========================================================================
        // 6. RIBBED STRUCTURAL STEEL & GIRDERS (Bridges, trusses, tower crowns, dark/bronze steel)
        // =========================================================================
        private static PbrTexSet GenerateStructuralSteelSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            const int ribs = 12;
            const int tiers = 4;

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                float tierFrac = (v * tiers) % 1f;
                int tierIdx = Mathf.FloorToInt(v * tiers);
                float tierEdge = Mathf.Min(tierFrac, 1f - tierFrac);
                float crossBeam = 1.0f - SmoothStep(0.03f, 0.075f, tierEdge);
                float crossGroove = 1.0f - SmoothStep(0.008f, 0.022f, tierEdge);

                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;
                    float ribFrac = (u * ribs) % 1f;
                    int ribIdx = Mathf.FloorToInt(u * ribs);
                    float ribEdge = Mathf.Min(ribFrac, 1f - ribFrac);

                    // Raised trapezoidal architectural steel flute profile
                    float flute = SmoothStep(0.08f, 0.22f, ribEdge);
                    float panelHash = Hash(ribIdx * 29 + tierIdx * 53 + 17);
                    float brushed = TileableBrushNoise(u, v, 40, 8) * 0.055f + TileableValueNoise(u, v, 18) * 0.03f;

                    // Structural bolt heads along horizontal cross-beam flange
                    float bolt = 0f;
                    if (crossBeam > 0.25f)
                    {
                        float bU = Mathf.Abs(ribFrac - 0.5f);
                        float bV = Mathf.Abs(tierEdge - 0.048f);
                        float bDist = Mathf.Sqrt(bU * bU * 0.35f + bV * bV * 3.5f);
                        if (bDist < 0.09f)
                            bolt = (1.0f - SmoothStep(0.03f, 0.08f, bDist)) * 0.35f;
                    }

                    int idx = y * TexSize + x;
                    float h = 0.42f + flute * 0.32f + crossBeam * 0.16f + bolt * 0.20f + brushed - crossGroove * 0.36f;
                    height[idx] = Mathf.Clamp01(h);

                    float tone = 0.88f + flute * 0.14f + (panelHash - 0.5f) * 0.10f + brushed * 0.6f + bolt * 0.12f - crossGroove * 0.30f;
                    tone = Mathf.Clamp(tone, 0.46f, 1.08f);
                    albedo[idx] = new Color(tone, tone, tone, 1f);

                    float met = Mathf.Clamp01(0.92f + flute * 0.06f - crossGroove * 0.45f);
                    float ao  = Mathf.Clamp01(0.74f + flute * 0.26f - crossGroove * 0.60f);
                    float wear = Mathf.Clamp01(0.50f + crossBeam * 0.25f + bolt * 0.35f);
                    float smooth = Mathf.Clamp01(0.72f + flute * 0.18f + brushed * 1.1f - crossGroove * 0.42f);
                    mask[idx] = new Color(met, ao, wear, smooth);
                }
            }

            return SavePbrSet(CityTexDir, "Tex_CitySteel", albedo, height, mask, normalStrength: 4.8f);
        }

        // =========================================================================
        // PHASE 16B.2: NEON TRIM HDR OVERHAUL + EMISSION FIX + 1024px WET ASPHALT PBR
        // =========================================================================
        [MenuItem("AirCroft/Assets/Phase 16B.2: Upgrade Neon Emissions, Windows & PBR Roads (Showcase-First)")]
        public static void RunPhase16B2UpgradeMenu()
        {
            RunPhase16B2Upgrade(logSummary: true);
        }

        public static void RunPhase16B2Upgrade(bool logSummary = true)
        {
            Directory.CreateDirectory(CityTexDir);

            // 1. Generate seamless 1024x1024 PBR Asphalt texture set (aggregate grit, tar cracks, tire-rut puddle basins)
            GenerateAsphaltPbrSet();
            AssetDatabase.Refresh();
            PbrTexSet asphaltSet = ReloadSetFrom(CityTexDir, "Tex_CityAsphalt");

            // 2. Wire PBR Asphalt textures & calibrated wetness onto all 12 road materials (Night/Day/Sunset)
            int roadsUpdated = ApplyAsphaltPbrToRoadMaterials(asphaltSet);

            // 3. Upgrade all 12 architectural Mat_Arena_Trim* materials to AirCroft/NeonTrim (incandescent core + lush HDR bloom!)
            int trimsUpgraded = UpgradeArchitecturalNeonTrims();

            // 4. Repair stripped _EMISSION keyword (clear EmissiveIsBlack) across all jet & ordnance emissive materials
            int emissivesRepaired = RepairStrippedEmissionKeywords("Assets/Materials/CyberAssets");

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 5. Showcase-First: rebuild ONLY AssetShowcase.unity & PbrShowcase.unity (leave Victoria Bay arenas untouched)
            AirCroftAssetIntegration.BuildShowcaseMenu();
            AirCroftPbrShowcaseBuilder.BuildPbrShowcaseScene(logSummary: true);

            if (logSummary)
            {
                Debug.Log($"[AirCroftPbrTextureGenerator] Phase 16B.2 Showcase-First complete: Generated 1024px Asphalt PBR, updated {roadsUpdated} road mats, upgraded {trimsUpgraded} NeonTrim mats, repaired {emissivesRepaired} emissive jet/ordnance mats, and refreshed PbrShowcase & AssetShowcase.");
            }
        }

        private static PbrTexSet GenerateAsphaltPbrSet()
        {
            float[] height = new float[TexSize * TexSize];
            Color[] albedo = new Color[TexSize * TexSize];
            Color[] mask   = new Color[TexSize * TexSize];

            for (int y = 0; y < TexSize; y++)
            {
                float v = (float)y / TexSize;
                for (int x = 0; x < TexSize; x++)
                {
                    float u = (float)x / TexSize;

                    // Multi-octave crushed basalt/granite tarmac aggregate (fine sparkle + medium stone + macro patch)
                    float gFine   = TileableValueNoise(u, v, 160);
                    float gMed    = TileableValueNoise(u, v, 64);
                    float gCoarse = TileableValueNoise(u, v, 20);
                    float gMacro  = TileableValueNoise(u, v, 6);

                    // Subtle organic puddle basin field (smooth multi-octave — zero blocky grid squares!)
                    float basinA = TileableValueNoise(u, v, 3) * 0.5f + 0.5f;
                    float basinB = TileableValueNoise(u + 0.37f, v + 0.19f, 7) * 0.5f + 0.5f;
                    float basinC = TileableValueNoise(u + 0.11f, v + 0.63f, 14) * 0.5f + 0.5f;
                    float puddleBasin = Mathf.Clamp01(basinA * 0.55f + basinB * 0.32f + basinC * 0.13f);

                    // Subtle organic tar-sealed bitumen cracks (domain-warped ridge lines)
                    float warpU = u + TileableValueNoise(u, v, 8) * 0.045f;
                    float warpV = v + TileableValueNoise(u + 0.5f, v + 0.25f, 8) * 0.045f;
                    float crackFieldA = Mathf.Abs(TileableValueNoise(warpU, warpV, 5));
                    float crackFieldB = Mathf.Abs(TileableValueNoise(warpU * 1.0f + 0.31f, warpV * 1.0f + 0.71f, 9));
                    float crackA = 1.0f - SmoothStep(0.012f, 0.032f, crackFieldA);
                    float crackB = (1.0f - SmoothStep(0.008f, 0.024f, crackFieldB)) * 0.65f;
                    float tarCrack = Mathf.Clamp01(Mathf.Max(crackA, crackB) * 0.75f);

                    // Longitudinal asphalt paving joint seam down center of tile
                    float jointDist = Mathf.Abs(u - 0.5f);
                    float paveJoint = (1.0f - SmoothStep(0.003f, 0.011f, jointDist)) * 0.55f;

                    float aggregate = gFine * 0.48f + gMed * 0.34f + gCoarse * 0.18f;
                    int idx = y * TexSize + x;

                    float h = 0.52f + aggregate * 0.26f + gMacro * 0.06f - tarCrack * 0.16f - paveJoint * 0.12f;
                    height[idx] = Mathf.Clamp01(h);

                    // Mineral speckle variation (bright quartz flecks + dark bitumen binder + dark tar cracks)
                    float speck = gFine > 0.58f ? 0.14f : (gFine < -0.55f ? -0.10f : 0f);
                    float tone = 0.90f + aggregate * 0.16f + gMacro * 0.08f + speck - tarCrack * 0.42f - paveJoint * 0.22f;
                    tone = Mathf.Clamp(tone, 0.32f, 1.18f);
                    albedo[idx] = new Color(tone, tone * 0.995f, tone * 1.01f, 1f);

                    // Mask: R=Wear, G=MicroAO, B=PuddleBasin, A=Smoothness (tar cracks are slightly glossier bitumen)
                    float wear   = Mathf.Clamp01(0.45f + gCoarse * 0.20f + gMacro * 0.18f);
                    float ao     = Mathf.Clamp01(0.88f + aggregate * 0.18f - tarCrack * 0.35f - paveJoint * 0.25f);
                    float smooth = Mathf.Clamp01(0.32f + tarCrack * 0.42f + (1.0f - Mathf.Abs(aggregate)) * 0.15f + puddleBasin * 0.12f);
                    mask[idx] = new Color(wear, ao, puddleBasin, smooth);
                }
            }

            return SavePbrSet(CityTexDir, "Tex_CityAsphalt", albedo, height, mask, normalStrength: 6.2f);
        }

        private static int ApplyAsphaltPbrToRoadMaterials(PbrTexSet asphaltSet)
        {
            if (asphaltSet.Albedo == null || asphaltSet.Normal == null || asphaltSet.Mask == null)
                return 0;

            string[] themeFolders =
            {
                "Assets/Materials/CyberArena",
                "Assets/Materials/CyberArena_Day",
                "Assets/Materials/CyberArena_Sunset"
            };
            string[] roadNames =
            {
                "Mat_RoadRibbon_Cyan",
                "Mat_RoadRibbon_Crimson",
                "Mat_RoadRibbon_Gold",
                "Mat_RoadRibbon_Violet"
            };

            int count = 0;
            for (int t = 0; t < themeFolders.Length; t++)
            {
                bool isNight  = t == 0;
                bool isDay    = t == 1;
                float wetness = isDay ? 0.38f : (isNight ? 0.72f : 0.56f);
                float iblRefl = isDay ? 1.15f : (isNight ? 1.55f : 1.35f);

                for (int r = 0; r < roadNames.Length; r++)
                {
                    string path = $"{themeFolders[t]}/{roadNames[r]}.mat";
                    Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null) continue;

                    if (mat.HasProperty("_AsphaltBaseMap"))   mat.SetTexture("_AsphaltBaseMap", asphaltSet.Albedo);
                    if (mat.HasProperty("_AsphaltBumpMap"))   mat.SetTexture("_AsphaltBumpMap", asphaltSet.Normal);
                    if (mat.HasProperty("_AsphaltMaskMap"))   mat.SetTexture("_AsphaltMaskMap", asphaltSet.Mask);
                    if (mat.HasProperty("_AsphaltTileScale")) mat.SetFloat("_AsphaltTileScale", 0.14f);
                    if (mat.HasProperty("_AsphaltBumpScale")) mat.SetFloat("_AsphaltBumpScale", 1.55f);
                    if (mat.HasProperty("_Wetness"))          mat.SetFloat("_Wetness", wetness);
                    if (mat.HasProperty("_IblReflection"))    mat.SetFloat("_IblReflection", iblRefl);

                    // Calibrate crisp HDR traffic lights & curb neon per time-of-day
                    if (mat.HasProperty("_TrafficHead"))
                        mat.SetColor("_TrafficHead", isDay ? new Color(1.3f, 1.1f, 0.65f) : new Color(2.4f, 1.75f, 0.72f));
                    if (mat.HasProperty("_TrafficTail"))
                        mat.SetColor("_TrafficTail", isDay ? new Color(1.4f, 0.24f, 0.28f) : new Color(2.6f, 0.20f, 0.30f));

                    EditorUtility.SetDirty(mat);
                    count++;
                }
            }
            return count;
        }

        public static int UpgradeArchitecturalNeonTrims()
        {
            Shader neonShader = Shader.Find(NeonTrimShaderName);
            if (neonShader == null)
            {
                Debug.LogError($"[AirCroftPbrTextureGenerator] Shader '{NeonTrimShaderName}' not found.");
                return 0;
            }

            string[] themeFolders =
            {
                "Assets/Materials/CyberArena",
                "Assets/Materials/CyberArena_Day",
                "Assets/Materials/CyberArena_Sunset"
            };

            (string name, Color neonCol, Color coreCol)[] trims =
            {
                ("Mat_Arena_TrimCyan",    new Color(0.10f, 0.92f, 1.00f, 1f), new Color(0.92f, 1.00f, 1.00f, 1f)),
                ("Mat_Arena_TrimCrimson", new Color(1.00f, 0.14f, 0.40f, 1f), new Color(1.00f, 0.90f, 0.94f, 1f)),
                ("Mat_Arena_TrimGold",    new Color(1.00f, 0.80f, 0.08f, 1f), new Color(1.00f, 0.98f, 0.86f, 1f)),
                ("Mat_Arena_TrimViolet",  new Color(0.74f, 0.20f, 1.00f, 1f), new Color(0.96f, 0.88f, 1.00f, 1f))
            };

            int count = 0;
            for (int t = 0; t < themeFolders.Length; t++)
            {
                bool isNight  = t == 0;
                bool isDay    = t == 1;
                float intensity = isNight ? 3.4f : (isDay ? 1.45f : 2.5f);
                float coreMix   = isNight ? 0.44f : (isDay ? 0.30f : 0.38f);

                for (int i = 0; i < trims.Length; i++)
                {
                    string path = $"{themeFolders[t]}/{trims[i].name}.mat";
                    Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null) continue;

                    mat.shader = neonShader;
                    mat.SetColor("_BaseColor", trims[i].neonCol);
                    mat.SetColor("_CoreColor", trims[i].coreCol);
                    mat.SetColor("_HousingColor", isDay ? new Color(0.14f, 0.16f, 0.20f, 1f) : new Color(0.04f, 0.045f, 0.065f, 1f));
                    mat.SetFloat("_EmissionIntensity", intensity);
                    mat.SetFloat("_CoreWhiteMix", coreMix);
                    mat.SetFloat("_CoreSharpness", 1.45f);
                    mat.SetFloat("_SegmentLength", 2.6f);
                    mat.SetFloat("_SegmentStrength", 0.35f);
                    mat.SetFloat("_PulseSpeed", 1.4f);
                    mat.SetFloat("_PulseAmp", isDay ? 0.02f : 0.06f);
                    mat.enableInstancing = true;
                    EditorUtility.SetDirty(mat);
                    count++;
                }
            }
            return count;
        }

        // =========================================================================
        // PHASE 16B.3: GROUND & HANGAR DECK PBR OVERHAUL (CONCRETE + GRATES + HELIPADS + PUDDLES)
        // =========================================================================
        [MenuItem("AirCroft/Assets/Phase 16B.3: Upgrade Ground & Hangar Decks PBR")]
        public static void RunPhase16B3GroundDeckUpgradeMenu()
        {
            RunPhase16B3GroundDeckUpgrade(logSummary: true);
        }

        public static void RunPhase16B3GroundDeckUpgrade(bool logSummary = true)
        {
            PbrTexSet concreteSet = ReloadSetFrom(CityTexDir, "Tex_CityConcrete");
            Texture2D puddleMask  = AssetDatabase.LoadAssetAtPath<Texture2D>($"{CityTexDir}/Tex_CityAsphalt_Mask.png");
            Shader landDeckShader = Shader.Find(LandDeckShaderName);

            if (concreteSet.Albedo == null || landDeckShader == null)
            {
                Debug.LogWarning("[AirCroftPbrTextureGenerator] Missing Tex_CityConcrete or AirCroft/CyberLandDeck shader.");
                return;
            }

            // 1. Wire PBR Concrete + Puddle Basin maps onto all 12 Victoria Bay & PbrShowcase LandDeck materials
            string[] themeFolders =
            {
                "Assets/Materials/CyberArena",
                "Assets/Materials/CyberArena_Day",
                "Assets/Materials/CyberArena_Sunset"
            };
            string[] deckNames =
            {
                "Mat_LandDeck_Cyan",
                "Mat_LandDeck_Crimson",
                "Mat_LandDeck_Gold",
                "Mat_LandDeck_Violet"
            };

            int decksUpdated = 0;
            for (int t = 0; t < themeFolders.Length; t++)
            {
                bool isNight = t == 0;
                bool isDay   = t == 1;
                float wetness  = isDay ? 0.30f : (isNight ? 0.58f : 0.44f);
                float iblRefl  = isDay ? 1.05f : (isNight ? 1.40f : 1.20f);
                float glowMult = isDay ? 0.15f : (isNight ? 0.75f : 0.45f);

                for (int d = 0; d < deckNames.Length; d++)
                {
                    string path = $"{themeFolders[t]}/{deckNames[d]}.mat";
                    Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (mat == null) continue;

                    if (mat.shader != landDeckShader)
                        mat.shader = landDeckShader;
                    mat.SetTexture("_DeckBaseMap", concreteSet.Albedo);
                    mat.SetTexture("_DeckBumpMap", concreteSet.Normal);
                    mat.SetTexture("_DeckMaskMap", concreteSet.Mask);
                    if (puddleMask != null)
                        mat.SetTexture("_PuddleMaskMap", puddleMask);
                    mat.SetFloat("_DeckTileScale", 0.09f);
                    mat.SetFloat("_DeckBumpScale", 1.35f);
                    mat.SetFloat("_DeckGlowIntensity", glowMult);
                    mat.SetFloat("_Wetness", wetness);
                    mat.SetFloat("_IblReflection", iblRefl);
                    mat.enableInstancing = true;
                    EditorUtility.SetDirty(mat);
                    decksUpdated++;
                }
            }

            // 2. Upgrade Mat_Showcase_Floor.mat (PbrShowcase & AssetShowcase ground!) to realistic weathered concrete + rain puddles
            string floorPath = "Assets/Materials/CyberAssets/Mat_Showcase_Floor.mat";
            Material floorMat = AssetDatabase.LoadAssetAtPath<Material>(floorPath);
            if (floorMat != null)
            {
                floorMat.shader = landDeckShader;
                floorMat.SetColor("_ConcreteColor", new Color(0.13f, 0.14f, 0.165f, 1f));
                floorMat.SetColor("_SeawallColor",  new Color(0.085f, 0.095f, 0.115f, 1f));
                floorMat.SetColor("_TileColor",     new Color(0.18f, 0.19f, 0.215f, 1f));
                floorMat.SetColor("_DistrictTint",  new Color(0.16f, 0.92f, 1.15f, 1f));
                floorMat.SetFloat("_SlabSize", 24.0f);
                floorMat.SetTexture("_DeckBaseMap", concreteSet.Albedo);
                floorMat.SetTexture("_DeckBumpMap", concreteSet.Normal);
                floorMat.SetTexture("_DeckMaskMap", concreteSet.Mask);
                if (puddleMask != null)
                    floorMat.SetTexture("_PuddleMaskMap", puddleMask);
                floorMat.SetFloat("_DeckTileScale", 0.095f);
                floorMat.SetFloat("_DeckBumpScale", 1.35f);
                floorMat.SetFloat("_DeckGlowIntensity", 0.30f);
                floorMat.SetFloat("_Wetness", 0.46f);
                floorMat.SetFloat("_IblReflection", 1.15f);
                floorMat.enableInstancing = true;
                EditorUtility.SetDirty(floorMat);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
            {
                Debug.Log($"[AirCroftPbrTextureGenerator] Phase 16B.3 complete: Upgraded {decksUpdated} LandDeck materials + Mat_Showcase_Floor to PBR Cyber-Hangar/Plaza Deck.");
            }
        }

        private static int RepairStrippedEmissionKeywords(string folderPath)
        {
            string[] guids = AssetDatabase.FindAssets("t:Material", new[] { folderPath });
            int repaired = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null || mat.shader == null) continue;
                if (mat.shader.name != "Universal Render Pipeline/Lit") continue;
                if (!mat.HasProperty("_EmissionColor")) continue;

                Color em = mat.GetColor("_EmissionColor");
                if (em.r > 0.01f || em.g > 0.01f || em.b > 0.01f)
                {
                    // Clearing EmissiveIsBlack prevents Unity's LitShader validator from stripping _EMISSION!
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    mat.EnableKeyword("_EMISSION");
                    EditorUtility.SetDirty(mat);
                    repaired++;
                }
            }
            return repaired;
        }

        // =========================================================================
        // Texture Writing, Sobel Normal Synthesis & Unity Importer Setup
        // =========================================================================
        private static PbrTexSet SavePbrSet(string baseName, Color[] albedo, float[] height, Color[] mask, float normalStrength)
        {
            return SavePbrSet(JetTexDir, baseName, albedo, height, mask, normalStrength);
        }

        private static PbrTexSet SavePbrSet(string dir, string baseName, Color[] albedo, float[] height, Color[] mask, float normalStrength)
        {
            Color[] normals = HeightToNormalMap(height, TexSize, normalStrength);

            string albPath  = $"{dir}/{baseName}_Albedo.png";
            string normPath = $"{dir}/{baseName}_Normal.png";
            string maskPath = $"{dir}/{baseName}_Mask.png";

            WritePng(albPath, albedo, TexSize);
            WritePng(normPath, normals, TexSize);
            WritePng(maskPath, mask, TexSize);

            AssetDatabase.ImportAsset(albPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(normPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.ImportAsset(maskPath, ImportAssetOptions.ForceUpdate);

            ConfigureTextureImporter(albPath, isNormal: false, isSRGB: true);
            ConfigureTextureImporter(normPath, isNormal: true, isSRGB: false);
            ConfigureTextureImporter(maskPath, isNormal: false, isSRGB: false);

            return ReloadSetFrom(dir, baseName);
        }

        private static PbrTexSet ReloadSet(string baseName) => ReloadSetFrom(JetTexDir, baseName);

        private static PbrTexSet ReloadSetFrom(string dir, string baseName)
        {
            return new PbrTexSet
            {
                Albedo = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{baseName}_Albedo.png"),
                Normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{baseName}_Normal.png"),
                Mask   = AssetDatabase.LoadAssetAtPath<Texture2D>($"{dir}/{baseName}_Mask.png")
            };
        }

        private static void WritePng(string assetPath, Color[] pixels, int size)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false, linear: true);
            tex.SetPixels(pixels);
            tex.Apply(false, false);
            byte[] png = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);
            File.WriteAllBytes(assetPath, png);
        }

        private static void ConfigureTextureImporter(string assetPath, bool isNormal, bool isSRGB)
        {
            TextureImporter ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (ti == null)
                return;

            ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            ti.sRGBTexture = isSRGB;
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = TexSize;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.SaveAndReimport();
        }

        private static Color[] HeightToNormalMap(float[] height, int size, float strength)
        {
            Color[] normals = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                int ym = (y - 1 + size) % size;
                int yp = (y + 1) % size;
                for (int x = 0; x < size; x++)
                {
                    int xm = (x - 1 + size) % size;
                    int xp = (x + 1) % size;

                    float tl = height[ym * size + xm];
                    float t  = height[ym * size + x];
                    float tr = height[ym * size + xp];
                    float l  = height[y  * size + xm];
                    float r  = height[y  * size + xp];
                    float bl = height[yp * size + xm];
                    float b  = height[yp * size + x];
                    float br = height[yp * size + xp];

                    float dX = (tr + 2f * r + br) - (tl + 2f * l + bl);
                    float dY = (bl + 2f * b + br) - (tl + 2f * t + tr);

                    Vector3 n = new Vector3(-dX * strength, -dY * strength, 1f).normalized;
                    normals[y * size + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f);
                }
            }
            return normals;
        }

        // =========================================================================
        // Deterministic Tileable Math Helpers
        // =========================================================================
        private static int FindBand(float t, float[] cuts, out float localT, out float edgeDist)
        {
            for (int i = 0; i < cuts.Length - 1; i++)
            {
                if (t >= cuts[i] && t <= cuts[i + 1])
                {
                    float w = Mathf.Max(0.0001f, cuts[i + 1] - cuts[i]);
                    localT = (t - cuts[i]) / w;
                    edgeDist = Mathf.Min(t - cuts[i], cuts[i + 1] - t);
                    return i;
                }
            }
            localT = 0f;
            edgeDist = 0f;
            return 0;
        }

        private static float SmoothStep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / Mathf.Max(1e-5f, b - a));
            return t * t * (3f - 2f * t);
        }

        private static float Hash(int n)
        {
            uint x = (uint)n;
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            x ^= x >> 16;
            return (x & 0x00FFFFFFu) / 16777215f;
        }

        private static float Hash2D(int x, int y, int periodX, int periodY)
        {
            int px = ((x % periodX) + periodX) % periodX;
            int py = ((y % periodY) + periodY) % periodY;
            return Hash(px * 374761 + py * 668265 + periodX * 13);
        }

        private static float TileableValueNoise(float u, float v, int period)
        {
            float gx = u * period;
            float gy = v * period;
            int x0 = Mathf.FloorToInt(gx);
            int y0 = Mathf.FloorToInt(gy);
            float fx = gx - x0;
            float fy = gy - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float a = Hash2D(x0, y0, period, period);
            float b = Hash2D(x0 + 1, y0, period, period);
            float c = Hash2D(x0, y0 + 1, period, period);
            float d = Hash2D(x0 + 1, y0 + 1, period, period);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) * 2f - 1f;
        }

        private static float TileableBrushNoise(float u, float v, int periodAlong, int periodAcross)
        {
            float gx = u * periodAcross;
            float gy = v * periodAlong;
            int x0 = Mathf.FloorToInt(gx);
            int y0 = Mathf.FloorToInt(gy);
            float fx = gx - x0;
            float fy = gy - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);

            float a = Hash2D(x0, y0, periodAcross, periodAlong);
            float b = Hash2D(x0 + 1, y0, periodAcross, periodAlong);
            float c = Hash2D(x0, y0 + 1, periodAcross, periodAlong);
            float d = Hash2D(x0 + 1, y0 + 1, periodAcross, periodAlong);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy) * 2f - 1f;
        }
    }
}

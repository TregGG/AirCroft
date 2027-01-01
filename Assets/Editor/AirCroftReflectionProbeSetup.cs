using System;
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
    /// Phase 16A — Bakes lightweight 256x256 GGX-convolved HDR sky cubemaps (.exr) from
    /// AirCroft/CyberSkybox (Night, Day, Sunset) into Assets/Textures/PBR/Env/ and assigns
    /// them as static RenderSettings custom reflections (0 ms/frame runtime cost).
    ///
    /// Workflow:
    /// 1) Runs Showcase-First automatically (or via menu) to update ONLY PbrShowcase.unity
    ///    and AssetShowcase.unity for visual inspection.
    /// 2) After visual approval, run the Victoria Bay menu item to roll out to SampleScene,
    ///    SampleScene_Day, and SampleScene_Sunset.
    /// </summary>
    [InitializeOnLoad]
    public static class AirCroftReflectionProbeSetup
    {
        public enum SkyTheme
        {
            Night,
            Day,
            Sunset
        }

        private const string EnvDir = "Assets/Textures/PBR/Env";
        private const string NightCubePath  = EnvDir + "/Env_CyberSky_Night.exr";
        private const string DayCubePath    = EnvDir + "/Env_CyberSky_Day.exr";
        private const string SunsetCubePath = EnvDir + "/Env_CyberSky_Sunset.exr";

        private const string NightSkyMatPath  = "Assets/Materials/CyberArena/Mat_CyberSkybox.mat";
        private const string DaySkyMatPath    = "Assets/Materials/CyberArena_Day/Mat_CyberSkybox.mat";
        private const string SunsetSkyMatPath = "Assets/Materials/CyberArena_Sunset/Mat_CyberSkybox.mat";

        private const int BakeCubeFaceSize = 256;
        private const int EquirectWidth    = 512;
        private const int EquirectHeight   = 256;

        static AirCroftReflectionProbeSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                if (File.Exists(NightCubePath) && File.Exists(DayCubePath) && File.Exists(SunsetCubePath))
                    return;

                // Showcase-First auto-run once on fresh Phase 16A compile (never modifies Victoria Bay arenas automatically)
                BakeSkyCubemapsAndApplyToShowcases(logSummary: true);
            };
        }

        [MenuItem("AirCroft/Lighting/Phase 16A (1) Bake Sky IBL & Apply To Showcase Scenes")]
        public static void BakeSkyCubemapsAndApplyToShowcasesMenu()
        {
            BakeSkyCubemapsAndApplyToShowcases(logSummary: true);
        }

        [MenuItem("AirCroft/Lighting/Phase 16A (2) Apply Sky IBL To Victoria Bay Arenas")]
        public static void ApplySkyCubemapsToVictoriaBayMenu()
        {
            EnsureAllCubemapsExist();
            ApplyCubemapToScene("Assets/Scenes/SampleScene.unity",        SkyTheme.Night,  1.55f);
            ApplyCubemapToScene("Assets/Scenes/SampleScene_Day.unity",    SkyTheme.Day,    1.15f);
            ApplyCubemapToScene("Assets/Scenes/SampleScene_Sunset.unity", SkyTheme.Sunset, 1.25f);
            AssetDatabase.SaveAssets();
            Debug.Log("[AirCroftReflectionProbeSetup] Applied baked Sky IBL cubemaps to SampleScene (Night), SampleScene_Day, and SampleScene_Sunset.");
        }

        public static string GetCubemapPath(SkyTheme theme)
        {
            switch (theme)
            {
                case SkyTheme.Day:    return DayCubePath;
                case SkyTheme.Sunset: return SunsetCubePath;
                default:              return NightCubePath;
            }
        }

        public static Cubemap LoadSkyCubemap(SkyTheme theme)
        {
            return AssetDatabase.LoadAssetAtPath<Cubemap>(GetCubemapPath(theme));
        }

        public static void BakeSkyCubemapsAndApplyToShowcases(bool logSummary)
        {
            Directory.CreateDirectory(EnvDir);

            BakeSingleSkyCubemap(SkyTheme.Night,  NightSkyMatPath,  NightCubePath);
            BakeSingleSkyCubemap(SkyTheme.Day,    DaySkyMatPath,    DayCubePath);
            BakeSingleSkyCubemap(SkyTheme.Sunset, SunsetSkyMatPath, SunsetCubePath);

            AssetDatabase.Refresh();

            ConfigureCubemapImporter(NightCubePath);
            ConfigureCubemapImporter(DayCubePath);
            ConfigureCubemapImporter(SunsetCubePath);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Rebuild ONLY the two inspection scenes first (leaves Victoria Bay arenas untouched until approved)
            AirCroftAssetIntegration.BuildShowcaseMenu();
            AirCroftPbrShowcaseBuilder.BuildPbrShowcaseScene(logSummary: true);

            if (logSummary)
            {
                Debug.Log("[AirCroftReflectionProbeSetup] Phase 16A Showcase-First complete: Baked Night/Day/Sunset GGX HDR cubemaps and updated PbrShowcase.unity & AssetShowcase.unity.");
            }
        }

        private static void EnsureAllCubemapsExist()
        {
            if (File.Exists(NightCubePath) && File.Exists(DayCubePath) && File.Exists(SunsetCubePath))
                return;

            Directory.CreateDirectory(EnvDir);
            BakeSingleSkyCubemap(SkyTheme.Night,  NightSkyMatPath,  NightCubePath);
            BakeSingleSkyCubemap(SkyTheme.Day,    DaySkyMatPath,    DayCubePath);
            BakeSingleSkyCubemap(SkyTheme.Sunset, SunsetSkyMatPath, SunsetCubePath);
            AssetDatabase.Refresh();
            ConfigureCubemapImporter(NightCubePath);
            ConfigureCubemapImporter(DayCubePath);
            ConfigureCubemapImporter(SunsetCubePath);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        private static void BakeSingleSkyCubemap(SkyTheme theme, string skyMatPath, string outputExrPath)
        {
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>(skyMatPath);
            if (skyMat == null)
            {
                Debug.LogError($"[AirCroftReflectionProbeSetup] Missing skybox material at '{skyMatPath}' for {theme}.");
                return;
            }

            Material prevSkybox = RenderSettings.skybox;
            RenderTexture prevActive = RenderTexture.active;

            RenderTexture cubeRT = null;
            RenderTexture equirectRT = null;
            Texture2D cpuTex = null;
            GameObject camGo = null;

            try
            {
                RenderSettings.skybox = skyMat;

                camGo = new GameObject("__AirCroft_SkyIblBakerCam")
                {
                    hideFlags = HideFlags.HideAndDontSave
                };
                camGo.transform.position = Vector3.zero;
                camGo.transform.rotation = Quaternion.identity;

                Camera cam = camGo.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.Skybox;
                cam.cullingMask = 0; // Render skybox ONLY — zero scene geometry
                cam.allowHDR = true;
                cam.allowMSAA = false;
                cam.nearClipPlane = 0.1f;
                cam.farClipPlane = 100f;
                cam.backgroundColor = Color.black;

                UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
                urpCam.renderPostProcessing = false;
                urpCam.renderShadows = false;
                urpCam.requiresColorOption = CameraOverrideOption.Off;
                urpCam.requiresDepthOption = CameraOverrideOption.Off;

                cubeRT = new RenderTexture(BakeCubeFaceSize, BakeCubeFaceSize, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
                {
                    dimension = TextureDimension.Cube,
                    useMipMap = false,
                    autoGenerateMips = false,
                    hideFlags = HideFlags.HideAndDontSave
                };
                cubeRT.Create();

                bool rendered = cam.RenderToCubemap(cubeRT, 63);
                if (!rendered)
                {
                    Debug.LogError($"[AirCroftReflectionProbeSetup] Camera.RenderToCubemap failed for {theme}.");
                    return;
                }

                equirectRT = new RenderTexture(EquirectWidth, EquirectHeight, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear)
                {
                    dimension = TextureDimension.Tex2D,
                    useMipMap = false,
                    autoGenerateMips = false,
                    hideFlags = HideFlags.HideAndDontSave
                };
                equirectRT.Create();

                cubeRT.ConvertToEquirect(equirectRT, Camera.MonoOrStereoscopicEye.Mono);

                cpuTex = new Texture2D(EquirectWidth, EquirectHeight, TextureFormat.RGBAFloat, false, true);
                RenderTexture.active = equirectRT;
                cpuTex.ReadPixels(new Rect(0, 0, EquirectWidth, EquirectHeight), 0, 0, false);
                cpuTex.Apply(false, false);

                // Verify orientation & non-zero HDR energy:
                // On D3D11/D3D12, ConvertToEquirect + ReadPixels can land Y-inverted.
                // Check sampled zenith vs nadir against skybox's _ZenithColor and _LowerFogColor to guarantee zenith is always at top (v=1).
                Color[] pixels = cpuTex.GetPixels();
                Color topAvg = SampleRowAverage(pixels, EquirectWidth, EquirectHeight - 6);
                Color botAvg = SampleRowAverage(pixels, EquirectWidth, 6);

                Color expectedZenith = skyMat.HasProperty("_ZenithColor") ? skyMat.GetColor("_ZenithColor").linear : topAvg;
                Color expectedLower  = skyMat.HasProperty("_LowerFogColor") ? skyMat.GetColor("_LowerFogColor").linear : botAvg;

                float normalErr  = ColorDist(topAvg, expectedZenith) + ColorDist(botAvg, expectedLower);
                float flippedErr = ColorDist(topAvg, expectedLower)  + ColorDist(botAvg, expectedZenith);
                bool flippedY = false;

                if (flippedErr + 0.002f < normalErr)
                {
                    FlipVerticalInPlace(pixels, EquirectWidth, EquirectHeight);
                    cpuTex.SetPixels(pixels);
                    cpuTex.Apply(false, false);
                    flippedY = true;
                    Color tmp = topAvg;
                    topAvg = botAvg;
                    botAvg = tmp;
                }

                // Clamp negative/NaN values cleanly while preserving true HDR sun/moon highlights
                float maxRgb = 0f;
                double lumaSum = 0.0;
                for (int i = 0; i < pixels.Length; i++)
                {
                    Color c = pixels[i];
                    float r = float.IsNaN(c.r) || float.IsInfinity(c.r) ? 0f : Mathf.Max(0f, c.r);
                    float g = float.IsNaN(c.g) || float.IsInfinity(c.g) ? 0f : Mathf.Max(0f, c.g);
                    float b = float.IsNaN(c.b) || float.IsInfinity(c.b) ? 0f : Mathf.Max(0f, c.b);
                    if (r > maxRgb) maxRgb = r;
                    if (g > maxRgb) maxRgb = g;
                    if (b > maxRgb) maxRgb = b;
                    lumaSum += 0.2126 * r + 0.7152 * g + 0.0722 * b;
                    pixels[i] = new Color(r, g, b, 1f);
                }
                cpuTex.SetPixels(pixels);
                cpuTex.Apply(false, false);

                byte[] exrBytes = cpuTex.EncodeToEXR(Texture2D.EXRFlags.OutputAsFloat | Texture2D.EXRFlags.CompressZIP);
                File.WriteAllBytes(outputExrPath, exrBytes);

                float avgLuma = (float)(lumaSum / pixels.Length);
                Debug.Log($"[AirCroftReflectionProbeSetup] Baked {theme} HDR sky -> {outputExrPath} (avgLuma={avgLuma:F3}, maxHDR={maxRgb:F2}, topRGB=({topAvg.r:F2},{topAvg.g:F2},{topAvg.b:F2}), botRGB=({botAvg.r:F2},{botAvg.g:F2},{botAvg.b:F2}), flippedY={flippedY}).");
            }
            finally
            {
                RenderTexture.active = prevActive;
                RenderSettings.skybox = prevSkybox;

                if (camGo != null) UnityEngine.Object.DestroyImmediate(camGo);
                if (cpuTex != null) UnityEngine.Object.DestroyImmediate(cpuTex);
                if (cubeRT != null) { cubeRT.Release(); UnityEngine.Object.DestroyImmediate(cubeRT); }
                if (equirectRT != null) { equirectRT.Release(); UnityEngine.Object.DestroyImmediate(equirectRT); }
            }
        }

        private static void ConfigureCubemapImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogWarning($"[AirCroftReflectionProbeSetup] Could not get TextureImporter for {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Default;
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            importer.maxTextureSize = BakeCubeFaceSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;

            TextureImporterSettings settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.textureShape = TextureImporterShape.TextureCube;
            settings.cubemapConvolution = TextureImporterCubemapConvolution.Specular; // GGX glossy specular mipchain!
            settings.sRGBTexture = false; // Linear HDR
            settings.mipmapEnabled = true;
            settings.readable = false;
            settings.filterMode = FilterMode.Trilinear;
            settings.wrapMode = TextureWrapMode.Clamp;
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
        }

        private static void ApplyCubemapToScene(string scenePath, SkyTheme theme, float intensity)
        {
            if (!File.Exists(scenePath))
            {
                Debug.LogWarning($"[AirCroftReflectionProbeSetup] Scene not found: {scenePath}");
                return;
            }

            Cubemap cube = LoadSkyCubemap(theme);
            if (cube == null)
            {
                Debug.LogError($"[AirCroftReflectionProbeSetup] Cubemap not loaded for {theme}");
                return;
            }

            Scene prevScene = EditorSceneManager.GetActiveScene();
            string prevPath = prevScene.path;

            Scene scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = cube;
            RenderSettings.reflectionIntensity = intensity;
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, scenePath);

            if (!string.IsNullOrEmpty(prevPath) && prevPath != scenePath && File.Exists(prevPath))
                EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);
        }

        private static Color SampleRowAverage(Color[] pixels, int w, int y)
        {
            int rowOffset = Mathf.Clamp(y, 0, (pixels.Length / w) - 1) * w;
            float r = 0f, g = 0f, b = 0f;
            for (int x = 0; x < w; x++)
            {
                Color c = pixels[rowOffset + x];
                r += c.r;
                g += c.g;
                b += c.b;
            }
            float inv = 1f / w;
            return new Color(r * inv, g * inv, b * inv, 1f);
        }

        private static float ColorDist(Color a, Color b)
        {
            float dr = a.r - b.r;
            float dg = a.g - b.g;
            float db = a.b - b.b;
            return Mathf.Sqrt(dr * dr + dg * dg + db * db);
        }

        private static void FlipVerticalInPlace(Color[] pixels, int w, int h)
        {
            int half = h / 2;
            for (int y = 0; y < half; y++)
            {
                int topRow = y * w;
                int botRow = (h - 1 - y) * w;
                for (int x = 0; x < w; x++)
                {
                    Color tmp = pixels[topRow + x];
                    pixels[topRow + x] = pixels[botRow + x];
                    pixels[botRow + x] = tmp;
                }
            }
        }
    }
}

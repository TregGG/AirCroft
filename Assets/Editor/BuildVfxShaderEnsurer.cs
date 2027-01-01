using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace AirCroft.Editor
{
    /// <summary>
    /// Ensures runtime tracer/pulse VFX template materials exist in Resources and required
    /// URP Unlit / Sprites shaders are listed in GraphicsSettings AlwaysIncludedShaders
    /// so bullets and trails are never stripped in standalone builds.
    /// </summary>
    [InitializeOnLoad]
    public sealed class BuildVfxShaderEnsurer : IPreprocessBuildWithReport
    {
        private const string ResourcesFolder = "Assets/Resources";
        private const string VfxFolder = "Assets/Resources/VFX";
        private const string HeadMatPath = "Assets/Resources/VFX/AirCroft_TracerHead.mat";
        private const string TrailMatPath = "Assets/Resources/VFX/AirCroft_TracerTrail.mat";
        private const string StealthMatPath        = "Assets/Resources/VFX/AirCroft_StealthCloak.mat";
        private const string KamikazeMatPath       = "Assets/Resources/VFX/AirCroft_Kamikaze.mat";
        private const string ThrusterPlumeMatPath  = "Assets/Resources/VFX/AirCroft_ThrusterPlume.mat";
        private const string WingVortexMatPath     = "Assets/Resources/VFX/AirCroft_WingVortex.mat";
        private const string HeatHazeMatPath       = "Assets/Resources/VFX/AirCroft_HeatHaze.mat";
        private const string ShockwaveDomeMatPath  = "Assets/Resources/VFX/AirCroft_ShockwaveDome.mat";
        private const string ShockwaveRingMatPath  = "Assets/Resources/VFX/AirCroft_ShockwaveRing.mat";
        private const string VfxSparkMatPath       = "Assets/Resources/VFX/AirCroft_VfxSpark.mat";
        private const string VfxSmokeMatPath       = "Assets/Resources/VFX/AirCroft_VfxSmoke.mat";

        public int callbackOrder => 0;

        static BuildVfxShaderEnsurer()
        {
            EditorApplication.delayCall += () => EnsureBuildVfxAssets(logSummary: false);
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            EnsureBuildVfxAssets(logSummary: true);
            EnsureEnvironmentMeshesReadable(logSummary: true);
        }

        [MenuItem("AirCroft/Setup/Ensure Build VFX Shaders & Materials")]
        public static void EnsureBuildVfxAssetsMenu()
        {
            EnsureBuildVfxAssets(logSummary: true);
            EnsureEnvironmentMeshesReadable(logSummary: true);
        }

        /// <summary>
        /// Standalone builds strip CPU mesh data when Read/Write is disabled, which causes PhysX to reject
        /// non-uniformly scaled static MeshColliders on buildings, bridges, highways, and skybridges.
        /// Ensures every FBX under Assets/Models/Buildings has isReadable = true before building.
        /// </summary>
        public static int EnsureEnvironmentMeshesReadable(bool logSummary)
        {
            string[] guids = AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models/Buildings" });
            int updated = 0;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (string.IsNullOrEmpty(path)) continue;
                ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
                if (importer != null && !importer.isReadable)
                {
                    importer.isReadable = true;
                    importer.SaveAndReimport();
                    updated++;
                }
            }

            if (logSummary)
                Debug.Log($"[BuildVfxShaderEnsurer] Verified Read/Write on {guids.Length} building/infrastructure FBX models (updated {updated}).");
            return updated;
        }

        public static void EnsureBuildVfxAssets(bool logSummary)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                return;

            Shader urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader urpParticlesUnlit = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            Shader spritesDefault = Shader.Find("Sprites/Default");
            Shader stealthShader = Shader.Find("AirCroft/StealthCloak");
            Shader kamikazeShader = Shader.Find("AirCroft/Kamikaze");
            Shader hologramShader = Shader.Find("AirCroft/Hologram");
            Shader phantomShader = Shader.Find("AirCroft/Phantom");
            Shader emissiveTrailShader = Shader.Find("AirCroft/EmissiveTrail");
            Shader cyberSkyboxShader = Shader.Find("AirCroft/CyberSkybox");
            Shader cyberBuildingShader = Shader.Find("AirCroft/CyberBuilding");
            Shader cyberGroundShader = Shader.Find("AirCroft/CyberGround");
            Shader holoBillboardShader = Shader.Find("AirCroft/HoloBillboard");
            Shader cityMistShader = Shader.Find("AirCroft/CityMist");
            Shader cyberWaterShader = Shader.Find("AirCroft/CyberWater");
            Shader cyberLandDeckShader = Shader.Find("AirCroft/CyberLandDeck");
            Shader cyberRoadRibbonShader = Shader.Find("AirCroft/CyberRoadRibbon");
            Shader thrusterPlumeShader = Shader.Find("AirCroft/ThrusterPlume");
            Shader wingVortexShader = Shader.Find("AirCroft/WingVortex");
            Shader heatHazeShader = Shader.Find("AirCroft/HeatHaze");
            Shader shockwaveRingShader = Shader.Find("AirCroft/ShockwaveRing");
            Shader vfxParticleShader = Shader.Find("AirCroft/VfxParticle");
            Shader stylizedPbrShader = Shader.Find("AirCroft/StylizedPBR");
            Shader neonTrimShader = Shader.Find("AirCroft/NeonTrim");
            Shader volumetricFogShader = Shader.Find("AirCroft/VolumetricFog");

            if (urpUnlit == null && spritesDefault == null)
                return;

            bool dirty = false;

            if (!AssetDatabase.IsValidFolder(ResourcesFolder))
            {
                AssetDatabase.CreateFolder("Assets", "Resources");
                dirty = true;
            }
            if (!AssetDatabase.IsValidFolder(VfxFolder))
            {
                AssetDatabase.CreateFolder(ResourcesFolder, "VFX");
                dirty = true;
            }

            Shader headShader = urpUnlit ?? spritesDefault;
            dirty |= EnsureMaterialAsset(HeadMatPath, headShader, enableInstancing: true);

            Shader trailShader = emissiveTrailShader ?? spritesDefault ?? urpParticlesUnlit ?? urpUnlit;
            dirty |= EnsureTracerTrailMaterialAsset(TrailMatPath, trailShader);

            dirty |= EnsureCustomShaderMaterialAsset(StealthMatPath, stealthShader);
            dirty |= EnsureCustomShaderMaterialAsset(KamikazeMatPath, kamikazeShader);
            dirty |= EnsureCustomShaderMaterialAsset(ThrusterPlumeMatPath, thrusterPlumeShader);
            dirty |= EnsureCustomShaderMaterialAsset(WingVortexMatPath, wingVortexShader);
            dirty |= EnsureCustomShaderMaterialAsset(HeatHazeMatPath, heatHazeShader);
            dirty |= EnsureCustomShaderMaterialAsset(ShockwaveDomeMatPath, shockwaveRingShader);
            dirty |= EnsureCustomShaderMaterialAsset(ShockwaveRingMatPath, shockwaveRingShader);
            dirty |= EnsureCustomShaderMaterialAsset(VfxSparkMatPath, vfxParticleShader);
            dirty |= EnsureCustomShaderMaterialAsset(VfxSmokeMatPath, vfxParticleShader);

            dirty |= EnsureAlwaysIncludedShaders(new List<Shader>
            {
                urpUnlit, urpParticlesUnlit, spritesDefault,
                stealthShader, kamikazeShader, hologramShader, phantomShader, emissiveTrailShader,
                cyberSkyboxShader, cyberBuildingShader, cyberGroundShader, holoBillboardShader, cityMistShader,
                cyberWaterShader, cyberLandDeckShader, cyberRoadRibbonShader,
                thrusterPlumeShader, wingVortexShader, heatHazeShader, shockwaveRingShader, vfxParticleShader, stylizedPbrShader, neonTrimShader, volumetricFogShader
            });

            if (dirty)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            if (logSummary)
            {
                Debug.Log($"[AirCroft] Build VFX materials & AlwaysIncludedShaders verified (head={headShader?.name}, trail={trailShader?.name}).");
            }
        }

        private static bool EnsureMaterialAsset(string path, Shader shader, bool enableInstancing)
        {
            if (shader == null)
                return false;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader)
                {
                    color = Color.white,
                    enableInstancing = enableInstancing
                };
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", Color.white);
                AssetDatabase.CreateAsset(mat, path);
                return true;
            }

            if (mat.shader != shader)
            {
                mat.shader = shader;
                mat.color = Color.white;
                if (mat.HasProperty("_BaseColor"))
                    mat.SetColor("_BaseColor", Color.white);
                mat.enableInstancing = enableInstancing;
                EditorUtility.SetDirty(mat);
                return true;
            }

            return false;
        }

        private static bool EnsureTracerTrailMaterialAsset(string path, Shader shader)
        {
            if (shader == null)
                return false;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool createdOrChanged = false;
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
                createdOrChanged = true;
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
                createdOrChanged = true;
            }

            if (createdOrChanged)
            {
                if (mat.HasProperty("_MainColor")) mat.SetColor("_MainColor", Color.white);
                if (mat.HasProperty("_CoreColor")) mat.SetColor("_CoreColor", Color.white);
                if (mat.HasProperty("_EmissionIntensity")) mat.SetFloat("_EmissionIntensity", 3.6f);
                if (mat.HasProperty("_HeadFade")) mat.SetFloat("_HeadFade", 0.01f);
                if (mat.HasProperty("_TailFadeStart")) mat.SetFloat("_TailFadeStart", 0.35f);
                if (mat.HasProperty("_Turbulence")) mat.SetFloat("_Turbulence", 0.18f);
                mat.color = Color.white;
                EditorUtility.SetDirty(mat);
            }

            return createdOrChanged;
        }

        private static bool EnsureCustomShaderMaterialAsset(string path, Shader shader)
        {
            if (shader == null)
                return false;

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
                return true;
            }

            if (mat.shader != shader)
            {
                mat.shader = shader;
                EditorUtility.SetDirty(mat);
                return true;
            }

            return false;
        }

        private static bool EnsureAlwaysIncludedShaders(List<Shader> shaders)
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null)
                return false;

            SerializedObject so = new SerializedObject(assets[0]);
            SerializedProperty alwaysProp = so.FindProperty("m_AlwaysIncludedShaders");
            if (alwaysProp == null || !alwaysProp.isArray)
                return false;

            bool changed = false;
            for (int s = 0; s < shaders.Count; s++)
            {
                Shader sh = shaders[s];
                if (sh == null)
                    continue;

                bool exists = false;
                for (int i = 0; i < alwaysProp.arraySize; i++)
                {
                    if (alwaysProp.GetArrayElementAtIndex(i).objectReferenceValue == sh)
                    {
                        exists = true;
                        break;
                    }
                }

                if (!exists)
                {
                    int idx = alwaysProp.arraySize;
                    alwaysProp.InsertArrayElementAtIndex(idx);
                    alwaysProp.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                    changed = true;
                }
            }

            if (changed)
                so.ApplyModifiedPropertiesWithoutUndo();

            return changed;
        }
    }
}

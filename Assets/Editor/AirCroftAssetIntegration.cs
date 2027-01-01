using System.Collections.Generic;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace AirCroft.Editor
{
    /// <summary>
    /// Integrates exported Cyberpunk 3D aircraft & ordnance FBXs, assigns custom URP Hologram/Phantom
    /// shaders and Cyberpunk PBR materials to prefabs, and generates Assets/Scenes/AssetShowcase.unity.
    /// </summary>
    public static class AirCroftAssetIntegration
    {
        private const string MaterialsDir = "Assets/Materials/CyberAssets";
        private const string ShowcaseScenePath = "Assets/Scenes/AssetShowcase.unity";

        private const string CyberJetFbx = "Assets/Models/Aircraft/CyberJet.fbx";
        private const string CyberJet2Fbx = "Assets/Models/Aircraft/CyberJet2.fbx";
        private const string StealthWingFbx = "Assets/Models/Aircraft/StealthWing.fbx";

        private const string HomingFbx = "Assets/Models/Ordnance/CyberHomingMissile.fbx";
        private const string RocketDartFbx = "Assets/Models/Ordnance/CyberRocketDart.fbx";
        private const string ShockCruiseFbx = "Assets/Models/Ordnance/CyberShockCruiseMissile.fbx";
        private const string HackingDroneFbx = "Assets/Models/Ordnance/CyberHackingDrone.fbx";

        private static readonly string[] RequiredBuildShaders =
        {
            "AirCroft/Hologram",
            "AirCroft/Phantom",
            "AirCroft/StealthCloak",
            "AirCroft/Kamikaze",
            "AirCroft/EmissiveTrail",
            "Universal Render Pipeline/Lit",
            "Universal Render Pipeline/Unlit",
            "Universal Render Pipeline/Particles/Unlit"
        };

        [InitializeOnLoadMethod]
        private static void AutoRunOnceIfShowcaseMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(CyberJetFbx) == null)
                    return;
                if (System.IO.File.Exists(ShowcaseScenePath) &&
                    System.IO.File.ReadAllText(ShowcaseScenePath).Contains("ShowcaseTrail_v6"))
                    return;
                RunFullPhase6ASetup();
            };
        }

        [MenuItem("AirCroft/Assets/Run Full Phase 6A Setup (Prefabs + Showcase)")]
        public static void RunFullPhase6ASetup()
        {
            EnsureShaderListForBuilds();
            Dictionary<string, Material> mats = CreateOrUpdateAllMaterials();
            ApplyModelsToGameplayPrefabs(mats);
            BuildAssetShowcaseScene(mats);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AirCroftAssetIntegration] Phase 6A complete: Prefabs updated & AssetShowcase.unity built.");
        }

        [MenuItem("AirCroft/Assets/Apply 3D Models & Shaders to Prefabs")]
        public static void ApplyToPrefabsMenu()
        {
            EnsureShaderListForBuilds();
            Dictionary<string, Material> mats = CreateOrUpdateAllMaterials();
            ApplyModelsToGameplayPrefabs(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[AirCroftAssetIntegration] Updated aircraft, hologram, phantom, missile, and drone prefabs.");
        }

        [MenuItem("AirCroft/Assets/Build Asset Showcase Test Scene")]
        public static void BuildShowcaseMenu()
        {
            EnsureShaderListForBuilds();
            Dictionary<string, Material> mats = CreateOrUpdateAllMaterials();
            BuildAssetShowcaseScene(mats);
            AssetDatabase.SaveAssets();
            Debug.Log("[AirCroftAssetIntegration] Built Assets/Scenes/AssetShowcase.unity.");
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

        private static void EnsureShaderListForBuilds()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            if (assets == null || assets.Length == 0 || assets[0] == null)
                return;

            SerializedObject so = new SerializedObject(assets[0]);
            SerializedProperty prop = so.FindProperty("m_AlwaysIncludedShaders");
            if (prop == null || !prop.isArray)
                return;

            bool changed = false;
            for (int s = 0; s < RequiredBuildShaders.Length; s++)
            {
                Shader sh = Shader.Find(RequiredBuildShaders[s]);
                if (sh == null) continue;
                bool exists = false;
                for (int i = 0; i < prop.arraySize; i++)
                {
                    if (prop.GetArrayElementAtIndex(i).objectReferenceValue == sh)
                    {
                        exists = true;
                        break;
                    }
                }
                if (!exists)
                {
                    int idx = prop.arraySize;
                    prop.InsertArrayElementAtIndex(idx);
                    prop.GetArrayElementAtIndex(idx).objectReferenceValue = sh;
                    changed = true;
                }
            }
            if (changed)
                so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Dictionary<string, Material> CreateOrUpdateAllMaterials()
        {
            EnsureFolder(MaterialsDir);
            Dictionary<string, Material> m = new Dictionary<string, Material>();

            // --- CyberJet (Crimson & Gold) ---
            m["CyberJet_Armor_Dark"] = GetOrCreateUrpLit("Mat_CyberJet_ArmorDark", new Color(0.42f, 0.04f, 0.07f), 0.62f, 0.72f);
            m["CyberJet_Canopy_Glass"] = GetOrCreateUrpLit("Mat_CyberJet_CanopyGold", new Color(0.95f, 0.58f, 0.06f), 0.90f, 0.92f, new Color(0.40f, 0.22f, 0.02f));
            m["CyberJet_Frame_Titanium"] = GetOrCreateUrpLit("Mat_CyberJet_Titanium", new Color(0.11f, 0.12f, 0.15f), 0.88f, 0.64f);
            m["CyberJet_Neon_Cyan"] = GetOrCreateUrpLit("Mat_CyberJet_NeonGold", new Color(1f, 0.88f, 0.12f), 0.1f, 0.8f, new Color(1.0f, 0.86f, 0.10f) * 2.2f);
            m["CyberJet_Neon_Magenta"] = GetOrCreateUrpLit("Mat_CyberJet_Afterburner", new Color(1f, 0.32f, 0.08f), 0f, 0.8f, new Color(1.0f, 0.35f, 0.08f) * 2.8f);
            m["Material"] = m["CyberJet_Neon_Magenta"];
            m["Material.007"] = GetOrCreateUrpLit("Mat_CyberJet_NozzleCopper", new Color(0.82f, 0.32f, 0.04f), 0.92f, 0.35f, new Color(0.45f, 0.14f, 0.02f));

            // --- CyberJet2 (White / Graphite / Teal / Magenta) ---
            m["CyberJet2_Armor_White"] = GetOrCreateUrpLit("Mat_CyberJet2_ArmorWhite", new Color(0.84f, 0.87f, 0.91f), 0.18f, 0.72f);
            m["CyberJet2_Canopy_TealGlass"] = GetOrCreateUrpLit("Mat_CyberJet2_CanopyTeal", new Color(0.03f, 0.28f, 0.38f), 0.78f, 0.94f, new Color(0.04f, 0.34f, 0.42f));
            m["CyberJet2_Frame_Graphite"] = GetOrCreateUrpLit("Mat_CyberJet2_Graphite", new Color(0.09f, 0.10f, 0.13f), 0.84f, 0.62f);
            m["CyberJet2_Neon_Teal"] = GetOrCreateUrpLit("Mat_CyberJet2_NeonTeal", new Color(0.12f, 0.95f, 0.92f), 0f, 0.8f, new Color(0.15f, 0.96f, 1.0f) * 2.4f);
            m["CyberJet2_Neon_Magenta"] = GetOrCreateUrpLit("Mat_CyberJet2_NeonMagenta", new Color(1f, 0.16f, 0.58f), 0f, 0.8f, new Color(1.0f, 0.18f, 0.62f) * 2.7f);

            // --- StealthWing (Dark Stealth Blue Chevron) ---
            m["Material.001"] = GetOrCreateUrpLit("Mat_StealthWing_Hull", new Color(0.08f, 0.09f, 0.12f), 0.62f, 0.40f);
            m["Material.003"] = GetOrCreateUrpLit("Mat_StealthWing_NeonBlue", new Color(0.28f, 0.62f, 1.0f), 0f, 0.8f, new Color(0.32f, 0.68f, 1.0f) * 2.6f);
            m["Material.004"] = GetOrCreateUrpLit("Mat_StealthWing_Trim", new Color(0.16f, 0.19f, 0.26f), 0.82f, 0.55f);
            m["fire 1"] = GetOrCreateUrpLit("Mat_StealthWing_Exhaust", new Color(0.25f, 0.82f, 1f), 0f, 0.8f, new Color(0.25f, 0.85f, 1.0f) * 2.8f);

            // --- Custom URP Shaders (Hologram Cyan, Phantom Crimson/Violet, Neutral Stealth Cloak, Orange-Stripe Kamikaze) ---
            m["HOLOGRAM"] = GetOrCreateCustomShaderMat("Mat_HoloClone_Hologram", "AirCroft/Hologram");
            m["PHANTOM"] = GetOrCreateCustomShaderMat("Mat_PhantomWingman_Shader", "AirCroft/Phantom");
            m["STEALTH"] = GetOrCreateCustomShaderMatAtPath("Assets/Resources/VFX/AirCroft_StealthCloak.mat", "AirCroft/StealthCloak");
            m["KAMIKAZE"] = GetOrCreateCustomShaderMatAtPath("Assets/Resources/VFX/AirCroft_Kamikaze.mat", "AirCroft/Kamikaze");

            // --- HDR Emissive Trail Materials (bloom cleanly with URP Volume Post-Processing!) ---
            m["TRAIL_CYBERJET"] = GetOrCreateEmissiveTrailMat("Mat_Trail_CyberJet", new Color(1.0f, 0.78f, 0.16f, 0.92f), new Color(1.0f, 0.96f, 0.78f, 1f), 3.4f, 6.5f, 0.25f);
            m["TRAIL_CYBERJET_ENG"] = GetOrCreateEmissiveTrailMat("Mat_Trail_CyberJet_Engine", new Color(1.0f, 0.36f, 0.08f, 0.96f), new Color(1.0f, 0.92f, 0.55f, 1f), 4.6f, 12.0f, 0.45f);
            m["TRAIL_CYBERJET2"] = GetOrCreateEmissiveTrailMat("Mat_Trail_CyberJet2", new Color(0.18f, 0.96f, 1.0f, 0.92f), new Color(0.9f, 1.0f, 1.0f, 1f), 3.4f, 6.5f, 0.25f);
            m["TRAIL_CYBERJET2_ENG"] = GetOrCreateEmissiveTrailMat("Mat_Trail_CyberJet2_Engine", new Color(1.0f, 0.16f, 0.62f, 0.96f), new Color(1.0f, 0.85f, 0.96f, 1f), 4.5f, 12.0f, 0.45f);
            m["TRAIL_STEALTHWING"] = GetOrCreateEmissiveTrailMat("Mat_Trail_StealthWing", new Color(0.28f, 0.62f, 1.0f, 0.92f), new Color(0.82f, 0.94f, 1.0f, 1f), 3.6f, 7.0f, 0.28f);
            m["TRAIL_STEALTHWING_ENG"] = GetOrCreateEmissiveTrailMat("Mat_Trail_StealthWing_Engine", new Color(0.20f, 0.84f, 1.0f, 0.96f), new Color(0.90f, 0.98f, 1.0f, 1f), 4.5f, 11.5f, 0.42f);
            m["TRAIL_HOLOGRAM"] = GetOrCreateEmissiveTrailMat("Mat_Trail_HologramCyan", new Color(0.25f, 0.96f, 1.0f, 0.90f), new Color(0.88f, 1.0f, 1.0f, 1f), 3.8f, 9.0f, 0.42f);
            m["TRAIL_STEALTHCLOAK"] = GetOrCreateEmissiveTrailMat("Mat_Trail_StealthGlass", new Color(0.85f, 0.88f, 0.92f, 0.48f), new Color(1.0f, 1.0f, 1.0f, 0.75f), 1.9f, 5.0f, 0.25f);
            m["TRAIL_PHANTOM"] = GetOrCreateEmissiveTrailMat("Mat_Trail_PhantomCrimson", new Color(1.0f, 0.20f, 0.62f, 0.92f), new Color(1.0f, 0.72f, 0.95f, 1f), 3.8f, 8.5f, 0.42f);
            m["TRAIL_KAMIKAZE"] = GetOrCreateEmissiveTrailMat("Mat_Trail_KamikazeOrange", new Color(1.0f, 0.42f, 0.05f, 0.96f), new Color(1.0f, 0.90f, 0.35f, 1f), 4.6f, 12.0f, 0.48f);
            m["TRAIL_ROCKET"] = GetOrCreateEmissiveTrailMat("Mat_Trail_RocketAmber", new Color(1.0f, 0.48f, 0.08f, 0.96f), new Color(1.0f, 0.94f, 0.60f, 1f), 4.2f, 11.0f, 0.45f);
            m["TRAIL_HOMING"] = GetOrCreateEmissiveTrailMat("Mat_Trail_HomingCrimson", new Color(1.0f, 0.22f, 0.26f, 0.96f), new Color(1.0f, 0.88f, 0.55f, 1f), 4.4f, 10.5f, 0.42f);
            m["TRAIL_SHOCK"] = GetOrCreateEmissiveTrailMat("Mat_Trail_ShockCyan", new Color(0.22f, 0.94f, 1.0f, 0.96f), new Color(0.92f, 1.0f, 1.0f, 1f), 4.4f, 12.0f, 0.50f);
            m["TRAIL_MANUAL"] = GetOrCreateEmissiveTrailMat("Mat_Trail_ManualEmerald", new Color(0.22f, 0.96f, 0.48f, 0.96f), new Color(0.88f, 1.0f, 0.88f, 1f), 4.0f, 9.5f, 0.38f);
            m["TRAIL_SWARM"] = GetOrCreateEmissiveTrailMat("Mat_Trail_SwarmMagenta", new Color(1.0f, 0.22f, 0.82f, 0.96f), new Color(1.0f, 0.85f, 0.98f, 1f), 4.4f, 11.5f, 0.45f);
            m["TRAIL_DRONE"] = GetOrCreateEmissiveTrailMat("Mat_Trail_DroneViolet", new Color(0.92f, 0.20f, 1.0f, 0.92f), new Color(0.96f, 0.80f, 1.0f, 1f), 4.0f, 10.0f, 0.45f);

            // Upgrade shared Resources tracer trail material to bloom too
            Material tracerTrail = GetOrCreateCustomShaderMatAtPath("Assets/Resources/VFX/AirCroft_TracerTrail.mat", "AirCroft/EmissiveTrail");
            if (tracerTrail != null)
            {
                if (tracerTrail.HasProperty("_MainColor")) tracerTrail.SetColor("_MainColor", Color.white);
                if (tracerTrail.HasProperty("_CoreColor")) tracerTrail.SetColor("_CoreColor", Color.white);
                if (tracerTrail.HasProperty("_EmissionIntensity")) tracerTrail.SetFloat("_EmissionIntensity", 3.6f);
                if (tracerTrail.HasProperty("_HeadFade")) tracerTrail.SetFloat("_HeadFade", 0.01f);
                EditorUtility.SetDirty(tracerTrail);
            }

            // --- Ordnance Shared PBR & Emissive Materials ---
            m["Mat_Missile_ArmorDark"] = GetOrCreateUrpLit("Mat_Ordnance_ArmorDark", new Color(0.09f, 0.10f, 0.14f), 0.70f, 0.64f);
            m["Mat_Missile_ArmorTrim"] = GetOrCreateUrpLit("Mat_Ordnance_ArmorTrim", new Color(0.24f, 0.27f, 0.34f), 0.86f, 0.72f);
            m["Mat_Missile_ArmorSteel"] = GetOrCreateUrpLit("Mat_Ordnance_ArmorSteel", new Color(0.34f, 0.38f, 0.45f), 0.82f, 0.68f);
            m["Mat_Missile_AccentYellow"] = GetOrCreateUrpLit("Mat_Ordnance_AccentYellow", new Color(0.99f, 0.90f, 0.04f), 0.18f, 0.66f, new Color(0.35f, 0.30f, 0.0f));
            m["Mat_Missile_EmissiveCrimson"] = GetOrCreateUrpLit("Mat_Ordnance_EmissiveCrimson", new Color(1f, 0.18f, 0.32f), 0f, 0.8f, new Color(1.0f, 0.18f, 0.34f) * 2.6f);
            m["Mat_Missile_EmissiveCyan"] = GetOrCreateUrpLit("Mat_Ordnance_EmissiveCyan", new Color(0.25f, 0.95f, 1f), 0f, 0.8f, new Color(0.28f, 0.96f, 1.0f) * 2.5f);
            m["Mat_Missile_EmissiveAmber"] = GetOrCreateUrpLit("Mat_Ordnance_EmissiveAmber", new Color(1f, 0.45f, 0.08f), 0f, 0.8f, new Color(1.0f, 0.45f, 0.08f) * 2.6f);
            m["Mat_Drone_EmissiveMagenta"] = GetOrCreateUrpLit("Mat_Ordnance_EmissiveMagenta", new Color(0.96f, 0.18f, 1f), 0f, 0.8f, new Color(0.96f, 0.20f, 1.0f) * 2.7f);
            m["ORD_MANUAL_GREEN"] = GetOrCreateUrpLit("Mat_Ordnance_EmissiveEmerald", new Color(0.22f, 0.96f, 0.48f), 0f, 0.8f, new Color(0.24f, 0.98f, 0.50f) * 2.5f);

            // --- Showcase Environment ---
            m["SHOWCASE_FLOOR"] = GetOrCreateUrpLit("Mat_Showcase_Floor", new Color(0.05f, 0.055f, 0.075f), 0.35f, 0.78f);
            m["SHOWCASE_PEDESTAL"] = GetOrCreateUrpLit("Mat_Showcase_Pedestal", new Color(0.10f, 0.08f, 0.12f), 0.65f, 0.60f);

            return m;
        }

        private static Material GetOrCreateUrpLit(string assetName, Color baseColor, float metallic, float smoothness, Color? emission = null)
        {
            string path = $"{MaterialsDir}/{assetName}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != null && (mat.shader.name == "AirCroft/StylizedPBR" || mat.shader.name == "AirCroft/CyberLandDeck" || mat.shader.name == "AirCroft/NeonTrim"))
            {
                // Preserve Stylized PBR / CyberLandDeck / NeonTrim upgrades from Phases 15-16
                return mat;
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.color = baseColor;
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", metallic);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", smoothness);

            if (emission.HasValue)
            {
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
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

        private static Material GetOrCreateCustomShaderMat(string assetName, string shaderName)
        {
            return GetOrCreateCustomShaderMatAtPath($"{MaterialsDir}/{assetName}.mat", shaderName);
        }

        private static Material GetOrCreateCustomShaderMatAtPath(string path, string shaderName)
        {
            string dir = System.IO.Path.GetDirectoryName(path).Replace("\\", "/");
            if (!string.IsNullOrEmpty(dir))
                EnsureFolder(dir);

            Shader sh = Shader.Find(shaderName);
            if (sh == null)
            {
                Debug.LogError($"[AirCroftAssetIntegration] Shader '{shaderName}' not found!");
                sh = Shader.Find("Universal Render Pipeline/Lit");
            }

            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(sh);
                AssetDatabase.CreateAsset(mat, path);
            }
            else if (mat.shader != null && (mat.shader.name == "AirCroft/StylizedPBR" || mat.shader.name == "AirCroft/CyberLandDeck" || mat.shader.name == "AirCroft/NeonTrim"))
            {
                // Preserve Stylized PBR / CyberLandDeck / NeonTrim upgrades from Phases 15-16
                return mat;
            }
            else if (mat.shader != sh)
            {
                mat.shader = sh;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateEmissiveTrailMat(
            string assetName,
            Color mainColor,
            Color coreColor,
            float intensity,
            float scrollSpeed,
            float turbulence)
        {
            Material mat = GetOrCreateCustomShaderMat(assetName, "AirCroft/EmissiveTrail");
            if (mat != null)
            {
                if (mat.HasProperty("_MainColor")) mat.SetColor("_MainColor", mainColor);
                if (mat.HasProperty("_CoreColor")) mat.SetColor("_CoreColor", coreColor);
                if (mat.HasProperty("_EmissionIntensity")) mat.SetFloat("_EmissionIntensity", intensity);
                if (mat.HasProperty("_ScrollSpeed")) mat.SetFloat("_ScrollSpeed", scrollSpeed);
                if (mat.HasProperty("_Turbulence")) mat.SetFloat("_Turbulence", turbulence);
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        private static void ApplyModelsToGameplayPrefabs(Dictionary<string, Material> mats)
        {
            GameObject jetFbx = AssetDatabase.LoadAssetAtPath<GameObject>(CyberJetFbx);
            if (jetFbx != null)
            {
                SwapAircraftPrefabVisuals("Assets/Prefabs/Aircraft.prefab", jetFbx, mats, overrideMat: null, wingTrailMat: mats["TRAIL_CYBERJET"], engineTrailMat: mats["TRAIL_CYBERJET_ENG"], scale: 1.0f, updateSockets: true);
                SwapAircraftPrefabVisuals("Assets/Prefabs/HoloClone.prefab", jetFbx, mats, overrideMat: mats["HOLOGRAM"], wingTrailMat: mats["TRAIL_HOLOGRAM"], engineTrailMat: mats["TRAIL_HOLOGRAM"], scale: 1.0f, updateSockets: false);
                SwapAircraftPrefabVisuals("Assets/Prefabs/PhantomWingman.prefab", jetFbx, mats, overrideMat: mats["PHANTOM"], wingTrailMat: mats["TRAIL_PHANTOM"], engineTrailMat: mats["TRAIL_PHANTOM"], scale: 0.78f, updateSockets: false);
            }
            else
            {
                Debug.LogWarning($"[AirCroftAssetIntegration] Missing {CyberJetFbx}");
            }

            // Ordnance prefabs + matching blooming HDR emissive trails
            SwapOrdnancePrefabVisuals("Assets/Prefabs/RocketProjectile.prefab", RocketDartFbx, mats, scale: 1.0f, swapCyanTo: null, trailMat: mats["TRAIL_ROCKET"], trailZ: -1.36f);
            SwapOrdnancePrefabVisuals("Assets/Prefabs/HomingMissileProjectile.prefab", HomingFbx, mats, scale: 1.05f, swapCyanTo: null, trailMat: mats["TRAIL_HOMING"], trailZ: -1.92f);
            SwapOrdnancePrefabVisuals("Assets/Prefabs/SwarmMissileProjectile.prefab", HomingFbx, mats, scale: 0.68f, swapCyanTo: mats["Mat_Drone_EmissiveMagenta"], trailMat: mats["TRAIL_SWARM"], trailZ: -1.92f);
            SwapOrdnancePrefabVisuals("Assets/Prefabs/ShockRocketProjectile.prefab", ShockCruiseFbx, mats, scale: 1.15f, swapCyanTo: null, trailMat: mats["TRAIL_SHOCK"], trailZ: -2.15f);
            SwapOrdnancePrefabVisuals("Assets/Prefabs/ManualMissileProjectile.prefab", ShockCruiseFbx, mats, scale: 1.05f, swapCyanTo: mats["ORD_MANUAL_GREEN"], trailMat: mats["TRAIL_MANUAL"], trailZ: -2.15f);
            SwapOrdnancePrefabVisuals("Assets/Prefabs/HackingDrone.prefab", HackingDroneFbx, mats, scale: 1.35f, swapCyanTo: null, trailMat: mats["TRAIL_DRONE"], trailZ: -0.92f);
        }

        private static void SwapAircraftPrefabVisuals(
            string prefabPath,
            GameObject jetFbx,
            Dictionary<string, Material> mats,
            Material overrideMat,
            Material wingTrailMat,
            Material engineTrailMat,
            float scale,
            bool updateSockets)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
                return;

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                Transform visuals = root.transform.Find("Visuals");
                if (visuals == null)
                {
                    Debug.LogWarning($"[AirCroftAssetIntegration] No 'Visuals' child found on {prefabPath}");
                    return;
                }

                // Preserve sockets & trail children; remove only old primitive meshes or old ModelRoot
                List<GameObject> toDestroy = new List<GameObject>();
                for (int i = 0; i < visuals.childCount; i++)
                {
                    Transform ch = visuals.GetChild(i);
                    string n = ch.name;
                    bool keep = n.StartsWith("Muzzle_") || n.StartsWith("Pylon_") || n.StartsWith("Exhaust_")
                                || n == "CenterOrigin"
                                || n == "Trail_Left" || n == "Trail_Right"
                                || n == "EngineTrail_Left" || n == "EngineTrail_Right";
                    if (!keep)
                        toDestroy.Add(ch.gameObject);
                }
                for (int i = 0; i < toDestroy.Count; i++)
                    Object.DestroyImmediate(toDestroy[i]);

                GameObject modelInst = InstantiateFbxClean(jetFbx, "CyberJetModel", visuals, Vector3.zero, Quaternion.identity, Vector3.one * scale);
                RemapMaterials(modelInst, mats, overrideMat, swapCyanTo: null);

                // 4 Exact Trails per Jet: 2 Wingtips + 2 Twin Engines (starting right inside copper exhaust nozzles!)
                EnsurePrefabTrail(visuals, "Trail_Left", new Vector3(-3.98f, -0.13f, -2.43f) * scale, wingTrailMat, 0.18f * scale, 0.02f, 0.95f);
                EnsurePrefabTrail(visuals, "Trail_Right", new Vector3(3.98f, -0.13f, -2.43f) * scale, wingTrailMat, 0.18f * scale, 0.02f, 0.95f);
                EnsurePrefabTrail(visuals, "EngineTrail_Left", new Vector3(-0.23f, -0.39f, -3.85f) * scale, engineTrailMat, 0.28f * scale, 0.04f, 0.45f);
                EnsurePrefabTrail(visuals, "EngineTrail_Right", new Vector3(0.23f, -0.39f, -3.85f) * scale, engineTrailMat, 0.28f * scale, 0.04f, 0.45f);

                if (updateSockets)
                {
                    SetChildLocalPos(visuals, "Muzzle_Left", new Vector3(-0.95f, -0.10f, 3.60f));
                    SetChildLocalPos(visuals, "Muzzle_Right", new Vector3(0.95f, -0.10f, 3.60f));
                    SetChildLocalPos(visuals, "Pylon_Left", new Vector3(-1.90f, -0.26f, -0.55f));
                    SetChildLocalPos(visuals, "Pylon_Right", new Vector3(1.90f, -0.26f, -0.55f));
                    SetChildLocalPos(visuals, "Exhaust_Socket", new Vector3(0f, -0.39f, -4.66f));
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void EnsurePrefabTrail(Transform parent, string trailName, Vector3 localPos, Material trailMat, float startW, float endW, float time)
        {
            Transform t = parent.Find(trailName);
            GameObject go;
            if (t == null)
            {
                go = new GameObject(trailName);
                go.transform.SetParent(parent, false);
            }
            else
            {
                go = t.gameObject;
            }
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;
            TrailRenderer tr = go.GetComponent<TrailRenderer>();
            if (tr == null) tr = go.AddComponent<TrailRenderer>();
            ConfigureTrailRenderer(tr, trailMat, startW, endW, time);
        }

        private static void SwapOrdnancePrefabVisuals(
            string prefabPath,
            string fbxPath,
            Dictionary<string, Material> mats,
            float scale,
            Material swapCyanTo,
            Material trailMat,
            float trailZ)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null || AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null)
                return;

            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                List<GameObject> toDestroy = new List<GameObject>();
                for (int i = 0; i < root.transform.childCount; i++)
                {
                    Transform ch = root.transform.GetChild(i);
                    // Preserve SmokeTrail or any TrailRenderer children!
                    if (ch.GetComponent<TrailRenderer>() != null || ch.name.Contains("Trail"))
                        continue;
                    toDestroy.Add(ch.gameObject);
                }
                for (int i = 0; i < toDestroy.Count; i++)
                    Object.DestroyImmediate(toDestroy[i]);

                GameObject modelInst = InstantiateFbxClean(fbx, "OrdnanceModel", root.transform, Vector3.zero, Quaternion.identity, Vector3.one * scale);
                RemapMaterials(modelInst, mats, overrideMat: null, swapCyanTo: swapCyanTo);

                // Reposition & upgrade any TrailRenderer child to our HDR Emissive Trail material!
                TrailRenderer[] trails = root.GetComponentsInChildren<TrailRenderer>(true);
                for (int i = 0; i < trails.Length; i++)
                {
                    trails[i].transform.localPosition = new Vector3(0f, 0f, trailZ * scale);
                    ConfigureTrailRenderer(trails[i], trailMat, Mathf.Max(0.28f, 0.42f * scale), 0.04f, trails[i].time);
                }

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void ConfigureTrailRenderer(TrailRenderer tr, Material trailMat, float startW, float endW, float time)
        {
            if (tr == null) return;
            if (trailMat != null) tr.sharedMaterial = trailMat;
            tr.time = time;
            tr.startWidth = startW;
            tr.endWidth = endW;
            tr.startColor = Color.white;
            tr.endColor = new Color(1f, 1f, 1f, 0f);
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.alignment = LineAlignment.View;
        }

        private static GameObject InstantiateFbxClean(GameObject fbxAsset, string name, Transform parent, Vector3 localPos, Quaternion localRot, Vector3 localScale)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxAsset);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = name;
            inst.transform.SetParent(parent, false);
            inst.transform.localPosition = localPos;
            inst.transform.localRotation = localRot;
            inst.transform.localScale = localScale;

            // Remove any extra colliders on pure visual children
            foreach (Collider col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            return inst;
        }

        private static void RemapMaterials(GameObject target, Dictionary<string, Material> mats, Material overrideMat, Material swapCyanTo)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Renderer rend = renderers[r];
                Material[] src = rend.sharedMaterials;
                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    if (overrideMat != null)
                    {
                        dst[i] = overrideMat;
                        continue;
                    }

                    string rawName = src[i] != null ? src[i].name : string.Empty;
                    string key = rawName.Replace(" (Instance)", "").Trim();
                    if (swapCyanTo != null && (key == "Mat_Missile_EmissiveCyan" || key == "Mat_Missile_EmissiveCrimson"))
                    {
                        dst[i] = swapCyanTo;
                    }
                    else if (mats.TryGetValue(key, out Material mapped))
                    {
                        dst[i] = mapped;
                    }
                    else
                    {
                        dst[i] = src[i] != null ? src[i] : mats["Mat_Missile_ArmorDark"];
                    }
                }
                rend.sharedMaterials = dst;
            }
        }

        private static void SetChildLocalPos(Transform parent, string childName, Vector3 pos)
        {
            Transform t = parent.Find(childName);
            if (t != null)
                t.localPosition = pos;
        }

        private static void BuildAssetShowcaseScene(Dictionary<string, Material> mats)
        {
            Scene previousScene = EditorSceneManager.GetActiveScene();
            string prevPath = previousScene.path;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Dark Cyberpunk Hangar Ambient & Fog + Phase 16A Night Sky IBL Cubemap
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.14f, 0.16f, 0.28f);
            RenderSettings.ambientEquatorColor = new Color(0.18f, 0.06f, 0.12f);
            RenderSettings.ambientGroundColor = new Color(0.04f, 0.04f, 0.06f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.05f, 0.04f, 0.08f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.012f;

            Cubemap nightIbl = AirCroftReflectionProbeSetup.LoadSkyCubemap(AirCroftReflectionProbeSetup.SkyTheme.Night);
            if (nightIbl != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = nightIbl;
                RenderSettings.reflectionIntensity = 1.45f;
            }
            Material nightSky = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberArena/Mat_CyberSkybox.mat");
            if (nightSky != null)
                RenderSettings.skybox = nightSky;

            // Main Camera with Orbit Controller
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = nightSky != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.035f, 0.025f, 0.055f);
            cam.fieldOfView = 50f;
            cam.farClipPlane = 500f;
            cam.allowHDR = true;
            UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            urpCam.antialiasingQuality = AntialiasingQuality.High;
            camGo.AddComponent<ShowcaseCameraController>();
            camGo.transform.position = new Vector3(0f, 8.8f, -21.5f);
            camGo.transform.LookAt(new Vector3(0f, 1.8f, -1.5f));

            // Global URP Post-Processing Volume (Bloom!)
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            if (profile != null)
            {
                GameObject volGo = new GameObject("Global Volume");
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            // Dramatic 3-Point Cyberpunk Hangar Lighting (Key casts soft shadows for PBR depth)
            CreateLight("KeyLight_Warm", LightType.Directional, new Vector3(0, 12, 0), new Vector3(42, -32, 0), new Color(1f, 0.94f, 0.88f), 1.6f, LightShadows.Soft);
            CreateLight("RimLight_Cyan", LightType.Directional, new Vector3(0, 10, 0), new Vector3(24, 145, 0), new Color(0.32f, 0.94f, 1f), 1.2f, LightShadows.None);
            CreateLight("RimLight_Crimson", LightType.Directional, new Vector3(0, 10, 0), new Vector3(18, -140, 0), new Color(1f, 0.22f, 0.42f), 0.95f, LightShadows.None);

            // Hangar Floor + Neon Trim Strips (marker name triggers clean v6 showcase refresh with Post-Processing enabled!)
            GameObject env = new GameObject("ShowcaseEnvironment_ShowcaseTrail_v6");
            CreateBox("Floor", env.transform, new Vector3(0f, -0.25f, 2f), new Vector3(64f, 0.5f, 64f), mats["SHOWCASE_FLOOR"]);
            CreateBox("NeonStrip_Left", env.transform, new Vector3(-18f, 0.02f, 2f), new Vector3(0.25f, 0.05f, 42f), mats["Mat_Missile_EmissiveCrimson"]);
            CreateBox("NeonStrip_Right", env.transform, new Vector3(18f, 0.02f, 2f), new Vector3(0.25f, 0.05f, 42f), mats["Mat_Missile_EmissiveCyan"]);
            CreateBox("NeonStrip_Front", env.transform, new Vector3(0f, 0.02f, -13.5f), new Vector3(36f, 0.05f, 0.25f), mats["Mat_Missile_AccentYellow"]);

            GameObject showcaseRoot = new GameObject("AssetLineup");

            // Exact measured Unity-space wingtip & twin-engine sockets for each jet (+Z = nose forward!)
            Vector3[] jet1Wings = { new Vector3(-3.98f, -0.13f, -2.43f), new Vector3(3.98f, -0.13f, -2.43f) };
            Vector3[] jet1Engines = { new Vector3(-0.23f, -0.39f, -3.85f), new Vector3(0.23f, -0.39f, -3.85f) };
            Vector3[] jet2Wings = { new Vector3(-3.68f, -0.07f, -0.22f), new Vector3(3.68f, -0.07f, -0.22f) };
            Vector3[] jet2Engines = { new Vector3(-0.24f, -0.29f, -4.68f), new Vector3(0.24f, -0.29f, -4.68f) };
            Vector3[] stealthWings = { new Vector3(-3.57f, -0.34f, -2.71f), new Vector3(3.57f, -0.34f, -2.71f) };
            Vector3[] stealthEngines = { new Vector3(-1.28f, -0.29f, -4.15f), new Vector3(1.28f, -0.29f, -4.15f) };

            // --- ROW 1 (BACK): ALL 3 PLAYER JETS WITH 4 EXACT TRAILS + PHASE 16C MACH DIAMONDS, HEAT HAZE & VORTICES ---
            PlaceShowcaseAsset("01_CyberJet_CrimsonGold", CyberJetFbx, showcaseRoot.transform, new Vector3(-11.0f, 2.3f, 8.5f), 160f, 1.0f, mats, null, null, "CYBERJET (DEFAULT)",
                mats["TRAIL_CYBERJET"], jet1Wings, 0.18f, 6.2f, mats["TRAIL_CYBERJET_ENG"], jet1Engines, 0.30f, 4.4f, addFlightVfx: true);
            PlaceShowcaseAsset("02_CyberJet2_WhiteTeal", CyberJet2Fbx, showcaseRoot.transform, new Vector3(0.0f, 2.3f, 9.5f), 160f, 1.0f, mats, null, null, "CYBERJET MK-II",
                mats["TRAIL_CYBERJET2"], jet2Wings, 0.18f, 6.2f, mats["TRAIL_CYBERJET2_ENG"], jet2Engines, 0.30f, 4.4f, addFlightVfx: true);
            PlaceShowcaseAsset("03_StealthWing_Blue", StealthWingFbx, showcaseRoot.transform, new Vector3(11.0f, 2.3f, 8.5f), 160f, 1.0f, mats, null, null, "STEALTH WING",
                mats["TRAIL_STEALTHWING"], stealthWings, 0.18f, 6.2f, mats["TRAIL_STEALTHWING_ENG"], stealthEngines, 0.32f, 4.4f, addFlightVfx: true);

            // --- ROW 2 (MIDDLE): ALL 4 LIVE ANIMATED CUSTOM URP SHADERS WITH 4 TRAILS EACH ---
            PlaceShowcaseAsset("04_HoloClone_Shader", CyberJetFbx, showcaseRoot.transform, new Vector3(-12.6f, 2.1f, -1.8f), 160f, 0.90f, mats, mats["HOLOGRAM"], null, "HOLO-CLONE (CYAN)",
                mats["TRAIL_HOLOGRAM"], jet1Wings, 0.16f, 5.2f, mats["TRAIL_HOLOGRAM"], jet1Engines, 0.26f, 3.8f);
            PlaceShowcaseAsset("05_StealthCloak_Shader", CyberJetFbx, showcaseRoot.transform, new Vector3(-4.2f, 2.1f, -1.8f), 160f, 0.90f, mats, mats["STEALTH"], null, "INVISIBILITY CLOAK",
                mats["TRAIL_STEALTHCLOAK"], jet1Wings, 0.14f, 4.8f, mats["TRAIL_STEALTHCLOAK"], jet1Engines, 0.22f, 3.5f);
            PlaceShowcaseAsset("06_PhantomWingman_Shader", CyberJetFbx, showcaseRoot.transform, new Vector3(4.2f, 2.1f, -1.8f), 160f, 0.85f, mats, mats["PHANTOM"], null, "PHANTOM WINGMAN",
                mats["TRAIL_PHANTOM"], jet1Wings, 0.16f, 5.2f, mats["TRAIL_PHANTOM"], jet1Engines, 0.26f, 3.8f);
            PlaceShowcaseAsset("07_Kamikaze_Shader", CyberJetFbx, showcaseRoot.transform, new Vector3(12.6f, 2.1f, -1.8f), 160f, 0.90f, mats, mats["KAMIKAZE"], null, "KAMIKAZE OVERDRIVE",
                mats["TRAIL_KAMIKAZE"], jet1Wings, 0.22f, 5.8f, mats["TRAIL_KAMIKAZE"], jet1Engines, 0.34f, 4.6f);

            // --- ROW 3 (FRONT): ALL 4 ORDNANCE ASSETS + EXACT REAR NOZZLE EXHAUST TRAILS ---
            PlaceShowcaseAsset("08_ShockCruiseMissile", ShockCruiseFbx, showcaseRoot.transform, new Vector3(-7.5f, 1.5f, -10.2f), 155f, 1.0f, mats, null, null, "SHOCK / EMP CRUISE",
                mats["TRAIL_SHOCK"], new[] { new Vector3(0f, 0f, -2.16f) }, 0.34f, 4.5f, null, null, 0f, 0f);
            PlaceShowcaseAsset("09_HomingMissile", HomingFbx, showcaseRoot.transform, new Vector3(-2.5f, 1.5f, -10.2f), 155f, 1.0f, mats, null, null, "HOMING INTERCEPTOR",
                mats["TRAIL_HOMING"], new[] { new Vector3(0f, 0f, -1.92f) }, 0.32f, 4.5f, null, null, 0f, 0f);
            PlaceShowcaseAsset("10_RocketDart", RocketDartFbx, showcaseRoot.transform, new Vector3(2.5f, 1.5f, -10.2f), 155f, 1.0f, mats, null, null, "ROCKET SALVO DART",
                mats["TRAIL_ROCKET"], new[] { new Vector3(0f, 0f, -1.37f) }, 0.30f, 4.2f, null, null, 0f, 0f);
            PlaceShowcaseAsset("11_HackingDrone", HackingDroneFbx, showcaseRoot.transform, new Vector3(7.5f, 1.6f, -10.2f), 155f, 1.1f, mats, null, null, "HACKING DRONE",
                mats["TRAIL_DRONE"], new[] { new Vector3(-0.15f, 0f, -0.96f), new Vector3(0.15f, 0f, -0.96f) }, 0.22f, 3.8f, null, null, 0f, 0f);

            EditorSceneManager.SaveScene(scene, ShowcaseScenePath);

            // Keep AssetShowcase open if it was already the active scene; otherwise return to previous scene
            if (!string.IsNullOrEmpty(prevPath) && prevPath != ShowcaseScenePath)
                EditorSceneManager.OpenScene(prevPath);
        }

        private static void PlaceShowcaseAsset(
            string bayName,
            string fbxPath,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            float scale,
            Dictionary<string, Material> mats,
            Material overrideMat,
            Material swapCyanTo,
            string labelText,
            Material wingTrailMat,
            Vector3[] wingSockets,
            float wingTrailWidth,
            float wingTrailLength,
            Material engineTrailMat,
            Vector3[] engineSockets,
            float engineTrailWidth,
            float engineTrailLength,
            bool addFlightVfx = false)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogWarning($"[AirCroftAssetIntegration] Showcase missing FBX: {fbxPath}");
                return;
            }

            GameObject bay = new GameObject(bayName);
            bay.transform.SetParent(parent, false);
            bay.transform.position = new Vector3(pos.x, 0f, pos.z);

            // Sleek pedestal disc under each asset
            CreateBox("Pedestal", bay.transform, new Vector3(0f, 0.12f, 0f), new Vector3(2.8f, 0.24f, 2.8f), mats["SHOWCASE_PEDESTAL"]);

            GameObject holder = new GameObject("HoverRig");
            holder.transform.SetParent(bay.transform, false);
            holder.transform.localPosition = new Vector3(0f, pos.y, 0f);
            holder.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
            holder.AddComponent<ShowcaseTurntable>();

            GameObject inst = InstantiateFbxClean(fbx, "Model", holder.transform, Vector3.zero, Quaternion.identity, Vector3.one * scale);
            RemapMaterials(inst, mats, overrideMat, swapCyanTo);

            // Attach wingtip / primary trails + twin engine trails at exact verified sockets (scaled to match model)!
            AttachShowcaseRibbons(holder.transform, "WingTrail", wingTrailMat, wingSockets, scale, wingTrailWidth * scale, wingTrailLength);
            AttachShowcaseRibbons(holder.transform, "EngineTrail", engineTrailMat, engineSockets, scale, engineTrailWidth * scale, engineTrailLength);

            if (addFlightVfx && engineSockets != null && engineSockets.Length >= 2 && wingSockets != null && wingSockets.Length >= 2)
            {
                AircraftThrusterVfx vfx = holder.AddComponent<AircraftThrusterVfx>();
                vfx.ConfigureNozzles(engineSockets[0] * scale, engineSockets[1] * scale);
                vfx.ConfigureWingtips(wingSockets[0] * scale, wingSockets[1] * scale);
                vfx.ConfigureShowcaseAutoDemo(ThrusterVisualMode.Afterburner, highGVortex: true);
            }

            // Crisp floating 3D label facing camera cleanly (0 deg Y = reads left-to-right from -Z!)
            GameObject lblGo = new GameObject("Label");
            lblGo.transform.SetParent(bay.transform, false);
            lblGo.transform.localPosition = new Vector3(0f, 0.36f, -1.95f);
            lblGo.transform.localRotation = Quaternion.Euler(32f, 0f, 0f);
            TextMesh tm = lblGo.AddComponent<TextMesh>();
            tm.text = labelText;
            tm.characterSize = 0.105f;
            tm.fontSize = 36;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = overrideMat == mats["HOLOGRAM"]
                ? new Color(0.37f, 0.96f, 1f)
                : (overrideMat == mats["STEALTH"]
                    ? new Color(0.88f, 0.91f, 0.94f)
                    : (overrideMat == mats["KAMIKAZE"]
                        ? new Color(1f, 0.52f, 0.08f)
                        : (overrideMat == mats["PHANTOM"] ? new Color(1f, 0.24f, 0.48f) : new Color(0.99f, 0.93f, 0.04f))));
        }

        private static void AttachShowcaseRibbons(Transform parent, string prefix, Material trailMat, Vector3[] sockets, float scale, float width, float length)
        {
            if (trailMat == null || sockets == null || sockets.Length == 0)
                return;

            for (int t = 0; t < sockets.Length; t++)
            {
                GameObject tGo = new GameObject($"{prefix}_{t}");
                tGo.transform.SetParent(parent, false);
                tGo.transform.localPosition = sockets[t] * scale;
                tGo.transform.localRotation = Quaternion.identity;

                LineRenderer lr = tGo.AddComponent<LineRenderer>();
                lr.sharedMaterial = trailMat;
                lr.startWidth = width;
                lr.endWidth = 0.02f;
                lr.startColor = Color.white;
                lr.endColor = new Color(1f, 1f, 1f, 0f);
                lr.shadowCastingMode = ShadowCastingMode.Off;
                lr.receiveShadows = false;
                lr.alignment = LineAlignment.View;
                lr.textureMode = LineTextureMode.Stretch;
                lr.numCapVertices = 2;

                ShowcaseWindTunnelTrail wind = tGo.AddComponent<ShowcaseWindTunnelTrail>();
                wind.Configure(length);
            }
        }

        private static void CreateLight(string name, LightType type, Vector3 pos, Vector3 euler, Color col, float intensity, LightShadows shadows = LightShadows.None)
        {
            GameObject go = new GameObject(name);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(euler);
            Light l = go.AddComponent<Light>();
            l.type = type;
            l.color = col;
            l.intensity = intensity;
            l.shadows = shadows;
        }

        private static void CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            Renderer r = go.GetComponent<Renderer>();
            if (r != null && mat != null)
                r.sharedMaterial = mat;
        }
    }
}

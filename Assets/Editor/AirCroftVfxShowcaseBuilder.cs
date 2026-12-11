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
    /// Builds Assets/Scenes/VfxShowcase.unity — an interactive dark Cyberpunk VFX Test Range
    /// featuring a live CyberJet (with dynamic twin thruster plumes, damage smoke & 4 trails),
    /// a Hologram Target Dummy, ACES + Bloom post-processing, and on-screen trigger buttons.
    /// </summary>
    public static class AirCroftVfxShowcaseBuilder
    {
        private const string VfxScenePath     = "Assets/Scenes/VfxShowcase.unity";
        private const string CyberJetFbxPath  = "Assets/Models/Aircraft/CyberJet.fbx";
        private const string VolumeProfilePath = "Assets/Settings/SampleSceneProfile.asset";
        private const string SceneMarker      = "VfxShowcase_v1";

        [InitializeOnLoadMethod]
        private static void AutoBuildOnceIfMissing()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                if (AssetDatabase.LoadAssetAtPath<GameObject>(CyberJetFbxPath) == null)
                    return;
                if (Shader.Find("AirCroft/ThrusterPlume") == null || Shader.Find("AirCroft/ShockwaveRing") == null)
                    return;
                if (System.IO.File.Exists(VfxScenePath) && System.IO.File.ReadAllText(VfxScenePath).Contains(SceneMarker))
                    return;

                Scene active = EditorSceneManager.GetActiveScene();
                if (active.isDirty)
                    return;

                BuildVfxShowcaseSceneInternal(promptSave: false);
            };
        }

        [MenuItem("AirCroft/Assets/Build VFX Test Showcase Scene (Phase 6C)")]
        public static void BuildVfxShowcaseMenu()
        {
            BuildVfxShowcaseSceneInternal(promptSave: true);
        }

        private static void BuildVfxShowcaseSceneInternal(bool promptSave)
        {
            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: false);

            Scene prevScene = EditorSceneManager.GetActiveScene();
            string prevPath = prevScene.path;
            if (promptSave)
                EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Dark Cyberpunk Range Ambient & Fog so HDR bloom + dynamic explosion PointLights pop!
            Material skyMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberArena/Mat_CyberSkybox.mat");
            if (skyMat != null)
                RenderSettings.skybox = skyMat;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor     = new Color(0.14f, 0.18f, 0.30f);
            RenderSettings.ambientEquatorColor = new Color(0.22f, 0.08f, 0.18f);
            RenderSettings.ambientGroundColor  = new Color(0.05f, 0.05f, 0.08f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.06f, 0.035f, 0.10f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0025f;

            // Main Camera with URP ACES + Bloom & SMAA High
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = skyMat != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.025f, 0.055f);
            cam.fieldOfView = 52f;
            cam.farClipPlane = 1500f;
            cam.allowHDR = true;

            UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            urpCam.antialiasingQuality = AntialiasingQuality.High;

            // Global Post-Processing Volume (ACES + Bloom!)
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile != null)
            {
                GameObject volGo = new GameObject("Global Volume");
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            // Dramatic 3-Point Range Lighting
            CreateLight("KeyLight_Moon", LightType.Directional, new Vector3(40f, -35f, 0f), new Color(0.84f, 0.90f, 1.0f), 1.55f);
            CreateLight("RimLight_Cyan", LightType.Directional, new Vector3(20f, 145f, 0f), new Color(0.26f, 0.92f, 1.0f), 0.95f);

            // Range Floor + Distance Lanes (reflects explosion PointLights!)
            GameObject env = new GameObject($"VfxRangeEnvironment_{SceneMarker}");
            Material floorMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_Showcase_Floor.mat");
            Material cyanTrim = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberArena/Mat_Arena_TrimCyan.mat");
            Material crimTrim = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberArena/Mat_Arena_TrimCrimson.mat");
            Material goldTrim = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberArena/Mat_Arena_TrimGold.mat");

            CreateBox("RangeFloor", env.transform, new Vector3(0f, -0.5f, 20f), new Vector3(280f, 1f, 320f), floorMat);
            CreateBox("LaneRail_L", env.transform, new Vector3(-26f, 0.05f, 20f), new Vector3(0.4f, 0.1f, 180f), cyanTrim);
            CreateBox("LaneRail_R", env.transform, new Vector3( 26f, 0.05f, 20f), new Vector3(0.4f, 0.1f, 180f), crimTrim);
            CreateBox("TargetPad",  env.transform, new Vector3(0f, 0.08f, 44f),   new Vector3(14f, 0.16f, 14f), goldTrim);

            // --- 1. DEMO CYBERJET (with live AircraftThrusterVfx + 4 wind-tunnel trails!) ---
            GameObject jetFbx = AssetDatabase.LoadAssetAtPath<GameObject>(CyberJetFbxPath);
            GameObject demoJet = new GameObject("DemoCyberJet");
            demoJet.transform.position = new Vector3(0f, 4.0f, -8f);
            demoJet.transform.rotation = Quaternion.identity; // +Z nose pointing straight at Target Dummy!

            if (jetFbx != null)
            {
                GameObject jetModel = (GameObject)PrefabUtility.InstantiatePrefab(jetFbx);
                PrefabUtility.UnpackPrefabInstance(jetModel, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                jetModel.name = "CyberJetModel";
                jetModel.transform.SetParent(demoJet.transform, false);
                ApplyCyberJetDefaultMaterials(jetModel);
            }

            demoJet.AddComponent<AircraftThrusterVfx>();

            // Attach 2 wingtip wind-tunnel trails so the jet looks alive while hovering
            Material wingTrailMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_Trail_CyberJet.mat");
            if (wingTrailMat != null)
            {
                AttachTrail(demoJet.transform, "WingTrail_L", new Vector3(-3.98f, -0.13f, -2.43f), wingTrailMat, 0.18f, 9f);
                AttachTrail(demoJet.transform, "WingTrail_R", new Vector3( 3.98f, -0.13f, -2.43f), wingTrailMat, 0.18f, 9f);
            }

            // --- 2. HOLOGRAM TARGET DUMMY (52m straight ahead of Demo Jet for weapon & explosion tests!) ---
            GameObject targetDummy = new GameObject("TargetDummy_Holo");
            targetDummy.transform.position = new Vector3(0f, 4.5f, 44f);
            targetDummy.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            Material holoMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_HoloClone_Hologram.mat");
            if (jetFbx != null)
            {
                GameObject dummyModel = (GameObject)PrefabUtility.InstantiatePrefab(jetFbx);
                PrefabUtility.UnpackPrefabInstance(dummyModel, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                dummyModel.name = "TargetModel";
                dummyModel.transform.SetParent(targetDummy.transform, false);
                if (holoMat != null)
                {
                    foreach (Renderer r in dummyModel.GetComponentsInChildren<Renderer>(true))
                    {
                        Material[] arr = new Material[r.sharedMaterials.Length];
                        for (int i = 0; i < arr.Length; i++) arr[i] = holoMat;
                        r.sharedMaterials = arr;
                    }
                }
            }

            // --- 3. INTERACTIVE VFX TEST CONTROLLER (On-Screen Buttons + 1-9 Keys + Right-Drag Orbit) ---
            GameObject ctrlGo = new GameObject("VfxShowcaseController");
            VfxShowcaseController ctrl = ctrlGo.AddComponent<VfxShowcaseController>();
            SerializedObject so = new SerializedObject(ctrl);
            so.FindProperty("_demoJetRoot").objectReferenceValue = demoJet.transform;
            so.FindProperty("_targetDummyRoot").objectReferenceValue = targetDummy.transform;
            so.FindProperty("_orbitCamera").objectReferenceValue = cam;
            so.FindProperty("_stealthMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/VFX/AirCroft_StealthCloak.mat");
            so.FindProperty("_kamikazeMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/VFX/AirCroft_Kamikaze.mat");
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.SaveScene(scene, VfxScenePath);
            if (!string.IsNullOrEmpty(prevPath) && prevPath != VfxScenePath && System.IO.File.Exists(prevPath))
                EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[AirCroftVfxShowcaseBuilder] Built Assets/Scenes/VfxShowcase.unity — press Play to test all Phase 6C VFX!");
        }

        private static void ApplyCyberJetDefaultMaterials(GameObject target)
        {
            Material armor = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_CyberJet_ArmorDark.mat");
            Material canopy = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_CyberJet_CanopyGold.mat");
            Material frame = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_CyberJet_Titanium.mat");
            Material gold = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_CyberJet_NeonGold.mat");
            Material burn = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_CyberJet_Afterburner.mat");
            Material copper = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/CyberAssets/Mat_CyberJet_NozzleCopper.mat");

            foreach (Renderer r in target.GetComponentsInChildren<Renderer>(true))
            {
                Material[] src = r.sharedMaterials;
                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string k = src[i] != null ? src[i].name.Replace(" (Instance)", "").Trim() : "";
                    if (k == "CyberJet_Armor_Dark" && armor != null) dst[i] = armor;
                    else if (k == "CyberJet_Canopy_Glass" && canopy != null) dst[i] = canopy;
                    else if (k == "CyberJet_Frame_Titanium" && frame != null) dst[i] = frame;
                    else if (k == "CyberJet_Neon_Cyan" && gold != null) dst[i] = gold;
                    else if ((k == "CyberJet_Neon_Magenta" || k == "Material") && burn != null) dst[i] = burn;
                    else if (k == "Material.007" && copper != null) dst[i] = copper;
                    else dst[i] = src[i];
                }
                r.sharedMaterials = dst;
            }
        }

        private static void AttachTrail(Transform parent, string name, Vector3 localPos, Material mat, float width, float length)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = mat;
            lr.startWidth = width;
            lr.endWidth = 0.02f;
            lr.startColor = Color.white;
            lr.endColor = new Color(1f, 1f, 1f, 0f);
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.alignment = LineAlignment.View;
            lr.textureMode = LineTextureMode.Stretch;
            go.AddComponent<ShowcaseWindTunnelTrail>().Configure(length);
        }

        private static void CreateLight(string name, LightType type, Vector3 euler, Color col, float intensity)
        {
            GameObject go = new GameObject(name);
            go.transform.rotation = Quaternion.Euler(euler);
            Light l = go.AddComponent<Light>();
            l.type = type;
            l.color = col;
            l.intensity = intensity;
        }

        private static void CreateBox(string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        }
    }
}

using System.Collections.Generic;
using AirCroft.Aircraft;
using FishNet.Managing.Object;
using FishNet.Object;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace AirCroft.Editor
{
    /// <summary>
    /// Phase 8A — Builds all 3 playable fighter jet prefabs (CyberJet Mk.I, CyberJet Mk-II, Stealth Wing)
    /// sharing identical DefaultAircraftStats for pure balance while giving each jet its exact Blender FBX,
    /// PBR materials, 4 wing/engine trails, and twin thruster nozzle sockets. Registers all 3 in FishNet's
    /// DefaultPrefabObjects and generates Assets/Resources/AircraftCatalog.asset.
    /// </summary>
    public static class AirCroftJetVariantsSetup
    {
        private const string BaseAircraftPrefabPath  = "Assets/Prefabs/Aircraft.prefab";
        private const string Mk2AircraftPrefabPath   = "Assets/Prefabs/Aircraft_CyberJet2.prefab";
        private const string StealthPrefabPath       = "Assets/Prefabs/Aircraft_StealthWing.prefab";
        private const string CatalogAssetPath        = "Assets/Resources/AircraftCatalog.asset";
        private const string DefaultPrefabsAssetPath = "Assets/DefaultPrefabObjects.asset";
        private const string MaterialsDir            = "Assets/Materials/CyberAssets";

        private const string CyberJet2Fbx   = "Assets/Models/Aircraft/CyberJet2.fbx";
        private const string StealthWingFbx = "Assets/Models/Aircraft/StealthWing.fbx";

        [MenuItem("AirCroft/Assets/Build 3 Playable Jet Prefabs & Catalog")]
        public static void BuildAllPlayableJetsMenu()
        {
            BuildAllPlayableJets(logSummary: true);
        }

        public static void BuildAllPlayableJets(bool logSummary = true)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(BaseAircraftPrefabPath) == null)
            {
                Debug.LogError($"[AirCroftJetVariantsSetup] Missing base prefab {BaseAircraftPrefabPath}");
                return;
            }

            // 1. Ensure CyberJet Mk.I base prefab has explicit AircraftThrusterVfx nozzle & wingtip sockets baked
            ConfigureBaseJetThrusters(BaseAircraftPrefabPath,
                new Vector3(-0.23f, -0.39f, -3.72f),
                new Vector3( 0.23f, -0.39f, -3.72f),
                new Vector3(-3.98f, -0.13f, -2.43f),
                new Vector3( 3.98f, -0.13f, -2.43f));

            // 2. Build CyberJet Mk-II (White / Graphite / Teal / Magenta)
            Dictionary<string, Material> matMap = LoadKnownJetMaterials();
            BuildVariantPrefab(
                Mk2AircraftPrefabPath,
                CyberJet2Fbx,
                matMap,
                wingTrailMat: LoadMat("Mat_Trail_CyberJet2"),
                engineTrailMat: LoadMat("Mat_Trail_CyberJet2_Engine"),
                wingLeft:   new Vector3(-3.68f, -0.07f, -0.22f),
                wingRight:  new Vector3( 3.68f, -0.07f, -0.22f),
                engLeft:    new Vector3(-0.24f, -0.29f, -4.68f),
                engRight:   new Vector3( 0.24f, -0.29f, -4.68f),
                nozLeft:    new Vector3(-0.24f, -0.29f, -4.52f),
                nozRight:   new Vector3( 0.24f, -0.29f, -4.52f),
                exhaustPos: new Vector3( 0.00f, -0.29f, -4.85f));

            // 3. Build Stealth Wing (Midnight Graphite & Electric Blue)
            BuildVariantPrefab(
                StealthPrefabPath,
                StealthWingFbx,
                matMap,
                wingTrailMat: LoadMat("Mat_Trail_StealthWing"),
                engineTrailMat: LoadMat("Mat_Trail_StealthWing_Engine"),
                wingLeft:   new Vector3(-3.57f, -0.34f, -2.71f),
                wingRight:  new Vector3( 3.57f, -0.34f, -2.71f),
                engLeft:    new Vector3(-1.28f, -0.29f, -4.15f),
                engRight:   new Vector3( 1.28f, -0.29f, -4.15f),
                nozLeft:    new Vector3(-1.28f, -0.29f, -4.00f),
                nozRight:   new Vector3( 1.28f, -0.29f, -4.00f),
                exhaustPos: new Vector3( 0.00f, -0.29f, -4.40f));

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            NetworkObject jet1Nob = AssetDatabase.LoadAssetAtPath<NetworkObject>(BaseAircraftPrefabPath);
            NetworkObject jet2Nob = AssetDatabase.LoadAssetAtPath<NetworkObject>(Mk2AircraftPrefabPath);
            NetworkObject jet3Nob = AssetDatabase.LoadAssetAtPath<NetworkObject>(StealthPrefabPath);

            // 4. Register all 3 prefabs in FishNet DefaultPrefabObjects
            RegisterInFishNetPrefabs(jet1Nob, jet2Nob, jet3Nob);

            // 5. Create/update Resources/AircraftCatalog.asset
            CreateOrUpdateCatalog(jet1Nob, jet2Nob, jet3Nob);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (logSummary)
            {
                Debug.Log("[AirCroftJetVariantsSetup] Built & registered all 3 playable jet prefabs (CyberJet Mk.I, CyberJet Mk-II, Stealth Wing) and updated Assets/Resources/AircraftCatalog.asset.");
            }
        }

        private static void ConfigureBaseJetThrusters(string prefabPath, Vector3 leftNoz, Vector3 rightNoz, Vector3 leftWing, Vector3 rightWing)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                AircraftThrusterVfx vfx = root.GetComponent<AircraftThrusterVfx>();
                if (vfx == null)
                    vfx = root.AddComponent<AircraftThrusterVfx>();
                vfx.ConfigureNozzles(leftNoz, rightNoz);
                vfx.ConfigureWingtips(leftWing, rightWing);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void BuildVariantPrefab(
            string targetPrefabPath,
            string fbxPath,
            Dictionary<string, Material> matMap,
            Material wingTrailMat,
            Material engineTrailMat,
            Vector3 wingLeft,
            Vector3 wingRight,
            Vector3 engLeft,
            Vector3 engRight,
            Vector3 nozLeft,
            Vector3 nozRight,
            Vector3 exhaustPos)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogError($"[AirCroftJetVariantsSetup] Missing FBX: {fbxPath}");
                return;
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(targetPrefabPath) == null)
                AssetDatabase.CopyAsset(BaseAircraftPrefabPath, targetPrefabPath);

            GameObject root = PrefabUtility.LoadPrefabContents(targetPrefabPath);
            try
            {
                Transform visuals = root.transform.Find("Visuals");
                if (visuals == null)
                {
                    Debug.LogError($"[AirCroftJetVariantsSetup] No 'Visuals' child on {targetPrefabPath}");
                    return;
                }

                // Clear old jet mesh children while keeping sockets & trail transforms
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

                GameObject modelInst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
                PrefabUtility.UnpackPrefabInstance(modelInst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                modelInst.name = "JetMeshModel";
                modelInst.transform.SetParent(visuals, false);
                modelInst.transform.localPosition = Vector3.zero;
                modelInst.transform.localRotation = Quaternion.identity;
                modelInst.transform.localScale = Vector3.one;

                foreach (Collider col in modelInst.GetComponentsInChildren<Collider>(true))
                    Object.DestroyImmediate(col);

                RemapJetMaterials(modelInst, matMap);

                // Configure exact 4 trails for this airframe
                SetTrail(visuals, "Trail_Left",        wingLeft,  wingTrailMat,   0.18f, 0.02f, 0.95f);
                SetTrail(visuals, "Trail_Right",       wingRight, wingTrailMat,   0.18f, 0.02f, 0.95f);
                SetTrail(visuals, "EngineTrail_Left",  engLeft,   engineTrailMat, 0.28f, 0.04f, 0.45f);
                SetTrail(visuals, "EngineTrail_Right", engRight,  engineTrailMat, 0.28f, 0.04f, 0.45f);

                Transform exhaust = visuals.Find("Exhaust_Socket");
                if (exhaust != null)
                    exhaust.localPosition = exhaustPos;

                AircraftThrusterVfx vfx = root.GetComponent<AircraftThrusterVfx>();
                if (vfx == null)
                    vfx = root.AddComponent<AircraftThrusterVfx>();
                vfx.ConfigureNozzles(nozLeft, nozRight);
                vfx.ConfigureWingtips(wingLeft, wingRight);

                PrefabUtility.SaveAsPrefabAsset(root, targetPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetTrail(Transform parent, string trailName, Vector3 localPos, Material mat, float startW, float endW, float time)
        {
            Transform t = parent.Find(trailName);
            GameObject go = t != null ? t.gameObject : new GameObject(trailName);
            if (t == null) go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.identity;

            TrailRenderer tr = go.GetComponent<TrailRenderer>();
            if (tr == null) tr = go.AddComponent<TrailRenderer>();
            if (mat != null) tr.sharedMaterial = mat;
            tr.time = time;
            tr.startWidth = startW;
            tr.endWidth = endW;
            tr.minVertexDistance = 0.25f;
            tr.shadowCastingMode = ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.alignment = LineAlignment.View;
        }

        private static Dictionary<string, Material> LoadKnownJetMaterials()
        {
            Dictionary<string, Material> m = new Dictionary<string, Material>();
            // CyberJet Mk-II
            AddIfPresent(m, "CyberJet2_Armor_White",    "Mat_CyberJet2_ArmorWhite");
            AddIfPresent(m, "CyberJet2_Canopy_TealGlass","Mat_CyberJet2_CanopyTeal");
            AddIfPresent(m, "CyberJet2_Frame_Graphite", "Mat_CyberJet2_Graphite");
            AddIfPresent(m, "CyberJet2_Neon_Teal",      "Mat_CyberJet2_NeonTeal");
            AddIfPresent(m, "CyberJet2_Neon_Magenta",   "Mat_CyberJet2_NeonMagenta");
            // Stealth Wing
            AddIfPresent(m, "Material.001",             "Mat_StealthWing_Hull");
            AddIfPresent(m, "Material.003",             "Mat_StealthWing_NeonBlue");
            AddIfPresent(m, "Material.004",             "Mat_StealthWing_Trim");
            AddIfPresent(m, "fire 1",                   "Mat_StealthWing_Exhaust");
            return m;
        }

        private static void AddIfPresent(Dictionary<string, Material> dict, string key, string assetName)
        {
            Material mat = LoadMat(assetName);
            if (mat != null)
                dict[key] = mat;
        }

        private static Material LoadMat(string assetName)
        {
            return AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/{assetName}.mat");
        }

        private static void RemapJetMaterials(GameObject target, Dictionary<string, Material> matMap)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] src = renderers[r].sharedMaterials;
                Material[] dst = new Material[src.Length];
                for (int i = 0; i < src.Length; i++)
                {
                    string key = src[i] != null ? src[i].name.Replace(" (Instance)", "").Trim() : string.Empty;
                    if (matMap.TryGetValue(key, out Material mapped))
                        dst[i] = mapped;
                    else
                        dst[i] = src[i];
                }
                renderers[r].sharedMaterials = dst;
            }
        }

        private static void RegisterInFishNetPrefabs(params NetworkObject[] prefabs)
        {
            DefaultPrefabObjects dpo = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(DefaultPrefabsAssetPath);
            if (dpo == null)
            {
                Debug.LogWarning($"[AirCroftJetVariantsSetup] Could not find {DefaultPrefabsAssetPath}.");
                return;
            }

            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i] != null)
                    dpo.AddObject(prefabs[i], checkForDuplicates: true);
            }
            EditorUtility.SetDirty(dpo);
        }

        private static void CreateOrUpdateCatalog(NetworkObject jet1, NetworkObject jet2, NetworkObject jet3)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");

            AircraftCatalogSO catalog = AssetDatabase.LoadAssetAtPath<AircraftCatalogSO>(CatalogAssetPath);
            if (catalog == null)
            {
                catalog = ScriptableObject.CreateInstance<AircraftCatalogSO>();
                AssetDatabase.CreateAsset(catalog, CatalogAssetPath);
            }

            Texture2D prevJet1 = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/Sprites/Jets/jet_cyberjet.png");
            Texture2D prevJet2 = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/Sprites/Jets/jet_cyberjet_mk2.png");
            Texture2D prevJet3 = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/UI/Sprites/Jets/jet_stealth_wing.png");

            catalog.Jets = new[]
            {
                new AircraftCatalogSO.JetEntry
                {
                    JetId = AircraftCatalogSO.JetIdCyberJet,
                    DisplayName = "CYBERJET MK.I",
                    Designation = "ARASAKA // CRIMSON-GOLD",
                    Description = "Crimson titanium delta-wing frame with gilded solar canopy and twin amber plasma thrusters.",
                    AccentColor = new Color(1.0f, 0.24f, 0.36f, 1f),
                    SecondaryColor = new Color(0.99f, 0.93f, 0.04f, 1f),
                    PreviewTexture = prevJet1,
                    Prefab = jet1
                },
                new AircraftCatalogSO.JetEntry
                {
                    JetId = AircraftCatalogSO.JetIdCyberJetMk2,
                    DisplayName = "CYBERJET MK-II",
                    Designation = "MILITECH // CERAMIC-TEAL",
                    Description = "Pearl-ceramic air superiority frame with cyan optical canopy and magenta afterburner exhaust.",
                    AccentColor = new Color(0.18f, 0.96f, 1.0f, 1f),
                    SecondaryColor = new Color(1.0f, 0.18f, 0.62f, 1f),
                    PreviewTexture = prevJet2,
                    Prefab = jet2
                },
                new AircraftCatalogSO.JetEntry
                {
                    JetId = AircraftCatalogSO.JetIdStealthWing,
                    DisplayName = "STEALTH WING",
                    Designation = "NETWATCH // OBSIDIAN-BLUE",
                    Description = "Low-profile faceted flying-wing silhouette finished in matte carbon and electric cobalt trim.",
                    AccentColor = new Color(0.30f, 0.68f, 1.0f, 1f),
                    SecondaryColor = new Color(0.18f, 0.92f, 1.0f, 1f),
                    PreviewTexture = prevJet3,
                    Prefab = jet3
                }
            };

            EditorUtility.SetDirty(catalog);
        }
    }
}

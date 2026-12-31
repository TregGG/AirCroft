using System.Collections.Generic;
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
    /// Phase 15B — Builds Assets/Scenes/PbrShowcase.unity: a dedicated PBR inspection gallery displaying
    /// all 3 player jets, close-up PBR material spheres/cubes (Jet + City Concrete/Steel), and a lineup
    /// of hero Megacity buildings & bridges with live 1=Day / 2=Sunset / 3=Night lighting & material switching.
    /// </summary>
    public static class AirCroftPbrShowcaseBuilder
    {
        private const string ScenePath = "Assets/Scenes/PbrShowcase.unity";
        private const string JetMatDir = "Assets/Materials/CyberAssets";
        private const string NightDir  = "Assets/Materials/CyberArena";
        private const string DayDir    = "Assets/Materials/CyberArena_Day";
        private const string SunsetDir = "Assets/Materials/CyberArena_Sunset";

        [MenuItem("AirCroft/Assets/Phase 15B: Build PBR Architecture & Jet Showcase Scene")]
        public static void BuildPbrShowcaseSceneMenu()
        {
            BuildPbrShowcaseScene(logSummary: true);
        }

        public static void BuildPbrShowcaseScene(bool logSummary = true)
        {
            Scene previous = EditorSceneManager.GetActiveScene();
            string prevPath = previous.path;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // Start with bright Coastal Day defaults so Scene View immediately shows crisp PBR normals & specular
            Material daySky    = LoadMat(DayDir, "Mat_CyberSkybox");
            Material sunsetSky = LoadMat(SunsetDir, "Mat_CyberSkybox");
            Material nightSky  = LoadMat(NightDir, "Mat_CyberSkybox");

            RenderSettings.skybox = daySky != null ? daySky : nightSky;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.72f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.58f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.25f, 0.28f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.68f, 0.80f, 0.92f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0018f;

            // Global URP Post-Processing Volume
            VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            if (profile != null)
            {
                GameObject volGo = new GameObject("Global Volume");
                Volume vol = volGo.AddComponent<Volume>();
                vol.isGlobal = true;
                vol.sharedProfile = profile;
            }

            // 3-Point Rig (Key Sun + Cool Sky Fill + Grazing Rim)
            Light keyLight  = CreateDirLight("KeyLight_Sun",  new Vector3(48f, -34f, 0f), new Color(1.0f, 0.97f, 0.90f), 2.15f, LightShadows.Soft);
            Light fillLight = CreateDirLight("FillLight_Sky", new Vector3(26f, 145f, 0f), new Color(0.62f, 0.82f, 1.0f), 0.75f, LightShadows.None);
            Light rimLight  = CreateDirLight("RimLight_Edge", new Vector3(18f, -155f, 0f), new Color(1.0f, 0.92f, 0.82f), 0.45f, LightShadows.None);

            // Ground Deck
            GameObject env = new GameObject("ShowcaseFloor");
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "GalleryDeck";
            floor.transform.SetParent(env.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 62f);
            floor.transform.localScale = new Vector3(260f, 1f, 220f);
            Material floorMat = LoadMat(JetMatDir, "Mat_Showcase_Floor");
            if (floorMat != null) floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            List<PbrShowcaseController.ThemeMaterialSlot> themeSlots = new List<PbrShowcaseController.ThemeMaterialSlot>();

            // =========================================================================
            // ZONE 1 (Z = 0): ALL 3 PLAYABLE JETS CLOSE-UP
            // =========================================================================
            GameObject jetsRoot = new GameObject("01_Jets_PBR_Lineup");
            PlaceJetPrefab("CyberJet_Mk1",  "Assets/Prefabs/Aircraft.prefab",             jetsRoot.transform, new Vector3(-12f, 2.2f, 0f), 155f, "CYBERJET MK.I (PBR)");
            PlaceJetPrefab("CyberJet_Mk2",  "Assets/Prefabs/Aircraft_CyberJet2.prefab",   jetsRoot.transform, new Vector3(  0f, 2.2f, 0f), 155f, "CYBERJET MK-II (PBR)");
            PlaceJetPrefab("Stealth_Wing",  "Assets/Prefabs/Aircraft_StealthWing.prefab", jetsRoot.transform, new Vector3( 12f, 2.2f, 0f), 155f, "STEALTH WING (PBR)");

            // =========================================================================
            // ZONE 2 (Z = 18): PBR MATERIAL SWATCH GALLERY (SPHERES + BEVELED BLOCKS)
            // =========================================================================
            GameObject swatchRoot = new GameObject("02_PBR_Material_Swatches");

            string[] jetMatNames =
            {
                "Mat_CyberJet_ArmorDark", "Mat_CyberJet_Titanium", "Mat_CyberJet_CanopyGold", "Mat_CyberJet_NozzleCopper",
                "Mat_CyberJet2_ArmorWhite", "Mat_CyberJet2_Graphite", "Mat_CyberJet2_CanopyTeal",
                "Mat_StealthWing_Hull", "Mat_StealthWing_Trim"
            };
            string[] jetLabels =
            {
                "MK1 ARMOR", "MK1 TITANIUM", "MK1 CANOPY", "MK1 NOZZLE",
                "MK2 ARMOR", "MK2 GRAPHITE", "MK2 CANOPY",
                "STEALTH HULL", "STEALTH TRIM"
            };

            float startX = -(jetMatNames.Length - 1) * 2.1f;
            for (int i = 0; i < jetMatNames.Length; i++)
            {
                Material m = LoadMat(JetMatDir, jetMatNames[i]);
                PlaceSwatchPair(swatchRoot.transform, jetLabels[i], new Vector3(startX + i * 4.2f, 0f, 16f), m, null, null, null, themeSlots);
            }

            string[] cityMatNames =
            {
                "Mat_Arch_ConcreteCool", "Mat_Arch_ConcreteDark", "Mat_Arch_ConcreteIndigo", "Mat_Arch_ConcreteWarm",
                "Mat_Arena_DarkSteel", "Mat_Arena_BronzeSteel"
            };
            string[] cityLabels =
            {
                "CONCRETE COOL", "CONCRETE DARK", "CONCRETE INDIGO", "CONCRETE WARM",
                "DARK STEEL", "BRONZE STEEL"
            };

            float cityStartX = -(cityMatNames.Length - 1) * 3.0f;
            for (int i = 0; i < cityMatNames.Length; i++)
            {
                Material mDay    = LoadMat(DayDir, cityMatNames[i]);
                Material mSunset = LoadMat(SunsetDir, cityMatNames[i]);
                Material mNight  = LoadMat(NightDir, cityMatNames[i]);
                PlaceSwatchPair(swatchRoot.transform, cityLabels[i], new Vector3(cityStartX + i * 6.0f, 0f, 24f), mDay ?? mNight, mDay, mSunset, mNight, themeSlots, scale: 1.45f);
            }

            // =========================================================================
            // ZONE 3 (Z = 60): HERO MEGACITY BUILDINGS (0.28x INSPECTION SCALE)
            // =========================================================================
            GameObject buildingsRoot = new GameObject("03_Megacity_Buildings_PBR");
            (string label, string fbx, float x, float scale, string glassMat, string trimMat)[] towers =
            {
                ("ARCOLOGY PYRAMID",   "CyberArcology_Pyramid.fbx",     -84f, 0.24f, "Mat_Building_Crimson", "Mat_Arena_TrimCrimson"),
                ("BLADE SPIRE",        "CyberSpire_Blade.fbx",          -60f, 0.24f, "Mat_Building_Cyan",    "Mat_Arena_TrimCyan"),
                ("BRUTALIST BLOCK",    "CyberMegablock_Brutalist.fbx",  -36f, 0.26f, "Mat_Building_Gold",    "Mat_Arena_TrimGold"),
                ("TWIN CROWN",         "CyberTower_TwinCrown.fbx",      -12f, 0.25f, "Mat_Building_Violet",  "Mat_Arena_TrimViolet"),
                ("DIAGRID SAIL",       "CyberTower_DiagridSail.fbx",     12f, 0.24f, "Mat_Building_Cyan",    "Mat_Arena_TrimCyan"),
                ("CANTILEVER ARCH",    "CyberTower_CantileverArch.fbx",  36f, 0.26f, "Mat_Building_Crimson", "Mat_Arena_TrimCrimson"),
                ("STEPPED ZIGGURAT",   "CyberTower_SteppedZiggurat.fbx", 60f, 0.25f, "Mat_Building_Gold",    "Mat_Arena_TrimGold"),
                ("APEX SUPERTALL",     "CyberSpire_ApexSupertall.fbx",   84f, 0.20f, "Mat_Building_Violet",  "Mat_Arena_TrimViolet")
            };

            for (int i = 0; i < towers.Length; i++)
            {
                var t = towers[i];
                PlaceCityAsset(buildingsRoot.transform, t.label, $"Assets/Models/Buildings/{t.fbx}",
                    new Vector3(t.x, 0f, 60f), Quaternion.Euler(0f, 180f, 0f), t.scale, t.glassMat, t.trimMat, themeSlots);
            }

            // =========================================================================
            // ZONE 4 (Z = 112): BRIDGES, SKYBRIDGES & HIGHWAYS
            // =========================================================================
            GameObject bridgesRoot = new GameObject("04_Bridges_Infrastructure_PBR");
            PlaceCityAsset(bridgesRoot.transform, "SUSPENSION BRIDGE", "Assets/Models/Buildings/CyberBridge_SuspensionSpan.fbx",
                new Vector3(-36f, 0f, 112f), Quaternion.Euler(0f, 90f, 0f), 0.34f, "Mat_Building_Cyan", "Mat_Arena_TrimCyan", themeSlots);
            PlaceCityAsset(bridgesRoot.transform, "SKYBRIDGE TRUSS",   "Assets/Models/Buildings/CyberSkybridge_Truss.fbx",
                new Vector3( 26f, 8f, 112f), Quaternion.Euler(0f, 90f, 0f), 0.55f, "Mat_Building_Gold", "Mat_Arena_TrimGold", themeSlots);
            PlaceCityAsset(bridgesRoot.transform, "HARBOR TERMINAL",   "Assets/Models/Buildings/CyberBlock_HarborTerminal.fbx",
                new Vector3( 72f, 0f, 112f), Quaternion.Euler(0f, 180f, 0f), 0.35f, "Mat_Building_Crimson", "Mat_Arena_TrimCrimson", themeSlots);

            // =========================================================================
            // CAMERA + INTERACTIVE PBR SHOWCASE CONTROLLER
            // =========================================================================
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.fieldOfView = 52f;
            cam.nearClipPlane = 0.2f;
            cam.farClipPlane = 1200f;
            cam.allowHDR = true;
            UniversalAdditionalCameraData urpCam = camGo.AddComponent<UniversalAdditionalCameraData>();
            urpCam.renderPostProcessing = true;
            urpCam.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            urpCam.antialiasingQuality = AntialiasingQuality.High;

            List<PbrShowcaseController.CameraBookmark> bookmarks = new List<PbrShowcaseController.CameraBookmark>
            {
                new PbrShowcaseController.CameraBookmark { Label = "JETS",      Position = new Vector3(0f, 7.5f, -15f),   LookAt = new Vector3(0f, 2.0f, 0f) },
                new PbrShowcaseController.CameraBookmark { Label = "SWATCHES",  Position = new Vector3(0f, 7.2f, 5.5f),   LookAt = new Vector3(0f, 2.0f, 20f) },
                new PbrShowcaseController.CameraBookmark { Label = "BUILDINGS", Position = new Vector3(0f, 26f, 12f),     LookAt = new Vector3(0f, 16f, 60f) },
                new PbrShowcaseController.CameraBookmark { Label = "OVERVIEW",  Position = new Vector3(-62f, 44f, -24f),  LookAt = new Vector3(6f, 14f, 62f) }
            };

            camGo.transform.position = bookmarks[0].Position;
            camGo.transform.LookAt(bookmarks[0].LookAt);

            PbrShowcaseController ctrl = camGo.AddComponent<PbrShowcaseController>();
            ctrl.Configure(keyLight, fillLight, rimLight, daySky, sunsetSky, nightSky, themeSlots, bookmarks);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();

            // Return to whatever scene the user had open so we don't disrupt their active Editor tab
            if (!string.IsNullOrEmpty(prevPath) && prevPath != ScenePath && System.IO.File.Exists(prevPath))
                EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);

            if (logSummary)
                Debug.Log($"[AirCroftPbrShowcaseBuilder] Built {ScenePath} ({themeSlots.Count} live Day/Sunset/Night material slots). Open it and press Play to inspect!");
        }

        private static Light CreateDirLight(string name, Vector3 euler, Color col, float intensity, LightShadows shadows)
        {
            GameObject go = new GameObject(name);
            go.transform.rotation = Quaternion.Euler(euler);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = col;
            l.intensity = intensity;
            l.shadows = shadows;
            return l;
        }

        private static void PlaceJetPrefab(string name, string prefabPath, Transform parent, Vector3 pos, float yawDeg, string label)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return;

            GameObject holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.position = pos;

            // Extract pure Visuals mesh copy so FishNet NetworkObject scripts don't complain in an offline showcase scene
            Transform visSrc = prefab.transform.Find("Visuals");
            if (visSrc != null)
            {
                GameObject visCopy = Object.Instantiate(visSrc.gameObject, holder.transform);
                visCopy.name = "JetVisuals";
                visCopy.transform.localPosition = Vector3.zero;
                visCopy.transform.localRotation = Quaternion.Euler(0f, yawDeg, 0f);
                visCopy.transform.localScale = Vector3.one;
                foreach (TrailRenderer tr in visCopy.GetComponentsInChildren<TrailRenderer>(true))
                    tr.enabled = false;
            }

            CreateWorldLabel(holder.transform, label, new Vector3(0f, -1.7f, -4.4f), 0.14f, new Color(0.99f, 0.93f, 0.04f));
        }

        private static void PlaceSwatchPair(
            Transform parent,
            string label,
            Vector3 pos,
            Material initialMat,
            Material dayMat,
            Material sunsetMat,
            Material nightMat,
            List<PbrShowcaseController.ThemeMaterialSlot> themeSlots,
            float scale = 1.0f)
        {
            GameObject grp = new GameObject("Swatch_" + label.Replace(' ', '_'));
            grp.transform.SetParent(parent, false);
            grp.transform.position = pos;

            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Sphere";
            sphere.transform.SetParent(grp.transform, false);
            sphere.transform.localPosition = new Vector3(0f, 1.3f * scale, 0f);
            sphere.transform.localScale = Vector3.one * (1.7f * scale);
            Renderer sr = sphere.GetComponent<Renderer>();
            if (initialMat != null) sr.sharedMaterial = initialMat;

            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube.name = "PanelBlock";
            cube.transform.SetParent(grp.transform, false);
            cube.transform.localPosition = new Vector3(0f, 3.25f * scale, 0f);
            cube.transform.localRotation = Quaternion.Euler(0f, 24f, 0f);
            cube.transform.localScale = new Vector3(1.8f, 1.4f, 0.45f) * scale;
            Renderer cr = cube.GetComponent<Renderer>();
            if (initialMat != null) cr.sharedMaterial = initialMat;

            if (dayMat != null && sunsetMat != null && nightMat != null)
            {
                themeSlots.Add(new PbrShowcaseController.ThemeMaterialSlot { TargetRenderer = sr, MaterialIndex = 0, DayMaterial = dayMat, SunsetMaterial = sunsetMat, NightMaterial = nightMat });
                themeSlots.Add(new PbrShowcaseController.ThemeMaterialSlot { TargetRenderer = cr, MaterialIndex = 0, DayMaterial = dayMat, SunsetMaterial = sunsetMat, NightMaterial = nightMat });
            }

            CreateWorldLabel(grp.transform, label, new Vector3(0f, 0.15f, -1.6f * scale), 0.085f * scale, Color.white);
        }

        private static void PlaceCityAsset(
            Transform parent,
            string label,
            string fbxPath,
            Vector3 pos,
            Quaternion rot,
            float scale,
            string glassMatName,
            string trimMatName,
            List<PbrShowcaseController.ThemeMaterialSlot> themeSlots)
        {
            GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
            if (fbx == null)
            {
                Debug.LogWarning($"[AirCroftPbrShowcaseBuilder] Missing building FBX: {fbxPath}");
                return;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = label.Replace(' ', '_');
            inst.transform.SetParent(parent, false);
            inst.transform.position = pos;
            inst.transform.rotation = rot;
            inst.transform.localScale = Vector3.one * scale;

            foreach (Collider col in inst.GetComponentsInChildren<Collider>(true))
                Object.DestroyImmediate(col);

            // Ground cleanly on Y = pos.y
            Renderer[] rends = inst.GetComponentsInChildren<Renderer>(true);
            if (rends.Length > 0)
            {
                Bounds b = rends[0].bounds;
                for (int i = 1; i < rends.Length; i++) b.Encapsulate(rends[i].bounds);
                inst.transform.position += new Vector3(0f, pos.y - b.min.y, 0f);
            }

            for (int r = 0; r < rends.Length; r++)
            {
                Renderer rend = rends[r];
                Material[] src = rend.sharedMaterials;
                Material[] dst = new Material[src.Length];

                for (int i = 0; i < src.Length; i++)
                {
                    string raw = src[i] != null ? src[i].name.Replace(" (Instance)", "").Trim() : string.Empty;
                    string matAssetName = ResolveCityMaterialName(raw, glassMatName, trimMatName);

                    Material mDay    = LoadMat(DayDir, matAssetName);
                    Material mSunset = LoadMat(SunsetDir, matAssetName);
                    Material mNight  = LoadMat(NightDir, matAssetName);

                    dst[i] = mDay ?? mNight ?? src[i];
                    if (mDay != null && mSunset != null && mNight != null)
                    {
                        themeSlots.Add(new PbrShowcaseController.ThemeMaterialSlot
                        {
                            TargetRenderer = rend,
                            MaterialIndex = i,
                            DayMaterial = mDay,
                            SunsetMaterial = mSunset,
                            NightMaterial = mNight
                        });
                    }
                }
                rend.sharedMaterials = dst;
            }

            CreateWorldLabel(parent, label, new Vector3(pos.x, 0.3f, pos.z - 12f), 0.20f, new Color(0.36f, 0.96f, 1.0f));
        }

        private static string ResolveCityMaterialName(string rawName, string glassMatName, string trimMatName)
        {
            string k = rawName.ToUpperInvariant();
            if (k.Contains("GLASS") || k.Contains("WINDOW") || k.Contains("FACADE"))
                return glassMatName;
            if (k.Contains("TRIM") || k.Contains("NEON") || k.Contains("EMISSIVE") || k.Contains("LIGHT") || k.Contains("ACCENT"))
                return trimMatName;
            if (k.Contains("BRONZE"))
                return "Mat_Arena_BronzeSteel";
            if (k.Contains("STEEL") || k.Contains("METAL") || k.Contains("TRUSS") || k.Contains("CABLE") || k.Contains("FRAME") || k.Contains("DECK"))
                return "Mat_Arena_DarkSteel";
            if (k.Contains("WARM"))
                return "Mat_Arch_ConcreteWarm";
            if (k.Contains("INDIGO"))
                return "Mat_Arch_ConcreteIndigo";
            if (k.Contains("DARK") || k.Contains("SAND"))
                return "Mat_Arch_ConcreteDark";
            return "Mat_Arch_ConcreteCool";
        }

        private static void CreateWorldLabel(Transform parent, string text, Vector3 localPos, float charSize, Color col)
        {
            GameObject go = new GameObject("Lbl_" + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(28f, 0f, 0f);
            TextMesh tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.characterSize = charSize;
            tm.fontSize = 64;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = col;
        }

        private static Material LoadMat(string dir, string name)
        {
            return AssetDatabase.LoadAssetAtPath<Material>($"{dir}/{name}.mat");
        }
    }
}

using System.Collections.Generic;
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
    /// Phase 15B — Builds Assets/Scenes/PbrShowcase.unity: a dedicated PBR inspection gallery displaying
    /// all 3 player jets, close-up PBR material spheres/cubes (Jet + City Concrete/Steel), and a lineup
    /// of hero Megacity buildings & bridges with live 1=Day / 2=Sunset / 3=Night lighting & material switching.
    /// </summary>
    [InitializeOnLoad]
    public static class AirCroftPbrShowcaseBuilder
    {
        private const string ScenePath = "Assets/Scenes/PbrShowcase.unity";
        private const string JetMatDir = "Assets/Materials/CyberAssets";
        private const string NightDir  = "Assets/Materials/CyberArena";
        private const string DayDir    = "Assets/Materials/CyberArena_Day";
        private const string SunsetDir = "Assets/Materials/CyberArena_Sunset";
        private const string Phase16BZoneMarker = "05_Environment_Water_Roads_Mist";
        private const string Phase16CVfxMarker  = "Phase16C_VolumetricCloudsAndJetVfx_v1";

        static AirCroftPbrShowcaseBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                if (!System.IO.File.Exists(ScenePath))
                    return;
                if (System.IO.File.ReadAllText(ScenePath).Contains(Phase16CVfxMarker))
                    return;

                // Re-bake HDR Sky IBL cubemaps so they capture the new 3D Volumetric Clouds, then refresh Showcase scenes!
                AirCroftReflectionProbeSetup.BakeSkyCubemapsAndApplyToShowcases(logSummary: true);
            };
        }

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

            Cubemap dayRefl    = AirCroftReflectionProbeSetup.LoadSkyCubemap(AirCroftReflectionProbeSetup.SkyTheme.Day);
            Cubemap sunsetRefl = AirCroftReflectionProbeSetup.LoadSkyCubemap(AirCroftReflectionProbeSetup.SkyTheme.Sunset);
            Cubemap nightRefl  = AirCroftReflectionProbeSetup.LoadSkyCubemap(AirCroftReflectionProbeSetup.SkyTheme.Night);

            RenderSettings.skybox = daySky != null ? daySky : nightSky;
            if (dayRefl != null)
            {
                RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
                RenderSettings.customReflectionTexture = dayRefl;
                RenderSettings.reflectionIntensity = 1.05f;
            }
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.56f, 0.72f, 0.92f);
            RenderSettings.ambientEquatorColor = new Color(0.52f, 0.58f, 0.66f);
            RenderSettings.ambientGroundColor = new Color(0.24f, 0.25f, 0.28f);
            RenderSettings.fog = true;
            RenderSettings.fogColor = new Color(0.68f, 0.80f, 0.92f);
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.0018f;

            // Global URP Post-Processing Volume (swapped live across Day / Sunset / Night by PbrShowcaseController)
            VolumeProfile dayProfile    = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile_Day.asset");
            VolumeProfile sunsetProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile_Sunset.asset");
            VolumeProfile nightProfile  = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/SampleSceneProfile.asset");
            Volume globalVol = null;
            if (dayProfile != null || nightProfile != null)
            {
                GameObject volGo = new GameObject("Global Volume");
                globalVol = volGo.AddComponent<Volume>();
                globalVol.isGlobal = true;
                globalVol.sharedProfile = dayProfile != null ? dayProfile : nightProfile;
            }

            // 3-Point Rig (Key Sun + Cool Sky Fill + Grazing Rim)
            Light keyLight  = CreateDirLight("KeyLight_Sun",  new Vector3(48f, -34f, 0f), new Color(1.0f, 0.97f, 0.90f), 2.15f, LightShadows.Soft);
            Light fillLight = CreateDirLight("FillLight_Sky", new Vector3(26f, 145f, 0f), new Color(0.62f, 0.82f, 1.0f), 0.75f, LightShadows.None);
            Light rimLight  = CreateDirLight("RimLight_Edge", new Vector3(18f, -155f, 0f), new Color(1.0f, 0.92f, 0.82f), 0.45f, LightShadows.None);

            // Ground Deck (ends cleanly at Z = 136 waterfront edge so Zone 5 bay basin has true harbor depth)
            GameObject env = new GameObject("ShowcaseFloor");
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "GalleryDeck";
            floor.transform.SetParent(env.transform, false);
            floor.transform.position = new Vector3(0f, -0.5f, 48f);
            floor.transform.localScale = new Vector3(260f, 1f, 176f);
            Material floorMat = LoadMat(JetMatDir, "Mat_Showcase_Floor");
            if (floorMat != null) floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            List<PbrShowcaseController.ThemeMaterialSlot> themeSlots = new List<PbrShowcaseController.ThemeMaterialSlot>();

            // =========================================================================
            // ZONE 1 (Z = 0): ALL 3 PLAYABLE JETS CLOSE-UP + PHASE 16C LIVE FLIGHT VFX
            // =========================================================================
            GameObject jetsRoot = new GameObject("01_Jets_PBR_Lineup_" + Phase16CVfxMarker);
            List<AircraftThrusterVfx> jetVfxRigs = new List<AircraftThrusterVfx>();
            jetVfxRigs.Add(PlaceJetPrefab("CyberJet_Mk1", "Assets/Prefabs/Aircraft.prefab", jetsRoot.transform,
                new Vector3(-12f, 2.2f, 0f), 155f, "CYBERJET MK.I (PBR)",
                new Vector3(-0.23f, -0.39f, -3.72f), new Vector3( 0.23f, -0.39f, -3.72f),
                new Vector3(-3.98f, -0.13f, -2.43f), new Vector3( 3.98f, -0.13f, -2.43f)));
            jetVfxRigs.Add(PlaceJetPrefab("CyberJet_Mk2", "Assets/Prefabs/Aircraft_CyberJet2.prefab", jetsRoot.transform,
                new Vector3(  0f, 2.2f, 0f), 155f, "CYBERJET MK-II (PBR)",
                new Vector3(-0.24f, -0.29f, -4.52f), new Vector3( 0.24f, -0.29f, -4.52f),
                new Vector3(-3.68f, -0.07f, -0.22f), new Vector3( 3.68f, -0.07f, -0.22f)));
            jetVfxRigs.Add(PlaceJetPrefab("Stealth_Wing", "Assets/Prefabs/Aircraft_StealthWing.prefab", jetsRoot.transform,
                new Vector3( 12f, 2.2f, 0f), 155f, "STEALTH WING (PBR)",
                new Vector3(-1.28f, -0.29f, -4.00f), new Vector3( 1.28f, -0.29f, -4.00f),
                new Vector3(-3.57f, -0.34f, -2.71f), new Vector3( 3.57f, -0.34f, -2.71f)));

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
            // ZONE 5 (Z = 158): PHASE 16B WATER, SEAWALL DECKS, WET ROADS & CANYON MIST
            // =========================================================================
            BuildEnvironmentShowcaseZone(themeSlots);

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
                new PbrShowcaseController.CameraBookmark { Label = "JETS",          Position = new Vector3(-10f, 6.2f, 13.5f),  LookAt = new Vector3(0f, 2.2f, -1.5f) },
                new PbrShowcaseController.CameraBookmark { Label = "SWATCHES",      Position = new Vector3(0f, 7.2f, 5.5f),     LookAt = new Vector3(0f, 2.0f, 20f) },
                new PbrShowcaseController.CameraBookmark { Label = "BUILDINGS",     Position = new Vector3(0f, 26f, 12f),       LookAt = new Vector3(0f, 16f, 60f) },
                new PbrShowcaseController.CameraBookmark { Label = "OVERVIEW",      Position = new Vector3(-62f, 44f, -24f),    LookAt = new Vector3(6f, 14f, 62f) },
                new PbrShowcaseController.CameraBookmark { Label = "WATER & ROADS", Position = new Vector3(-42f, 20f, 126f),    LookAt = new Vector3(8f, 3.0f, 168f) },
                new PbrShowcaseController.CameraBookmark { Label = "CLOUDS & SKY",  Position = new Vector3(-28f, 22f, -12f),    LookAt = new Vector3(36f, 68f, 110f) }
            };

            camGo.transform.position = bookmarks[0].Position;
            camGo.transform.LookAt(bookmarks[0].LookAt);

            PbrShowcaseController ctrl = camGo.AddComponent<PbrShowcaseController>();
            ctrl.Configure(keyLight, fillLight, rimLight, daySky, sunsetSky, nightSky, themeSlots, bookmarks,
                dayRefl, sunsetRefl, nightRefl, globalVol, dayProfile, sunsetProfile, nightProfile, jetVfxRigs);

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

        private static AircraftThrusterVfx PlaceJetPrefab(
            string name,
            string prefabPath,
            Transform parent,
            Vector3 pos,
            float yawDeg,
            string label,
            Vector3 leftNozzle,
            Vector3 rightNozzle,
            Vector3 leftWingtip,
            Vector3 rightWingtip)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null) return null;

            GameObject holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            holder.transform.position = pos;

            AircraftThrusterVfx vfx = null;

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

                // Attach Phase 16C live thruster VFX (Mach shock diamonds, exhaust heat haze & wind-tunnel vortices!)
                vfx = visCopy.AddComponent<AircraftThrusterVfx>();
                vfx.ConfigureNozzles(leftNozzle, rightNozzle);
                vfx.ConfigureWingtips(leftWingtip, rightWingtip);
            }

            CreateWorldLabel(holder.transform, label, new Vector3(0f, -1.7f, -4.4f), 0.14f, new Color(0.99f, 0.93f, 0.04f));
            return vfx;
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

        private static void BuildEnvironmentShowcaseZone(List<PbrShowcaseController.ThemeMaterialSlot> themeSlots)
        {
            GameObject envZone = new GameObject(Phase16BZoneMarker);

            // 1. Deep submerged harbor seabed basin so CyberWater shoreline depth fade & lapping foam read authentically
            GameObject seabed = GameObject.CreatePrimitive(PrimitiveType.Cube);
            seabed.name = "HarborSeabed";
            seabed.transform.SetParent(envZone.transform, false);
            seabed.transform.position = new Vector3(0f, -12f, 184f);
            seabed.transform.localScale = new Vector3(240f, 1f, 110f);
            Object.DestroyImmediate(seabed.GetComponent<Collider>());
            Material seabedMat = LoadMat(JetMatDir, "Mat_Showcase_Floor");
            if (seabedMat != null) seabed.GetComponent<Renderer>().sharedMaterial = seabedMat;

            // Sloped coastal shelf rising toward piers so depth transitions smoothly from 0m -> 12m
            GameObject shelf = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shelf.name = "CoastalShelfSlope";
            shelf.transform.SetParent(envZone.transform, false);
            shelf.transform.position = new Vector3(0f, -4.2f, 142f);
            shelf.transform.rotation = Quaternion.Euler(14f, 0f, 0f);
            shelf.transform.localScale = new Vector3(220f, 1f, 34f);
            Object.DestroyImmediate(shelf.GetComponent<Collider>());
            if (seabedMat != null) shelf.GetComponent<Renderer>().sharedMaterial = seabedMat;

            // 2. Victoria Bay Water Surface (Z = 140..236, Y = 0.35)
            GameObject waterGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
            waterGo.name = "VictoriaBay_WaterSurface";
            waterGo.transform.SetParent(envZone.transform, false);
            waterGo.transform.position = new Vector3(0f, 0.35f, 188f);
            waterGo.transform.localScale = new Vector3(24f, 1f, 10f); // 240m x 100m
            Object.DestroyImmediate(waterGo.GetComponent<Collider>());
            AssignThemedEnvironmentMaterial(waterGo.GetComponent<Renderer>(), "Mat_CyberWater", themeSlots);

            // 3. Sculpted Island Seawall Piers protruding into the water (shows shoreline foam + wet waterline concrete + top puddles)
            GameObject pierLeft = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pierLeft.name = "SeawallPier_Cyan";
            pierLeft.transform.SetParent(envZone.transform, false);
            pierLeft.transform.position = new Vector3(-28f, 1.8f, 166f);
            pierLeft.transform.localScale = new Vector3(36f, 8.2f, 52f); // Y = -2.3..+5.9 (waterline at +0.35, stripe near +5.0)
            Object.DestroyImmediate(pierLeft.GetComponent<Collider>());
            AssignThemedEnvironmentMaterial(pierLeft.GetComponent<Renderer>(), "Mat_LandDeck_Cyan", themeSlots);

            GameObject pierRight = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pierRight.name = "SeawallPier_Crimson";
            pierRight.transform.SetParent(envZone.transform, false);
            pierRight.transform.position = new Vector3(36f, 1.8f, 174f);
            pierRight.transform.localScale = new Vector3(34f, 8.2f, 44f);
            Object.DestroyImmediate(pierRight.GetComponent<Collider>());
            AssignThemedEnvironmentMaterial(pierRight.GetComponent<Renderer>(), "Mat_LandDeck_Crimson", themeSlots);

            // 4. Wet Cyberpunk Road Ribbons with proper road UVs (u = 0..1 across width, v = meters along length)
            CreateRoadStrip(envZone.transform, "WetRoad_Cyan",    new Vector3(-28f, 5.95f, 166f), 14f, 50f, "Mat_RoadRibbon_Cyan",    themeSlots);
            CreateRoadStrip(envZone.transform, "WetRoad_Crimson", new Vector3( 36f, 5.95f, 174f), 14f, 42f, "Mat_RoadRibbon_Crimson", themeSlots);

            // 5. Harbor Pylon Tower standing in the bay to demonstrate cascaded shadows on water + shoreline foam ring
            PlaceCityAsset(envZone.transform, "BAY PYLON TOWER", "Assets/Models/Buildings/CyberTower_HexCore.fbx",
                new Vector3(4f, -4.0f, 176f), Quaternion.Euler(0f, 25f, 0f), 0.22f, "Mat_Building_Cyan", "Mat_Arena_TrimCyan", themeSlots);

            // 6. Low Canyon Atmospheric Mist Layer hovering softly across the bay (depth-softened + sun in-scattering)
            GameObject mistGo = GameObject.CreatePrimitive(PrimitiveType.Plane);
            mistGo.name = "CanyonMist_Layer";
            mistGo.transform.SetParent(envZone.transform, false);
            mistGo.transform.position = new Vector3(0f, 10.5f, 198f);
            mistGo.transform.localScale = new Vector3(22f, 1f, 8f);
            Object.DestroyImmediate(mistGo.GetComponent<Collider>());
            Renderer mistRend = mistGo.GetComponent<Renderer>();
            mistRend.shadowCastingMode = ShadowCastingMode.Off;
            mistRend.receiveShadows = false;
            AssignThemedEnvironmentMaterial(mistRend, "Mat_CityMist_Low", themeSlots);

            CreateWorldLabel(envZone.transform, "PHASE 16B: WATER • SEAWALL • WET ROADS • MIST", new Vector3(0f, 6.8f, 138f), 0.22f, new Color(0.99f, 0.93f, 0.04f));
        }

        private static void CreateRoadStrip(
            Transform parent,
            string name,
            Vector3 center,
            float width,
            float length,
            string matName,
            List<PbrShowcaseController.ThemeMaterialSlot> themeSlots)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.position = center;

            string meshPath = $"{JetMatDir}/Mesh_{name}.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null)
            {
                mesh = new Mesh { name = "Mesh_" + name };
                AssetDatabase.CreateAsset(mesh, meshPath);
            }

            float hw = width * 0.5f;
            float hl = length * 0.5f;
            mesh.Clear();
            mesh.vertices = new[]
            {
                new Vector3(-hw, 0f, -hl),
                new Vector3( hw, 0f, -hl),
                new Vector3(-hw, 0f,  hl),
                new Vector3( hw, 0f,  hl)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, length),
                new Vector2(1f, length)
            };
            mesh.normals = new[] { Vector3.up, Vector3.up, Vector3.up, Vector3.up };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            mesh.RecalculateBounds();
            EditorUtility.SetDirty(mesh);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            AssignThemedEnvironmentMaterial(mr, matName, themeSlots);
        }

        private static void AssignThemedEnvironmentMaterial(
            Renderer rend,
            string matName,
            List<PbrShowcaseController.ThemeMaterialSlot> themeSlots)
        {
            if (rend == null) return;
            Material mDay    = LoadMat(DayDir, matName);
            Material mSunset = LoadMat(SunsetDir, matName);
            Material mNight  = LoadMat(NightDir, matName);
            rend.sharedMaterial = mDay ?? mNight;
            if (mDay != null && mSunset != null && mNight != null)
            {
                themeSlots.Add(new PbrShowcaseController.ThemeMaterialSlot
                {
                    TargetRenderer = rend,
                    MaterialIndex = 0,
                    DayMaterial = mDay,
                    SunsetMaterial = mSunset,
                    NightMaterial = mNight
                });
            }
        }
    }
}

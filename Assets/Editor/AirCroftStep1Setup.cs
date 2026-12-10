using System.IO;
using AirCroft.Abilities;
using AirCroft.Aircraft;
using AirCroft.Combat;
using AirCroft.Networking;
using FishNet.Component.Spawning;
using FishNet.Component.Transforming;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Timing;
using FishNet.Object;
using FishNet.Transporting.Tugboat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace AirCroft.Editor
{
    public static class AirCroftStep1Setup
    {
        private const string StatsAssetPath = "Assets/Settings/DefaultAircraftStats.asset";
        private const string AbilitiesDir = "Assets/Settings/Abilities";
        private const string AbilityRegistryPath = "Assets/Settings/Abilities/AbilityRegistry.asset";
        private const string PrefabPath = "Assets/Prefabs/Aircraft.prefab";
        private const string RocketPrefabPath = "Assets/Prefabs/RocketProjectile.prefab";
        private const string HomingMissilePrefabPath = "Assets/Prefabs/HomingMissileProjectile.prefab";
        private const string ShockRocketPrefabPath = "Assets/Prefabs/ShockRocketProjectile.prefab";
        private const string HackingDronePrefabPath = "Assets/Prefabs/HackingDrone.prefab";
        private const string ManualMissilePrefabPath = "Assets/Prefabs/ManualMissileProjectile.prefab";
        private const string HoloClonePrefabPath = "Assets/Prefabs/HoloClone.prefab";
        private const string SwarmMissilePrefabPath = "Assets/Prefabs/SwarmMissileProjectile.prefab";
        private const string PhantomWingmanPrefabPath = "Assets/Prefabs/PhantomWingman.prefab";
        private const string MaterialsDir = "Assets/Materials";
        private const string DefaultPrefabsPath = "Assets/DefaultPrefabObjects.asset";

        [MenuItem("AirCroft/Build Step 1 Scene & Prefab")]
        public static void BuildAll()
        {
            EnsureFolder("Assets/Settings");
            EnsureFolder(AbilitiesDir);
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(MaterialsDir);

            AircraftStatsSO stats = CreateOrLoadStatsAsset();
            GameObject rocketPrefab = CreateRocketPrefabVariant(
                "RocketProjectile",
                RocketPrefabPath,
                new Color(0.86f, 0.88f, 0.92f),
                new Color(1f, 0.48f, 0.1f),
                new Color(1f, 0.45f, 0.1f),
                new Color(0.9f, 0.86f, 0.78f),
                3.5f,
                1.0f);
            GameObject homingPrefab = CreateRocketPrefabVariant(
                "HomingMissileProjectile",
                HomingMissilePrefabPath,
                new Color(0.95f, 0.55f, 0.18f),
                new Color(1f, 0.25f, 0.1f),
                new Color(1f, 0.35f, 0.12f),
                new Color(1f, 0.82f, 0.65f),
                4.2f,
                1.1f);
            GameObject shockPrefab = CreateRocketPrefabVariant(
                "ShockRocketProjectile",
                ShockRocketPrefabPath,
                new Color(0.22f, 0.88f, 1f),
                new Color(0.35f, 0.96f, 1f),
                new Color(0.25f, 0.9f, 1f),
                new Color(0.55f, 0.96f, 1f),
                9.5f,
                2.0f);
            GameObject dronePrefab = CreateHackingDronePrefab();
            GameObject manualPrefab = CreateRocketPrefabVariant(
                "ManualMissileProjectile",
                ManualMissilePrefabPath,
                new Color(0.32f, 0.92f, 0.42f),
                new Color(0.45f, 1f, 0.32f),
                new Color(0.35f, 1f, 0.45f),
                new Color(0.75f, 1f, 0.72f),
                4.2f,
                1.15f);
            GameObject holoClonePrefab = CreateHoloClonePrefab();
            GameObject swarmMissilePrefab = CreateSwarmMissilePrefab();
            GameObject wingmanPrefab = CreatePhantomWingmanPrefab();

            CreateOrLoadPrototypeAbilities(
                rocketPrefab,
                homingPrefab,
                shockPrefab,
                dronePrefab,
                manualPrefab,
                holoClonePrefab,
                swarmMissilePrefab,
                wingmanPrefab,
                out AbilityRegistrySO registry,
                out AbilityDefinitionSO basicAbility,
                out AbilityDefinitionSO secondaryAbility,
                out AbilityDefinitionSO tacticalAbility,
                out AbilityDefinitionSO ultAbility);

            GameObject prefab = CreateOrUpdateAircraftPrefab(stats, registry, basicAbility, secondaryAbility, tacticalAbility, ultAbility);
            RegisterPrefabInDefaultPrefabs(prefab);
            RegisterPrefabInDefaultPrefabs(rocketPrefab);
            RegisterPrefabInDefaultPrefabs(homingPrefab);
            RegisterPrefabInDefaultPrefabs(shockPrefab);
            RegisterPrefabInDefaultPrefabs(dronePrefab);
            RegisterPrefabInDefaultPrefabs(manualPrefab);
            RegisterPrefabInDefaultPrefabs(holoClonePrefab);
            RegisterPrefabInDefaultPrefabs(swarmMissilePrefab);
            RegisterPrefabInDefaultPrefabs(wingmanPrefab);
            SetupSampleScene(prefab, registry);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");
            AssetDatabase.SaveAssets();
            Debug.Log("[AirCroftStep1Setup] Scene, aircraft prefab, rocket/missile prefabs, and ability database built successfully.");
        }

        private static GameObject CreateRocketPrefabVariant(
            string name,
            string prefabPath,
            Color bodyColor,
            Color flameColor,
            Color explosionColor,
            Color smokeColor,
            float proximityRadius,
            float visualScale)
        {
            Material matBody = GetOrCreateLitMaterial($"Mat_{name}_Body", bodyColor, 0.45f, 0.5f);
            Material matFlame = GetOrCreateEmissiveMaterial($"Mat_{name}_Flame", flameColor, flameColor * 3.5f);
            Material matSmoke = GetOrCreateSpriteTrailMaterial("Mat_RocketSmokeTrail");

            GameObject root = new GameObject(name);
            root.AddComponent<NetworkObject>();
            NetworkRocketProjectile proj = root.AddComponent<NetworkRocketProjectile>();

            SerializedObject projSo = new SerializedObject(proj);
            SetFloat(projSo, "_proximityRadius", proximityRadius);
            SerializedProperty expProp = projSo.FindProperty("_explosionColor");
            if (expProp != null) expProp.colorValue = explosionColor;
            projSo.ApplyModifiedPropertiesWithoutUndo();

            CreatePrimitivePart(
                "Body",
                PrimitiveType.Cylinder,
                root.transform,
                new Vector3(0f, 0f, 0.25f * visualScale),
                new Vector3(90f, 0f, 0f),
                new Vector3(0.34f * visualScale, 1.0f * visualScale, 0.34f * visualScale),
                matBody,
                false);
            CreatePrimitivePart(
                "Flame",
                PrimitiveType.Sphere,
                root.transform,
                new Vector3(0f, 0f, -0.85f * visualScale),
                Vector3.zero,
                new Vector3(0.45f * visualScale, 0.45f * visualScale, 0.8f * visualScale),
                matFlame,
                false);

            GameObject smokeGo = new GameObject("SmokeTrail");
            smokeGo.transform.SetParent(root.transform, false);
            smokeGo.transform.localPosition = new Vector3(0f, 0f, -1.05f * visualScale);
            TrailRenderer smoke = smokeGo.AddComponent<TrailRenderer>();
            smoke.time = 1.6f;
            smoke.minVertexDistance = 0.6f;
            smoke.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            smoke.receiveShadows = false;
            smoke.alignment = LineAlignment.View;
            smoke.sharedMaterial = matSmoke;
            smoke.widthCurve = new AnimationCurve(
                new Keyframe(0f, 0.55f * visualScale),
                new Keyframe(0.25f, 1.35f * visualScale),
                new Keyframe(1f, 0.2f * visualScale));
            Gradient smokeGrad = new Gradient();
            smokeGrad.SetKeys(
                new[]
                {
                    new GradientColorKey(flameColor, 0f),
                    new GradientColorKey(smokeColor, 0.22f),
                    new GradientColorKey(smokeColor * 0.7f, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f),
                    new GradientAlphaKey(0.62f, 0.25f),
                    new GradientAlphaKey(0f, 1f)
                });
            smoke.colorGradient = smokeGrad;

            PreserveExistingAssetPathHash(root, prefabPath);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static GameObject CreateHackingDronePrefab()
        {
            Material matBody = GetOrCreateLitMaterial("Mat_DroneBody", new Color(0.16f, 0.14f, 0.24f), 0.6f, 0.65f);
            Material matCore = GetOrCreateEmissiveMaterial("Mat_DroneCore", new Color(0.9f, 0.25f, 1f), new Color(0.95f, 0.3f, 1f) * 3.2f);
            Material matSmoke = GetOrCreateSpriteTrailMaterial("Mat_RocketSmokeTrail");

            GameObject root = new GameObject("HackingDrone");
            BoxCollider col = root.AddComponent<BoxCollider>();
            col.center = Vector3.zero;
            col.size = new Vector3(5.5f, 3.5f, 5.5f);

            root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkHackingDrone>();

            CreatePrimitivePart("Core", PrimitiveType.Sphere, root.transform, Vector3.zero, Vector3.zero, new Vector3(1.6f, 1.2f, 1.8f), matCore, false);
            CreatePrimitivePart("RotorArmX", PrimitiveType.Cube, root.transform, Vector3.zero, Vector3.zero, new Vector3(3.8f, 0.24f, 0.45f), matBody, false);
            CreatePrimitivePart("RotorArmZ", PrimitiveType.Cube, root.transform, Vector3.zero, Vector3.zero, new Vector3(0.45f, 0.24f, 3.8f), matBody, false);

            GameObject trailGo = new GameObject("DroneTrail");
            trailGo.transform.SetParent(root.transform, false);
            TrailRenderer tr = trailGo.AddComponent<TrailRenderer>();
            tr.time = 1.2f;
            tr.minVertexDistance = 0.6f;
            tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            tr.receiveShadows = false;
            tr.alignment = LineAlignment.View;
            tr.sharedMaterial = matSmoke;
            tr.startWidth = 0.7f;
            tr.endWidth = 0.08f;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.95f, 0.32f, 1f), 0f), new GradientColorKey(new Color(0.45f, 0.2f, 0.85f), 1f) },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            tr.colorGradient = g;

            PreserveExistingAssetPathHash(root, HackingDronePrefabPath);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, HackingDronePrefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static void PreserveExistingAssetPathHash(GameObject root, string prefabPath)
        {
            GameObject existing = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (existing == null) return;
            NetworkObject existingNob = existing.GetComponent<NetworkObject>();
            NetworkObject newNob = root.GetComponent<NetworkObject>();
            if (existingNob == null || newNob == null || existingNob.AssetPathHash == 0) return;

            SerializedObject existingSo = new SerializedObject(existingNob);
            SerializedObject newSo = new SerializedObject(newNob);
            SerializedProperty existingHash = existingSo.FindProperty("<AssetPathHash>k__BackingField");
            SerializedProperty newHash = newSo.FindProperty("<AssetPathHash>k__BackingField");
            if (existingHash != null && newHash != null)
            {
                newHash.ulongValue = existingHash.ulongValue;
                newSo.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        [InitializeOnLoadMethod]
        private static void EnsureExtraPrefabsOnLoad()
        {
            if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Contains("VP_"))
                return;

            EditorApplication.delayCall += () =>
            {
                if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode || Application.dataPath.Contains("VP_"))
                    return;

                bool needsClone = NeedsPrefabSync<HoloCloneAbilitySO>(HoloClonePrefabPath, "HoloCloneAbility", "_clonePrefab");
                bool needsSwarm = NeedsPrefabSync<MissileSwarmAbilitySO>(SwarmMissilePrefabPath, "MissileSwarmAbility", "_swarmMissilePrefab");
                bool needsWingman = NeedsPrefabSync<PhantomSquadronAbilitySO>(PhantomWingmanPrefabPath, "PhantomSquadronAbility", "_wingmanPrefab");

                if (needsClone || needsSwarm || needsWingman)
                    SyncExtraAbilityPrefabs();
            };
        }

        [MenuItem("AirCroft/Sync Extra Ability Prefabs")]
        public static void SyncExtraAbilityPrefabs()
        {
            EnsureFolder("Assets/Prefabs");
            EnsureFolder(MaterialsDir);

            GameObject holoClonePrefab = CreateHoloClonePrefab();
            GameObject swarmMissilePrefab = CreateSwarmMissilePrefab();
            GameObject wingmanPrefab = CreatePhantomWingmanPrefab();

            RegisterPrefabInDefaultPrefabs(holoClonePrefab);
            RegisterPrefabInDefaultPrefabs(swarmMissilePrefab);
            RegisterPrefabInDefaultPrefabs(wingmanPrefab);

            LinkPrefabToAbility<HoloCloneAbilitySO>("HoloCloneAbility", "_clonePrefab", holoClonePrefab);
            LinkPrefabToAbility<MissileSwarmAbilitySO>("MissileSwarmAbility", "_swarmMissilePrefab", swarmMissilePrefab);
            LinkPrefabToAbility<PhantomSquadronAbilitySO>("PhantomSquadronAbility", "_wingmanPrefab", wingmanPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorApplication.ExecuteMenuItem("Tools/Fish-Networking/Utility/Refresh Default Prefabs");
            AssetDatabase.SaveAssets();
        }

        private static bool NeedsPrefabSync<TAbility>(string prefabPath, string assetName, string propName) where TAbility : ScriptableObject
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            NetworkObject nob = prefab != null ? prefab.GetComponent<NetworkObject>() : null;
            if (prefab == null || nob == null || nob.AssetPathHash == 0)
                return true;

            TAbility ability = AssetDatabase.LoadAssetAtPath<TAbility>($"{AbilitiesDir}/{assetName}.asset");
            if (ability == null)
                return false;

            SerializedObject so = new SerializedObject(ability);
            SerializedProperty prop = so.FindProperty(propName);
            return prop != null && prop.objectReferenceValue as NetworkObject != nob;
        }

        private static void LinkPrefabToAbility<TAbility>(string assetName, string propName, GameObject prefab) where TAbility : ScriptableObject
        {
            if (prefab == null)
                return;

            TAbility ability = AssetDatabase.LoadAssetAtPath<TAbility>($"{AbilitiesDir}/{assetName}.asset");
            if (ability == null)
                return;

            SerializedObject so = new SerializedObject(ability);
            SerializedProperty prop = so.FindProperty(propName);
            if (prop != null)
            {
                prop.objectReferenceValue = prefab.GetComponent<NetworkObject>();
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(ability);
            }
        }

        private static GameObject CreateSwarmMissilePrefab()
        {
            return CreateRocketPrefabVariant(
                "SwarmMissileProjectile",
                SwarmMissilePrefabPath,
                new Color(0.95f, 0.35f, 0.72f),
                new Color(1f, 0.28f, 0.85f),
                new Color(1f, 0.35f, 0.78f),
                new Color(0.95f, 0.72f, 0.9f),
                4.5f,
                0.8f);
        }

        private static GameObject CreatePhantomWingmanPrefab()
        {
            GameObject root = new GameObject("PhantomWingman");
            NetworkObject netObj = root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkPhantomWingman>();

            GameObject visuals = CreateAircraftVisualsHierarchy(root.transform);
            visuals.transform.localScale = Vector3.one * 0.78f;

            SerializedObject netObjSo = new SerializedObject(netObj);
            SetBool(netObjSo, "_enablePrediction", false);
            SetBool(netObjSo, "_enableStateForwarding", true);
            SetObject(netObjSo, "_graphicalObject", visuals.transform);
            SetInt(netObjSo, "_spectatorInterpolation", 2);
            netObjSo.ApplyModifiedPropertiesWithoutUndo();

            PreserveExistingAssetPathHash(root, PhantomWingmanPrefabPath);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, PhantomWingmanPrefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static GameObject CreateHoloClonePrefab()
        {
            GameObject root = new GameObject("HoloClone");
            BoxCollider collider = root.AddComponent<BoxCollider>();
            collider.center = Vector3.zero;
            collider.size = new Vector3(11.5f, 5.2f, 11.5f);

            NetworkObject netObj = root.AddComponent<NetworkObject>();
            root.AddComponent<NetworkHoloClone>();

            GameObject visuals = CreateAircraftVisualsHierarchy(root.transform);

            SerializedObject netObjSo = new SerializedObject(netObj);
            SetBool(netObjSo, "_enablePrediction", false);
            SetBool(netObjSo, "_enableStateForwarding", true);
            SetObject(netObjSo, "_graphicalObject", visuals.transform);
            SetInt(netObjSo, "_spectatorInterpolation", 2);
            netObjSo.ApplyModifiedPropertiesWithoutUndo();

            PreserveExistingAssetPathHash(root, HoloClonePrefabPath);
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(root, HoloClonePrefabPath);
            Object.DestroyImmediate(root);
            return saved;
        }

        private static void CreateOrLoadPrototypeAbilities(
            GameObject rocketPrefab,
            GameObject homingPrefab,
            GameObject shockPrefab,
            GameObject dronePrefab,
            GameObject manualPrefab,
            GameObject holoClonePrefab,
            GameObject swarmMissilePrefab,
            GameObject wingmanPrefab,
            out AbilityRegistrySO registry,
            out AbilityDefinitionSO basic,
            out AbilityDefinitionSO secondary,
            out AbilityDefinitionSO tactical,
            out AbilityDefinitionSO ult)
        {
            AbilityRuntimeParams basicParams = AbilityRuntimeParams.Default;
            basicParams.FireRatePerSecond = 10f;
            basicParams.HeatPerUse = 0.055f;
            basicParams.HeatCoolRate = 0.25f;
            basicParams.OverheatPenaltySeconds = 2.2f;
            basicParams.Damage = 15f;
            basicParams.Range = 1100f;
            basicParams.HitRadius = 4.2f;
            basicParams.ProjectileSpeed = 780f;
            basicParams.SpreadDeg = 0.4f;

            string basicPath = $"{AbilitiesDir}/BasicCannonAbility.asset";
            bool basicIsNew = AssetDatabase.LoadAssetAtPath<PrototypeTracerAbilitySO>(basicPath) == null;
            PrototypeTracerAbilitySO basicSo = CreateOrLoadAsset<PrototypeTracerAbilitySO>(basicPath);
            if (basicIsNew)
            {
                basicSo.ConfigureBaseMetadata(
                    "proto_basic_cannon",
                    "Autocannon",
                    AbilitySlotType.BasicFire,
                    false,
                    AbilityInputMode.Hold,
                    AbilityResourceMode.Heat,
                    AbilityHardpointType.Muzzle,
                    basicParams);
                EditorUtility.SetDirty(basicSo);
            }

            AbilityRuntimeParams secParams = AbilityRuntimeParams.Default;
            secParams.CooldownSeconds = 0.35f;
            secParams.MaxCharges = 3;
            secParams.ChargeRegenSeconds = 4.5f;
            secParams.ProjectileCount = 2;
            secParams.ProjectileSpeed = 240f;
            secParams.Damage = 40f;
            secParams.BlastRadius = 14f;
            secParams.Range = 750f;
            secParams.SpreadDeg = 2.2f;

            string secPath = $"{AbilitiesDir}/RocketSalvoAbility.asset";
            bool secIsNew = AssetDatabase.LoadAssetAtPath<PrototypeSalvoAbilitySO>(secPath) == null;
            PrototypeSalvoAbilitySO secSo = CreateOrLoadAsset<PrototypeSalvoAbilitySO>(secPath);
            if (secIsNew)
            {
                secSo.ConfigureBaseMetadata(
                    "proto_rocket_salvo",
                    "Rocket Salvo",
                    AbilitySlotType.SecondaryFire,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.Charges,
                    AbilityHardpointType.WingPylon,
                    secParams);
            }
            secSo.SetRocketPrefab(rocketPrefab != null ? rocketPrefab.GetComponent<NetworkObject>() : null);
            EditorUtility.SetDirty(secSo);

            AbilityRuntimeParams tacParams = AbilityRuntimeParams.Default;
            tacParams.CooldownSeconds = 7f;
            tacParams.DurationSeconds = 2.8f;
            tacParams.SpeedMultiplier = 1.55f;
            tacParams.TurnMultiplier = 0.85f;
            tacParams.RollMultiplier = 1.1f;

            string tacPath = $"{AbilitiesDir}/AfterburnerAbility.asset";
            bool tacIsNew = AssetDatabase.LoadAssetAtPath<PrototypeFlightBoostAbilitySO>(tacPath) == null;
            PrototypeFlightBoostAbilitySO tacSo = CreateOrLoadAsset<PrototypeFlightBoostAbilitySO>(tacPath);
            if (tacIsNew)
            {
                tacSo.ConfigureBaseMetadata(
                    "proto_afterburner",
                    "Afterburner",
                    AbilitySlotType.Tactical,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.Cooldown,
                    AbilityHardpointType.Exhaust,
                    tacParams);
                EditorUtility.SetDirty(tacSo);
            }

            AbilityRuntimeParams ultParams = AbilityRuntimeParams.Default;
            ultParams.CooldownSeconds = 1f;
            ultParams.UltCost = 100f;
            ultParams.UltPassivePerSecond = 10f;
            ultParams.DurationSeconds = 4.5f;
            ultParams.SpeedMultiplier = 1.45f;
            ultParams.TurnMultiplier = 1.4f;
            ultParams.RollMultiplier = 1.3f;

            string ultPath = $"{AbilitiesDir}/OverdriveUltAbility.asset";
            bool ultIsNew = AssetDatabase.LoadAssetAtPath<PrototypeOverdriveUltAbilitySO>(ultPath) == null;
            PrototypeOverdriveUltAbilitySO ultSo = CreateOrLoadAsset<PrototypeOverdriveUltAbilitySO>(ultPath);
            if (ultIsNew)
            {
                ultSo.ConfigureBaseMetadata(
                    "proto_overdrive_ult",
                    "Overdrive",
                    AbilitySlotType.Ultimate,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.UltimateCharge,
                    AbilityHardpointType.Center,
                    ultParams);
                EditorUtility.SetDirty(ultSo);
            }

            // Homing Missile (Secondary, balanced turn-rate seeker)
            string homingPath = $"{AbilitiesDir}/HomingMissileAbility.asset";
            bool homingIsNew = AssetDatabase.LoadAssetAtPath<HomingMissileAbilitySO>(homingPath) == null;
            HomingMissileAbilitySO homingSo = CreateOrLoadAsset<HomingMissileAbilitySO>(homingPath);
            if (homingIsNew)
            {
                AbilityRuntimeParams homingParams = AbilityRuntimeParams.Default;
                homingParams.CooldownSeconds = 1.2f;
                homingParams.MaxCharges = 2;
                homingParams.ChargeRegenSeconds = 6.5f;
                homingParams.ProjectileCount = 1;
                homingParams.ProjectileSpeed = 290f;
                homingParams.Damage = 32f;
                homingParams.BlastRadius = 15f;
                homingParams.Range = 950f;
                homingSo.ConfigureBaseMetadata(
                    "sec_homing_missile",
                    "Homing Missile",
                    AbilitySlotType.SecondaryFire,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.Charges,
                    AbilityHardpointType.WingPylon,
                    homingParams);
            }
            homingSo.SetMissilePrefab(homingPrefab != null ? homingPrefab.GetComponent<NetworkObject>() : null);
            EditorUtility.SetDirty(homingSo);

            // Shock Rocket (Secondary, bullet-speed wide EMP stasis rocket)
            string shockPath = $"{AbilitiesDir}/ShockRocketAbility.asset";
            bool shockIsNew = AssetDatabase.LoadAssetAtPath<ShockRocketAbilitySO>(shockPath) == null;
            ShockRocketAbilitySO shockSo = CreateOrLoadAsset<ShockRocketAbilitySO>(shockPath);
            if (shockIsNew)
            {
                AbilityRuntimeParams shockParams = AbilityRuntimeParams.Default;
                shockParams.CooldownSeconds = 8f;
                shockParams.DurationSeconds = 2.5f; // Modifiable EMP stasis hold duration
                shockParams.ProjectileCount = 1;
                shockParams.ProjectileSpeed = 780f;
                shockParams.Damage = 0f;
                shockParams.BlastRadius = 26f;
                shockParams.Range = 1100f;
                shockSo.ConfigureBaseMetadata(
                    "sec_shock_rocket",
                    "Shock Rocket",
                    AbilitySlotType.SecondaryFire,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.Cooldown,
                    AbilityHardpointType.WingPylon,
                    shockParams);
            }
            shockSo.SetRocketPrefab(shockPrefab != null ? shockPrefab.GetComponent<NetworkObject>() : null);
            EditorUtility.SetDirty(shockSo);

            // 360 Rail Gun (Secondary, HoldAndRelease 360° free-aim, 2x bullet speed, high damage)
            string railPath = $"{AbilitiesDir}/RailGunAbility.asset";
            bool railIsNew = AssetDatabase.LoadAssetAtPath<RailGunAbilitySO>(railPath) == null;
            RailGunAbilitySO railSo = CreateOrLoadAsset<RailGunAbilitySO>(railPath);
            if (railIsNew)
            {
                AbilityRuntimeParams railParams = AbilityRuntimeParams.Default;
                railParams.CooldownSeconds = 8f;
                railParams.ProjectileSpeed = 1560f;
                railParams.Damage = 68f;
                railParams.Range = 1800f;
                railParams.HitRadius = 4.6f;
                railSo.ConfigureBaseMetadata(
                    "sec_rail_gun",
                    "360 Rail Gun",
                    AbilitySlotType.SecondaryFire,
                    false,
                    AbilityInputMode.HoldAndRelease,
                    AbilityResourceMode.Cooldown,
                    AbilityHardpointType.Center,
                    railParams);
                railSo.SetAimMode(AbilityAimMode.CursorAim);
                EditorUtility.SetDirty(railSo);
            }

            // Hacking Drone (Secondary, homing 1-HP drone that jams enemy radar inside 100u while circling wide)
            string dronePath = $"{AbilitiesDir}/HackingDroneAbility.asset";
            bool droneIsNew = AssetDatabase.LoadAssetAtPath<HackingDroneAbilitySO>(dronePath) == null;
            HackingDroneAbilitySO droneSo = CreateOrLoadAsset<HackingDroneAbilitySO>(dronePath);
            if (droneIsNew)
            {
                AbilityRuntimeParams droneParams = AbilityRuntimeParams.Default;
                droneParams.CooldownSeconds = 11f;
                droneParams.ProjectileSpeed = 240f;
                droneParams.DurationSeconds = 14f; // Max hack duration if not shot down
                droneParams.Range = 1100f;
                droneSo.ConfigureBaseMetadata(
                    "sec_hacking_drone",
                    "Hacking Drone",
                    AbilitySlotType.SecondaryFire,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.Cooldown,
                    AbilityHardpointType.WingPylon,
                    droneParams);
            }
            droneSo.SetDronePrefab(dronePrefab != null ? dronePrefab.GetComponent<NetworkObject>() : null);
            EditorUtility.SetDirty(droneSo);

            // Manual Guided Missile (Secondary, keep target + missile inside modifiable HUD circle while fuel lasts)
            string manualPath = $"{AbilitiesDir}/ManualRocketAbility.asset";
            bool manualIsNew = AssetDatabase.LoadAssetAtPath<ManualRocketAbilitySO>(manualPath) == null;
            ManualRocketAbilitySO manualSo = CreateOrLoadAsset<ManualRocketAbilitySO>(manualPath);
            if (manualIsNew)
            {
                AbilityRuntimeParams manualParams = AbilityRuntimeParams.Default;
                manualParams.CooldownSeconds = 1.0f;
                manualParams.MaxCharges = 2;
                manualParams.ChargeRegenSeconds = 6.5f;
                manualParams.ProjectileCount = 1;
                manualParams.ProjectileSpeed = 280f;
                manualParams.Damage = 48f;
                manualParams.BlastRadius = 16f;
                manualParams.Range = 3800f;
                manualParams.DurationSeconds = 9.0f; // Fuel burn duration (seconds)
                manualSo.ConfigureBaseMetadata(
                    "sec_manual_rocket",
                    "Manual Missile",
                    AbilitySlotType.SecondaryFire,
                    false,
                    AbilityInputMode.Press,
                    AbilityResourceMode.Charges,
                    AbilityHardpointType.WingPylon,
                    manualParams);
            }
            manualSo.SetRocketPrefab(manualPrefab != null ? manualPrefab.GetComponent<NetworkObject>() : null);
            EditorUtility.SetDirty(manualSo);

            HoloCloneAbilitySO cloneSo = AssetDatabase.LoadAssetAtPath<HoloCloneAbilitySO>($"{AbilitiesDir}/HoloCloneAbility.asset");
            if (cloneSo != null)
            {
                cloneSo.SetClonePrefab(holoClonePrefab != null ? holoClonePrefab.GetComponent<NetworkObject>() : null);
                EditorUtility.SetDirty(cloneSo);
            }

            PrototypeFlightBoostAbilitySO cobraSo = AssetDatabase.LoadAssetAtPath<PrototypeFlightBoostAbilitySO>($"{AbilitiesDir}/CobraTurnAbility.asset");
            PhaseBlinkAbilitySO blinkSo = AssetDatabase.LoadAssetAtPath<PhaseBlinkAbilitySO>($"{AbilitiesDir}/PhaseBlinkAbility.asset");
            TemporalAnchorAbilitySO anchorSo = AssetDatabase.LoadAssetAtPath<TemporalAnchorAbilitySO>($"{AbilitiesDir}/TemporalAnchorAbility.asset");
            SpatialSwitchAbilitySO switchSo = AssetDatabase.LoadAssetAtPath<SpatialSwitchAbilitySO>($"{AbilitiesDir}/SpatialSwitchAbility.asset");

            MissileSwarmAbilitySO swarmSo = AssetDatabase.LoadAssetAtPath<MissileSwarmAbilitySO>($"{AbilitiesDir}/MissileSwarmAbility.asset");
            if (swarmSo != null)
            {
                swarmSo.SetMissilePrefab(swarmMissilePrefab != null ? swarmMissilePrefab.GetComponent<NetworkObject>() : null);
                EditorUtility.SetDirty(swarmSo);
            }
            EmpNovaAbilitySO novaSo = AssetDatabase.LoadAssetAtPath<EmpNovaAbilitySO>($"{AbilitiesDir}/EmpNovaAbility.asset");
            InvisibilityAbilitySO invisSo = AssetDatabase.LoadAssetAtPath<InvisibilityAbilitySO>($"{AbilitiesDir}/InvisibilityAbility.asset");
            KamikazeAbilitySO kamikazeSo = AssetDatabase.LoadAssetAtPath<KamikazeAbilitySO>($"{AbilitiesDir}/KamikazeAbility.asset");
            PhantomSquadronAbilitySO squadSo = AssetDatabase.LoadAssetAtPath<PhantomSquadronAbilitySO>($"{AbilitiesDir}/PhantomSquadronAbility.asset");
            if (squadSo != null)
            {
                squadSo.SetWingmanPrefab(wingmanPrefab != null ? wingmanPrefab.GetComponent<NetworkObject>() : null);
                EditorUtility.SetDirty(squadSo);
            }

            registry = CreateOrLoadAsset<AbilityRegistrySO>(AbilityRegistryPath);
            registry.SetAbilities(new AbilityDefinitionSO[]
            {
                basicSo, secSo, homingSo, shockSo, railSo, droneSo, manualSo,
                tacSo, cobraSo, blinkSo, anchorSo, cloneSo, switchSo,
                ultSo, swarmSo, novaSo, invisSo, kamikazeSo, squadSo
            });
            EditorUtility.SetDirty(registry);

            basic = basicSo;
            secondary = secSo;
            tactical = tacSo;
            ult = ultSo;
        }

        private static T CreateOrLoadAsset<T>(string path) where T : ScriptableObject
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<T>();
                AssetDatabase.CreateAsset(asset, path);
            }
            return asset;
        }

        private static AircraftStatsSO CreateOrLoadStatsAsset()
        {
            AircraftStatsSO stats = AssetDatabase.LoadAssetAtPath<AircraftStatsSO>(StatsAssetPath);
            if (stats != null)
                return stats;

            stats = ScriptableObject.CreateInstance<AircraftStatsSO>();
            AssetDatabase.CreateAsset(stats, StatsAssetPath);

            stats.MinSpeed = 28f;
            stats.MaxSpeed = 115f;
            stats.DefaultThrottle = 0.55f;
            stats.ThrottleChangeRate = 0.5f;
            stats.AccelerationRate = 32f;
            stats.TurnSpeedPenaltyFraction = 0.25f;
            stats.TurnDragRate = 18f;
            stats.MaxTurnSpeedDeg = 75f;
            stats.TurnSmoothness = 6f;
            stats.TurnRampAngleDeg = 22f;
            stats.AimDeadzone = 0.06f;
            stats.AimProjectionDistance = 300f;
            stats.AutoBankSensitivity = 1.6f;
            stats.MaxAutoBankDeg = 62f;
            stats.AutoRollSpeedDeg = 75f;
            stats.ManualRollSpeedDeg = 165f;
            stats.ManualRollOverrideCooldown = 0.35f;
            stats.MinAltitude = 4f;
            stats.MaxHealth = 100f;
            stats.RespawnDelaySeconds = 3.5f;
            stats.SpawnProtectionSeconds = 2.0f;
            stats.CameraOffset = new Vector3(0f, 3.4f, -12.5f);
            stats.CameraPositionFollowSpeed = 14f;
            stats.CameraRotationFollowSpeed = 10f;
            stats.BaseFov = 62f;
            stats.MaxSpeedFov = 78f;

            EditorUtility.SetDirty(stats);
            return stats;
        }

        private static GameObject CreateAircraftVisualsHierarchy(Transform root)
        {
            Material matBody = GetOrCreateLitMaterial("Mat_JetBody", new Color(0.76f, 0.80f, 0.85f), 0.55f, 0.65f);
            Material matAccent = GetOrCreateLitMaterial("Mat_JetAccent", new Color(0.14f, 0.52f, 0.95f), 0.2f, 0.55f);
            Material matCanopy = GetOrCreateLitMaterial("Mat_JetCanopy", new Color(0.10f, 0.16f, 0.22f), 0.15f, 0.9f);
            Material matExhaust = GetOrCreateEmissiveMaterial("Mat_JetExhaust", new Color(1f, 0.45f, 0.12f), new Color(1f, 0.45f, 0.12f) * 2.5f);
            Material matTrail = GetOrCreateTrailMaterial("Mat_WingTrail");

            GameObject visuals = new GameObject("Visuals");
            visuals.transform.SetParent(root, false);

            // Fuselage (+Z forward)
            CreatePrimitivePart("Fuselage", PrimitiveType.Cube, visuals.transform, new Vector3(0f, 0f, -0.2f), Vector3.zero, new Vector3(1.1f, 0.85f, 5.4f), matBody);
            // Nose cone
            CreatePrimitivePart("Nose", PrimitiveType.Cylinder, visuals.transform, new Vector3(0f, -0.04f, 3.2f), new Vector3(90f, 0f, 0f), new Vector3(0.62f, 0.95f, 0.62f), matAccent);
            // Canopy
            CreatePrimitivePart("Canopy", PrimitiveType.Capsule, visuals.transform, new Vector3(0f, 0.52f, 1.0f), new Vector3(90f, 0f, 0f), new Vector3(0.58f, 1.05f, 0.52f), matCanopy);
            // Main swept wings
            CreatePrimitivePart("Wing_Left", PrimitiveType.Cube, visuals.transform, new Vector3(-2.1f, -0.05f, -0.35f), new Vector3(0f, 16f, 0f), new Vector3(3.6f, 0.12f, 1.55f), matBody);
            CreatePrimitivePart("Wing_Right", PrimitiveType.Cube, visuals.transform, new Vector3(2.1f, -0.05f, -0.35f), new Vector3(0f, -16f, 0f), new Vector3(3.6f, 0.12f, 1.55f), matBody);
            // Wingtip accents
            CreatePrimitivePart("WingTip_Left", PrimitiveType.Cube, visuals.transform, new Vector3(-3.8f, -0.05f, -0.85f), Vector3.zero, new Vector3(0.28f, 0.22f, 1.1f), matAccent);
            CreatePrimitivePart("WingTip_Right", PrimitiveType.Cube, visuals.transform, new Vector3(3.8f, -0.05f, -0.85f), Vector3.zero, new Vector3(0.28f, 0.22f, 1.1f), matAccent);
            // Tail stabilizers & vertical fin
            CreatePrimitivePart("TailWing_Left", PrimitiveType.Cube, visuals.transform, new Vector3(-1.0f, 0.05f, -2.65f), new Vector3(0f, 18f, 0f), new Vector3(1.45f, 0.10f, 0.85f), matAccent);
            CreatePrimitivePart("TailWing_Right", PrimitiveType.Cube, visuals.transform, new Vector3(1.0f, 0.05f, -2.65f), new Vector3(0f, -18f, 0f), new Vector3(1.45f, 0.10f, 0.85f), matAccent);
            CreatePrimitivePart("TailFin", PrimitiveType.Cube, visuals.transform, new Vector3(0f, 0.85f, -2.55f), new Vector3(-18f, 0f, 0f), new Vector3(0.14f, 1.35f, 1.15f), matAccent);
            // Engine exhaust
            CreatePrimitivePart("Exhaust", PrimitiveType.Cylinder, visuals.transform, new Vector3(0f, 0f, -3.05f), new Vector3(90f, 0f, 0f), new Vector3(0.65f, 0.25f, 0.65f), matExhaust);

            // Wingtip trails for clear motion/bank feedback
            AddWingTrail("Trail_Left", visuals.transform, new Vector3(-3.8f, -0.05f, -1.35f), matTrail);
            AddWingTrail("Trail_Right", visuals.transform, new Vector3(3.8f, -0.05f, -1.35f), matTrail);
            return visuals;
        }

        private static GameObject CreateOrUpdateAircraftPrefab(
            AircraftStatsSO stats,
            AbilityRegistrySO registry,
            AbilityDefinitionSO basicAbility,
            AbilityDefinitionSO secondaryAbility,
            AbilityDefinitionSO tacticalAbility,
            AbilityDefinitionSO ultAbility)
        {
            GameObject root = new GameObject("Aircraft");
            BoxCollider collider = root.AddComponent<BoxCollider>();
            collider.center = Vector3.zero;
            collider.size = new Vector3(11.5f, 5.2f, 11.5f);

            NetworkObject netObj = root.AddComponent<NetworkObject>();
            NetworkAircraft netAircraft = root.AddComponent<NetworkAircraft>();
            root.AddComponent<AircraftRollbackHistory>();
            root.AddComponent<NetworkAircraftHealth>();
            root.AddComponent<NetworkTargetLock>();
            AircraftHardpoints hardpoints = root.AddComponent<AircraftHardpoints>();
            NetworkAbilityLoadout loadout = root.AddComponent<NetworkAbilityLoadout>();

            GameObject visuals = CreateAircraftVisualsHierarchy(root.transform);

            // Standardized Hardpoint Sockets under Visuals
            Transform muzzleLeft = CreateSocket("Muzzle_Left", visuals.transform, new Vector3(-0.75f, -0.05f, 2.3f));
            Transform muzzleRight = CreateSocket("Muzzle_Right", visuals.transform, new Vector3(0.75f, -0.05f, 2.3f));
            Transform pylonLeft = CreateSocket("Pylon_Left", visuals.transform, new Vector3(-2.15f, -0.25f, -0.1f));
            Transform pylonRight = CreateSocket("Pylon_Right", visuals.transform, new Vector3(2.15f, -0.25f, -0.1f));
            Transform exhaustSocket = CreateSocket("Exhaust_Socket", visuals.transform, new Vector3(0f, 0f, -3.2f));
            Transform centerOrigin = CreateSocket("CenterOrigin", visuals.transform, Vector3.zero);
            hardpoints.SetSockets(
                new[] { muzzleLeft, muzzleRight },
                new[] { pylonLeft, pylonRight },
                new[] { exhaustSocket },
                centerOrigin);

            // Configure NetworkObject prediction & smoothing
            SerializedObject netObjSo = new SerializedObject(netObj);
            SetBool(netObjSo, "_enablePrediction", true);
            SetEnum(netObjSo, "_predictionType", 0); // Other
            SetBool(netObjSo, "_enableStateForwarding", true);
            SetObject(netObjSo, "_graphicalObject", visuals.transform);
            SetInt(netObjSo, "_ownerInterpolation", 1);
            SetInt(netObjSo, "_spectatorInterpolation", 2);
            SetEnum(netObjSo, "_adaptiveInterpolation", 1); // Low
            netObjSo.ApplyModifiedPropertiesWithoutUndo();

            // Preserve live mouse-aim tuning if Aircraft.prefab already exists on disk.
            float aimDeadzone = stats.AimDeadzone;
            float turnSmoothness = stats.TurnSmoothness;
            float maxTurnSpeedDeg = stats.MaxTurnSpeedDeg;
            float turnRampAngleDeg = stats.TurnRampAngleDeg;
            GameObject existingPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (existingPrefab != null)
            {
                NetworkAircraft existingAircraft = existingPrefab.GetComponent<NetworkAircraft>();
                if (existingAircraft != null)
                {
                    SerializedObject existingSo = new SerializedObject(existingAircraft);
                    aimDeadzone = GetFloat(existingSo, "_aimDeadzone", aimDeadzone);
                    turnSmoothness = GetFloat(existingSo, "_turnSmoothness", turnSmoothness);
                    maxTurnSpeedDeg = GetFloat(existingSo, "_maxTurnSpeedDeg", maxTurnSpeedDeg);
                    turnRampAngleDeg = GetFloat(existingSo, "_turnRampAngleDeg", turnRampAngleDeg);
                }
            }

            // Configure NetworkAircraft serialized references and live-tuning values
            SerializedObject netAircraftSo = new SerializedObject(netAircraft);
            SetObject(netAircraftSo, "_stats", stats);
            SetObject(netAircraftSo, "_visualRoot", visuals.transform);
            SetFloat(netAircraftSo, "_aimDeadzone", aimDeadzone);
            SetFloat(netAircraftSo, "_turnSmoothness", turnSmoothness);
            SetFloat(netAircraftSo, "_maxTurnSpeedDeg", maxTurnSpeedDeg);
            SetFloat(netAircraftSo, "_turnRampAngleDeg", turnRampAngleDeg);
            netAircraftSo.ApplyModifiedPropertiesWithoutUndo();

            // Configure NetworkAbilityLoadout 4 drag-and-drop slots
            SerializedObject loadoutSo = new SerializedObject(loadout);
            SetObject(loadoutSo, "_abilityRegistry", registry);
            SetObject(loadoutSo, "_basicFireSlot", basicAbility);
            SetObject(loadoutSo, "_secondaryFireSlot", secondaryAbility);
            SetObject(loadoutSo, "_tacticalSlot", tacticalAbility);
            SetObject(loadoutSo, "_ultimateSlot", ultAbility);
            loadoutSo.ApplyModifiedPropertiesWithoutUndo();

            PreserveExistingAssetPathHash(root, PrefabPath);
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Object.DestroyImmediate(root);
            return savedPrefab;
        }

        private static void RegisterPrefabInDefaultPrefabs(GameObject prefabAsset)
        {
            if (prefabAsset == null) return;
            NetworkObject nob = prefabAsset.GetComponent<NetworkObject>();
            if (nob == null) return;

            DefaultPrefabObjects dpo = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(DefaultPrefabsPath);
            if (dpo == null)
            {
                dpo = ScriptableObject.CreateInstance<DefaultPrefabObjects>();
                AssetDatabase.CreateAsset(dpo, DefaultPrefabsPath);
            }

            dpo.AddObject(nob, checkForDuplicates: true, initializeAdded: true);
            EditorUtility.SetDirty(dpo);
        }

        private static void SetupSampleScene(GameObject aircraftPrefab, AbilityRegistrySO registry)
        {
            EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");

            // Main Camera -> AircraftChaseCamera
            Camera mainCam = Camera.main;
            if (mainCam == null)
            {
                GameObject camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                mainCam = camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
            }
            if (mainCam.GetComponent<AircraftChaseCamera>() == null)
                mainCam.gameObject.AddComponent<AircraftChaseCamera>();
            mainCam.farClipPlane = 15000f;
            mainCam.transform.position = new Vector3(0f, 110f, -180f);
            mainCam.transform.LookAt(new Vector3(0f, 65f, 0f), Vector3.up);

            // Remove old NetworkManager / MatchFeed / TestArena if rebuilding
            GameObject oldNm = GameObject.Find("NetworkManager");
            if (oldNm != null) Object.DestroyImmediate(oldNm);
            GameObject oldFeed = GameObject.Find("MatchFeed");
            if (oldFeed != null) Object.DestroyImmediate(oldFeed);
            GameObject oldArena = GameObject.Find("TestArena");
            if (oldArena != null) Object.DestroyImmediate(oldArena);
            GameObject oldSpawns = GameObject.Find("SpawnPoints");
            if (oldSpawns != null) Object.DestroyImmediate(oldSpawns);

            // In-scene NetworkMatchFeed & ServerBallisticManager object
            GameObject feedGo = new GameObject("MatchFeed");
            feedGo.AddComponent<NetworkObject>();
            feedGo.AddComponent<NetworkMatchFeed>();
            feedGo.AddComponent<ServerBallisticManager>();

            // Spawn points in the air facing +Z
            GameObject spawnsRoot = new GameObject("SpawnPoints");
            Transform[] spawnPoints = new Transform[4];
            Vector3[] spawnPositions =
            {
                new Vector3(-18f, 80f, -60f),
                new Vector3(18f, 80f, -60f),
                new Vector3(-54f, 85f, -80f),
                new Vector3(54f, 85f, -80f),
            };
            for (int i = 0; i < spawnPositions.Length; i++)
            {
                GameObject sp = new GameObject($"SpawnPoint_{i + 1}");
                sp.transform.SetParent(spawnsRoot.transform, false);
                sp.transform.SetPositionAndRotation(spawnPositions[i], Quaternion.identity);
                spawnPoints[i] = sp.transform;
            }

            // NetworkManager + TimeManager (60 Hz) + Tugboat + PlayerSpawner + ConnectionUI
            GameObject nmGo = new GameObject("NetworkManager");
            NetworkManager nm = nmGo.AddComponent<NetworkManager>();
            TimeManager tm = nmGo.GetComponent<TimeManager>();
            if (tm == null) tm = nmGo.AddComponent<TimeManager>();
            Tugboat tugboat = nmGo.AddComponent<Tugboat>();
            PlayerSpawner spawner = nmGo.AddComponent<PlayerSpawner>();
            ConnectionUI connUi = nmGo.AddComponent<ConnectionUI>();

            SerializedObject connUiSo = new SerializedObject(connUi);
            SetObject(connUiSo, "_abilityRegistry", registry);
            connUiSo.ApplyModifiedPropertiesWithoutUndo();

            DefaultPrefabObjects dpo = AssetDatabase.LoadAssetAtPath<DefaultPrefabObjects>(DefaultPrefabsPath);
            SerializedObject nmSo = new SerializedObject(nm);
            SetObject(nmSo, "_spawnablePrefabs", dpo);
            SetBool(nmSo, "_refreshDefaultPrefabs", true);
            nmSo.ApplyModifiedPropertiesWithoutUndo();

            if (tm != null)
            {
                SerializedObject tmSo = new SerializedObject(tm);
                SetInt(tmSo, "_tickRate", 60);
                tmSo.ApplyModifiedPropertiesWithoutUndo();
            }

            tugboat.SetPort(7770);
            tugboat.SetClientAddress("127.0.0.1");

            NetworkObject aircraftNob = aircraftPrefab.GetComponent<NetworkObject>();
            spawner.SetPlayerPrefab(aircraftNob);
            spawner.Spawns = spawnPoints;

            BuildTestArena();

            EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
            EditorSceneManager.SaveOpenScenes();
        }

        private static void BuildTestArena()
        {
            Material matGround = GetOrCreateLitMaterial("Mat_ArenaGround", new Color(0.22f, 0.28f, 0.24f), 0f, 0.15f);
            Material matRunway = GetOrCreateLitMaterial("Mat_ArenaRunway", new Color(0.18f, 0.19f, 0.21f), 0f, 0.3f);
            Material matPillar = GetOrCreateLitMaterial("Mat_ArenaPillar", new Color(0.55f, 0.58f, 0.62f), 0.1f, 0.35f);
            Material matRing = GetOrCreateEmissiveMaterial("Mat_ArenaRing", new Color(0.15f, 0.85f, 1f), new Color(0.15f, 0.85f, 1f) * 1.4f);

            GameObject arena = new GameObject("TestArena");

            // Large terrain floor
            GameObject floor = CreatePrimitivePart("Ground", PrimitiveType.Cube, arena.transform, new Vector3(0f, -1f, 0f), Vector3.zero, new Vector3(16000f, 2f, 16000f), matGround);
            floor.isStatic = true;

            // Central reference runway strip
            CreatePrimitivePart("Runway", PrimitiveType.Cube, arena.transform, new Vector3(0f, 0.05f, 250f), Vector3.zero, new Vector3(40f, 0.1f, 1200f), matRunway);

            // Distance towers around the perimeter for clear speed/parallax feedback
            for (int x = -600; x <= 600; x += 300)
            {
                for (int z = -300; z <= 1200; z += 300)
                {
                    if (Mathf.Abs(x) < 120 && z >= -100 && z <= 600) continue;
                    float height = 45f + Mathf.Abs((x + z) % 70);
                    CreatePrimitivePart($"Tower_{x}_{z}", PrimitiveType.Cube, arena.transform, new Vector3(x, height * 0.5f, z), Vector3.zero, new Vector3(14f, height, 14f), matPillar);
                }
            }

            // Sky rings forming a gentle forward/banking test circuit
            Vector3[] ringCenters =
            {
                new Vector3(0f, 82f, 80f),
                new Vector3(45f, 92f, 240f),
                new Vector3(140f, 110f, 400f),
                new Vector3(260f, 125f, 540f),
                new Vector3(240f, 110f, 720f),
                new Vector3(80f, 95f, 840f),
                new Vector3(-120f, 90f, 760f),
                new Vector3(-200f, 105f, 560f),
                new Vector3(-140f, 95f, 340f),
                new Vector3(-40f, 85f, 180f),
            };

            for (int i = 0; i < ringCenters.Length; i++)
            {
                Vector3 next = ringCenters[(i + 1) % ringCenters.Length];
                Vector3 dir = (next - ringCenters[i]).normalized;
                Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                CreateSkyGate($"SkyGate_{i + 1}", arena.transform, ringCenters[i], rot, 26f, matRing);
            }
        }

        private static void CreateSkyGate(string name, Transform parent, Vector3 pos, Quaternion rot, float size, Material mat)
        {
            GameObject gate = new GameObject(name);
            gate.transform.SetParent(parent, false);
            gate.transform.SetPositionAndRotation(pos, rot);

            float half = size * 0.5f;
            float bar = 1.6f;
            CreatePrimitivePart("Top", PrimitiveType.Cube, gate.transform, new Vector3(0f, half, 0f), Vector3.zero, new Vector3(size + bar, bar, bar), mat, false);
            CreatePrimitivePart("Bottom", PrimitiveType.Cube, gate.transform, new Vector3(0f, -half, 0f), Vector3.zero, new Vector3(size + bar, bar, bar), mat, false);
            CreatePrimitivePart("Left", PrimitiveType.Cube, gate.transform, new Vector3(-half, 0f, 0f), Vector3.zero, new Vector3(bar, size, bar), mat, false);
            CreatePrimitivePart("Right", PrimitiveType.Cube, gate.transform, new Vector3(half, 0f, 0f), Vector3.zero, new Vector3(bar, size, bar), mat, false);
        }

        private static GameObject CreatePrimitivePart(
            string name,
            PrimitiveType type,
            Transform parent,
            Vector3 localPos,
            Vector3 localEuler,
            Vector3 localScale,
            Material mat,
            bool keepCollider = true)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localEulerAngles = localEuler;
            go.transform.localScale = localScale;
            if (!keepCollider)
            {
                Collider col = go.GetComponent<Collider>();
                if (col != null) Object.DestroyImmediate(col);
            }
            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && mat != null)
                rend.sharedMaterial = mat;
            return go;
        }

        private static Transform CreateSocket(string name, Transform parent, Vector3 localPos)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            return go.transform;
        }

        private static void AddWingTrail(string name, Transform parent, Vector3 localPos, Material mat)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            TrailRenderer tr = go.AddComponent<TrailRenderer>();
            tr.time = 1.1f;
            tr.startWidth = 0.18f;
            tr.endWidth = 0.02f;
            tr.minVertexDistance = 0.5f;
            tr.material = mat;
            tr.startColor = new Color(0.85f, 0.94f, 1f, 0.55f);
            tr.endColor = new Color(0.85f, 0.94f, 1f, 0f);
        }

        private static Material GetOrCreateLitMaterial(string name, Color color, float metallic, float smoothness)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateEmissiveMaterial(string name, Color baseColor, Color emissionColor)
        {
            Material mat = GetOrCreateLitMaterial(name, baseColor, 0f, 0.5f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", emissionColor);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateTrailMaterial(string name)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material GetOrCreateSpriteTrailMaterial(string name)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit");
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = Color.white;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void EnsureFolder(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            string parent = Path.GetDirectoryName(assetPath)?.Replace("\\", "/");
            string folderName = Path.GetFileName(assetPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
                EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, folderName);
        }

        private static void SetBool(SerializedObject so, string prop, bool val)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null) p.boolValue = val;
        }

        private static void SetInt(SerializedObject so, string prop, int val)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null) p.intValue = val;
        }

        private static void SetFloat(SerializedObject so, string prop, float val)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null) p.floatValue = val;
        }

        private static float GetFloat(SerializedObject so, string prop, float fallback)
        {
            SerializedProperty p = so.FindProperty(prop);
            return p != null ? p.floatValue : fallback;
        }

        private static void SetEnum(SerializedObject so, string prop, int enumIdx)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null) p.enumValueIndex = enumIdx;
        }

        private static void SetObject(SerializedObject so, string prop, Object val)
        {
            SerializedProperty p = so.FindProperty(prop);
            if (p != null) p.objectReferenceValue = val;
        }
    }
}

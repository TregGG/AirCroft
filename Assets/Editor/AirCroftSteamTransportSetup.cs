using System.IO;
using AirCroft.Networking;
using FishNet.Component.Spawning;
using FishNet.Managing;
using FishNet.Managing.Transporting;
using FishNet.Transporting;
using FishNet.Transporting.Multipass;
using FishNet.Transporting.Tugboat;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using SteamTransport = FishySteamworks.FishySteamworks;

namespace AirCroft.Editor
{
    /// <summary>
    /// Phase 1 (Steam Networking) — Configures FishNet Multipass wrapping both
    /// FishySteamworks (index 0, Peer-to-Peer SDR) and Tugboat (index 1, LAN/MPPM UDP)
    /// identically across all 3 Victoria Bay arena scenes, wires TransportManager.Transport
    /// to Multipass, and ensures FishNet PlayerSpawner is never present.
    /// </summary>
    public static class AirCroftSteamTransportSetup
    {
        private static readonly string[] ArenaScenes =
        {
            "Assets/Scenes/SampleScene.unity",
            "Assets/Scenes/SampleScene_Day.unity",
            "Assets/Scenes/SampleScene_Sunset.unity"
        };

        private const ushort DefaultPort = 7770;
        private const int DefaultMaxClients = 4095;

        [MenuItem("AirCroft/Networking/Configure Multipass Steam + Tugboat On All Victoria Bay Scenes")]
        public static void ConfigureAllVictoriaBayScenes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogError("[AirCroftSteamTransportSetup] Exit Play Mode before running scene setup.");
                return;
            }

            Scene previous = EditorSceneManager.GetActiveScene();
            string prevPath = previous.path;
            EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();

            int updated = 0;
            try
            {
                for (int i = 0; i < ArenaScenes.Length; i++)
                {
                    string path = ArenaScenes[i];
                    if (!File.Exists(path))
                    {
                        Debug.LogWarning($"[AirCroftSteamTransportSetup] Scene not found: {path}");
                        continue;
                    }

                    Scene sc = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    if (ConfigureOpenScene(sc, path))
                    {
                        EditorSceneManager.MarkSceneDirty(sc);
                        EditorSceneManager.SaveScene(sc, path);
                        updated++;
                    }
                }
            }
            finally
            {
                if (!string.IsNullOrEmpty(prevPath) && File.Exists(prevPath))
                    EditorSceneManager.OpenScene(prevPath, OpenSceneMode.Single);
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[AirCroftSteamTransportSetup] Configured Multipass (FishySteamworks P2P + Tugboat) across {updated}/{ArenaScenes.Length} Victoria Bay scenes.");
        }

        private static bool ConfigureOpenScene(Scene scene, string scenePath)
        {
            NetworkManager nm = Object.FindFirstObjectByType<NetworkManager>();
            if (nm == null)
            {
                Debug.LogError($"[AirCroftSteamTransportSetup] No NetworkManager found in {scenePath}!");
                return false;
            }

            GameObject go = nm.gameObject;
            bool changed = false;

            // 1. Defensively strip any FishNet PlayerSpawner (breaks Hangar Lobby deferred spawning).
            PlayerSpawner[] spawners = Object.FindObjectsByType<PlayerSpawner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < spawners.Length; i++)
            {
                Object.DestroyImmediate(spawners[i]);
                changed = true;
            }

            // 2. Ensure Multipass, FishySteamworks, and Tugboat components exist on NetworkManager.
            Multipass multipass = go.GetComponent<Multipass>();
            if (multipass == null)
            {
                multipass = go.AddComponent<Multipass>();
                changed = true;
            }

            SteamTransport steamTransport = go.GetComponent<SteamTransport>();
            if (steamTransport == null)
            {
                steamTransport = go.AddComponent<SteamTransport>();
                changed = true;
            }

            Tugboat tugboat = go.GetComponent<Tugboat>();
            if (tugboat == null)
            {
                tugboat = go.AddComponent<Tugboat>();
                changed = true;
            }

            // 3. Configure FishySteamworks for Steam SDR Peer-to-Peer relay.
            SerializedObject steamSo = new SerializedObject(steamTransport);
            changed |= SetBoolProp(steamSo, "_peerToPeer", true);
            changed |= SetIntProp(steamSo, "_port", DefaultPort);
            changed |= SetIntProp(steamSo, "_maximumClients", DefaultMaxClients);
            steamSo.ApplyModifiedPropertiesWithoutUndo();

            // 4. Configure Tugboat defaults (LAN / MPPM fallback).
            SerializedObject tugboatSo = new SerializedObject(tugboat);
            changed |= SetIntProp(tugboatSo, "_port", DefaultPort);
            changed |= SetIntProp(tugboatSo, "_maximumClients", DefaultMaxClients);
            tugboatSo.ApplyModifiedPropertiesWithoutUndo();

            // 5. Configure Multipass: GlobalServerActions = false, Transports = [FishySteamworks, Tugboat].
            if (multipass.GlobalServerActions)
            {
                multipass.GlobalServerActions = false;
                changed = true;
            }

            SerializedObject multipassSo = new SerializedObject(multipass);
            SerializedProperty transportsProp = multipassSo.FindProperty("_transports");
            if (transportsProp != null)
            {
                bool listMatches = transportsProp.arraySize == 2
                    && transportsProp.GetArrayElementAtIndex(0).objectReferenceValue == steamTransport
                    && transportsProp.GetArrayElementAtIndex(1).objectReferenceValue == tugboat;

                if (!listMatches)
                {
                    transportsProp.arraySize = 2;
                    transportsProp.GetArrayElementAtIndex(0).objectReferenceValue = steamTransport;
                    transportsProp.GetArrayElementAtIndex(1).objectReferenceValue = tugboat;
                    changed = true;
                }
            }
            multipassSo.ApplyModifiedPropertiesWithoutUndo();

            // 6. Ensure TransportManager exists and explicitly targets Multipass.
            TransportManager tm = go.GetComponent<TransportManager>();
            if (tm == null)
            {
                tm = go.AddComponent<TransportManager>();
                changed = true;
            }

            if (tm.Transport != multipass)
            {
                tm.Transport = multipass;
                EditorUtility.SetDirty(tm);
                changed = true;
            }

            // 7. Ensure SteamBootstrap and SteamLobbyManager are attached to NetworkManager.
            if (go.GetComponent<SteamBootstrap>() == null)
            {
                go.AddComponent<SteamBootstrap>();
                changed = true;
            }

            if (go.GetComponent<SteamLobbyManager>() == null)
            {
                go.AddComponent<SteamLobbyManager>();
                changed = true;
            }

            Debug.Log($"[AirCroftSteamTransportSetup] Verified {scene.name}: TransportManager -> Multipass [0: FishySteamworks (P2P=true), 1: Tugboat (Port={DefaultPort})], SteamBootstrap + SteamLobbyManager attached, GlobalServerActions=false, PlayerSpawner=none (changed={changed}).");
            return changed;
        }

        private static bool SetBoolProp(SerializedObject so, string propName, bool value)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p == null || p.boolValue == value)
                return false;
            p.boolValue = value;
            return true;
        }

        private static bool SetIntProp(SerializedObject so, string propName, int value)
        {
            SerializedProperty p = so.FindProperty(propName);
            if (p == null || p.intValue == value)
                return false;
            p.intValue = value;
            return true;
        }
    }
}

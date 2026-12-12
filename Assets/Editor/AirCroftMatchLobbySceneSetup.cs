using System.IO;
using AirCroft.Networking;
using FishNet.Component.Spawning;
using FishNet.Object;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace AirCroft.Editor
{
    /// <summary>
    /// Phase 8B — Attaches NetworkMatchLobby onto the in-scene MatchFeed NetworkObject and disables
    /// auto-spawn PlayerSpawner across Night, Day, and Sunset Victoria Bay scenes so all players
    /// land in the connected Hangar Lobby before deploying.
    /// </summary>
    public static class AirCroftMatchLobbySceneSetup
    {
        private static readonly string[] ArenaScenes =
        {
            "Assets/Scenes/SampleScene.unity",
            "Assets/Scenes/SampleScene_Day.unity",
            "Assets/Scenes/SampleScene_Sunset.unity"
        };

        [MenuItem("AirCroft/Networking/Attach NetworkMatchLobby To All Victoria Bay Scenes")]
        public static void SetupAllArenaScenesMenu()
        {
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
                        Debug.LogWarning($"[AirCroftMatchLobbySceneSetup] Scene not found: {path}");
                        continue;
                    }

                    Scene sc = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                    bool changed = false;

                    // 1. Attach NetworkMatchLobby onto MatchFeed NetworkObject
                    NetworkMatchFeed feed = Object.FindFirstObjectByType<NetworkMatchFeed>();
                    if (feed != null)
                    {
                        if (feed.GetComponent<NetworkMatchLobby>() == null)
                        {
                            feed.gameObject.AddComponent<NetworkMatchLobby>();
                            changed = true;
                        }
                    }
                    else
                    {
                        GameObject go = new GameObject("MatchLobby");
                        go.AddComponent<NetworkObject>();
                        go.AddComponent<NetworkMatchLobby>();
                        changed = true;
                    }

                    // 2. Disable FishNet auto-spawn PlayerSpawner (NetworkMatchLobby owns deferred spawning)
                    PlayerSpawner spawner = Object.FindFirstObjectByType<PlayerSpawner>();
                    if (spawner != null && spawner.enabled)
                    {
                        spawner.enabled = false;
                        EditorUtility.SetDirty(spawner);
                        changed = true;
                    }

                    if (changed)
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
            Debug.Log($"[AirCroftMatchLobbySceneSetup] Wired NetworkMatchLobby and deferred spawning across {updated}/{ArenaScenes.Length} Victoria Bay scenes.");
        }
    }
}

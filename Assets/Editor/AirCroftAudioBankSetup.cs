using AirCroft.Audio;
using UnityEditor;
using UnityEngine;

namespace AirCroft.Editor
{
    /// <summary>
    /// Ensures Assets/Resources/Audio/DefaultAudioBank.asset exists so designers can inspect
    /// default bus levels or drop custom WAV/OGG AudioClip overrides per sound ID at any time.
    /// </summary>
    public static class AirCroftAudioBankSetup
    {
        private const string AudioResourcesDir = "Assets/Resources/Audio";
        private const string DefaultBankPath = "Assets/Resources/Audio/DefaultAudioBank.asset";

        [InitializeOnLoadMethod]
        private static void EnsureDefaultAudioBankOnLoad()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                EnsureDefaultAudioBankInternal(logIfCreated: false);
            };
        }

        [MenuItem("AirCroft/Audio/Ensure Default Audio Bank Asset")]
        public static void EnsureDefaultAudioBankMenu()
        {
            AirCroftAudioBankSO bank = EnsureDefaultAudioBankInternal(logIfCreated: true);
            if (bank != null)
                Selection.activeObject = bank;
        }

        public static AirCroftAudioBankSO EnsureDefaultAudioBankInternal(bool logIfCreated)
        {
            AirCroftAudioBankSO existing = AssetDatabase.LoadAssetAtPath<AirCroftAudioBankSO>(DefaultBankPath);
            if (existing != null)
                return existing;

            if (!AssetDatabase.IsValidFolder("Assets/Resources"))
                AssetDatabase.CreateFolder("Assets", "Resources");
            if (!AssetDatabase.IsValidFolder(AudioResourcesDir))
                AssetDatabase.CreateFolder("Assets/Resources", "Audio");

            AirCroftAudioBankSO bank = ScriptableObject.CreateInstance<AirCroftAudioBankSO>();
            AssetDatabase.CreateAsset(bank, DefaultBankPath);
            AssetDatabase.SaveAssets();
            if (logIfCreated)
                Debug.Log($"[AirCroftAudioBankSetup] Created {DefaultBankPath}");
            return bank;
        }
    }
}

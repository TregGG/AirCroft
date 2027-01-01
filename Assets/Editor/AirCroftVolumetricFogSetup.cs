using AirCroft.Rendering;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace AirCroft.Editor
{
    /// <summary>
    /// Attaches & configures AirCroftVolumetricFogFeature cleanly on Assets/Settings/PC_Renderer.asset
    /// using official Unity sub-asset serialization so zero hand-edited GUID hacks are needed.
    /// </summary>
    [InitializeOnLoad]
    public static class AirCroftVolumetricFogSetup
    {
        private const string PcRendererPath = "Assets/Settings/PC_Renderer.asset";
        private const string ShaderName     = "AirCroft/VolumetricFog";

        static AirCroftVolumetricFogSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                    return;
                EnsureVolumetricFogOnPcRenderer(logIfAlreadyPresent: false);
            };
        }

        [MenuItem("AirCroft/Lighting/Add Or Refresh Volumetric Fog Feature On PC_Renderer")]
        public static void EnsureVolumetricFogMenu()
        {
            EnsureVolumetricFogOnPcRenderer(logIfAlreadyPresent: true);
        }

        public static void EnsureVolumetricFogOnPcRenderer(bool logIfAlreadyPresent)
        {
            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(PcRendererPath);
            if (rendererData == null)
            {
                Debug.LogWarning($"[AirCroftVolumetricFogSetup] Could not load {PcRendererPath}");
                return;
            }

            Shader fogShader = Shader.Find(ShaderName);
            AirCroftVolumetricFogFeature existing = null;
            for (int i = 0; i < rendererData.rendererFeatures.Count; i++)
            {
                if (rendererData.rendererFeatures[i] is AirCroftVolumetricFogFeature f)
                {
                    existing = f;
                    break;
                }
            }

            if (existing != null)
            {
                if (fogShader != null && existing.FogSettings.VolumetricFogShader != fogShader)
                {
                    existing.FogSettings.VolumetricFogShader = fogShader;
                    EditorUtility.SetDirty(existing);
                    AssetDatabase.SaveAssets();
                }
                if (logIfAlreadyPresent)
                    Debug.Log("[AirCroftVolumetricFogSetup] AirCroftVolumetricFogFeature is already active on PC_Renderer.asset.");
                return;
            }

            AirCroftVolumetricFogFeature feature = ScriptableObject.CreateInstance<AirCroftVolumetricFogFeature>();
            feature.name = "AirCroftVolumetricFogFeature";
            feature.FogSettings.VolumetricFogShader = fogShader;

            AssetDatabase.AddObjectToAsset(feature, rendererData);

            SerializedObject so = new SerializedObject(rendererData);
            SerializedProperty featuresProp = so.FindProperty("m_RendererFeatures");
            int idx = featuresProp.arraySize;
            featuresProp.InsertArrayElementAtIndex(idx);
            featuresProp.GetArrayElementAtIndex(idx).objectReferenceValue = feature;
            so.ApplyModifiedPropertiesWithoutUndo();

            rendererData.SetDirty();
            EditorUtility.SetDirty(feature);
            EditorUtility.SetDirty(rendererData);

            BuildVfxShaderEnsurer.EnsureBuildVfxAssets(logSummary: false);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[AirCroftVolumetricFogSetup] Attached AirCroftVolumetricFogFeature (Half-Res Render Graph) to Assets/Settings/PC_Renderer.asset.");
        }
    }
}

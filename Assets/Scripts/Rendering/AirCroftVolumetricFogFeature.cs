using System;
using AirCroft.Aircraft;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace AirCroft.Rendering
{
    /// <summary>
    /// Unity 6.3 URP 17.3 Render Graph Renderer Feature for subtle Volumetric Height Fog
    /// & cascaded-shadow canyon light shafts.
    ///
    /// Optimization guardrails:
    /// - Half-resolution (0.5x x 0.5x = 25% pixels) IGN-jittered raymarch (8-12 steps).
    /// - Depth-aware 4-tap bilateral upscale composited in-place via hardware Blend One SrcAlpha
    ///   (ZERO full-screen color copy pass!).
    /// - Automatically skipped on LOW quality (0 ms) and skipped on non-Game/Scene cameras.
    /// </summary>
    public sealed class AirCroftVolumetricFogFeature : ScriptableRendererFeature
    {
        [Serializable]
        public sealed class Settings
        {
            [Header("Shader")]
            public Shader VolumetricFogShader;

            [Header("Overall Subtlety & Height Envelope")]
            [Range(0f, 1.5f)] public float Intensity = 0.72f;
            [Range(0.0003f, 0.008f)] public float Density = 0.0024f;
            public float BaseHeight = 0f;
            [Range(0.002f, 0.04f)] public float HeightFalloff = 0.011f;

            [Header("Distance & Sun/Moon Light Shafts")]
            [Range(120f, 900f)] public float MaxDistance = 520f;
            [Range(80f, 600f)] public float SkyMaxDistance = 320f;
            [Range(0.0f, 0.85f)] public float ScatterAnisotropy = 0.62f;
            [Range(0.0f, 2.5f)] public float ShaftStrength = 1.35f;

            [Header("Volumetric Atmospheric Texture & Quality")]
            [Range(0.0f, 1.0f)] public float NoiseStrength = 0.38f;
            [Range(0.001f, 0.02f)] public float NoiseScale = 0.0055f;
            [Range(0.0f, 0.5f)] public float DriftSpeed = 0.14f;
            [Range(6, 16)] public int StepCountHigh = 12;
            [Range(6, 12)] public int StepCountMedium = 8;
        }

        /// <summary>Live client-side toggle (used by PbrShowcase [G] A/B comparison).</summary>
        public static bool RuntimeEnabled { get; set; } = true;

        public Settings FogSettings = new Settings();

        private Material _material;
        private VolumetricFogPass _pass;

        public override void Create()
        {
            Shader sh = FogSettings.VolumetricFogShader != null
                ? FogSettings.VolumetricFogShader
                : Shader.Find("AirCroft/VolumetricFog");

            if (sh != null)
            {
                if (_material == null || _material.shader != sh)
                {
                    CoreUtils.Destroy(_material);
                    _material = CoreUtils.CreateEngineMaterial(sh);
                }
            }

            if (_pass == null)
                _pass = new VolumetricFogPass();
            _pass.renderPassEvent = RenderPassEvent.BeforeRenderingPostProcessing;
        }

        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            if (!RuntimeEnabled)
                return;

            CameraType camType = renderingData.cameraData.cameraType;
            if (camType != CameraType.Game && camType != CameraType.SceneView)
                return;

            // Quality guardrail: skip volumetric fog cleanly on LOW quality (0 ms GPU)
            if (Application.isPlaying && AirCroftGraphicsQuality.CurrentTier == GraphicsQualityTier.Low)
                return;

            if (FogSettings.Intensity <= 0.001f || FogSettings.Density <= 0.00001f)
                return;

            if (_material == null)
            {
                Shader sh = FogSettings.VolumetricFogShader != null
                    ? FogSettings.VolumetricFogShader
                    : Shader.Find("AirCroft/VolumetricFog");
                if (sh == null)
                    return;
                _material = CoreUtils.CreateEngineMaterial(sh);
            }

            int steps = (Application.isPlaying && AirCroftGraphicsQuality.CurrentTier == GraphicsQualityTier.Medium)
                ? FogSettings.StepCountMedium
                : FogSettings.StepCountHigh;

            _pass.Setup(_material, FogSettings, steps);
            renderer.EnqueuePass(_pass);
        }

        protected override void Dispose(bool disposing)
        {
            CoreUtils.Destroy(_material);
            _material = null;
        }

        private sealed class VolumetricFogPass : ScriptableRenderPass
        {
            private static readonly int PropFogParams0   = Shader.PropertyToID("_FogParams0");
            private static readonly int PropFogParams1   = Shader.PropertyToID("_FogParams1");
            private static readonly int PropFogParams2   = Shader.PropertyToID("_FogParams2");
            private static readonly int PropFogTex       = Shader.PropertyToID("_AirCroftVolumetricFogTex");
            private static readonly int PropFogTexelSize = Shader.PropertyToID("_AirCroftFogTexelSize");

            private static readonly MaterialPropertyBlock s_SharedMpb = new MaterialPropertyBlock();

            private static readonly ProfilingSampler RaymarchSampler  = new ProfilingSampler("AirCroft_VolumetricFog_Raymarch");
            private static readonly ProfilingSampler CompositeSampler = new ProfilingSampler("AirCroft_VolumetricFog_Composite");

            private Material _material;
            private Vector4 _params0;
            private Vector4 _params1;
            private Vector4 _params2;

            private sealed class RaymarchPassData
            {
                public Material Material;
                public Vector4 Params0;
                public Vector4 Params1;
                public Vector4 Params2;
            }

            private sealed class CompositePassData
            {
                public Material Material;
                public TextureHandle HalfFogTex;
                public Vector4 Params0;
                public Vector4 HalfTexelSize;
            }

            public VolumetricFogPass()
            {
                ConfigureInput(ScriptableRenderPassInput.Depth);
            }

            public void Setup(Material mat, Settings s, int stepCount)
            {
                _material = mat;
                _params0 = new Vector4(s.Intensity, s.Density, s.BaseHeight, s.HeightFalloff);
                _params1 = new Vector4(s.MaxDistance, s.SkyMaxDistance, s.ScatterAnisotropy, s.ShaftStrength);
                _params2 = new Vector4(s.NoiseStrength, s.NoiseScale, s.DriftSpeed, stepCount);
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                if (_material == null)
                    return;

                UniversalResourceData resourcesData = frameData.Get<UniversalResourceData>();
                if (!resourcesData.activeColorTexture.IsValid() || !resourcesData.cameraDepthTexture.IsValid())
                    return;

                // Derive half-res descriptor from activeColorTexture per URP Render Graph best practices
                TextureDesc halfDesc = renderGraph.GetTextureDesc(resourcesData.activeColorTexture);
                halfDesc.name            = "AirCroft_VolumetricFog_HalfRes";
                halfDesc.width           = Mathf.Max(1, halfDesc.width / 2);
                halfDesc.height          = Mathf.Max(1, halfDesc.height / 2);
                halfDesc.depthBufferBits = DepthBits.None;
                halfDesc.msaaSamples     = MSAASamples.None;
                halfDesc.format          = GraphicsFormat.R16G16B16A16_SFloat;
                halfDesc.filterMode      = FilterMode.Bilinear;
                halfDesc.clearBuffer     = false;

                TextureHandle halfFogTex = renderGraph.CreateTexture(halfDesc);

                // PASS 1: Half-Res Volumetric Raymarch (reads Depth + MainShadows if valid -> writes halfFogTex)
                using (var builder = renderGraph.AddRasterRenderPass<RaymarchPassData>("AirCroft Volumetric Fog Raymarch", out var passData, RaymarchSampler))
                {
                    passData.Material = _material;
                    passData.Params0  = _params0;
                    passData.Params1  = _params1;
                    passData.Params2  = _params2;

                    builder.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    if (resourcesData.mainShadowsTexture.IsValid())
                        builder.UseTexture(resourcesData.mainShadowsTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(halfFogTex, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (RaymarchPassData data, RasterGraphContext ctx) =>
                    {
                        s_SharedMpb.Clear();
                        s_SharedMpb.SetVector(PropFogParams0, data.Params0);
                        s_SharedMpb.SetVector(PropFogParams1, data.Params1);
                        s_SharedMpb.SetVector(PropFogParams2, data.Params2);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 0, MeshTopology.Triangles, 3, 1, s_SharedMpb);
                    });
                }

                // PASS 2: Depth-Aware Bilateral Composite directly onto activeColorTexture via hardware Blend One SrcAlpha (ZERO color copy!)
                using (var builder = renderGraph.AddRasterRenderPass<CompositePassData>("AirCroft Volumetric Fog Composite", out var passData, CompositeSampler))
                {
                    passData.Material      = _material;
                    passData.HalfFogTex    = halfFogTex;
                    passData.Params0       = _params0;
                    passData.HalfTexelSize = new Vector4(1f / halfDesc.width, 1f / halfDesc.height, halfDesc.width, halfDesc.height);

                    builder.UseTexture(halfFogTex, AccessFlags.Read);
                    builder.UseTexture(resourcesData.cameraDepthTexture, AccessFlags.Read);
                    builder.SetRenderAttachment(resourcesData.activeColorTexture, 0, AccessFlags.Write);

                    builder.SetRenderFunc(static (CompositePassData data, RasterGraphContext ctx) =>
                    {
                        s_SharedMpb.Clear();
                        s_SharedMpb.SetTexture(PropFogTex, data.HalfFogTex);
                        s_SharedMpb.SetVector(PropFogTexelSize, data.HalfTexelSize);
                        s_SharedMpb.SetVector(PropFogParams0, data.Params0);
                        ctx.cmd.DrawProcedural(Matrix4x4.identity, data.Material, 1, MeshTopology.Triangles, 3, 1, s_SharedMpb);
                    });
                }
            }
        }
    }
}

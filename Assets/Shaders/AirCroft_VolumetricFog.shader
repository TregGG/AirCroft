Shader "AirCroft/VolumetricFog"
{
    Properties
    {
        _FogParams0 ("Intensity, Density, BaseHeight, HeightFalloff", Vector) = (0.72, 0.0024, 0.0, 0.011)
        _FogParams1 ("MaxDist, SkyMaxDist, Anisotropy, ShaftStrength", Vector) = (520.0, 340.0, 0.62, 1.35)
        _FogParams2 ("NoiseStrength, NoiseScale, DriftSpeed, StepCount", Vector) = (0.38, 0.0055, 0.14, 12.0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
        }

        ZWrite Off
        ZTest Always
        Cull Off

        // =========================================================================
        // PASS 0: Half-Res Volumetric Height Fog & Cascaded Shadow Shaft Raymarch
        // Output: rgb = premultiplied in-scattered fog, a = transmittance (1 = clear)
        // =========================================================================
        Pass
        {
            Name "VolumetricFogRaymarch"

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragRaymarch
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float4 _FogParams0; // x=Intensity, y=Density, z=BaseHeight, w=HeightFalloff
            float4 _FogParams1; // x=MaxDist, y=SkyMaxDist, z=Anisotropy, w=ShaftStrength
            float4 _FogParams2; // x=NoiseStrength, y=NoiseScale, z=DriftSpeed, w=StepCount

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.yzx + 33.33);
                return frac((p.x + p.y) * p.z);
            }

            float ValueNoise3D(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);

                float n000 = Hash31(i + float3(0, 0, 0));
                float n100 = Hash31(i + float3(1, 0, 0));
                float n010 = Hash31(i + float3(0, 1, 0));
                float n110 = Hash31(i + float3(1, 1, 0));
                float n001 = Hash31(i + float3(0, 0, 1));
                float n101 = Hash31(i + float3(1, 0, 1));
                float n011 = Hash31(i + float3(0, 1, 1));
                float n111 = Hash31(i + float3(1, 1, 1));

                float nx00 = lerp(n000, n100, f.x);
                float nx10 = lerp(n010, n110, f.x);
                float nx01 = lerp(n001, n101, f.x);
                float nx11 = lerp(n011, n111, f.x);
                float nxy0 = lerp(nx00, nx10, f.y);
                float nxy1 = lerp(nx01, nx11, f.y);
                return lerp(nxy0, nxy1, f.z);
            }

            float InterleavedGradientNoise(float2 pixelCoord)
            {
                float3 magic = float3(0.06711056, 0.00583715, 52.9829189);
                return frac(magic.z * frac(dot(pixelCoord, magic.xy)));
            }

            float HenyeyGreenstein(float cosTheta, float g)
            {
                float g2 = g * g;
                return (1.0 - g2) / (4.0 * 3.14159265 * pow(max(0.001, 1.0 + g2 - 2.0 * g * cosTheta), 1.5));
            }

            half4 FragRaymarch(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                float2 uv = IN.texcoord;

                float rawDepth = SampleSceneDepth(uv);
                #if UNITY_REVERSED_Z
                    bool isSky = rawDepth <= 0.00001;
                #else
                    bool isSky = rawDepth >= 0.99999;
                #endif

                float3 camPos = _WorldSpaceCameraPos;

                // Reconstruct world-space ray cleanly from depth (or far clip plane for sky)
                #if UNITY_REVERSED_Z
                    float sampleDepth = isSky ? 0.0001 : rawDepth;
                #else
                    float sampleDepth = isSky ? 0.9999 : rawDepth;
                #endif

                float3 worldPos = ComputeWorldSpacePosition(uv, sampleDepth, UNITY_MATRIX_I_VP);
                float3 toPixel = worldPos - camPos;
                float sceneDist = length(toPixel);
                float3 rayDir = toPixel / max(0.0001, sceneDist);

                // Clamp march distance (keep foreground jets razor-clear via soft near start + sky band cap)
                float maxDist = isSky ? _FogParams1.y : min(sceneDist, _FogParams1.x);
                float startDist = 14.0;
                if (maxDist <= startDist + 1.0)
                    return half4(0.0, 0.0, 0.0, 1.0);

                int steps = clamp((int)_FogParams2.w, 6, 16);
                float marchLen = maxDist - startDist;
                float stepLen = marchLen / (float)steps;

                // Interleaved Gradient Noise jitter removes all step-slicing / banding cleanly
                float jitter = InterleavedGradientNoise(IN.positionCS.xy);

                float baseDensity   = _FogParams0.y;
                float baseHeight    = _FogParams0.z;
                float heightFalloff = max(0.0005, _FogParams0.w);
                float anisotropy    = clamp(_FogParams1.z, 0.0, 0.88);
                float shaftStrength = _FogParams1.w;
                float noiseStrength = _FogParams2.x;
                float noiseScale    = _FogParams2.y;
                float3 windDrift    = float3(_Time.y * _FogParams2.z, 0.0, _Time.y * (_FogParams2.z * 0.55));

                float3 lightDir = normalize(_MainLightPosition.xyz);
                half3 lightCol  = _MainLightColor.rgb;
                float cosTheta  = dot(rayDir, lightDir);
                float phase     = lerp(0.28, HenyeyGreenstein(cosTheta, anisotropy) * 3.2, 0.78);

                // Automatic Day / Sunset / Night ambient fog color matching scene RenderSettings.fogColor
                half3 ambientFogCol = unity_FogColor.rgb * 0.82 + SampleSH(float3(0.0, 1.0, 0.0)) * 0.22;
                half3 sunScatterCol = lightCol * (phase * shaftStrength);

                half3 inScatter = half3(0.0, 0.0, 0.0);
                float transmittance = 1.0;

                [loop]
                for (int i = 0; i < steps; i++)
                {
                    float dist = startDist + ((float)i + jitter) * stepLen;
                    float3 p = camPos + rayDir * dist;

                    // Exponential altitude falloff: rich canyon mist low down, crystal-clear high altitude!
                    float hAbove = max(0.0, p.y - baseHeight);
                    float heightFactor = exp(-hAbove * heightFalloff);

                    // Subtle drifting 3D atmospheric wisps so the fog feels genuinely volumetric
                    float n = ValueNoise3D(p * noiseScale + windDrift);
                    float densityMod = lerp(1.0, 0.45 + 1.10 * n, noiseStrength);

                    // Gentle near ramp so aircraft wings & close-up camera views stay ultra crisp
                    float nearRamp = smoothstep(startDist, startDist + 48.0, dist);
                    float localDensity = baseDensity * heightFactor * densityMod * nearRamp;

                    if (localDensity > 0.00001)
                    {
                        // Real cascaded shadow map lookup -> genuine crepuscular sun shafts between skyscrapers!
                        float4 shadowCoord = TransformWorldToShadowCoord(p);
                        half shadowAtten = MainLightRealtimeShadow(shadowCoord);

                        half3 stepLight = ambientFogCol + sunScatterCol * shadowAtten;
                        float stepExt = localDensity * stepLen;
                        float stepTrans = exp(-stepExt);

                        inScatter += transmittance * stepLight * (1.0 - stepTrans);
                        transmittance *= stepTrans;

                        if (transmittance < 0.12)
                            break;
                    }
                }

                // Soft cap on maximum opacity so Volumetric Fog stays tasteful ("a little bit of volumetric fog")
                // and never obscures dogfight targets or skyscraper silhouettes.
                float maxFogAlpha = isSky ? 0.34 : 0.46;
                float rawAlpha = 1.0 - transmittance;
                if (rawAlpha > maxFogAlpha && rawAlpha > 0.0001)
                {
                    float scale = maxFogAlpha / rawAlpha;
                    inScatter *= scale;
                    transmittance = 1.0 - maxFogAlpha;
                }

                return half4(inScatter, transmittance);
            }
            ENDHLSL
        }

        // =========================================================================
        // PASS 1: Depth-Aware Bilateral Upscale & In-Place Composite onto ActiveColor
        // Hardware Blend One SrcAlpha -> finalColor = inScatter + sceneColor * transmittance
        // =========================================================================
        Pass
        {
            Name "VolumetricFogComposite"
            Blend One SrcAlpha

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment FragComposite

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE2D_X(_AirCroftVolumetricFogTex);
            SAMPLER(sampler_AirCroftVolumetricFogTex);
            float4 _AirCroftFogTexelSize;
            float4 _FogParams0; // x = Intensity

            half4 FragComposite(Varyings IN) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);
                float2 uv = IN.texcoord;

                float centerDepth = Linear01Depth(SampleSceneDepth(uv), _ZBufferParams);
                float2 texel = _AirCroftFogTexelSize.xy;

                // 4-tap depth-aware bilateral upscale eliminates half-res haloing around jet wings & roofs
                float2 offsets[4] =
                {
                    float2(-0.5, -0.5) * texel,
                    float2( 0.5, -0.5) * texel,
                    float2(-0.5,  0.5) * texel,
                    float2( 0.5,  0.5) * texel
                };

                half4 accum = half4(0.0, 0.0, 0.0, 0.0);
                float weightSum = 0.0;

                [unroll]
                for (int i = 0; i < 4; i++)
                {
                    float2 sampleUV = uv + offsets[i];
                    float sampleDepth = Linear01Depth(SampleSceneDepth(sampleUV), _ZBufferParams);
                    float depthDiff = abs(centerDepth - sampleDepth);
                    float w = 1.0 / (0.00025 + depthDiff * 65.0);
                    accum += SAMPLE_TEXTURE2D_X(_AirCroftVolumetricFogTex, sampler_AirCroftVolumetricFogTex, sampleUV) * w;
                    weightSum += w;
                }

                half4 fog = accum / max(0.0001, weightSum);
                half intensity = saturate(_FogParams0.x);

                half3 finalScatter = fog.rgb * intensity;
                half finalTrans = lerp(1.0h, fog.a, intensity);
                return half4(finalScatter, finalTrans);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

Shader "AirCroft/StylizedPBR"
{
    Properties
    {
        [MainColor] _BaseColor ("Base Color", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Albedo Variation Map", 2D) = "white" {}
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Strength", Range(0.0, 2.5)) = 1.0
        _MaskMap ("PBR Mask (R=Met, G=AO, B=Wear, A=Smooth)", 2D) = "white" {}

        _Metallic ("Metallic Multiplier", Range(0.0, 1.0)) = 0.65
        _Smoothness ("Smoothness Multiplier", Range(0.0, 1.0)) = 0.68
        _OcclusionStrength ("AO Strength", Range(0.0, 1.0)) = 0.75
        _AlbedoVariation ("Albedo Texture Strength", Range(0.0, 1.0)) = 0.85

        [HDR] _EmissionColor ("Emission Color", Color) = (0, 0, 0, 1)
        _EdgeWearColor ("Edge / Panel Sheen Color", Color) = (0.75, 0.85, 1.0, 1)
        _EdgeWearStrength ("Fresnel Rim Sheen", Range(0.0, 1.0)) = 0.18

        [Enum(ObjectSpace, 0, WorldSpace, 1)] _CoordSpace ("Projection Space", Float) = 0
        _TriplanarScale ("Triplanar Tiling (cycles / meter)", Float) = 0.45
        _TriplanarSharpness ("Triplanar Blend Sharpness", Range(1.0, 12.0)) = 5.0
        _AeroSeamStrength ("Aircraft Symmetric Seams (Object Space)", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
        }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ _FORWARD_PLUS
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);   SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MaskMap);   SAMPLER(sampler_MaskMap);

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _EmissionColor;
                half4 _EdgeWearColor;
                float4 _BaseMap_ST;
                half _BumpScale;
                half _Metallic;
                half _Smoothness;
                half _OcclusionStrength;
                half _AlbedoVariation;
                half _EdgeWearStrength;
                float _CoordSpace;
                float _TriplanarScale;
                float _TriplanarSharpness;
                half _AeroSeamStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
                float3 normalOS   : TEXCOORD3;
                half   fogFactor  : TEXCOORD4;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS   = normInputs.normalWS;
                OUT.positionOS = IN.positionOS.xyz;
                OUT.normalOS   = IN.normalOS;
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half3 SampleTriplanarNormal(float3 pos, float3 nrm, float3 weights, float scale, half bumpScale)
            {
                float2 uvX = pos.zy * scale;
                float2 uvY = pos.xz * scale;
                float2 uvZ = pos.xy * scale;

                half3 tX = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvX), bumpScale);
                half3 tY = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvY), bumpScale);
                half3 tZ = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, uvZ), bumpScale);

                // Whiteout-style swizzle into projection space
                half3 nX = half3(tX.xy + nrm.zy, abs(tX.z) * nrm.x);
                half3 nY = half3(tY.xy + nrm.xz, abs(tY.z) * nrm.y);
                half3 nZ = half3(tZ.xy + nrm.xy, abs(tZ.z) * nrm.z);

                return normalize(nX.zyx * weights.x + nY.xzy * weights.y + nZ.xyz * weights.z);
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                bool useWorld = _CoordSpace > 0.5;
                float3 projPos = useWorld ? IN.positionWS : IN.positionOS;
                float3 projNrm = normalize(useWorld ? IN.normalWS : IN.normalOS);

                float3 weights = pow(abs(projNrm), _TriplanarSharpness);
                weights /= max(weights.x + weights.y + weights.z, 1e-4);

                float scale = max(0.01, _TriplanarScale);
                float2 uvX = projPos.zy * scale;
                float2 uvY = projPos.xz * scale;
                float2 uvZ = projPos.xy * scale;

                // Triplanar Albedo variation
                half3 albX = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvX).rgb;
                half3 albY = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvY).rgb;
                half3 albZ = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uvZ).rgb;
                half3 texAlbedo = albX * weights.x + albY * weights.y + albZ * weights.z;
                half3 finalAlbedo = _BaseColor.rgb * lerp(half3(1.0, 1.0, 1.0), texAlbedo, _AlbedoVariation);

                // Triplanar PBR Mask (R=Metallic, G=AO, B=PanelEdge/Wear, A=Smoothness)
                half4 mX = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uvX);
                half4 mY = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uvY);
                half4 mZ = SAMPLE_TEXTURE2D(_MaskMap, sampler_MaskMap, uvZ);
                half4 mask = mX * weights.x + mY * weights.y + mZ * weights.z;

                // Triplanar Normal mapped cleanly into World Space
                half3 blendedProjNormal = SampleTriplanarNormal(projPos, projNrm, weights, scale, _BumpScale);
                float3 normalWS = useWorld
                    ? blendedProjNormal
                    : normalize(TransformObjectToWorldNormal(blendedProjNormal));

                // Optional aircraft-symmetric aerospace panel seams (mirrored |X| along fuselage & swept wing chord)
                half aeroSeam = 0.0h;
                if (!useWorld && _AeroSeamStrength > 0.01h)
                {
                    float ax = abs(IN.positionOS.x);
                    float az = IN.positionOS.z;
                    float spineLine = 1.0 - smoothstep(0.008, 0.022, abs(ax - 0.68));
                    float rootLine  = 1.0 - smoothstep(0.008, 0.024, abs(ax - 1.42));
                    // Swept wing chord seam following delta sweep angle
                    float sweptCoord = frac((az + ax * 0.62) * 0.36 + 0.5);
                    float sweptLine = 1.0 - smoothstep(0.004, 0.012, min(sweptCoord, 1.0 - sweptCoord));
                    // Restraint: keep nose & wingtip clean, emphasize dorsal/wing surfaces
                    float dorsalMask = smoothstep(0.25, 0.75, abs(IN.normalOS.y));
                    aeroSeam = saturate(max(max(spineLine, rootLine), sweptLine * dorsalMask * 0.65)) * _AeroSeamStrength;
                }

                // Subtle panel edge highlight from Mask.B + grazing Fresnel rim so dark stealth hulls read sharply
                float3 viewDirWS = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                half ndotv = saturate(dot(normalWS, viewDirWS));
                half fresnel = pow(1.0 - ndotv, 3.0);
                half panelHighlight = saturate((mask.b - 0.5) * 2.0) * 0.14;
                finalAlbedo = saturate(finalAlbedo + _EdgeWearColor.rgb * panelHighlight) * (1.0h - aeroSeam * 0.42h);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo      = finalAlbedo;
                surfaceData.metallic    = saturate(_Metallic * mask.r * (1.0h - aeroSeam * 0.35h));
                surfaceData.smoothness  = saturate(_Smoothness * mask.a * (1.0h - aeroSeam * 0.45h));
                surfaceData.occlusion   = lerp(1.0h, mask.g, _OcclusionStrength) * (1.0h - aeroSeam * 0.55h);
                surfaceData.emission    = _EmissionColor.rgb + _EdgeWearColor.rgb * (fresnel * _EdgeWearStrength * (0.35 + 0.65 * surfaceData.smoothness));
                surfaceData.alpha       = 1.0h;

                InputData inputData = (InputData)0;
                inputData.positionWS              = IN.positionWS;
                inputData.normalWS                = normalWS;
                inputData.viewDirectionWS         = viewDirWS;
                inputData.shadowCoord             = TransformWorldToShadowCoord(IN.positionWS);
                inputData.fogCoord                = InitializeInputDataFog(float4(IN.positionWS, 1.0), IN.fogFactor);
                inputData.bakedGI                 = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(IN.positionCS);
                inputData.shadowMask              = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowPassVertex
            #pragma fragment ShadowPassFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings ShadowPassVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDir = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDir = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDir));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 ShadowPassFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 position : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.position.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_TARGET
            {
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVert
            #pragma fragment DepthNormalsFrag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS   : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthNormalsVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.normalWS = NormalizeNormalPerVertex(TransformObjectToWorldNormal(IN.normalOS));
                return OUT;
            }

            half4 DepthNormalsFrag(Varyings IN) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float3 normalWS = normalize(IN.normalWS);
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                    return half4(packedNormalWS, 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

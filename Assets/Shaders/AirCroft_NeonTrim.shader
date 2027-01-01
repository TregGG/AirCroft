Shader "AirCroft/NeonTrim"
{
    Properties
    {
        [HDR] _BaseColor ("Neon Outer Color", Color) = (1.0, 0.16, 0.42, 1)
        _CoreColor ("Incandescent Core Tint", Color) = (1.0, 0.96, 0.98, 1)
        _HousingColor ("Fixture Housing Metal", Color) = (0.05, 0.055, 0.075, 1)
        _EmissionIntensity ("HDR Emission Intensity", Range(0.2, 14.0)) = 5.2
        _CoreWhiteMix ("Hot Core Incandescence", Range(0.0, 1.0)) = 0.56
        _CoreSharpness ("Core Fresnel Tightness", Range(0.5, 4.0)) = 1.45
        _SegmentLength ("LED Diffuser Segment Length (m)", Range(0.4, 12.0)) = 2.6
        _SegmentStrength ("Fixture Seam Depth", Range(0.0, 1.0)) = 0.35
        _PulseSpeed ("Power Grid Hum Speed", Range(0.0, 6.0)) = 1.4
        _PulseAmp ("Power Grid Hum Depth", Range(0.0, 0.35)) = 0.06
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
            Name "NeonTrimForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _CoreColor;
                half4 _HousingColor;
                half _EmissionIntensity;
                half _CoreWhiteMix;
                half _CoreSharpness;
                half _SegmentLength;
                half _SegmentStrength;
                half _PulseSpeed;
                half _PulseAmp;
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
                half   fogFactor  : TEXCOORD2;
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
                OUT.fogFactor  = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(IN);

                float3 N = normalize(IN.normalWS);
                float3 V = GetWorldSpaceNormalizeViewDir(IN.positionWS);
                float ndotv = saturate(abs(dot(N, V)));

                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float detailFade = 1.0 - smoothstep(140.0, 520.0, camDist);

                // World-space LED diffuser joint & subtle housing ribbing along the fixture
                float segLen = max(0.35, _SegmentLength);
                float axisCoord = IN.positionWS.x + IN.positionWS.y * 1.15 + IN.positionWS.z;
                float segFrac = frac(axisCoord / segLen);
                float segEdge = min(segFrac, 1.0 - segFrac);
                float jointSeam = (1.0 - smoothstep(0.0, 0.045, segEdge)) * _SegmentStrength * detailFade;

                // Subtle fine diffuser lens ribbing (gives tactile luminous tube texture close-up)
                float microRib = (0.94 + 0.06 * sin(axisCoord * 14.0)) * detailFade + (1.0 - detailFade);

                // Calm power-grid living hum (smooth spatial wave, zero jarring flicker)
                float humPhase = _Time.y * _PulseSpeed + dot(floor(IN.positionWS * 0.05), float3(1.7, 2.3, 1.1));
                float hum = 1.0 + sin(humPhase) * _PulseAmp;

                // Physical neon tube profile:
                // Facing center = hot incandescent core (rolls off gracefully through ACES + blooms richly)
                // Grazing edges = deep saturated neon hue
                half coreMask = pow(ndotv, _CoreSharpness);
                half3 outerHue = _BaseColor.rgb;
                half3 coreHue = lerp(outerHue, _CoreColor.rgb * max(max(outerHue.r, outerHue.g), max(outerHue.b, 0.25h)), _CoreWhiteMix);
                half3 neonHue = lerp(outerHue, coreHue, coreMask);

                // Boost core energy slightly relative to grazing edges so URP Bloom throws a lush colored aura
                half energyProfile = lerp(0.72h, 1.32h, coreMask) * microRib * hum;
                half3 emissive = neonHue * (_EmissionIntensity * energyProfile);

                // Dark anodized fixture collar at segment seams
                half3 finalCol = lerp(emissive, _HousingColor.rgb, jointSeam * 0.85h);
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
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
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings ShadowVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }
            half4 ShadowFrag(Varyings IN) : SV_TARGET { return 0; }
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
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings DepthVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }
            half4 DepthFrag(Varyings IN) : SV_TARGET { return 0; }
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
                    float3 n = normalize(IN.normalWS);
                    float2 octN = PackNormalOctQuadEncode(n);
                    return half4(PackFloat2To888(saturate(octN * 0.5 + 0.5)), 0.0);
                #else
                    return half4(NormalizeNormalPerPixel(IN.normalWS), 0.0);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Unlit"
}

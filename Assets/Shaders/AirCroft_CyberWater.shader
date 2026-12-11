Shader "AirCroft/CyberWater"
{
    Properties
    {
        _DeepColor ("Deep Harbor Ocean Color", Color) = (0.012, 0.028, 0.062, 1)
        _ShallowTint ("Bay Teal Undertone", Color) = (0.028, 0.088, 0.145, 1)
        [HDR] _ReflectCyan ("Neon Cyan Water Reflection", Color) = (0.14, 0.92, 1.25, 1)
        [HDR] _ReflectMagenta ("Neon Magenta City Reflection", Color) = (1.10, 0.18, 0.62, 1)
        _WaveScale ("Wave Ripple Scale", Range(0.005, 0.15)) = 0.032
        _WaveSpeed ("Wave Drift Speed", Range(0.05, 3.0)) = 0.65
        _WaveStrength ("Normal Ripple Intensity", Range(0.02, 0.5)) = 0.16
        _FresnelPower ("Water Fresnel Sharpness", Range(1.0, 6.0)) = 3.2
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
            Name "CyberWaterForward"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _DeepColor;
                half4 _ShallowTint;
                half4 _ReflectCyan;
                half4 _ReflectMagenta;
                half _WaveScale;
                half _WaveSpeed;
                half _WaveStrength;
                half _FresnelPower;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float fogFactor : TEXCOORD1;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 p = IN.positionWS.xz;
                float t = _Time.y * _WaveSpeed;
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float rippleFade = 1.0 - smoothstep(600.0, 2800.0, camDist);

                // Multi-directional animated ocean swell & fine harbor chop normals
                float w1 = sin(p.x * _WaveScale + p.y * (_WaveScale * 0.65) + t * 1.4);
                float w2 = cos(p.x * (_WaveScale * 0.72) - p.y * (_WaveScale * 1.18) - t * 1.1);
                float w3 = sin((p.x * 1.9 - p.y * 1.3) * _WaveScale + t * 2.1) * 0.5;
                float w4 = cos((p.x * 0.35 + p.y * 0.42) * _WaveScale - t * 0.6) * 0.8;

                float nx = (w1 + w3) * _WaveStrength * (0.35 + 0.65 * rippleFade);
                float nz = (w2 + w4) * _WaveStrength * (0.35 + 0.65 * rippleFade);
                float3 N = normalize(float3(nx, 1.0, nz));

                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction);
                float3 H = normalize(L + V);
                float ndotv = saturate(dot(N, V));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Reflective harbor city shimmer (cyan/magenta skyline bounce across rippling waves)
                float3 R = reflect(-V, N);
                float azMix = 0.5 + 0.5 * sin(atan2(R.z, R.x) * 2.0 + 0.8 + w4 * 0.6);
                half3 cityBounce = lerp(_ReflectMagenta.rgb, _ReflectCyan.rgb, azMix);

                // Subtle glowing harbor reflection bands near central Victoria Bay
                float bayDist = length(p - float2(0.0, 350.0));
                float harborGlowMask = 1.0 - smoothstep(450.0, 2100.0, bayDist);
                float sparkle = pow(saturate(dot(N, H)), 96.0) * 1.35 + pow(saturate(dot(N, H)), 24.0) * 0.25;

                half3 baseWater = lerp(_DeepColor.rgb, _ShallowTint.rgb, harborGlowMask * 0.55 + (0.5 + 0.5 * w4) * 0.15);
                half3 refl = cityBounce * (fresnel * 0.72 + harborGlowMask * 0.14 * (0.6 + 0.4 * w1));
                half3 spec = lerp(mainLight.color, cityBounce, 0.45) * sparkle;

                half3 finalCol = baseWater + refl + spec;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

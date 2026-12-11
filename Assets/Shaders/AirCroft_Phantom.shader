Shader "AirCroft/Phantom"
{
    Properties
    {
        [HDR] _CoreColor ("Dark Spectral Core", Color) = (0.14, 0.02, 0.18, 1)
        [HDR] _CrimsonColor ("Crimson Edge Glow", Color) = (3.4, 0.32, 0.62, 1)
        [HDR] _VioletColor ("Violet Plasma Flow", Color) = (1.85, 0.28, 3.3, 1)
        _FresnelPower ("Rim Fresnel Power", Range(0.5, 8.0)) = 2.2
        _CoreAlpha ("Core Opacity", Range(0.05, 0.9)) = 0.36
        _RimAlpha ("Rim Opacity", Range(0.2, 1.0)) = 0.96
        _WaveFrequency ("Plasma Wave Frequency", Range(0.5, 20.0)) = 3.6
        _WaveSpeed ("Plasma Flow Speed", Range(-10.0, 10.0)) = 3.2
        _PulseSpeed ("Spectral Pulse Speed", Range(0.5, 10.0)) = 2.6
        _DistortAmount ("Phase Shimmer Amount", Range(0.0, 0.2)) = 0.03
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "IgnoreProjector" = "True"
        }

        // Pass 1: Clean Depth Prepass so phantom wings/fuselage silhouette cleanly
        Pass
        {
            Name "PhantomDepthPrepass"
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _CrimsonColor;
                half4 _VioletColor;
                half _FresnelPower;
                half _CoreAlpha;
                half _RimAlpha;
                half _WaveFrequency;
                half _WaveSpeed;
                half _PulseSpeed;
                half _DistortAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            Varyings vertDepth(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;
                float ripple = sin(posOS.z * _WaveFrequency + _Time.y * _WaveSpeed) * _DistortAmount;
                posOS += IN.normalOS * ripple;
                OUT.positionHCS = TransformObjectToHClip(posOS);
                return OUT;
            }

            half4 fragDepth(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // Pass 2: Dual-Tone Crimson & Violet Spectral Phantom Pass
        Pass
        {
            Name "PhantomForward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _CrimsonColor;
                half4 _VioletColor;
                half _FresnelPower;
                half _CoreAlpha;
                half _RimAlpha;
                half _WaveFrequency;
                half _WaveSpeed;
                half _PulseSpeed;
                half _DistortAmount;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS : TEXCOORD1;
                float3 positionOS : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;
                float ripple = sin(posOS.z * _WaveFrequency + _Time.y * _WaveSpeed) * _DistortAmount;
                posOS += IN.normalOS * ripple;

                VertexPositionInputs posInputs = GetVertexPositionInputs(posOS);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);

                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.positionOS = posOS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));

                // Dual-tone Crimson <-> Electric Violet rim energy
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Flowing longitudinal plasma interference waves streaming nose (+Z) -> tail (-Z) along jet body & wings
                float waveA = 0.5 + 0.5 * sin(IN.positionOS.z * _WaveFrequency + t * _WaveSpeed + IN.positionOS.x * 1.4);
                float waveB = 0.5 + 0.5 * sin(IN.positionOS.z * (_WaveFrequency * 2.1) + t * (_WaveSpeed * 1.65) - IN.positionOS.x * 2.2);
                float plasmaVein = smoothstep(0.55, 0.95, waveA * 0.65 + waveB * 0.35);

                // Color shift between crimson and violet flowing nose -> tail
                float colorShift = 0.5 + 0.5 * sin(IN.positionOS.z * 0.8 + t * _PulseSpeed + fresnel * 2.0);
                half3 energyCol = lerp(_CrimsonColor.rgb, _VioletColor.rgb, colorShift);

                // Subtle spectral phase breathing
                float pulse = 0.86 + 0.14 * sin(t * _PulseSpeed * 1.7);

                half3 col = lerp(_CoreColor.rgb, energyCol, saturate(fresnel * 1.15 + plasmaVein * 0.55));
                col += _CrimsonColor.rgb * (plasmaVein * 0.45 * pulse);
                col *= pulse;

                half alpha = saturate(lerp(_CoreAlpha, _RimAlpha, fresnel) + plasmaVein * 0.25);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

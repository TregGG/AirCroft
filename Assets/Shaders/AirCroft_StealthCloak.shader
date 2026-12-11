Shader "AirCroft/StealthCloak"
{
    Properties
    {
        [HDR] _CoreColor ("Glass Core Tint", Color) = (0.28, 0.30, 0.33, 1)
        [HDR] _RimColor ("Optical Edge Shimmer", Color) = (1.65, 1.72, 1.80, 1)
        [HDR] _SweepColor ("Refraction Sweep Highlight", Color) = (2.2, 2.25, 2.35, 1)
        _FresnelPower ("Edge Fresnel Power", Range(0.5, 8.0)) = 3.1
        _CoreAlpha ("Core Transparency", Range(0.0, 0.5)) = 0.08
        _RimAlpha ("Edge Opacity", Range(0.1, 0.95)) = 0.62
        _ScanlineDensity ("Micro-Scanline Density", Range(8.0, 140.0)) = 46.0
        _ScanlineSpeed ("Scanline Drift Speed", Range(-15.0, 15.0)) = 3.2
        _ScanlineStrength ("Scanline Subtlety", Range(0.0, 1.0)) = 0.38
        _SweepSpeed ("Cloak Wave Speed", Range(0.1, 6.0)) = 0.95
        _GlitchFrequency ("Shimmer Frequency", Range(0.0, 10.0)) = 2.4
        _GlitchStrength ("Refraction Ripple", Range(0.0, 0.15)) = 0.022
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

        // Pass 1: Depth prepass keeps transparent silhouette crisp without overlapping interior faces
        Pass
        {
            Name "StealthCloakDepthPrepass"
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _CoreColor;
                half4 _RimColor;
                half4 _SweepColor;
                half _FresnelPower;
                half _CoreAlpha;
                half _RimAlpha;
                half _ScanlineDensity;
                half _ScanlineSpeed;
                half _ScanlineStrength;
                half _SweepSpeed;
                half _GlitchFrequency;
                half _GlitchStrength;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
            };

            float ComputeCloakRipple(float3 posOS, float t)
            {
                float burst = step(0.93, sin(t * _GlitchFrequency * 6.2831 + sin(t * 13.7)));
                float wave = sin(posOS.z * 14.0 + t * 34.0);
                return burst * wave * _GlitchStrength;
            }

            Varyings vertDepth(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;
                posOS.x += ComputeCloakRipple(posOS, _Time.y);
                OUT.positionHCS = TransformObjectToHClip(posOS);
                return OUT;
            }

            half4 fragDepth(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // Pass 2: Neutral Optical Glass Stealth Cloak (transparent silver-white, zero blue tint)
        Pass
        {
            Name "StealthCloakForward"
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
                half4 _RimColor;
                half4 _SweepColor;
                half _FresnelPower;
                half _CoreAlpha;
                half _RimAlpha;
                half _ScanlineDensity;
                half _ScanlineSpeed;
                half _ScanlineStrength;
                half _SweepSpeed;
                half _GlitchFrequency;
                half _GlitchStrength;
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

            float ComputeCloakRipple(float3 posOS, float t)
            {
                float burst = step(0.93, sin(t * _GlitchFrequency * 6.2831 + sin(t * 13.7)));
                float wave = sin(posOS.z * 14.0 + t * 34.0);
                return burst * wave * _GlitchStrength;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;
                posOS.x += ComputeCloakRipple(posOS, _Time.y);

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

                // Clean glass-like optical Fresnel outline
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Subtle fine neutral scanlines flowing nose (+Z) -> tail (-Z) in object space
                float scanWave = 0.5 + 0.5 * sin(IN.positionOS.y * _ScanlineDensity + IN.positionOS.z * (_ScanlineDensity * 0.14) + t * _ScanlineSpeed);
                float scanMask = lerp(1.0 - _ScanlineStrength, 1.0, smoothstep(0.25, 0.85, scanWave));

                // Soft neutral refractive wave sweeping nose (+Z) -> tail (-Z) across the cloak hull
                float sweepPhase = frac(IN.positionOS.z * 0.12 + t * _SweepSpeed);
                float sweepBand = smoothstep(0.0, 0.06, sweepPhase) * (1.0 - smoothstep(0.06, 0.22, sweepPhase));

                float shimmer = 0.94 + 0.06 * sin(t * 29.0 + IN.positionOS.x * 5.0);
                float glitchFlash = step(0.95, sin(t * _GlitchFrequency * 6.2831 + sin(t * 13.7)));

                half3 col = lerp(_CoreColor.rgb, _RimColor.rgb, fresnel);
                col += _SweepColor.rgb * (sweepBand * 0.50 + glitchFlash * 0.30);
                col *= scanMask * shimmer;

                half alpha = saturate(lerp(_CoreAlpha, _RimAlpha, fresnel) * scanMask + sweepBand * 0.20 + glitchFlash * 0.12);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

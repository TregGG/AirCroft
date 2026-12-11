Shader "AirCroft/Hologram"
{
    Properties
    {
        [HDR] _BaseColor ("Core Color", Color) = (0.04, 0.42, 0.58, 1)
        [HDR] _RimColor ("Fresnel Rim Color", Color) = (0.37, 2.8, 3.2, 1)
        [HDR] _SweepColor ("Scan Sweep Color", Color) = (0.85, 3.4, 3.8, 1)
        _FresnelPower ("Fresnel Power", Range(0.5, 8.0)) = 2.6
        _BaseAlpha ("Core Alpha", Range(0.0, 0.9)) = 0.24
        _RimAlpha ("Rim Alpha", Range(0.1, 1.0)) = 0.94
        _ScanlineDensity ("Scanline Density", Range(4.0, 120.0)) = 38.0
        _ScanlineSpeed ("Scanline Speed", Range(-15.0, 15.0)) = 4.5
        _ScanlineStrength ("Scanline Contrast", Range(0.0, 1.0)) = 0.55
        _SweepSpeed ("Energy Sweep Speed", Range(0.1, 6.0)) = 1.35
        _GlitchFrequency ("Glitch Frequency", Range(0.0, 10.0)) = 3.2
        _GlitchStrength ("Vertex Glitch Amount", Range(0.0, 0.25)) = 0.045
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

        // Pass 1: Depth prepass prevents messy overlapping interior triangles on transparent aircraft
        Pass
        {
            Name "HologramDepthPrepass"
            ZWrite On
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma vertex vertDepth
            #pragma fragment fragDepth
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
                half4 _RimColor;
                half4 _SweepColor;
                half _FresnelPower;
                half _BaseAlpha;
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

            float ComputeGlitchOffset(float3 posOS, float t)
            {
                float burst = step(0.92, sin(t * _GlitchFrequency * 6.2831 + sin(t * 17.3)));
                float band = sin(posOS.y * 18.0 + t * 42.0);
                return burst * band * _GlitchStrength;
            }

            Varyings vertDepth(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;
                posOS.x += ComputeGlitchOffset(posOS, _Time.y);
                OUT.positionHCS = TransformObjectToHClip(posOS);
                return OUT;
            }

            half4 fragDepth(Varyings IN) : SV_Target
            {
                return 0;
            }
            ENDHLSL
        }

        // Pass 2: Animated Cyberpunk Cyan Hologram Forward Pass
        Pass
        {
            Name "HologramForward"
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
                half4 _BaseColor;
                half4 _RimColor;
                half4 _SweepColor;
                half _FresnelPower;
                half _BaseAlpha;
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

            float ComputeGlitchOffset(float3 posOS, float t)
            {
                float burst = step(0.92, sin(t * _GlitchFrequency * 6.2831 + sin(t * 17.3)));
                float band = sin(posOS.y * 18.0 + t * 42.0);
                return burst * band * _GlitchStrength;
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                float3 posOS = IN.positionOS.xyz;
                posOS.x += ComputeGlitchOffset(posOS, _Time.y);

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

                // Sharp Fresnel hologram rim
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, _FresnelPower);

                // Crisp holographic scanlines flowing nose (+Z) -> tail (-Z) in object space (locked to jet orientation)
                float scanWave = 0.5 + 0.5 * sin(IN.positionOS.y * _ScanlineDensity + IN.positionOS.z * (_ScanlineDensity * 0.18) + t * _ScanlineSpeed);
                float scanMask = lerp(1.0 - _ScanlineStrength, 1.0, smoothstep(0.25, 0.85, scanWave));

                // Sweeping bright data-projection wave running nose (+Z) -> tail (-Z)
                float sweepPhase = frac(IN.positionOS.z * 0.14 + t * _SweepSpeed);
                float sweepBand = smoothstep(0.0, 0.08, sweepPhase) * (1.0 - smoothstep(0.08, 0.24, sweepPhase));

                // Subtle Kiroshi hologram flicker
                float flicker = 0.92 + 0.08 * sin(t * 37.0 + sin(t * 11.3));
                float glitchFlash = step(0.94, sin(t * _GlitchFrequency * 6.2831 + sin(t * 17.3)));

                half3 col = lerp(_BaseColor.rgb, _RimColor.rgb, fresnel);
                col += _SweepColor.rgb * (sweepBand * 0.75 + glitchFlash * 0.45);
                col *= scanMask * flicker;

                half alpha = saturate(lerp(_BaseAlpha, _RimAlpha, fresnel) * scanMask + sweepBand * 0.35 + glitchFlash * 0.18);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

Shader "AirCroft/EmissiveTrail"
{
    Properties
    {
        [HDR] _MainColor ("Trail Color", Color) = (0.35, 0.96, 1.0, 1)
        [HDR] _CoreColor ("Hot Center Core Color", Color) = (1.0, 0.98, 0.95, 1)
        _EmissionIntensity ("HDR Bloom Intensity", Range(0.5, 12.0)) = 3.2
        _CoreTightness ("Core Sharpness", Range(1.0, 12.0)) = 4.2
        _EdgeSoftness ("Edge Feather Power", Range(0.5, 6.0)) = 1.8
        _ScrollSpeed ("Energy Scroll Speed", Range(-20.0, 20.0)) = 7.5
        _PulseFrequency ("Energy Wave Frequency", Range(0.5, 25.0)) = 6.0
        _Turbulence ("Plasma Flow Contrast", Range(0.0, 0.9)) = 0.35
        _HeadFade ("Tip Fade-In Length", Range(0.001, 0.2)) = 0.035
        _TailFadeStart ("Tail Dissolve Start", Range(0.1, 0.95)) = 0.45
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

        Pass
        {
            Name "EmissiveTrailAdditive"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MainColor;
                half4 _CoreColor;
                half _EmissionIntensity;
                half _CoreTightness;
                half _EdgeSoftness;
                half _ScrollSpeed;
                half _PulseFrequency;
                half _Turbulence;
                half _HeadFade;
                half _TailFadeStart;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionHCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = IN.uv;
                OUT.color = IN.color;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float t = _Time.y;
                // TrailRenderer UV: uv.x goes 0 (newest/head) -> 1 (oldest/tail), uv.y goes 0 -> 1 across ribbon width
                float u = saturate(IN.uv.x);
                float vDist = abs(IN.uv.y - 0.5) * 2.0; // 0 at center spine, 1 at outer edges

                // Smooth feathered cross-section + bright hot center plasma core
                float edgeMask = pow(saturate(1.0 - vDist), _EdgeSoftness);
                float coreMask = pow(saturate(1.0 - vDist), _CoreTightness);

                // Use TrailRenderer / LineRenderer vertex alpha (1 at emitter head -> 0 at oldest tail)
                // so fade direction is always guaranteed correct for both TrailRenderer and LineRenderer
                float headMask = smoothstep(0.0, max(0.001, _HeadFade), u);
                float tailMask = saturate(IN.color.a);
                float lengthMask = lerp(1.0, headMask, 0.35) * tailMask;

                // Animated scrolling Cyberpunk plasma waves along the trail ribbon
                float wave1 = 0.5 + 0.5 * sin(u * _PulseFrequency * 6.2831 - t * _ScrollSpeed);
                float wave2 = 0.5 + 0.5 * sin(u * (_PulseFrequency * 2.3) * 6.2831 - t * (_ScrollSpeed * 1.45) + vDist * 4.0);
                float energyFlow = lerp(1.0 - _Turbulence, 1.0, wave1 * 0.65 + wave2 * 0.35);

                // Multiply by vertex color so per-weapon/tracer gradients work seamlessly
                half3 tint = _MainColor.rgb * IN.color.rgb;
                half3 col = lerp(tint, _CoreColor.rgb * max(half3(0.35, 0.35, 0.35), IN.color.rgb), coreMask * 0.75);
                col *= _EmissionIntensity * energyFlow;

                half alpha = saturate(edgeMask * lengthMask * energyFlow * _MainColor.a);
                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

Shader "AirCroft/CityMist"
{
    Properties
    {
        [HDR] _MistColorA ("Neon Magenta Canyon Haze", Color) = (0.58, 0.08, 0.34, 1)
        [HDR] _MistColorB ("Neon Cyan Street Glow", Color) = (0.06, 0.38, 0.52, 1)
        _Opacity ("Haze Opacity", Range(0.02, 0.85)) = 0.32
        _DriftSpeed ("Smog Drift Speed", Range(0.0, 0.15)) = 0.018
        _NoiseScale ("Mist Cloud Scale", Range(0.0005, 0.01)) = 0.0022
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent-10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "CyberCityMist"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MistColorA;
                half4 _MistColorB;
                half _Opacity;
                half _DriftSpeed;
                half _NoiseScale;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float ValueNoise(float2 p)
            {
                float2 i = floor(p);
                float2 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(
                    lerp(Hash21(i), Hash21(i + float2(1.0, 0.0)), f.x),
                    lerp(Hash21(i + float2(0.0, 1.0)), Hash21(i + float2(1.0, 1.0)), f.x),
                    f.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.positionWS.xz * _NoiseScale;
                float t = _Time.y * _DriftSpeed;

                float n1 = ValueNoise(uv + float2(t, t * 0.45));
                float n2 = ValueNoise(uv * 2.1 - float2(t * 0.7, -t * 0.55));
                float cloud = saturate(n1 * 0.65 + n2 * 0.35);

                // Fade softly if camera dives right through the mist plane so cockpit view stays crystal clear!
                float camVertDist = abs(_WorldSpaceCameraPos.y - IN.positionWS.y);
                float nearCamFade = smoothstep(8.0, 38.0, camVertDist);

                // Radial fade toward far horizon
                float radialDist = length(IN.positionWS.xz - float2(0.0, 300.0));
                float radialFade = 1.0 - smoothstep(1100.0, 2200.0, radialDist);

                half3 mistCol = lerp(_MistColorA.rgb, _MistColorB.rgb, n2);
                half alpha = saturate((0.35 + cloud * 0.65) * _Opacity * nearCamFade * radialFade);
                return half4(mistCol, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

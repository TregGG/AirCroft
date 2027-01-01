Shader "AirCroft/HeatHaze"
{
    Properties
    {
        _DistortionStrength ("Heat Shimmer Strength", Range(0.0, 0.04)) = 0.011
        _ScrollSpeed ("Thermal Exhaust Speed", Range(1.0, 30.0)) = 12.0
        _TurbScale ("Turbulence Frequency", Range(2.0, 24.0)) = 9.0
        _FadeDistance ("Max Camera Distance Fade (m)", Range(30.0, 220.0)) = 120.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+20"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "ExhaustHeatHaze"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half _DistortionStrength;
                half _ScrollSpeed;
                half _TurbScale;
                half _FadeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0; // uv.y: 0 = nozzle exit -> 1 = wake tip
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float3 normalWS    : TEXCOORD1;
                float2 uv          : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 34.23);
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
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.normalWS    = normInputs.normalWS;
                OUT.uv          = IN.uv;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float distFade = 1.0 - smoothstep(_FadeDistance * 0.55, _FadeDistance, camDist);
                if (distFade <= 0.002 || _DistortionStrength <= 0.0001)
                    discard;

                float3 N = normalize(IN.normalWS);
                float3 V = normalize(GetWorldSpaceViewDir(IN.positionWS));
                float ndotv = saturate(abs(dot(N, V)));

                float v = saturate(IN.uv.y);
                // Soft wake envelope: zero hard mesh edges on nozzle mouth, sides, or tail
                float edgeMask = pow(ndotv, 1.75) * smoothstep(0.0, 0.14, v) * pow(1.0 - v, 1.25);

                float t = _Time.y * _ScrollSpeed;
                float2 p1 = float2(IN.uv.x * _TurbScale, v * (_TurbScale * 1.4) - t);
                float2 p2 = float2(IN.uv.x * (_TurbScale * 1.8) + 4.3, v * (_TurbScale * 2.3) - t * 1.45);
                float nx = (ValueNoise(p1) - 0.5) * 2.0 + (ValueNoise(p2) - 0.5);
                float ny = (ValueNoise(p1 + float2(13.7, 5.1)) - 0.5) * 2.0 + (ValueNoise(p2 + float2(7.3, 19.2)) - 0.5);

                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float2 offset = float2(nx, ny) * (_DistortionStrength * edgeMask * distFade);
                float2 refractedUV = clamp(screenUV + offset, float2(0.002, 0.002), float2(0.998, 0.998));

                half3 refractedScene = SampleSceneColor(refractedUV);
                half alpha = saturate(edgeMask * distFade * 0.88);
                return half4(refractedScene, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

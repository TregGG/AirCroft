Shader "AirCroft/CityMist"
{
    Properties
    {
        [HDR] _MistColorA ("Neon Magenta Canyon Haze", Color) = (0.58, 0.08, 0.34, 1)
        [HDR] _MistColorB ("Neon Cyan Street Glow", Color) = (0.06, 0.38, 0.52, 1)
        _Opacity ("Haze Opacity", Range(0.02, 0.85)) = 0.32
        _DriftSpeed ("Smog Drift Speed", Range(0.0, 0.15)) = 0.018
        _NoiseScale ("Mist Cloud Scale", Range(0.0005, 0.01)) = 0.0022

        // Phase 16B: Depth-softened mist intersections + directional sun/moon in-scattering
        _SunScatterStrength ("Sun / Moon In-Scattering Glow", Range(0.0, 2.5)) = 0.95
        _DepthSoftness ("Depth Soft-Edge Fade (m)", Range(1.0, 80.0)) = 22.0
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
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _MistColorA;
                half4 _MistColorB;
                half _Opacity;
                half _DriftSpeed;
                half _NoiseScale;
                half _SunScatterStrength;
                half _DepthSoftness;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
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

            // Henyey-Greenstein phase function for forward atmospheric sun/moon glow
            float HenyeyGreenstein(float cosTheta, float g)
            {
                float g2 = g * g;
                float denom = max(0.001, 1.0 + g2 - 2.0 * g * cosTheta);
                return (1.0 - g2) / (4.0 * 3.14159 * pow(denom, 1.5));
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);
                float2 uv = IN.positionWS.xz * _NoiseScale;
                float t = _Time.y * _DriftSpeed;

                float n1 = ValueNoise(uv + float2(t, t * 0.45));
                float n2 = ValueNoise(uv * 2.1 - float2(t * 0.7, -t * 0.55));
                float n3 = ValueNoise(uv * 4.4 + float2(-t * 0.4, t * 0.8));
                float cloud = saturate(n1 * 0.52 + n2 * 0.33 + n3 * 0.15);

                // Depth-softened edge fade so mist never hard-clips skyscrapers, piers, or water
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawSceneDepth = SampleSceneDepth(screenUV);
                float sceneEyeDepth = LinearEyeDepth(rawSceneDepth, _ZBufferParams);
                float surfEyeDepth  = LinearEyeDepth(IN.positionHCS.z, _ZBufferParams);
                float depthDiff     = max(0.0, sceneEyeDepth - surfEyeDepth);
                float depthFade     = saturate(depthDiff / max(1.0, _DepthSoftness));

                // Fade softly if camera dives right through the mist plane so cockpit view stays crystal clear
                float camVertDist = abs(_WorldSpaceCameraPos.y - IN.positionWS.y);
                float nearCamFade = smoothstep(5.0, 28.0, camVertDist);

                // Radial fade toward far horizon (wide enough to cover both Showcase and Victoria Bay)
                float radialDist = length(IN.positionWS.xz - float2(0.0, 300.0));
                float radialFade = 1.0 - smoothstep(1200.0, 2300.0, radialDist);

                // Directional sun/moon forward in-scattering (looking toward light through mist glows warmly)
                float3 viewRay = normalize(IN.positionWS - _WorldSpaceCameraPos);
                Light mainLight = GetMainLight();
                float cosTheta = dot(viewRay, normalize(mainLight.direction));
                float hg = saturate(HenyeyGreenstein(cosTheta, 0.58) * 1.45);
                half3 sunScatter = mainLight.color * (hg * _SunScatterStrength * (0.45 + 0.55 * cloud));

                half3 mistCol = lerp(_MistColorA.rgb, _MistColorB.rgb, n2) + sunScatter;
                half alpha = saturate((0.32 + cloud * 0.68) * _Opacity * nearCamFade * radialFade * depthFade);
                return half4(mistCol, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

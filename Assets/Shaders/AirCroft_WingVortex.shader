Shader "AirCroft/WingVortex"
{
    Properties
    {
        _VaporColor ("Condensation Vapor Color", Color) = (0.90, 0.95, 1.0, 1)
        _Opacity ("Vortex Opacity", Range(0.0, 1.5)) = 0.62
        _SwirlSpeed ("Helical Swirl Speed", Range(0.5, 25.0)) = 7.5
        _NoiseScale ("Vapor Noise Scale", Range(1.0, 20.0)) = 6.0
        _Softness ("Depth Soft-Edge Fade (m)", Range(0.2, 8.0)) = 1.6
        _FadeDistance ("Max Camera Distance Fade (m)", Range(40.0, 350.0)) = 180.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "WingVortexRibbon"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _VaporColor;
                half _Opacity;
                half _SwirlSpeed;
                half _NoiseScale;
                half _Softness;
                half _FadeDistance;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0; // uv.x: 0 = wingtip -> 1 = tail, uv.y: 0..1 across width
                half4  color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float3 positionWS  : TEXCOORD0;
                float2 uv          : TEXCOORD1;
                half4  color       : COLOR;
                half   fogFactor   : TEXCOORD2;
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
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS  = posInputs.positionWS;
                OUT.uv          = IN.uv;
                OUT.color       = IN.color;
                OUT.fogFactor   = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                // Optimization guardrail: smoothly fade wingtip vortices past readable distance
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float distFade = 1.0 - smoothstep(_FadeDistance * 0.55, _FadeDistance, camDist);
                if (distFade <= 0.002)
                    discard;

                float u = saturate(IN.uv.x); // along vortex length
                float v = saturate(IN.uv.y); // across vortex width
                float t = _Time.y;

                // Soft feathered Gaussian ribbon cross-section (dense vortex core, wispy curled edges)
                float across = abs(v - 0.5) * 2.0;
                float coreProfile = pow(saturate(1.0 - across), 1.65);

                // Helical swirling aerodynamic condensation strands scrolling backward off the wingtip
                float2 swirlUV1 = float2(u * _NoiseScale - t * _SwirlSpeed, v * 3.0 + u * 5.2 - t * (_SwirlSpeed * 0.45));
                float2 swirlUV2 = float2(u * (_NoiseScale * 1.9) - t * (_SwirlSpeed * 1.35), v * 5.5 - u * 4.0 + t * (_SwirlSpeed * 0.35));
                float wisp1 = ValueNoise(swirlUV1);
                float wisp2 = ValueNoise(swirlUV2);
                float helixBand = 0.55 + 0.45 * sin((v * 6.28318 + u * 16.0 - t * (_SwirlSpeed * 2.4)));
                float vaporDensity = saturate((wisp1 * 0.60 + wisp2 * 0.40) * (0.68 + 0.32 * helixBand));

                // Erode edges progressively as the condensation trail dissipates downstream
                float headFade = smoothstep(0.0, 0.08, u);
                float tailFade = pow(1.0 - u, 1.35);
                float erosion = smoothstep(0.18 + u * 0.34, 0.78, vaporDensity + coreProfile * 0.42);

                // Depth-softened fade so condensation ribbon never clips harshly into wings or towers
                float2 screenUV = GetNormalizedScreenSpaceUV(IN.positionHCS);
                float rawDepth = SampleSceneDepth(screenUV);
                float sceneEye = LinearEyeDepth(rawDepth, _ZBufferParams);
                float surfEye  = LinearEyeDepth(IN.positionHCS.z, _ZBufferParams);
                float depthFade = saturate(max(0.0, sceneEye - surfEye) / max(0.1, _Softness));

                // Lit aerodynamic mist catching sun/moon + sky ambient so it looks natural in Day, Sunset, and Night!
                Light mainLight = GetMainLight();
                float3 viewRay = normalize(IN.positionWS - _WorldSpaceCameraPos);
                float sunForward = pow(saturate(dot(viewRay, normalize(mainLight.direction)) * 0.5 + 0.5), 3.0);
                half3 ambient = SampleSH(float3(0.0, 1.0, 0.0));
                half3 litMist = _VaporColor.rgb * IN.color.rgb * (ambient * 0.95 + mainLight.color * (0.48 + 0.65 * sunForward) + half3(0.14, 0.16, 0.22));
                litMist = MixFog(litMist, IN.fogFactor);

                half alpha = saturate(coreProfile * erosion * headFade * tailFade * _Opacity * IN.color.a * distFade * depthFade);
                return half4(litMist, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

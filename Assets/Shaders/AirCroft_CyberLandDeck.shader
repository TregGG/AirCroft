Shader "AirCroft/CyberLandDeck"
{
    Properties
    {
        _ConcreteColor ("Urban Island Concrete", Color) = (0.13, 0.145, 0.195, 1)
        _SeawallColor ("Coastal Seawall Stone", Color) = (0.09, 0.10, 0.14, 1)
        _TileColor ("Architectural Plaza Slab", Color) = (0.17, 0.19, 0.25, 1)
        [HDR] _DistrictTint ("Subtle District Accent", Color) = (0.18, 0.85, 1.05, 1)
        _SlabSize ("Plaza Concrete Tile Size (m)", Range(10.0, 80.0)) = 28.0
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
            Name "CyberLandDeckForward"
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
                half4 _ConcreteColor;
                half4 _SeawallColor;
                half4 _TileColor;
                half4 _DistrictTint;
                half _SlabSize;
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
                float fogFactor : TEXCOORD2;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                VertexNormalInputs normInputs = GetVertexNormalInputs(IN.normalOS);
                OUT.positionHCS = posInputs.positionCS;
                OUT.positionWS = posInputs.positionWS;
                OUT.normalWS = normInputs.normalWS;
                OUT.fogFactor = ComputeFogFactor(posInputs.positionCS.z);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float3 posWS = IN.positionWS;
                float3 N = normalize(IN.normalWS);
                Light mainLight = GetMainLight();
                float ndotl = saturate(dot(N, normalize(mainLight.direction)));
                float camDist = length(_WorldSpaceCameraPos - posWS);
                float detailFade = 1.0 - smoothstep(450.0, 1400.0, camDist);

                float isTop = smoothstep(0.5, 0.85, N.y);

                // Clean architectural concrete plaza slabs on top deck (ZERO noisy static dots!)
                float2 uv = posWS.xz / max(8.0, _SlabSize);
                float2 cell = floor(uv);
                float2 local = abs(frac(uv) - 0.5);
                float seam = max(step(0.482, local.x), step(0.482, local.y)) * detailFade;
                float checker = fmod(abs(cell.x + cell.y), 2.0);
                half3 deckCol = lerp(_ConcreteColor.rgb, _TileColor.rgb, checker * 0.25);
                deckCol *= (1.0 - seam * 0.24);

                // Vertical coastal seawall concrete with waterline darkening + subtle glowing waterfront stripe near top!
                float wallTopStripe = (1.0 - isTop) * smoothstep(4.6, 5.4, posWS.y) * (1.0 - smoothstep(5.6, 6.0, posWS.y));
                float waterWet = smoothstep(-2.0, 2.5, posWS.y);
                half3 wallCol = _SeawallColor.rgb * lerp(0.45, 1.0, waterWet);

                half3 baseCol = lerp(wallCol, deckCol, isTop);
                half3 lit = baseCol * (mainLight.color * (ndotl * 0.65 + 0.25) + half3(0.18, 0.16, 0.26));
                half3 emissive = _DistrictTint.rgb * (wallTopStripe * 1.45);

                half3 finalCol = lit + emissive;
                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

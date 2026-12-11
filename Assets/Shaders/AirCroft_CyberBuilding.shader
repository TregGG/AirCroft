Shader "AirCroft/CyberBuilding"
{
    Properties
    {
        _GlassTint ("Curtain-Wall Glass Tint", Color) = (0.09, 0.15, 0.26, 1)
        _MullionColor ("Aluminum Mullion Frame", Color) = (0.16, 0.19, 0.25, 1)
        _ReflectSky ("Sky Reflection Zenith", Color) = (0.16, 0.28, 0.52, 1)
        _ReflectHorizon ("Sky Reflection Neon Horizon", Color) = (0.68, 0.18, 0.46, 1)
        [HDR] _WindowWarm ("Warm Office Interior", Color) = (1.45, 0.92, 0.36, 1)
        [HDR] _WindowCool ("Cool Cyber Office Interior", Color) = (0.38, 1.18, 1.48, 1)
        [HDR] _AccentColor ("District Glass Rim Tint", Color) = (0.28, 0.96, 1.25, 1)
        _FloorHeight ("Story Height (m)", Range(2.5, 10.0)) = 4.6
        _BayWidth ("Window Bay Width (m)", Range(1.5, 8.0)) = 3.2
        _Occupancy ("Lit Suite Density", Range(0.05, 0.85)) = 0.42
        _ReflectStrength ("Glass Reflection Strength", Range(0.1, 2.5)) = 1.35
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
            Name "CyberGlassFacadeForward"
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
                half4 _GlassTint;
                half4 _MullionColor;
                half4 _ReflectSky;
                half4 _ReflectHorizon;
                half4 _WindowWarm;
                half4 _WindowCool;
                half4 _AccentColor;
                half _FloorHeight;
                half _BayWidth;
                half _Occupancy;
                half _ReflectStrength;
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

            float Hash21(float2 p)
            {
                p = frac(p * float2(127.1, 311.7));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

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
                float3 V = normalize(GetWorldSpaceViewDir(posWS));

                Light mainLight = GetMainLight();
                float3 L = normalize(mainLight.direction);
                float ndotl = saturate(dot(N, L));
                float ndotv = saturate(abs(dot(N, V)));
                float fresnel = pow(1.0 - ndotv, 3.2);

                // Smooth horizontal wall coordinate that works cleanly on 90-deg, 45-deg chamfer, and 60-deg hex facades!
                float2 horizN = normalize(N.xz + float2(1e-5, 0.0));
                float2 wallTangent = float2(-horizN.y, horizN.x);
                float wallU = dot(posWS.xz, wallTangent);
                float wallV = posWS.y;

                // Distance fade to prevent far-distance window aliasing/shimmering
                float camDist = length(_WorldSpaceCameraPos - posWS);
                float detailFade = 1.0 - smoothstep(450.0, 1400.0, camDist);

                // Rooftop / angled crown faces get sleek dark glass skylight sheen without office windows
                float isRoof = smoothstep(0.45, 0.70, abs(N.y));

                // Architectural curtain-wall story & window bay grid
                float floorIdx = floor(wallV / max(2.0, _FloorHeight));
                float floorFrac = frac(wallV / max(2.0, _FloorHeight));
                float bayIdx = floor(wallU / max(1.5, _BayWidth));
                float bayFrac = frac(wallU / max(1.5, _BayWidth));

                // Crisp structural floor spandrels (bottom 26% + top 12% of each story) & slim vertical mullions
                float spandrel = step(floorFrac, 0.26) + step(0.90, floorFrac);
                float mullion = step(bayFrac, 0.08) + step(0.92, bayFrac);
                float isGlassPane = saturate(1.0 - max(spandrel, mullion)) * (1.0 - isRoof);

                // Realistic multi-bay office suite clusters (3-6 contiguous bays share suite lighting!)
                float2 towerId = floor(posWS.xz * 0.02);
                float suiteIdx = floor(bayIdx * 0.25);
                float floorActive = Hash21(float2(floorIdx, towerId.x * 13.7 + towerId.y * 29.1));
                float suiteSeed = Hash21(float2(suiteIdx + floorIdx * 7.3, towerId.x * 3.1 + towerId.y * 5.7));
                float baySeed = Hash21(float2(bayIdx, floorIdx) + towerId * 11.3);

                // Mechanical dark floors every 12 stories add authentic skyscraper architectural rhythm
                float isMechFloor = step(0.92, frac(floorIdx / 12.0));
                float aboveLobby = smoothstep(6.0, 18.0, wallV);

                // Combine floor activity + suite cluster + occasional individual late-night desk
                float suiteLit = step(1.0 - _Occupancy * (0.4 + floorActive * 1.15), suiteSeed) * step(0.22, baySeed);
                float loneDesk = step(0.93, baySeed);
                float litMask = saturate(suiteLit + loneDesk) * isGlassPane * (1.0 - isMechFloor) * aboveLobby;

                // Subtle 3D room depth gradient inside each window (bright ceiling fixture -> shaded floor)
                float roomV = saturate((floorFrac - 0.26) / 0.64);
                float interiorGrad = lerp(0.32, 1.0, pow(roomV, 0.72));
                // Subtle horizontal blind/desk silhouette variation inside lit rooms
                float deskShade = lerp(0.75, 1.0, step(0.18, roomV) * (0.8 + 0.2 * sin(bayFrac * 9.42)));

                // Natural warm-vs-cool interior office palette (restrained so 3D neon trims remain the bloom heroes!)
                float toneRnd = frac(suiteSeed * 23.7);
                half3 roomCol = toneRnd < 0.58
                    ? _WindowWarm.rgb
                    : (toneRnd < 0.88 ? _WindowCool.rgb : lerp(_WindowCool.rgb, _AccentColor.rgb, 0.5));
                float lumVar = 0.55 + 0.55 * frac(suiteSeed * 7.9);
                half3 interiorEmission = roomCol * (litMask * interiorGrad * deskShade * lumVar * lerp(0.55, 1.0, detailFade));

                // Procedural Cyberpunk Midnight Sky Reflection on dark glass panes!
                float3 R = reflect(-V, N);
                float horizonRefl = pow(1.0 - saturate(abs(R.y)), 3.2);
                float sideSplit = 0.5 + 0.5 * sin(atan2(R.z, R.x) * 2.0 + 0.6);
                half3 envHorizon = lerp(_ReflectHorizon.rgb, _AccentColor.rgb * 0.55, sideSplit * 0.5);
                half3 envRefl = lerp(_ReflectSky.rgb, envHorizon, horizonRefl);

                // Specular highlight from moonlight + grazing Fresnel glass reflection
                float3 H = normalize(L + V);
                float spec = pow(saturate(dot(N, H)), 48.0) * isGlassPane;

                half3 glassBase = lerp(_MullionColor.rgb, _GlassTint.rgb, isGlassPane);
                half3 ambientBounce = lerp(half3(0.14, 0.12, 0.22), half3(0.16, 0.22, 0.36), saturate(N.y * 0.5 + 0.5));
                half3 litHull = glassBase * (mainLight.color * (ndotl * 0.72 + 0.30) + ambientBounce);
                half3 reflection = envRefl * ((0.26 + fresnel * 0.74) * _ReflectStrength * lerp(0.32, 1.0, isGlassPane));
                half3 specular = mainLight.color * (spec * 0.65);

                // Subtle atmospheric height gradient at street base (keeps lower facades readable, never crushed black)
                float smogBase = lerp(0.74, 1.0, saturate(wallV / 38.0));
                half3 finalCol = (litHull + reflection + specular) * smogBase + interiorEmission;

                finalCol = MixFog(finalCol, IN.fogFactor);
                return half4(finalCol, 1.0);
            }
            ENDHLSL
        }
    }
    FallBack "Universal Render Pipeline/Lit"
}

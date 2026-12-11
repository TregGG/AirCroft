Shader "AirCroft/HoloBillboard"
{
    Properties
    {
        [HDR] _MainColor ("Primary Neon Color", Color) = (0.25, 2.8, 3.4, 1)
        [HDR] _SecondaryColor ("Secondary Accent Color", Color) = (3.2, 0.25, 0.85, 1)
        _Opacity ("Overall Opacity", Range(0.05, 1.0)) = 0.78
        _ScanlineDensity ("Scanline Density", Range(8.0, 120.0)) = 42.0
        _ScrollSpeed ("Scroll Speed", Range(-8.0, 8.0)) = 2.2
        _PatternSeed ("Ad Layout Seed", Range(0.0, 10.0)) = 1.0
        _BeamMode ("Mode (0=Billboard, 1=SkyBeam)", Range(0.0, 1.0)) = 0.0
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
            Name "HoloBillboardAdditive"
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
                half4 _SecondaryColor;
                half _Opacity;
                half _ScanlineDensity;
                half _ScrollSpeed;
                half _PatternSeed;
                half _BeamMode;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
            };

            float Hash21(float2 p)
            {
                p = frac(p * float2(234.34, 435.345));
                p += dot(p, p + 34.23);
                return frac(p.x * p.y);
            }

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs posInputs = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionHCS = posInputs.positionCS;
                OUT.uv = IN.uv;
                OUT.positionWS = posInputs.positionWS;
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                float2 uv = IN.uv;
                float t = _Time.y;
                float camDist = length(_WorldSpaceCameraPos - IN.positionWS);
                float distFade = 1.0 - smoothstep(1400.0, 3200.0, camDist);

                // Mode 1: Vertical atmospheric Cyberpunk Searchlight Sky-Beam
                if (_BeamMode > 0.5)
                {
                    float edge = 1.0 - abs(uv.x - 0.5) * 2.0;
                    float core = pow(saturate(edge), 2.4);
                    float heightFade = smoothstep(0.0, 0.12, uv.y) * pow(1.0 - uv.y, 1.35);
                    float pulse = 0.85 + 0.15 * sin(t * 1.4 + _PatternSeed * 3.1);
                    half3 beamCol = lerp(_MainColor.rgb, _SecondaryColor.rgb, uv.y * 0.45) * pulse;
                    half alpha = saturate(core * heightFade * _Opacity * distFade);
                    return half4(beamCol * alpha, alpha);
                }

                // Mode 0: Procedural Cyberpunk Holographic Rooftop Billboard
                float scan = 0.72 + 0.28 * sin(uv.y * _ScanlineDensity * 6.2831 - t * (_ScrollSpeed * 3.5));
                float flicker = 0.92 + 0.08 * sin(t * 23.0 + _PatternSeed * 7.0);

                // Crisp chamfered neon frame border
                float bx = min(uv.x, 1.0 - uv.x);
                float by = min(uv.y, 1.0 - uv.y);
                float border = step(min(bx, by), 0.045);

                // Procedural cyber-graphic blocks (bold banner bars + stylized glyph columns + scrolling ticker)
                float2 blockUv = float2(uv.x * 7.0, uv.y * 4.0);
                float2 cell = floor(blockUv);
                float2 cellLoc = frac(blockUv);
                float cellRnd = Hash21(cell + float2(_PatternSeed * 11.3, _PatternSeed * 5.7));
                float glyphBlock = step(0.45, cellRnd)
                                 * step(0.14, cellLoc.x) * step(cellLoc.x, 0.86)
                                 * step(0.18, cellLoc.y) * step(cellLoc.y, 0.82);

                // Scrolling bottom telemetry/ticker bar
                float inTicker = step(0.08, uv.y) * step(uv.y, 0.20);
                float tickerDash = step(0.35, frac(uv.x * 12.0 + t * _ScrollSpeed * 0.45 + _PatternSeed));
                float ticker = inTicker * tickerDash;

                // Subtle diagonal energy sweep across the whole hologram panel
                float sweep = frac((uv.x * 0.6 + uv.y) - t * 0.35 + _PatternSeed * 0.2);
                float sweepBand = smoothstep(0.0, 0.05, sweep) * (1.0 - smoothstep(0.05, 0.16, sweep));

                half3 col = _MainColor.rgb * (0.22 + border * 1.15 + sweepBand * 0.55);
                col += lerp(_MainColor.rgb, _SecondaryColor.rgb, step(0.72, cellRnd)) * (glyphBlock * 0.85);
                col += _SecondaryColor.rgb * (ticker * 0.95);
                col *= scan * flicker;

                // Soft outer edge fade so billboards float cleanly without harsh clipping
                float edgeMask = smoothstep(0.0, 0.02, bx) * smoothstep(0.0, 0.02, by);
                half alpha = saturate((0.18 + border * 0.72 + glyphBlock * 0.55 + ticker * 0.55 + sweepBand * 0.28) * scan * _Opacity * edgeMask * distFade);
                return half4(col * alpha, alpha);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

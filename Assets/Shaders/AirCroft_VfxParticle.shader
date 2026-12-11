Shader "AirCroft/VfxParticle"
{
    Properties
    {
        [HDR] _TintColor ("Particle Tint", Color) = (1, 1, 1, 1)
        _Softness ("Radial Softness Power", Range(0.5, 6.0)) = 2.2
        _CoreBoost ("Hot Center Core Boost", Range(0.0, 3.0)) = 1.2
        _BlendMode ("Mode (0=Additive Glow, 1=Alpha Smoke)", Range(0.0, 1.0)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType" = "Transparent"
            "Queue" = "Transparent+6"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VfxParticlePass"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _TintColor;
                half _Softness;
                half _CoreBoost;
                half _BlendMode;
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
                // Procedural soft circular glow/smoke puff (zero external PNG dependency!)
                float2 c = (IN.uv - 0.5) * 2.0;
                float r2 = dot(c, c);
                float radial = saturate(1.0 - r2);
                float mask = pow(radial, _Softness);
                float core = pow(radial, _Softness * 2.4);

                half4 vc = IN.color * _TintColor;
                if (_BlendMode > 0.5)
                {
                    // Soft dark smoke puff (alpha-blended)
                    half a = saturate(mask * vc.a);
                    return half4(vc.rgb, a);
                }

                // Bright HDR glowing spark / plasma ember (pre-boosted with hot white center!)
                half3 col = vc.rgb * (1.0 + core * _CoreBoost) + half3(1.0, 0.96, 0.90) * (core * 0.45 * _CoreBoost);
                half a = saturate(mask * vc.a);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    FallBack Off
}

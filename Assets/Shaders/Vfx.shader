// All effects (fire, smoke, dust, sparks, bullet trails): unlit, vertex coloured, one texture sample, premultiplied.
// _Add slides between covering what is behind (0) and adding light to it (1), so fire stays visible on pale sand.
// The dense middle of a particle gets a pale hot core brighter than 1 for bloom; clamped (LOW, no HDR) it is just pale.
Shader "Planetio/Vfx"
{
    Properties
    {
        _MainTex ("Shape (alpha only)", 2D) = "white" {}
        _BaseColor ("Tint", Color) = (1, 1, 1, 1)
        _Glow ("Hot core brightness", Float) = 1
        _Add ("Additive share", Range(0, 1)) = 0
        _Core ("Hot core amount", Range(0, 1)) = 0
        _Rim ("Darken the soft edge", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _BaseColor;
                half _Glow, _Add, _Core, _Rim;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : COLOR; float2 uv : TEXCOORD0; half fog : TEXCOORD1; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color * _BaseColor;
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half mask = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).a;
                half3 c = i.color.rgb;
                // The core dies as the colour darkens, so old fire turns into smoke instead of staying yellow.
                half hot = _Core * smoothstep(0.5h, 0.95h, mask) * saturate(max(c.r, max(c.g, c.b)) * 2 - 1);
                half3 core = saturate(c + half3(0.1, 0.2, 0.06));
                half3 rgb = lerp(c * (1 - _Rim * (1 - mask)), core * _Glow, hot);
                half a = saturate(mask * i.color.a);
                half cover = a * (1 - _Add);
                // Premultiplied: fog only tints the covering share, the additive share fades to nothing.
                rgb = MixFogColor(rgb * a, unity_FogColor.rgb * cover, i.fog);
                return half4(rgb, cover);
            }
            ENDHLSL
        }
    }
}

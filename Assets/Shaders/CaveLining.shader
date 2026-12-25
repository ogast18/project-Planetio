// The inside of a cave mouth: unlit vertex colours that darken with depth. The floor patch is drawn as a
// shadow over the real ground, so the sand runs on into the cave with no edge.
Shader "Planetio/CaveLining"
{
    Properties
    {
        _Boost ("Brightness", Float) = 1
        _Front ("Hide walls in front of this z (model space)", Float) = 100
        _Shade ("Depth at which the floor is darkest (m)", Float) = 3
    }
    SubShader
    {
        // After the other opaques, so the floor shades the ground that is already drawn.
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+10" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _Boost, _Front, _Shade;
        CBUFFER_END
        bool IsFloor(float3 positionOS) { return positionOS.y < 0.05; }
        ENDHLSL

        Pass
        {
            Name "Forward"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog

            struct Attributes { float4 positionOS : POSITION; half4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; half4 color : TEXCOORD0; half fog : TEXCOORD1; float3 positionOS : TEXCOORD2; };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.color = v.color;
                o.positionOS = v.positionOS.xyz;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                if (IsFloor(i.positionOS))
                    return half4(MixFog(half3(0.03, 0.021, 0.014), i.fog), 0.94 * smoothstep(-1.5, _Shade, -i.positionOS.z));
                // The front of the walls would stand out as a thin sheet before the rock.
                clip(_Front - i.positionOS.z);
                // Warm like the sand around it.
                half light = dot(i.color.rgb, half3(0.3, 0.6, 0.1)) * _Boost;
                return half4(MixFog(light * half3(1.2, 0.95, 0.7), i.fog), 1);
            }
            ENDHLSL
        }

        // So the walls hide what is behind them for effects that read depth.
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionOS : TEXCOORD0; };
            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.positionOS = positionOS.xyz;
                return o;
            }
            half Frag(Varyings i) : SV_Target
            {
                clip(IsFloor(i.positionOS) ? -1.0 : _Front - i.positionOS.z);
                return i.positionCS.z;
            }
            ENDHLSL
        }
    }
}

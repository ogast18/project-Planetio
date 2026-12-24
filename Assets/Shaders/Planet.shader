// A planet seen from orbit on the PLANETS page: the baked colour map (alpha = water) lit by one sun, with relief from
// the normal map, a soft terminator, the sun's glint on the seas and a thin atmosphere along the rim. The page's camera
// never turns, so the sun is a fixed world direction set on the material (PlanetView), independent of the scene's lights.
Shader "Planetio/Planet"
{
    Properties
    {
        _BaseMap ("Colour, alpha = water", 2D) = "gray" {}
        [Normal] _NormalMap ("Normal", 2D) = "bump" {}
        _SunDir ("Towards the sun", Vector) = (-0.35, 0.4, -0.85, 0)
        _Air ("Atmosphere", Color) = (0.95, 0.7, 0.5, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_local_fragment _ _NORMALMAP
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SunDir;
                half4 _Air;
            CBUFFER_END
            TEXTURE2D(_BaseMap);   SAMPLER(sampler_BaseMap);
            TEXTURE2D(_NormalMap); SAMPLER(sampler_NormalMap);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float4 tangentOS : TANGENT; float2 uv : TEXCOORD0; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half3 tangentWS : TEXCOORD3;
                half3 bitangentWS : TEXCOORD4;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = v.uv;
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.tangentWS = TransformObjectToWorldDir(v.tangentOS.xyz);
                o.bitangentWS = cross(o.normalWS, o.tangentWS) * v.tangentOS.w;
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half4 map = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half3 globe = normalize(i.normalWS);
                half3 n = globe;
            #if defined(_NORMALMAP)
                half3 t = UnpackNormal(SAMPLE_TEXTURE2D(_NormalMap, sampler_NormalMap, i.uv));
                n = normalize(t.x * i.tangentWS + t.y * i.bitangentWS + t.z * globe);
            #endif
                half3 sun = normalize(_SunDir.xyz);
                half3 view = GetWorldSpaceNormalizeViewDir(i.positionWS);
                half height = dot(globe, sun);
                half day = smoothstep(-0.16, 0.3, height);

                // Sunlight, warmer and redder near the terminator; a little blue light on the night side.
                half3 light = lerp(half3(1.25, 0.72, 0.45), half3(1.22, 1.16, 1.08), smoothstep(0.0, 0.6, height));
                half3 color = map.rgb * (light * saturate(dot(n, sun) * 0.9 + 0.08) * day + half3(0.022, 0.028, 0.048));

                // The sun on the water: a small hot spot inside a wide sheen.
                half spec = saturate(dot(globe, normalize(sun + view)));
                color += map.a * day * light * (pow(spec, 220) * 0.1 + pow(spec, 45) * 0.012) * half3(1, 0.85, 0.62);

                // Air seen at a slant, strongest on the sunlit limb.
                half rim = 1 - saturate(dot(globe, view));
                half sunlit = smoothstep(-0.25, 0.55, height);
                half3 air = _Air.rgb * (0.04 + 0.96 * sunlit);
                color = lerp(color, air, saturate(pow(rim, 3) * 0.75 + 0.02 * sunlit));
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}

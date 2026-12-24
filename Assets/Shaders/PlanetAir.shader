// Thin clouds and dust storms of a planet, on a sphere a little larger than the globe. The map (r = cloud, g = dust,
// baked by PlanetBaker) drifts around the axis; lit like Planet.shader.
Shader "Planetio/PlanetAir"
{
    Properties
    {
        _BaseMap ("r = clouds, g = dust", 2D) = "black" {}
        _SunDir ("Towards the sun", Vector) = (-0.35, 0.4, -0.85, 0)
        _DustColor ("Dust", Color) = (0.86, 0.6, 0.36, 1)
        _CloudColor ("Clouds", Color) = (0.93, 0.92, 0.9, 1)
        _DustAmount ("Dust amount", Range(0, 1.5)) = 0.8
        _CloudAmount ("Cloud amount", Range(0, 1.5)) = 0.5
        _Drift ("Drift (turns)", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _SunDir;
                half4 _DustColor, _CloudColor;
                float _DustAmount, _CloudAmount, _Drift;
            CBUFFER_END
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
            };

            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv = uv + float2(_Drift, 0);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half2 map = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rg;
                half3 n = normalize(i.normalWS);
                half3 sun = normalize(_SunDir.xyz);
                half height = dot(n, sun);
                half day = smoothstep(-0.16, 0.3, height);

                half dust = saturate(map.g * _DustAmount);
                half cloud = saturate(map.r * _CloudAmount);
                half alpha = 1 - (1 - dust) * (1 - cloud);
                half3 tone = lerp(_DustColor.rgb * (0.85 + 0.3 * map.g), _CloudColor.rgb, saturate(cloud / max(alpha, 0.001)));

                half3 light = lerp(half3(1.2, 0.7, 0.45), half3(1.12, 1.07, 1.0), smoothstep(0.0, 0.6, height));
                half3 color = tone * (light * saturate(height * 0.8 + 0.2) * day + half3(0.02, 0.025, 0.04));

                // Seen at a slant there is more of it, until the very edge fades out.
                half facing = saturate(dot(n, GetWorldSpaceNormalizeViewDir(i.positionWS)));
                alpha = saturate(alpha * (1.25 - 0.25 * facing)) * smoothstep(0.0, 0.2, facing);
                return half4(color, alpha);
            }
            ENDHLSL
        }
    }
}

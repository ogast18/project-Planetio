// The hangar's sky: a gradient from the hazy horizon to the zenith, a glow around the level's sun and two faint ranges
// of far mountains. The horizon colour is also the fog colour (PlanetLighting), so the land fades into the sky with no
// seam. Each planet has its own material with its own colours.
Shader "Planetio/Sky"
{
    Properties
    {
        _Zenith ("Zenith", Color) = (0.2, 0.36, 0.6, 1)
        _Horizon ("Horizon and haze", Color) = (0.7, 0.64, 0.56, 1)
        _SunGlow ("Sun glow", Color) = (1, 0.86, 0.62, 1)
        _Ridge ("Far mountains", Color) = (0.34, 0.26, 0.24, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Zenith, _Horizon, _SunGlow, _Ridge;
            CBUFFER_END

            struct Varyings { float4 positionCS : SV_POSITION; float3 direction : TEXCOORD0; };

            Varyings Vert(float4 positionOS : POSITION)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.direction = positionOS.xyz;
                return o;
            }

            float Hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }

            float Noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y);
            }

            // Height of a far range in the direction "around" (a point on the unit circle, so it has no seam).
            float Range(float2 around, float scale, float seed)
            {
                float2 p = around * scale + seed;
                return Noise(p) * 0.6 + Noise(p * 2.7) * 0.28 + Noise(p * 7.1) * 0.12;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float up = saturate(d.y);
                half3 color = lerp(_Horizon.rgb, _Zenith.rgb, pow(up, 0.5));

                // The sun: a bright core and a wide warm glow that reaches down to the horizon on its side.
                half s = saturate(dot(d, _MainLightPosition.xyz));
                color += _SunGlow.rgb * (pow(s, 600) * 4 + pow(s, 24) * 0.3);
                float2 around = d.xz * rsqrt(max(dot(d.xz, d.xz), 1e-4));
                float2 sunSide = _MainLightPosition.xz * rsqrt(max(dot(_MainLightPosition.xz, _MainLightPosition.xz), 1e-4));
                half side = saturate(dot(around, sunSide));
                color += _SunGlow.rgb * side * side * side * (1 - up) * (1 - up) * 0.12;

                // Two ranges behind the haze, the farther one paler. Their feet dissolve into it.
                float soft = max(fwidth(d.y), 0.0005);
                float farTop = pow(Range(around, 4.0, 3.1), 2) * 0.11;
                float nearTop = pow(Range(around, 6.5, 41.7), 3) * 0.1;
                half farCover = saturate((farTop - d.y) / soft) * saturate(d.y / 0.018);
                half nearCover = saturate((nearTop - d.y) / soft) * saturate(d.y / 0.012);
                color = lerp(color, lerp(_Horizon.rgb, _Ridge.rgb, 0.2), farCover);
                color = lerp(color, lerp(_Horizon.rgb, _Ridge.rgb, 0.38), nearCover);

                color += (Hash(i.positionCS.xy) - 0.5) / 255;   // no banding in the smooth gradient
                return half4(color, 1);
            }
            ENDHLSL
        }
    }
}

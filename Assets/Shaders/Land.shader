// The land around a level and its ground (LandBaker makes the meshes). Vertex colour: r = how much rock, g = baked
// shade (crevices and the sun behind mountains), b = colour variation. With _WATER: r = depth, g = foam.
// Sand is mapped from above, rock from the side that faces it most (triplanar), so cliffs are not stretched.
// Lit like URP Lit, so the flat ground looks the same as the ground material it takes its textures from.
Shader "Planetio/Land"
{
    Properties
    {
        _SandMap ("Sand", 2D) = "white" {}
        [Normal] _SandNormal ("Sand normal", 2D) = "bump" {}
        _SandTile ("Metres per sand tile", Float) = 8
        _RockMap ("Rock", 2D) = "white" {}
        [Normal] _RockNormal ("Rock normal / water normal", 2D) = "bump" {}
        _RockTile ("Metres per rock tile", Float) = 4
        _RockColor ("Rock tint / deep water", Color) = (0.93, 0.76, 0.6, 1)
        _ShallowColor ("Shallow water", Color) = (0.16, 0.36, 0.36, 1)
        [Toggle(_LANDNORMALS)] _LandNormals ("Normal maps", Float) = 1
        [Toggle(_WATER)] _Water ("Water", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float _SandTile, _RockTile, _LandNormals, _Water;
            half4 _RockColor, _ShallowColor;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma shader_feature_local_fragment _LANDNORMALS
            #pragma shader_feature_local_fragment _WATER
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_SandMap);    SAMPLER(sampler_SandMap);
            TEXTURE2D(_SandNormal); SAMPLER(sampler_SandNormal);
            TEXTURE2D(_RockMap);    SAMPLER(sampler_RockMap);
            TEXTURE2D(_RockNormal); SAMPLER(sampler_RockNormal);

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; half4 color : COLOR; };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half4 color : TEXCOORD2;
                half fog : TEXCOORD3;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.color = v.color;
                o.fog = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 p = i.positionWS;
                half3 n = normalize(i.normalWS);
                SurfaceData s = (SurfaceData)0;
                s.alpha = 1;
                s.occlusion = 1;

            #if defined(_WATER)
                // Two copies of one still normal map at different sizes hide the repeat.
                half3 a = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, p.xz / _RockTile));
                half3 b = UnpackNormal(SAMPLE_TEXTURE2D(_RockNormal, sampler_RockNormal, p.zx / (_RockTile * 0.37) + 0.3));
                half2 wave = a.xy + b.xy;
                n = normalize(half3(wave.x, 3, wave.y));
                half depth = i.color.r;
                half foam = saturate((i.color.g - 0.42 + wave.x * 0.7) * 2);
                s.albedo = lerp(lerp(_ShallowColor.rgb, _RockColor.rgb, depth), half3(0.75, 0.74, 0.68), foam);
                s.smoothness = lerp(0.72, 0.1, foam);
            #else
                float2 dx = ddx(p.xz), dy = ddy(p.xz);
                float2 sandUV = -p.xz / _SandTile;
                half3 sand = SAMPLE_TEXTURE2D_GRAD(_SandMap, sampler_SandMap, sandUV, -dx / _SandTile, -dy / _SandTile).rgb;
                half3 albedo = sand;
                half3 normal = n;
                half rockAmount = 0;
                #if defined(_LANDNORMALS)
                half3 sn = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_SandNormal, sampler_SandNormal, sandUV, -dx / _SandTile, -dy / _SandTile));
                normal = normalize(half3(n.x - sn.x, n.y * sn.z, n.z - sn.y));
                #endif

                float3 q = p / _RockTile;
                float3 qx = ddx(q), qy = ddy(q);
                [branch] if (i.color.r > 0.004)
                {
                    half3 w = n * n;
                    w *= w;
                    w /= w.x + w.y + w.z;
                    half3 cx = SAMPLE_TEXTURE2D_GRAD(_RockMap, sampler_RockMap, q.zy, qx.zy, qy.zy).rgb;
                    half3 cy = SAMPLE_TEXTURE2D_GRAD(_RockMap, sampler_RockMap, q.xz, qx.xz, qy.xz).rgb;
                    half3 cz = SAMPLE_TEXTURE2D_GRAD(_RockMap, sampler_RockMap, q.xy, qx.xy, qy.xy).rgb;
                    half3 rock = cx * w.x + cy * w.y + cz * w.z;

                    // Sand fills the low (dark) parts of the rock first, so the border between them is ragged, not a line.
                    rockAmount = saturate((i.color.r - 0.5 + (dot(rock, 0.333) - 0.3) * i.color.r * (1 - i.color.r) * 4) * 2.5 + 0.5);

                    // Layers of stone, and dust on whatever lies flat.
                    half layer = sin(p.y * 2.3 + sin(p.x * 0.31 + p.z * 0.23) * 2.0) * 0.6 + sin(p.y * 5.9 + p.x * 0.13) * 0.4;
                    rock *= _RockColor.rgb * (1 + layer * 0.3 * (1 - w.y));
                    rock *= 1 + half3(0.1, 0, -0.08) * sin(p.y * 1.1 + p.x * 0.07) * (1 - w.y);   // warmer and greyer layers
                    rock = lerp(rock, sand * 0.85, saturate((n.y - 0.78) * 3.5) * 0.6);
                    albedo = lerp(albedo, rock, rockAmount);

                    #if defined(_LANDNORMALS)
                    half3 tx = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_RockNormal, sampler_RockNormal, q.zy, qx.zy, qy.zy));
                    half3 ty = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_RockNormal, sampler_RockNormal, q.xz, qx.xz, qy.xz));
                    half3 tz = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(_RockNormal, sampler_RockNormal, q.xy, qx.xy, qy.xy));
                    // Each projection's bumps are added onto the surface normal in its own plane.
                    half3 bx = half3(0, tx.y, tx.x), by = half3(ty.x, 0, ty.y), bz = half3(tz.x, tz.y, 0);
                    half3 rn = normalize(n + (bx * w.x + by * w.y + bz * w.z) * 1.5);
                    normal = normalize(lerp(normal, rn, rockAmount));
                    #endif
                }
                n = normal;
                half shade = i.color.g;
                s.albedo = albedo * lerp(1, 0.8 + 0.4 * i.color.b, saturate(rockAmount + 1 - shade)) * lerp(0.68, 1, shade);
                s.occlusion = lerp(1, shade, 0.6);
                s.smoothness = lerp(0.05, 0.1, rockAmount);
            #endif

                InputData input = (InputData)0;
                input.positionWS = p;
                input.positionCS = i.positionCS;
                input.normalWS = n;
                input.viewDirectionWS = GetWorldSpaceNormalizeViewDir(p);
                input.shadowCoord = TransformWorldToShadowCoord(p);
                input.fogCoord = i.fog;
                input.bakedGI = SampleSH(n);
                input.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
                input.shadowMask = half4(1, 1, 1, 1);

                half4 color = UniversalFragmentPBR(input, s);
                color.rgb = MixFog(color.rgb, i.fog);
                return color;
            }
            ENDHLSL
        }

        // Depth and normals, for soft particles and SSAO.
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            struct Varyings { float4 positionCS : SV_POSITION; half3 normalWS : TEXCOORD0; };
            Varyings Vert(float4 positionOS : POSITION, float3 normalOS : NORMAL)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(positionOS.xyz);
                o.normalWS = TransformObjectToWorldNormal(normalOS);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target { return half4(normalize(i.normalWS), 0); }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            float4 Vert(float4 positionOS : POSITION) : SV_POSITION { return TransformObjectToHClip(positionOS.xyz); }
            half4 Frag() : SV_Target { return 0; }
            ENDHLSL
        }
    }
}

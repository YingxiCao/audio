Shader "Custom/InteractiveSnow/Snow"
{
    Properties
    {
        _Color("Color", Color) = (1,1,1,1)
        _MainTex("Original Albedo Fallback", 2D) = "white" {}
        _NormalMap("Original Normal Fallback", 2D) = "bump" {}
        _NormalMapAmount("Normal Map Amount", Float) = 1
        _Metallic("Metallic", Range(0,1)) = 0
        _MetallicGlossMap("Metallic Mask", 2D) = "white" {}
        [HideInInspector] _TessellationAmount("Legacy Tessellation (unused in URP)", Range(1,32)) = 8
        _BottomColor("Bottom Color", Color) = (.8,.8,1,1)

        [NoScaleOffset] _HeightMap("Footprint Height Map", 2D) = "white" {}
        [NoScaleOffset] _RegionMap("Global Region Map", 2D) = "red" {}
        _RegionUVTransform("Region UV Scale Offset", Vector) = (1,1,0,0)
        _SurfaceUVTransform("Surface UV Scale Offset", Vector) = (1,1,0,0)
        [NoScaleOffset] _SnowTex0("Fresh Snow Albedo", 2D) = "white" {}
        [NoScaleOffset] _SnowTex1("Compacted Snow Albedo", 2D) = "white" {}
        [NoScaleOffset] _SnowTex2("Ice Break Albedo", 2D) = "white" {}
        [NoScaleOffset] _SnowTex3("Wet Snow Albedo", 2D) = "white" {}
        [NoScaleOffset] [Normal] _SnowNormal0("Fresh Snow Normal", 2D) = "bump" {}
        [NoScaleOffset] [Normal] _SnowNormal1("Compacted Snow Normal", 2D) = "bump" {}
        [NoScaleOffset] [Normal] _SnowNormal2("Ice Break Normal", 2D) = "bump" {}
        [NoScaleOffset] [Normal] _SnowNormal3("Wet Snow Normal", 2D) = "bump" {}
        _FreshTileScale("Fresh Snow Tile Scale (relative)", Range(0.1,2)) = 0.5
        [HideInInspector] _FreshBlendScale("Legacy Fresh Snow Blend Noise Scale", Range(0.02,2)) = 0.25
        [HideInInspector] _FreshWarp("Legacy Fresh Snow UV Warp", Range(0,0.5)) = 0.18
        _FreshNormalStrength("Fresh Snow Normal Strength", Range(0,2)) = 0.65
        _OtherTileScales("Compacted / Ice / Wet Tile Scale (relative)", Vector) = (.85,1.0,.75,0)
        _FreshPatchMeters("Fresh Snow Random Patch Size (meters)", Range(.4,4)) = 2.4
        _CompactedPatchMeters("Compacted Snow Random Patch Size (meters)", Range(.4,4)) = 1.55
        _IcePatchMeters("Ice Random Patch Size (meters)", Range(.4,4)) = 1.35
        _WetPatchMeters("Wet Snow Random Patch Size (meters)", Range(.4,4)) = 1.75
        _IceWetPatchWarp("All Regions Patch Irregularity", Range(0,1.5)) = .85
        _IceWetBlendSharpness("All Regions Texture Blend Sharpness", Range(1,5)) = 2.8
        _SurfaceTileMeters("Surface Tile Meters (set by manager)", Float) = 2
        _MacroVariation("Natural Color Variation", Range(0,.15)) = .035
        _MicroRelief("Fresh / Compacted / Ice / Wet Relief (meters)", Vector) = (.018,.008,.004,.012)
        _ReliefScaleMeters("Relief Feature Size (meters)", Range(.15,4)) = .7
        _GeometryNormalStrength("Displacement Normal Strength", Range(0,1)) = .75
        _FootprintTintStrength("Footprint Color Strength", Range(0,1)) = .12
        _RegionTint0("Fresh Snow Tint", Color) = (1,1,1,1)
        _RegionTint1("Compacted Snow Tint", Color) = (.95,.97,1,1)
        _RegionTint2("Ice Break Tint", Color) = (.85,.94,1,1)
        _RegionTint3("Wet Snow Tint", Color) = (.91,.94,.97,1)
        _SnowThickness("Region Thickness", Vector) = (.25,.10,.03,.15)
        _FootprintDepth("Region Footprint Depth", Vector) = (.14,.025,.003,.08)
        _RegionSmoothness("Region Smoothness", Vector) = (.15,.45,.8,.65)
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" "RenderPipeline"="UniversalPipeline" }
        LOD 300
        Cull Back
        ZWrite On

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_HeightMap); SAMPLER(sampler_HeightMap);
        TEXTURE2D(_RegionMap); SAMPLER(sampler_RegionMap);
        // Use URP's inline sampler_LinearRepeat (from Core.hlsl), rather than
        // a sampler tied to the albedo texture. DepthNormals strips albedo
        // samples while still needing the same sampler for normal maps.
        TEXTURE2D(_SnowTex0);
        TEXTURE2D(_SnowTex1); TEXTURE2D(_SnowTex2); TEXTURE2D(_SnowTex3);
        TEXTURE2D(_SnowNormal0); TEXTURE2D(_SnowNormal1);
        TEXTURE2D(_SnowNormal2); TEXTURE2D(_SnowNormal3);
        TEXTURE2D(_MetallicGlossMap);

        CBUFFER_START(UnityPerMaterial)
        float4 _Color, _BottomColor;
        float4 _RegionTint0, _RegionTint1, _RegionTint2, _RegionTint3;
        float4 _SnowThickness, _FootprintDepth, _RegionSmoothness;
        float4 _RegionUVTransform, _SurfaceUVTransform;
        float4 _OtherTileScales, _MicroRelief;
        float4 _MainTex_ST, _NormalMap_ST, _MetallicGlossMap_ST;
        float _NormalMapAmount, _Metallic, _TessellationAmount;
        float _FreshTileScale, _FreshBlendScale, _FreshWarp, _FreshNormalStrength;
        float _FreshPatchMeters, _CompactedPatchMeters;
        float _IcePatchMeters, _WetPatchMeters, _IceWetPatchWarp, _IceWetBlendSharpness;
        float _SurfaceTileMeters, _MacroVariation, _ReliefScaleMeters;
        float _GeometryNormalStrength, _FootprintTintStrength;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float4 tangentOS : TANGENT;
            float2 uv : TEXCOORD0;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };
        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            half3 normalWS : TEXCOORD2;
            half4 tangentWS : TEXCOORD3;
            half4 fogAndVertexLight : TEXCOORD4;
            float4 shadowCoord : TEXCOORD5;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        float4 NormalizeWeights(float4 w)
        {
            w = saturate(w);
            float total = dot(w, float4(1,1,1,1));
            return total > 0.00001 ? w / total : float4(1,0,0,0);
        }

        // Continuous value noise in shared world-aligned surface UV space.
        float FreshHash(float2 p)
        {
            return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453);
        }

        float FreshNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            float2 u = f * f * (3.0 - 2.0 * f);
            return lerp(lerp(FreshHash(i), FreshHash(i + float2(1,0)), u.x),
                        lerp(FreshHash(i + float2(0,1)), FreshHash(i + float2(1,1)), u.x), u.y);
        }

        // Noise is evaluated in common scene coordinates, not per-terrain coordinates.
        float SurfaceRelief(float2 surfaceUV)
        {
            float2 q = surfaceUV * max(_SurfaceTileMeters, .01) / max(_ReliefScaleMeters, .15);
            return .7 * FreshNoise(q + float2(3.7, 19.1))
                 + .3 * FreshNoise(q * 2.17 + float2(29.3, 5.1)) - .5;
        }

        float Displacement(float2 uv)
        {
            float2 regionUV = uv * _RegionUVTransform.xy + _RegionUVTransform.zw;
            float2 surfaceUV = uv * _SurfaceUVTransform.xy + _SurfaceUVTransform.zw;
            float4 region = NormalizeWeights(SAMPLE_TEXTURE2D_LOD(_RegionMap, sampler_RegionMap, regionUV, 0));
            float height = saturate(SAMPLE_TEXTURE2D_LOD(_HeightMap, sampler_HeightMap, saturate(uv), 0).r);
            float thickness = max(0, dot(region, _SnowThickness));
            float depth = min(thickness, max(0,dot(region, _FootprintDepth)));
            float relief = SurfaceRelief(surfaceUV) * max(0,dot(region, _MicroRelief));
            // Reduce natural relief inside a footprint; never push below the base terrain.
            return max(0, thickness - (1-height)*depth + relief * height);
        }


        float3 DisplacedNormal(float2 uv, float3 n)
        {
            if (_GeometryNormalStrength > .001)
            {
                float stepM = .06;
                float2 stepUV = stepM / max(abs(_SurfaceUVTransform.xy * _SurfaceTileMeters), float2(.001,.001));
                float dx = (Displacement(uv + float2(stepUV.x,0)) - Displacement(uv - float2(stepUV.x,0))) / (2*stepM);
                float dz = (Displacement(uv + float2(0,stepUV.y)) - Displacement(uv - float2(0,stepUV.y))) / (2*stepM);
                n = normalize(float3(n.x-dx*n.y*_GeometryNormalStrength, n.y, n.z-dz*n.y*_GeometryNormalStrength));
            }
            return n;
        }
        // Stable stochastic texture transform per lattice vertex. Explicit
        // gradients prevent wrong mip levels where the random transform changes.
        // Albedo and normal use exactly the same UV, rotation and scale.
        void SampleRandomPatch(TEXTURE2D_PARAM(albedoMap, albedoSampler),
            TEXTURE2D_PARAM(normalMap, normalSampler), float2 p, float2 dpdx,
            float2 dpdy, float2 patchID, float seed, out float3 color, out float3 normal)
        {
            float2 h = patchID + float2(seed * 1.73, seed * .917);
            float angle = FreshHash(h + float2(31.9, 7.3)) * TWO_PI;
            float sn, cs;
            sincos(angle, sn, cs);
            float2x2 rotation = float2x2(cs, -sn, sn, cs);
            float variation = lerp(.78, 1.32, FreshHash(h + float2(5.7, 43.1)));
            float2 offset = float2(FreshHash(h + float2(17.3, 2.9)),
                                   FreshHash(h + float2(3.7, 23.6)));
            float2 uv = mul(rotation, p) * variation + offset;
            float2 dx = mul(rotation, dpdx) * variation;
            float2 dy = mul(rotation, dpdy) * variation;
            color = SAMPLE_TEXTURE2D_GRAD(albedoMap, albedoSampler, uv, dx, dy).rgb;
            normal = UnpackNormal(SAMPLE_TEXTURE2D_GRAD(normalMap, normalSampler, uv, dx, dy));
            // Transform the rotated texture's tangent-space direction back
            // to the common snow tangent frame before blending normals.
            normal.xy = mul(transpose(rotation), normal.xy);
        }

        // Irregular triangular lattice: every point blends the same three
        // vertex-associated samples, and neighboring triangles agree at edges.
        // Shared surfaceUV is continuous across all Terrain tiles.
        void SampleStochasticSnow(TEXTURE2D_PARAM(albedoMap, albedoSampler),
            TEXTURE2D_PARAM(normalMap, normalSampler), float2 surfaceUV,
            float2 surfaceDX, float2 surfaceDY, float tileScale,
            float patchMeters, float seed, out float3 albedo, out float3 normal)
        {
            float scale = max(tileScale, .001);
            float2 p = surfaceUV * scale;
            float2 q = surfaceUV * max(_SurfaceTileMeters, .01) / max(patchMeters, .4);
            float2 warpSeed = float2(seed * .391, seed * .673);
            float2 warp = float2(FreshNoise(q * .71 + warpSeed + float2(11.7, 2.4)),
                                 FreshNoise(q * .71 + warpSeed + float2(3.1, 19.8))) - .5;
            q += warp * _IceWetPatchWarp;

            // Map to equilateral triangular grid coordinates.
            float2 g = float2(q.x - q.y * .577350269, q.y * 1.154700538);
            float2 cell = floor(g);
            float2 f = frac(g);
            float2 id0, id1, id2;
            float3 w;
            if (f.x + f.y <= 1.0)
            {
                id0 = cell;
                id1 = cell + float2(1, 0);
                id2 = cell + float2(0, 1);
                w = float3(1.0 - f.x - f.y, f.x, f.y);
            }
            else
            {
                id0 = cell + float2(1, 1);
                id1 = cell + float2(0, 1);
                id2 = cell + float2(1, 0);
                w = float3(f.x + f.y - 1.0, 1.0 - f.x, 1.0 - f.y);
            }
            // Give the dominant patch more weight so ice cracks stay distinct
            // rather than becoming a uniform blurry crossfade.
            w = pow(saturate(w), max(1.0, _IceWetBlendSharpness));
            w /= max(dot(w, float3(1,1,1)), .00001);

            float3 c0, c1, c2, n0, n1, n2;
            float2 dx = surfaceDX * scale;
            float2 dy = surfaceDY * scale;
            SampleRandomPatch(TEXTURE2D_ARGS(albedoMap, albedoSampler), TEXTURE2D_ARGS(normalMap, normalSampler),
                p, dx, dy, id0, seed, c0, n0);
            SampleRandomPatch(TEXTURE2D_ARGS(albedoMap, albedoSampler), TEXTURE2D_ARGS(normalMap, normalSampler),
                p, dx, dy, id1, seed, c1, n1);
            SampleRandomPatch(TEXTURE2D_ARGS(albedoMap, albedoSampler), TEXTURE2D_ARGS(normalMap, normalSampler),
                p, dx, dy, id2, seed, c2, n2);
            albedo = c0*w.x + c1*w.y + c2*w.z;
            normal = normalize(n0*w.x + n1*w.y + n2*w.z);
        }


        Varyings SnowVertex(Attributes v)
        {
            Varyings o = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 pos = v.positionOS.xyz;
            pos.y += Displacement(v.uv);
            float3 n = DisplacedNormal(v.uv, v.normalOS);
            float3 t = normalize(v.tangentOS.xyz - n * dot(v.tangentOS.xyz,n));
            VertexPositionInputs p = GetVertexPositionInputs(pos);
            o.positionCS = p.positionCS;
            o.positionWS = p.positionWS;
            o.normalWS = TransformObjectToWorldNormal(n);
            o.tangentWS = half4(TransformObjectToWorldDir(t), v.tangentOS.w * GetOddNegativeScale());
            o.uv = v.uv;
            o.fogAndVertexLight = half4(ComputeFogFactor(p.positionCS.z), VertexLighting(p.positionWS,o.normalWS));
            o.shadowCoord = GetShadowCoord(p);
            return o;
        }

        void SnowSurface(float2 terrainUV, out SurfaceData s)
        {
            float2 regionUV = terrainUV * _RegionUVTransform.xy + _RegionUVTransform.zw;
            float2 surfaceUV = terrainUV * _SurfaceUVTransform.xy + _SurfaceUVTransform.zw;
            float4 region = NormalizeWeights(SAMPLE_TEXTURE2D(_RegionMap,sampler_RegionMap,regionUV));
            float height = saturate(SAMPLE_TEXTURE2D(_HeightMap,sampler_HeightMap,terrainUV).r);
            float thickness = dot(region,_SnowThickness);
            float depth = min(thickness,dot(region,_FootprintDepth));
            float3 c0,n0,c1,n1,c2,n2,c3,n3;
            // Derivatives must be taken before divergent region branches.
            float2 surfaceDX = ddx(surfaceUV);
            float2 surfaceDY = ddy(surfaceUV);
            c0 = c1 = c2 = c3 = float3(0,0,0);
            n0 = n1 = n2 = n3 = float3(0,0,1);
            // Sample only regions with nonzero weights, so pure snow uses a
            // single stochastic material rather than all four (stereo VR).
            UNITY_BRANCH
            if (region.r > .00001)
            {
                SampleStochasticSnow(TEXTURE2D_ARGS(_SnowTex0,sampler_LinearRepeat),TEXTURE2D_ARGS(_SnowNormal0,sampler_LinearRepeat),
                    surfaceUV,surfaceDX,surfaceDY,_FreshTileScale,_FreshPatchMeters,0,c0,n0);
                n0 = normalize(float3(n0.xy * _FreshNormalStrength,max(n0.z,.001)));
            }
            UNITY_BRANCH
            if (region.g > .00001)
                SampleStochasticSnow(TEXTURE2D_ARGS(_SnowTex1,sampler_LinearRepeat),TEXTURE2D_ARGS(_SnowNormal1,sampler_LinearRepeat),
                    surfaceUV,surfaceDX,surfaceDY,_OtherTileScales.x,_CompactedPatchMeters,11,c1,n1);
            UNITY_BRANCH
            if (region.b > .00001)
                SampleStochasticSnow(TEXTURE2D_ARGS(_SnowTex2,sampler_LinearRepeat),TEXTURE2D_ARGS(_SnowNormal2,sampler_LinearRepeat),
                    surfaceUV,surfaceDX,surfaceDY,_OtherTileScales.y,_IcePatchMeters,29,c2,n2);
            UNITY_BRANCH
            if (region.a > .00001)
                SampleStochasticSnow(TEXTURE2D_ARGS(_SnowTex3,sampler_LinearRepeat),TEXTURE2D_ARGS(_SnowNormal3,sampler_LinearRepeat),
                    surfaceUV,surfaceDX,surfaceDY,_OtherTileScales.z,_WetPatchMeters,47,c3,n3);
            float3 albedo = c0*_RegionTint0.rgb*region.r+c1*_RegionTint1.rgb*region.g+c2*_RegionTint2.rgb*region.b+c3*_RegionTint3.rgb*region.a;
            albedo *= 1 + (FreshNoise(surfaceUV*.17+float2(4.1,21.7))-.5)*2*_MacroVariation;
            float maxDepth = max(max(_FootprintDepth.x,_FootprintDepth.y),max(max(_FootprintDepth.z,_FootprintDepth.w),.00001));
            float tint = saturate((1-height)*depth/maxDepth)*_FootprintTintStrength;
            float3 n = n0*region.r+n1*region.g+n2*region.b+n3*region.a;
            s = (SurfaceData)0;
            s.albedo = albedo*lerp(_Color.rgb,_BottomColor.rgb,tint);
            s.normalTS = normalize(float3(n.xy*max(_NormalMapAmount,0),max(n.z,.001)));
            s.metallic = saturate(SAMPLE_TEXTURE2D(_MetallicGlossMap,sampler_LinearRepeat,surfaceUV).r*_Metallic);
            s.smoothness = saturate(dot(region,_RegionSmoothness));
            s.occlusion = 1;
            s.alpha = 1;
        }
        half3 SnowWorldNormal(Varyings i, half3 normalTS)
        {
            half3 n = normalize(i.normalWS);
            half3 t = normalize(i.tangentWS.xyz - n*dot(n,i.tangentWS.xyz));
            half3 b = cross(n,t)*i.tangentWS.w;
            return normalize(t*normalTS.x+b*normalTS.y+n*normalTS.z);
        }
        half4 SnowFragment(Varyings i) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(i);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            SurfaceData s;
            SnowSurface(i.uv,s);
            InputData d = (InputData)0;
            d.positionWS = i.positionWS;
            d.positionCS = i.positionCS;
            d.normalWS = SnowWorldNormal(i,s.normalTS);
            d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.positionWS);
            #if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
                d.shadowCoord = i.shadowCoord;
            #else
                d.shadowCoord = TransformWorldToShadowCoord(i.positionWS);
            #endif
            d.fogCoord = i.fogAndVertexLight.x;
            d.vertexLighting = i.fogAndVertexLight.yzw;
            d.bakedGI = SampleSH(d.normalWS);
            d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.positionCS);
            d.shadowMask = half4(1,1,1,1);
            half4 color = UniversalFragmentPBR(d,s);
            color.rgb = MixFog(color.rgb,d.fogCoord);
            return color;
        }
        struct DepthVaryings
        {
            float4 positionCS : SV_POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };
        DepthVaryings SnowDepthVertex(Attributes v)
        {
            DepthVaryings o = (DepthVaryings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 p = v.positionOS.xyz;
            p.y += Displacement(v.uv);
            o.positionCS = TransformObjectToHClip(p);
            return o;
        }
        half4 SnowDepthFragment(DepthVaryings i) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(i);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            return 0;
        }
        float3 _LightDirection;
        float3 _LightPosition;
        DepthVaryings SnowShadowVertex(Attributes v)
        {
            DepthVaryings o = (DepthVaryings)0;
            UNITY_SETUP_INSTANCE_ID(v);
            UNITY_TRANSFER_INSTANCE_ID(v,o);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
            float3 p = v.positionOS.xyz;
            p.y += Displacement(v.uv);
            float3 ws = TransformObjectToWorld(p);
            float3 n = TransformObjectToWorldNormal(v.normalOS);
            #if defined(_CASTING_PUNCTUAL_LIGHT_SHADOW)
                float3 l = normalize(_LightPosition-ws);
            #else
                float3 l = _LightDirection;
            #endif
            o.positionCS = TransformWorldToHClip(ApplyShadowBias(ws,n,l));
            #if UNITY_REVERSED_Z
                o.positionCS.z = min(o.positionCS.z, o.positionCS.w * UNITY_NEAR_CLIP_VALUE);
            #else
                o.positionCS.z = max(o.positionCS.z, o.positionCS.w * UNITY_NEAR_CLIP_VALUE);
            #endif
            return o;
        }
        half4 SnowDepthNormalsFragment(Varyings i) : SV_Target
        {
            UNITY_SETUP_INSTANCE_ID(i);
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
            SurfaceData s;
            SnowSurface(i.uv,s);
            float3 n = SnowWorldNormal(i,s.normalTS);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 oct = PackNormalOctQuadEncode(n);
                half3 packed = PackFloat2To888(saturate(oct*.5+.5));
                return half4(packed,0);
            #else
                return half4(n,0);
            #endif
        }
        ENDHLSL

        Pass
        {
            Name "SnowForward"
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SnowVertex
            #pragma fragment SnowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            ENDHLSL
        }
        Pass
        {
            Name "SnowShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SnowShadowVertex
            #pragma fragment SnowDepthFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            ENDHLSL
        }
        Pass
        {
            Name "SnowDepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ColorMask 0
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SnowDepthVertex
            #pragma fragment SnowDepthFragment
            #pragma multi_compile_instancing
            ENDHLSL
        }
        Pass
        {
            Name "SnowDepthNormals"
            Tags { "LightMode"="DepthNormalsOnly" }
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex SnowVertex
            #pragma fragment SnowDepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            ENDHLSL
        }
    }
    FallBack Off
}

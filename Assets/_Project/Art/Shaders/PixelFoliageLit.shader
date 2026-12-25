Shader "Xianxia/URP/PixelFoliageLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Foliage Texture", 2D) = "white" {}
        [MainColor] _BaseColor("Base Color", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.14
        _UseSharpBilinear("Use Sharp Bilinear", Float) = 1.0
        _ExteriorDimStrength("Exterior Dim Strength", Range(0.0, 1.0)) = 1.0

        [Header(Wind Sway)]
        _WindStrength("Wind Strength", Range(0.0, 1.0)) = 0.18
        _WindSpeed("Wind Speed", Range(0.0, 6.0)) = 1.6
        _WindWaveScale("Wind Wave Scale", Range(0.02, 1.0)) = 0.18
        _WindDirection("Wind Direction XZ", Vector) = (1.0, 0.0, 0.45, 0.0)

        [Header(Player and Sword Bending)]
        _BendStrength("Interactor Bend Strength", Range(0.0, 2.0)) = 0.85

        [Header(Backlight Translucency and Ground Blend)]
        _TranslucencyColor("Translucency Tint", Color) = (0.68, 0.92, 0.42, 1.0)
        _TranslucencyStrength("Translucency Strength", Range(0.0, 1.5)) = 0.42
        _GroundBlendColor("Ground Root Tint", Color) = (0.36, 0.38, 0.34, 1.0)
        _GroundBlendHeight("Ground Blend UV Height", Range(0.0, 0.6)) = 0.22
        [HDR] _EmissionColor("Spirit Herb Emission", Color) = (0,0,0,1)

        [Header(Ink Wash Sphere Normals)]
        _SkipVfaceFlip("Skip VFACE Flip (Sphere/Up Normals)", Float) = 1.0
        _SwayFromVertexColor("Use VertexColor.r for Sway (Trees)", Float) = 0.0
        _InkShadowTint("Ink Shadow Tint", Color) = (0.26, 0.34, 0.40, 1.0)
        _InkWashStrength("Ink Wash Shading Strength", Range(0.0, 1.0)) = 0.42
        _GrassWaveTint("Wind Wave Sun Shimmer", Range(0.0, 0.5)) = 0.14

        [Header(Fluid Wind and Arc Bending)]
        _ArcBendMode("Arc-Length Bend Mode (Reeds/Grass)", Float) = 1.0
        _FluidBendScale("Fluid Wind Bend Scale", Range(0.0, 2.5)) = 1.0
        _TipFlutterStrength("Plume Tip Flutter", Range(0.0, 0.5)) = 0.14
        _CardFlutterStrength("Leaf Card Flutter (Translate Mode)", Range(0.0, 1.5)) = 0.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "TransparentCutout"
            "Queue" = "AlphaTest"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        LOD 300
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            float4 _BaseMap_TexelSize;
            half4 _BaseColor;
            half _Cutoff;
            half _Smoothness;
            half _UseSharpBilinear;
            half _ExteriorDimStrength;
            half _WindStrength;
            half _WindSpeed;
            half _WindWaveScale;
            float4 _WindDirection;
            half _BendStrength;
            half4 _TranslucencyColor;
            half _TranslucencyStrength;
            half4 _GroundBlendColor;
            half _GroundBlendHeight;
            half4 _EmissionColor;
            half _SkipVfaceFlip;
            half _SwayFromVertexColor;
            half4 _InkShadowTint;
            half _InkWashStrength;
            half _GrassWaveTint;
            half _ArcBendMode;
            half _FluidBendScale;
            half _TipFlutterStrength;
            half _CardFlutterStrength;
        CBUFFER_END

        // Global uniforms outside UnityPerMaterial to preserve SRP Batcher + GPU Instancing compatibility.
        float4 _WorldOriginOffset;
        float _IndoorExteriorDim;
        float4 _FoliageInteractors[8]; // xyz = world pos, w = radius
        int _FoliageInteractorCount;

        TEXTURE2D(_FluidWindTex);
        SAMPLER(sampler_FluidWindTex);
        TEXTURE2D(_FluidWindPrevTex);
        float4 _FluidWindBounds; // xy = minXZ, zw = invSizeXZ
        float _FluidWindActive;

        TEXTURE2D(_BaseMap);
        SAMPLER(sampler_BaseMap);

        float ComputeSwayMask(float uvY, float vcolR)
        {
            return _SwayFromVertexColor > 0.5 ? saturate(vcolR) : saturate(uvY * uvY);
        }

        float2 ComputeSharpBilinearUV(float2 uv, float4 texelSize)
        {
            float2 texel = uv * texelSize.zw;
            float2 fl = floor(texel);
            float2 fr = frac(texel);
            float2 fw = max(fwidth(texel), 1e-4);
            float2 sharp = saturate((fr - 0.5) / fw + 0.5);
            return (fl + sharp) * texelSize.xy;
        }

        float3 ComputeFoliageWorldPosAndGust(
            float3 positionOS, float uvY, float swayMask, float timeSec,
            float4x4 objToWorld, bool usePrevFluid,
            out float outGust, out float2 outBendDir, out float outBendMag)
        {
            float3 rootWS = mul(objToWorld, float4(0.0, 0.0, 0.0, 1.0)).xyz;
            float3 posWS = mul(objToWorld, float4(positionOS, 1.0)).xyz;
            outGust = 0.0;
            outBendDir = float2(1.0, 0.0);
            outBendMag = 0.0;
            if (swayMask <= 1e-4 && _ArcBendMode <= 0.5) return posWS;

            float2 windDir = normalize(_WindDirection.xz + float2(1e-4, 0.0));
            float3 globalWS = posWS + _WorldOriginOffset.xyz;
            float phase = dot(globalWS.xz, windDir) * _WindWaveScale + timeSec * _WindSpeed;
            float gust = sin(phase) * 0.65 + sin(phase * 2.13 + globalWS.z * 0.37) * 0.35;
            float2 anWind = windDir * (gust * _WindStrength);

            float2 fluidUV = (rootWS.xz - _FluidWindBounds.xy) * _FluidWindBounds.zw;
            float edgeFade = saturate(min(min(fluidUV.x, 1.0 - fluidUV.x), min(fluidUV.y, 1.0 - fluidUV.y)) * 12.0) * saturate(_FluidWindActive);
            float4 fluid = float4(0.0, 0.0, 0.0, 0.0);
            if (edgeFade > 1e-3)
            {
                fluid = usePrevFluid
                    ? SAMPLE_TEXTURE2D_LOD(_FluidWindPrevTex, sampler_FluidWindTex, fluidUV, 0)
                    : SAMPLE_TEXTURE2D_LOD(_FluidWindTex, sampler_FluidWindTex, fluidUV, 0);
            }
            float2 bendXZ = lerp(anWind, fluid.xy * _FluidBendScale, edgeFade);

            int count = min(_FoliageInteractorCount, 8);
            [unroll]
            for (int i = 0; i < 8; i++)
            {
                if (i >= count) break;
                float4 inter = _FoliageInteractors[i];
                float rad = max(inter.w, 0.01);
                float3 delta = rootWS - inter.xyz;
                float dist = length(delta);
                float influence = saturate(1.0 - dist / rad);
                influence *= influence;
                float2 pushXZ = normalize(delta.xz + float2(1e-4, 1e-4));
                bendXZ += pushXZ * (influence * _BendStrength * 0.95);
            }

            float bendMag = length(bendXZ);
            float2 bendDir = bendMag > 1e-4 ? bendXZ / bendMag : windDir;
            outBendDir = bendDir;
            outBendMag = bendMag;

            if (_ArcBendMode > 0.5)
            {
                float3 relWS = posWS - rootWS;
                float h = max(relWS.y, 0.0);
                float t = saturate(uvY);
                float maxAngle = 1.22 * (1.0 - exp(-bendMag * 0.95));
                float theta = maxAngle * pow(t, 1.32);
                float arcHoriz = (theta > 1e-3) ? (h * (1.0 - cos(theta)) / theta) : (0.5 * h * theta);
                float arcVert = (theta > 1e-3) ? (h * sin(theta) / theta) : (h * (1.0 - theta * theta * 0.1666667));
                float flutterPhase = timeSec * 5.2 + dot(rootWS.xz, float2(1.73, 2.41));
                float flutterAmp = _TipFlutterStrength * (0.25 + bendMag * 0.65 + length(fluid.zw) * 0.25) * pow(t, 2.2);
                float2 perpDir = float2(-bendDir.y, bendDir.x);
                float2 flutterXZ = (bendDir * sin(flutterPhase) + perpDir * cos(flutterPhase * 1.31) * 0.55) * flutterAmp;
                float xzSquash = lerp(1.0, 0.85, saturate(theta * 0.5));
                posWS = rootWS + float3(relWS.x * xzSquash, arcVert, relWS.z * xzSquash)
                    + float3(bendDir.x * arcHoriz + flutterXZ.x, 0.0, bendDir.y * arcHoriz + flutterXZ.y);
                outGust = saturate(bendMag * 0.72 + length(fluid.zw) * 0.28) * swayMask;
            }
            else
            {
                // Whole-card sway driven by the fluid field (per-card weight baked into vertex color R).
                posWS += float3(bendXZ.x, -bendMag * 0.14, bendXZ.y) * (swayMask * 0.45);

                // Hinged card flutter: the lower leaf edge stays put while the upper edge flaps.
                // Arc-bend would tear these scattered billboard quads apart, so cards get their own
                // fan motion instead - this is what makes tree canopies read as "wind" up close.
                float cardT = saturate(uvY);
                float flapPhase = timeSec * 4.6 + dot(rootWS.xz, float2(2.13, 1.37)) + positionOS.x * 0.85;
                float flapOsc = sin(flapPhase) * 0.62 + sin(flapPhase * 1.77 + 1.3) * 0.38;
                float2 perpDir2 = float2(-bendDir.y, bendDir.x);
                float2 flap = (perpDir2 * (flapOsc * 0.8) + bendDir * 0.35)
                            * (_CardFlutterStrength * swayMask * cardT * (0.30 + bendMag * 0.55));
                posWS += float3(flap.x, 0.0, flap.y);

                outGust = saturate(bendMag * 0.5) * swayMask;
            }
            return posWS;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 normalWS   : TEXCOORD1;
                float2 uv         : TEXCOORD2;
                float  swayMask   : TEXCOORD3;
                half3  vertexSH   : TEXCOORD4;
                half   waveGust   : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);

                float swayMask = ComputeSwayMask(input.uv.y, input.color.r);
                float gustVal, bendMag; float2 bendDir;
                float3 posWS = ComputeFoliageWorldPosAndGust(
                    input.positionOS.xyz, input.uv.y, swayMask, _Time.y,
                    UNITY_MATRIX_M, false, gustVal, bendDir, bendMag);

                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                nrmWS = normalize(nrmWS + float3(bendDir.x, -0.18 * saturate(bendMag), bendDir.y) * (min(bendMag * 0.45, 0.55) * saturate(input.uv.y) * _ArcBendMode));

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = nrmWS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.swayMask = input.uv.y;
                o.waveGust = gustVal;
                o.vertexSH = SampleSHVertex(o.normalWS);
                return o;
            }

            void frag(
                Varyings input,
                half facing : VFACE,
                out half4 outColor : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float2 sampleUV = _UseSharpBilinear > 0.5
                    ? ComputeSharpBilinearUV(input.uv, _BaseMap_TexelSize)
                    : input.uv;
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, sampleUV) * _BaseColor;
                clip(tex.a - _Cutoff);

                // Root-to-ground subtle tint blend so grass & bamboo roots feel grounded
                half rootBlend = 1.0 - smoothstep(0.0, max(_GroundBlendHeight, 1e-4), input.swayMask);
                half3 albedo = lerp(tex.rgb, tex.rgb * _GroundBlendColor.rgb * 1.45, rootBlend * 0.55);

                half extMask = saturate(_IndoorExteriorDim) * _ExteriorDimStrength;
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                half signFace = _SkipVfaceFlip > 0.5 ? 1.0 : (facing >= 0.0 ? 1.0 : -1.0);
                inputData.normalWS = normalize(input.normalWS) * signFace;
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                inputData.shadowMask = half4(1, 1, 1, 1);
                inputData.bakedGI = SampleSHPixel(input.vertexSH, inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.preExposureMultiplier = GetPreExposureMultiplier();

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = albedo;
                surfaceData.alpha = 1.0;
                surfaceData.metallic = 0.0;
                surfaceData.smoothness = _Smoothness;
                surfaceData.emission = _EmissionColor.rgb;
                surfaceData.occlusion = lerp(0.72, 1.0, saturate(input.swayMask * 1.5));
                surfaceData.normalTS = half3(0, 0, 1);

                URP_LIGHT_ACCUM4 color = UniversalFragmentPBR(
                    inputData, surfaceData, false, true, false, false, true, false, true);

                Light mainLight = GetMainLight(inputData.shadowCoord, true, false);
                if (_InkWashStrength > 0.001)
                {
                    half inkLit = saturate(dot(inputData.normalWS, mainLight.direction) * 0.5 + 0.5) * lerp(0.45, 1.0, mainLight.shadowAttenuation);
                    half3 shadowCol = _InkShadowTint.rgb * albedo * 1.35;
                    color.rgb = lerp(color.rgb, lerp(shadowCol, color.rgb, smoothstep(0.18, 0.72, inkLit)), _InkWashStrength);
                }
                if (_GrassWaveTint > 0.001)
                    color.rgb += mainLight.color * albedo * (input.waveGust * _GrassWaveTint * mainLight.shadowAttenuation);

                // Fake Subsurface Scattering (backlight glow through sunlit bamboo & spirit herbs)
                if (_TranslucencyStrength > 0.001)
                {
                    half backDot = pow(saturate(dot(inputData.viewDirectionWS, -mainLight.direction)), 3.0);
                    half sss = backDot * _TranslucencyStrength * saturate(input.swayMask + 0.25) * mainLight.shadowAttenuation;
                    color.rgb += mainLight.color * _TranslucencyColor.rgb * albedo * sss;
                }

                color.rgb = ClampExposed(inputData.preExposureMultiplier * BlendDistanceFog(color.rgb, input.positionCS));
                color.rgb *= lerp(1.0, 0.72, extMask);
                outColor = half4(color.rgb, 1.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVert
            #pragma fragment ShadowFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            float3 _LightDirection;

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings ShadowVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float swayMask = ComputeSwayMask(input.uv.y, input.color.r);
                float gustVal, bendMag; float2 bendDir;
                float3 posWS = ComputeFoliageWorldPosAndGust(
                    input.positionOS.xyz, input.uv.y, swayMask, _Time.y,
                    UNITY_MATRIX_M, false, gustVal, bendDir, bendMag);
                float3 nrmWS = TransformObjectToWorldNormal(input.normalOS);
                o.positionCS = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    o.positionCS.z = min(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    o.positionCS.z = max(o.positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half4 ShadowFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            #pragma multi_compile_instancing

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float swayMask = ComputeSwayMask(input.uv.y, input.color.r);
                float gustVal, bendMag; float2 bendDir;
                float3 posWS = ComputeFoliageWorldPosAndGust(
                    input.positionOS.xyz, input.uv.y, swayMask, _Time.y,
                    UNITY_MATRIX_M, false, gustVal, bendDir, bendMag);
                o.positionCS = TransformWorldToHClip(posWS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            half DepthFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; UNITY_VERTEX_INPUT_INSTANCE_ID };

            Varyings DNVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float swayMask = ComputeSwayMask(input.uv.y, input.color.r);
                float gustVal, bendMag; float2 bendDir;
                float3 posWS = ComputeFoliageWorldPosAndGust(
                    input.positionOS.xyz, input.uv.y, swayMask, _Time.y,
                    UNITY_MATRIX_M, false, gustVal, bendDir, bendMag);
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            void DNFrag(
                Varyings input,
                half facing : VFACE,
                out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                half smoothnessOut = 0.0;
                #if defined(_WRITE_SMOOTHNESS)
                    smoothnessOut = _Smoothness;
                #endif
                half3 nrm = normalize(input.normalWS) * (_SkipVfaceFlip > 0.5 ? 1.0 : (facing >= 0.0 ? 1.0 : -1.0));
                outNormalWS = half4(PackNormalWSToTexture(nrm), smoothnessOut);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex MVVert
            #pragma fragment MVFrag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/MotionVectorsCommon.hlsl"

            struct Attributes
            {
                float4 positionOS  : POSITION;
                float2 uv          : TEXCOORD0;
                float4 color       : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS                 : SV_POSITION;
                float4 positionCSNoJitter         : TEXCOORD0;
                float4 previousPositionCSNoJitter : TEXCOORD1;
                float2 uv                         : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings MVVert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float swayMask = ComputeSwayMask(input.uv.y, input.color.r);
                float g0, g1, bm0, bm1; float2 bd0, bd1;
                float3 currWS = ComputeFoliageWorldPosAndGust(
                    input.positionOS.xyz, input.uv.y, swayMask, _Time.y,
                    UNITY_MATRIX_M, false, g0, bd0, bm0);
                float3 prevWS = ComputeFoliageWorldPosAndGust(
                    input.positionOS.xyz, input.uv.y, swayMask, _Time.y - unity_DeltaTime.x,
                    UNITY_PREV_MATRIX_M, true, g1, bd1, bm1);

                o.positionCS = TransformWorldToHClip(currWS);
                o.positionCSNoJitter = mul(_NonJitteredViewProjMatrix, float4(currWS, 1.0));
                o.previousPositionCSNoJitter = mul(_PrevViewProjMatrix, float4(prevWS, 1.0));
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }

            float4 MVFrag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a * _BaseColor.a - _Cutoff);
                return float4(CalcNdcMotionVectorFromCsPositions(input.positionCSNoJitter, input.previousPositionCSNoJitter), 0.0, 0.0);
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}

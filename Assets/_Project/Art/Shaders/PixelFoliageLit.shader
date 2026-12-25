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
        CBUFFER_END

        // Global uniforms outside UnityPerMaterial to preserve SRP Batcher + GPU Instancing compatibility.
        float4 _WorldOriginOffset;
        float _IndoorExteriorDim;
        float4 _FoliageInteractors[8]; // xyz = world pos, w = radius
        int _FoliageInteractorCount;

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

        float3 ComputeFoliageDisplacementWS(float3 posWS, float weight, float timeSec)
        {
            if (weight <= 1e-4) return float3(0.0, 0.0, 0.0);

            float3 globalWS = posWS + _WorldOriginOffset.xyz;
            float2 windDir = normalize(_WindDirection.xz + float2(1e-4, 0.0));
            float phase = dot(globalWS.xz, windDir) * _WindWaveScale + timeSec * _WindSpeed;
            float gust = sin(phase) * 0.65 + sin(phase * 2.13 + globalWS.z * 0.37) * 0.35;
            float3 disp = float3(windDir.x, 0.0, windDir.y) * (gust * _WindStrength * weight);
            disp.y -= abs(gust) * _WindStrength * 0.18 * weight;

            // Player / flying sword / sword-qi radial bending
            int count = min(_FoliageInteractorCount, 8);
            [unroll]
            for (int i = 0; i < 8; i++)
            {
                if (i >= count) break;
                float4 inter = _FoliageInteractors[i];
                float rad = max(inter.w, 0.01);
                float3 delta = posWS - inter.xyz;
                float dist = length(delta);
                float influence = saturate(1.0 - dist / rad);
                influence *= influence;
                float2 pushXZ = normalize(delta.xz + float2(1e-4, 1e-4));
                disp.xz += pushXZ * (influence * _BendStrength * weight);
                disp.y -= influence * _BendStrength * 0.45 * weight;
            }
            return disp;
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
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                float2 wDir = normalize(_WindDirection.xz + float2(1e-4, 0.0));
                float wPhase = dot((posWS + _WorldOriginOffset.xyz).xz, wDir) * _WindWaveScale + _Time.y * _WindSpeed;
                posWS += ComputeFoliageDisplacementWS(posWS, swayMask, _Time.y);

                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.swayMask = input.uv.y;
                o.waveGust = saturate(sin(wPhase) * 0.5 + 0.5) * swayMask;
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
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS += ComputeFoliageDisplacementWS(posWS, swayMask, _Time.y);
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
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS += ComputeFoliageDisplacementWS(posWS, swayMask, _Time.y);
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
                float3 posWS = TransformObjectToWorld(input.positionOS.xyz);
                posWS += ComputeFoliageDisplacementWS(posWS, swayMask, _Time.y);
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
                float3 currWS = TransformObjectToWorld(input.positionOS.xyz);
                currWS += ComputeFoliageDisplacementWS(currWS, swayMask, _Time.y);
                float3 prevWS = mul(UNITY_PREV_MATRIX_M, input.positionOS).xyz;
                prevWS += ComputeFoliageDisplacementWS(prevWS, swayMask, _Time.y - unity_DeltaTime.x);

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

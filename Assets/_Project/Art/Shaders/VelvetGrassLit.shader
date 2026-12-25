Shader "Xianxia/URP/VelvetGrassLit"
{
    Properties
    {
        _WindDirXZ("Base Wind Direction XZ", Vector) = (0.92, 0.39, 0.0, 0.0)
        _WindWaveFreq("Ocean Wave Spatial Freq", Range(0.05, 0.6)) = 0.22
        _WindWaveSpeed("Ocean Wave Speed", Range(0.2, 5.0)) = 2.15
        _BaseBendStrength("Base Wind Bend", Range(0.0, 1.0)) = 0.28
        _FluidBendScale("Fluid Wind Bend Scale", Range(0.0, 2.5)) = 1.05
        _InteractorBend("Player/Drake/Slash Bend", Range(0.0, 2.5)) = 1.45
        _TranslucencyStrength("Backlight Glow", Range(0.0, 1.5)) = 0.38
        _ExteriorDimStrength("Exterior Dim Strength", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Opaque"
            "Queue" = "Geometry"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
        }
        LOD 300
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/_Project/Art/Shaders/MeadowStylizedCommon.hlsl"

        struct GrassInstance
        {
            float3 pos;
            float scale;
            float yaw;
            float seed;
        };

        StructuredBuffer<GrassInstance> _VelvetGrassInstances;

        CBUFFER_START(UnityPerMaterial)
            float4 _WindDirXZ;
            half _WindWaveFreq;
            half _WindWaveSpeed;
            half _BaseBendStrength;
            half _FluidBendScale;
            half _InteractorBend;
            half _TranslucencyStrength;
            half _ExteriorDimStrength;
        CBUFFER_END

        TEXTURE2D(_FluidWindTex);
        SAMPLER(sampler_FluidWindTex);
        float4 _FluidWindBounds; // xy = minXZ, zw = invSizeXZ
        float _FluidWindActive;
        float4 _FoliageInteractors[8];
        int _FoliageInteractorCount;
        float _IndoorExteriorDim;

        float3 ComputeVelvetGrassWorldPos(
            float3 posOS, float2 uv, float4 vcol, uint instanceID,
            out float outGust, out float3 outRootWS, out float outHeight01, out float outBladeSeed)
        {
            GrassInstance inst = _VelvetGrassInstances[instanceID];
            float c = cos(inst.yaw);
            float s = sin(inst.yaw);
            float3 scaled = posOS * inst.scale;
            float3 localRot = float3(scaled.x * c - scaled.z * s, scaled.y, scaled.x * s + scaled.z * c);
            outRootWS = inst.pos;
            outHeight01 = saturate(uv.y);
            outBladeSeed = frac(inst.seed + vcol.r);

            float2 windDir = normalize(_WindDirXZ.xy + float2(1e-4, 0.0));
            float phase = dot(inst.pos.xz, windDir) * _WindWaveFreq - _Time.y * _WindWaveSpeed + vcol.g * 1.1;
            float oceanWave = sin(phase) * 0.55 + sin(phase * 1.87 + inst.pos.z * 0.19) * 0.30 + 0.15;
            float2 bendXZ = windDir * (oceanWave * _BaseBendStrength + _WeatherWetness * 0.22 + _WeatherRainIntensity * 0.24);

            float2 fUV = (inst.pos.xz - _FluidWindBounds.xy) * _FluidWindBounds.zw;
            float edgeFade = saturate(min(min(fUV.x, 1.0 - fUV.x), min(fUV.y, 1.0 - fUV.y)) * 12.0) * saturate(_FluidWindActive);
            if (edgeFade > 1e-3)
            {
                float4 fluid = SAMPLE_TEXTURE2D_LOD(_FluidWindTex, sampler_FluidWindTex, fUV, 0);
                bendXZ = lerp(bendXZ, bendXZ * 0.45 + fluid.xy * _FluidBendScale, edgeFade);
            }

            int count = min(_FoliageInteractorCount, 8);
            [unroll]
            for (int i = 0; i < 8; i++)
            {
                if (i >= count) break;
                float4 inter = _FoliageInteractors[i];
                float rad = max(inter.w, 0.05);
                float3 delta = inst.pos - inter.xyz;
                float dist = length(delta);
                float inf = saturate(1.0 - dist / rad);
                inf *= inf;
                bendXZ += normalize(delta.xz + float2(1e-4, 1e-4)) * (inf * _InteractorBend);
            }

            float bendMag = length(bendXZ);
            float2 bendDir = bendMag > 1e-4 ? bendXZ / bendMag : windDir;
            float maxAngle = 1.32 * (1.0 - exp(-bendMag * 0.95));
            float theta = maxAngle * pow(outHeight01, 1.35);
            float h = max(localRot.y, 0.0);
            float arcH = (theta > 1e-3) ? (h * (1.0 - cos(theta)) / theta) : (0.5 * h * theta);
            float arcV = (theta > 1e-3) ? (h * sin(theta) / theta) : (h * (1.0 - theta * theta * 0.1666667));

            outGust = saturate(oceanWave * 0.65 + bendMag * 0.52);
            return inst.pos + float3(localRot.x + bendDir.x * arcH, arcV, localRot.z + bendDir.y * arcH);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite On

            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float3 rootWS     : TEXCOORD1;
                float3 normalWS   : TEXCOORD2;
                half   height01   : TEXCOORD3;
                half   bladeSeed  : TEXCOORD4;
                half   gustWave   : TEXCOORD5;
                half3  vertexSH   : TEXCOORD6;
            };

            Varyings vert(Attributes input, uint instanceID : SV_InstanceID)
            {
                Varyings o = (Varyings)0;
                float gust, h01, bSeed; float3 rootWS;
                float3 posWS = ComputeVelvetGrassWorldPos(input.positionOS.xyz, input.uv, input.color, instanceID, gust, rootWS, h01, bSeed);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.rootWS = rootWS;
                o.normalWS = normalize(lerp(float3(0, 1, 0), TransformObjectToWorldNormal(input.normalOS), 0.25));
                o.height01 = h01;
                o.bladeSeed = bSeed;
                o.gustWave = gust;
                o.vertexSH = SampleSHVertex(o.normalWS);
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float cloudSun = 1.0;
                half3 albedo = SampleMeadowBladeAlbedo(input.rootWS.xz + _WorldOriginOffset.xz, input.height01, input.bladeSeed, input.gustWave, _Time.y, cloudSun);

                float4 shadowCoord = TransformWorldToShadowCoord(input.positionWS, false);
                Light mainLight = GetMainLight(shadowCoord, true, false);
                half nDotL = saturate(dot(input.normalWS, mainLight.direction) * 0.45 + 0.55);
                half shadow = lerp(0.56, 1.0, mainLight.shadowAttenuation);

                half3 ambient = SampleSHPixel(input.vertexSH, input.normalWS) * lerp(0.84, 1.04, input.height01);
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half backDot = pow(saturate(dot(viewDir, -mainLight.direction)), 3.0);
                half3 sss = mainLight.color * albedo * (backDot * _TranslucencyStrength * input.height01 * mainLight.shadowAttenuation * cloudSun);

                half rootAO = lerp(0.76, 1.0, input.height01);
                half wetGrass = saturate(_WeatherWetness);
                half3 wetSheen = mainLight.color * (pow(saturate(dot(viewDir, reflect(-mainLight.direction, input.normalWS))), 8.0) * wetGrass * 0.28 * input.height01);
                half3 color = (ambient + mainLight.color * (nDotL * shadow * lerp(0.62, 1.0, cloudSun))) * albedo * lerp(1.0, 0.86, wetGrass) * rootAO + sss + wetSheen;
                color += half3(0.42, 0.50, 0.66) * (_WeatherLightningFlash * albedo);

                half extMask = saturate(_IndoorExteriorDim) * _ExteriorDimStrength;
                color = ClampExposed(GetPreExposureMultiplier() * BlendDistanceFog(color, input.positionCS));
                color *= lerp(1.0, 0.72, extMask);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings DepthVert(Attributes input, uint instanceID : SV_InstanceID)
            {
                Varyings o = (Varyings)0;
                float g, h, s; float3 r;
                o.positionCS = TransformWorldToHClip(ComputeVelvetGrassWorldPos(input.positionOS.xyz, input.uv, input.color, instanceID, g, r, h, s));
                return o;
            }
            half DepthFrag(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; };
            struct Varyings { float4 positionCS : SV_POSITION; };
            Varyings DNVert(Attributes input, uint instanceID : SV_InstanceID)
            {
                Varyings o = (Varyings)0;
                float g, h, s; float3 r;
                o.positionCS = TransformWorldToHClip(ComputeVelvetGrassWorldPos(input.positionOS.xyz, input.uv, input.color, instanceID, g, r, h, s));
                return o;
            }
            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                outNormalWS = half4(PackNormalWSToTexture(half3(0.0, 1.0, 0.0)), 0.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
    FallBack "Hidden/Universal Render Pipeline/FallbackError"
}

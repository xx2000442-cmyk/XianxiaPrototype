Shader "Xianxia/URP/BiomePropIndirectLit"
{
    Properties
    {
        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Tint", Color) = (1,1,1,1)
        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.36
        _AlphaClip("Use Alpha Clip", Float) = 1.0
        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.10
        _WindStrength("Wind Strength", Range(0.0, 1.0)) = 0.14
        _SwayFromVertexColor("Sway From Vertex Color", Float) = 1.0
        _TranslucencyStrength("Translucency Strength", Range(0.0, 1.5)) = 0.38
        _TranslucencyColor("Translucency Color", Color) = (0.76, 0.90, 0.68, 1.0)
        _InkWashStrength("Ink Wrap Strength", Range(0.0, 1.0)) = 0.38
        _InkShadowTint("Ink Shadow Tint", Color) = (0.26, 0.34, 0.40, 1.0)
        _SnowTint("Snow Tint", Color) = (0.86, 0.93, 0.98, 1.0)
        _ExteriorDimStrength("Exterior Dim Strength", Range(0.0, 1.0)) = 1.0
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" }
        LOD 300
        Cull Off

        HLSLINCLUDE
        #pragma target 4.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/_Project/Art/Shaders/MeadowStylizedCommon.hlsl"

        struct FloraInstance
        {
            float3 pos;
            float scale;
            float yaw;
            float tilt;
            float snow;
            float seed;
        };

        StructuredBuffer<FloraInstance> _FloraInstances;
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_FluidWindTex); SAMPLER(sampler_FluidWindTex);
        float4 _FluidWindBounds;
        float _FluidWindActive;
        float _IndoorExteriorDim;
        float4 _FloraAmbientSky, _FloraAmbientEq, _FloraAmbientGnd;

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor, _TranslucencyColor, _InkShadowTint, _SnowTint;
            half _Cutoff, _AlphaClip, _Smoothness, _WindStrength, _SwayFromVertexColor;
            half _TranslucencyStrength, _InkWashStrength, _ExteriorDimStrength;
        CBUFFER_END

        half3 EvalFloraAmbient(half3 nrmWS)
        {
            half3 upIrr = _FloraAmbientSky.rgb * half(0.62) + _FloraAmbientEq.rgb * half(0.38);
            half3 eqIrr = _FloraAmbientEq.rgb * half(0.50) + (_FloraAmbientSky.rgb + _FloraAmbientGnd.rgb) * half(0.25);
            half3 dnIrr = _FloraAmbientGnd.rgb * half(0.62) + _FloraAmbientEq.rgb * half(0.38);
            half y = nrmWS.y;
            return y >= 0.0 ? lerp(eqIrr, upIrr, saturate(y)) : lerp(eqIrr, dnIrr, saturate(-y));
        }

        float3 EvalFloraVertex(float3 posOS, float3 nrmOS, float2 uv, float4 vcol, uint instanceID, out float3 outNrmWS, out float outSnow)
        {
            FloraInstance inst = _FloraInstances[instanceID];
            outSnow = inst.snow;
            float cz = cos(inst.tilt), sz = sin(inst.tilt);
            float3 pT = float3(posOS.x * cz - posOS.y * sz, posOS.x * sz + posOS.y * cz, posOS.z);
            float3 nT = float3(nrmOS.x * cz - nrmOS.y * sz, nrmOS.x * sz + nrmOS.y * cz, nrmOS.z);
            float cy = cos(inst.yaw), sy = sin(inst.yaw);
            float3 pR = float3(pT.x * cy - pT.z * sy, pT.y, pT.x * sy + pT.z * cy) * inst.scale;
            outNrmWS = normalize(float3(nT.x * cy - nT.z * sy, nT.y, nT.x * sy + nT.z * cy));

            float sway = _SwayFromVertexColor > 0.5 ? saturate(vcol.r) : saturate(uv.y * uv.y);
            float2 wDir = _WeatherActive > 0.5 ? normalize(_WeatherWindVecXZ.xy + float2(1e-4, 0.0)) : float2(0.92, 0.39);
            float gust = sin(_Time.y * 1.45 + dot(inst.pos.xz + _WorldOriginOffset.xz, float2(0.18, 0.11)) + inst.seed * 6.28);
            float2 swayXZ = wDir * (gust * _WindStrength * (1.0 + _WeatherRainIntensity * 0.5));
            float2 fUV = (inst.pos.xz - _FluidWindBounds.xy) * _FluidWindBounds.zw;
            float edge = saturate(min(min(fUV.x, 1.0 - fUV.x), min(fUV.y, 1.0 - fUV.y)) * 10.0) * saturate(_FluidWindActive);
            if (edge > 1e-3) swayXZ = lerp(swayXZ, swayXZ * 0.5 + SAMPLE_TEXTURE2D_LOD(_FluidWindTex, sampler_FluidWindTex, fUV, 0).xy * 0.35, edge);
            return inst.pos + pR + float3(swayXZ.x, 0.0, swayXZ.y) * (sway * inst.scale);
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
            #pragma multi_compile _ _EXPOSURE
            #pragma multi_compile_fog
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DistanceFog.hlsl"

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; uint instanceID : SV_InstanceID; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 positionWS : TEXCOORD0; float3 normalWS : TEXCOORD1; float2 uv : TEXCOORD2; float snow : TEXCOORD3; };

            Varyings vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                float3 nWS; float sn;
                float3 posWS = EvalFloraVertex(input.positionOS.xyz, input.normalOS, input.uv, input.color, input.instanceID, nWS, sn);
                o.positionWS = posWS;
                o.positionCS = TransformWorldToHClip(posWS);
                o.normalWS = nWS;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.snow = sn;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                if (_AlphaClip > 0.5) clip(tex.a - _Cutoff);

                half3 nrmWS = normalize(input.normalWS);
                half3 albedo = tex.rgb * _BaseColor.rgb;
                half snowAmt = saturate(max(input.snow, _MeadowSeasonSnow));
                if (snowAmt > 0.01) albedo = lerp(albedo, _SnowTint.rgb, snowAmt * saturate(nrmWS.y * 0.65 + 0.35) * 0.78);

                half wet = saturate(_WeatherWetness) * (1.0 - snowAmt);
                albedo *= lerp(1.0, 0.80, wet);

                half3 sunDir = normalize(_MainLightPosition.xyz);
                half3 sunCol = _MainLightColor.rgb;
                half3 viewDir = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half ndlRaw = saturate(dot(nrmWS, sunDir));
                half ndl = lerp(ndlRaw, saturate(dot(nrmWS, sunDir) * 0.5 + 0.5), _InkWashStrength);
                half back = pow(max(saturate(dot(viewDir, -sunDir)), 1e-5), 3.0);
                half3 sss = sunCol * albedo * _TranslucencyColor.rgb * (back * _TranslucencyStrength * (1.0 - snowAmt * 0.6));

                half3 amb = EvalFloraAmbient(nrmWS) * lerp(_InkShadowTint.rgb + half3(0.55, 0.55, 0.55), half3(1, 1, 1), saturate(nrmWS.y * 0.5 + 0.5));
                half3 col = albedo * (amb + sunCol * ndl * half(0.88)) + sss;
                col += half3(0.42, 0.50, 0.65) * (_WeatherLightningFlash * albedo);
                col = BlendDistanceFog(col, input.positionCS);
                half extMask = saturate(_IndoorExteriorDim) * _ExteriorDimStrength;
                return half4(ClampExposed(GetPreExposureMultiplier() * col * lerp(1.0, 0.72, extMask)), 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DepthVert
            #pragma fragment DepthFrag
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; uint instanceID : SV_InstanceID; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };
            Varyings DepthVert(Attributes input)
            {
                Varyings o = (Varyings)0; float3 n; float s;
                o.positionCS = TransformWorldToHClip(EvalFloraVertex(input.positionOS.xyz, input.normalOS, input.uv, input.color, input.instanceID, n, s));
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            half DepthFrag(Varyings input) : SV_Target
            {
                if (_AlphaClip > 0.5) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a - _Cutoff);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex DNVert
            #pragma fragment DNFrag
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; float4 color : COLOR; uint instanceID : SV_InstanceID; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 normalWS : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings DNVert(Attributes input)
            {
                Varyings o = (Varyings)0; float3 n; float s;
                o.positionCS = TransformWorldToHClip(EvalFloraVertex(input.positionOS.xyz, input.normalOS, input.uv, input.color, input.instanceID, n, s));
                o.normalWS = n;
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                return o;
            }
            void DNFrag(Varyings input, out half4 outNormalWS : SV_Target0
                #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
                #endif
            )
            {
                if (_AlphaClip > 0.5) clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).a - _Cutoff);
                outNormalWS = half4(PackNormalWSToTexture(normalize(input.normalWS)), 0.0);
                #ifdef _WRITE_RENDERING_LAYERS
                    outRenderingLayers = EncodeMeshRenderingLayer();
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}

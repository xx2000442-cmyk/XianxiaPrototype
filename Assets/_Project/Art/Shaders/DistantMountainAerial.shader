Shader "Xianxia/URP/DistantMountainAerial"
{
    Properties
    {
        _RockColor("Peak Lit Color", Color) = (0.48, 0.57, 0.66, 1)
        _ShadeColor("Peak Shadow Color", Color) = (0.28, 0.38, 0.50, 1)
        _SummitColor("Summit Mist Color", Color) = (0.76, 0.84, 0.90, 1)
        _AerialTint("Aerial Horizon Tint", Color) = (0.64, 0.78, 0.92, 1)
        _AerialStrength("Aerial Haze Strength", Range(0.0, 1.0)) = 0.45
        _BaseMistHeight("Base Cloud Mist Y", Float) = -10.0
        _MistFalloff("Base Mist Falloff", Range(0.01, 0.25)) = 0.045
        _SummitStartY("Summit Snow/Mist Y", Float) = 42.0
    }
    SubShader
    {
        Tags { "Queue"="Geometry+10" "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            CBUFFER_START(UnityPerMaterial)
                half4 _RockColor, _ShadeColor, _SummitColor, _AerialTint;
                half _AerialStrength;
                float _BaseMistHeight, _MistFalloff, _SummitStartY;
            CBUFFER_END
            float _WeatherRainIntensity;
            float _WeatherLightningFlash;
            float _WeatherActive;
            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 posWS : TEXCOORD0; float3 nWS : TEXCOORD1; };
            Varyings vert(Attributes input)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(input.positionOS.xyz);
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.nWS = TransformObjectToWorldNormal(input.normalOS);
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                float3 N = normalize(input.nWS);
                float3 L = normalize(_MainLightPosition.xyz);
                float3 V = normalize(_WorldSpaceCameraPos - input.posWS);
                float ndl = saturate(dot(N, L) * 0.5 + 0.5);
                half3 baseCol = lerp(_ShadeColor.rgb, _RockColor.rgb, ndl);
                half3 lightClamped = min(max(_MainLightColor.rgb, half3(0.24, 0.28, 0.38)), half3(0.95, 0.92, 0.88));
                half3 sunLit = baseCol * lerp(half3(0.68, 0.74, 0.84), lightClamped, 0.78);
                float rim = pow(1.0 - saturate(dot(N, V)), 3.0) * saturate(dot(L, -V) * 0.5 + 0.5);
                sunLit += lightClamped * (rim * 0.20);
                float summitT = smoothstep(_SummitStartY, _SummitStartY + 42.0, input.posWS.y);
                half3 col = lerp(sunLit, _SummitColor.rgb * max(unity_FogColor.rgb * 0.95, half3(0.22, 0.28, 0.38)), summitT * 0.42);
                float baseMist = exp(-max(input.posWS.y - _BaseMistHeight, 0.0) * _MistFalloff);
                col = lerp(col, unity_FogColor.rgb, saturate(baseMist * 0.85));
                half3 aerialTarget = lerp(_AerialTint.rgb, unity_FogColor.rgb, 0.55);
                half aerial = lerp(_AerialStrength, min(0.84, _AerialStrength + 0.30), saturate(_WeatherRainIntensity));
                col = lerp(col, aerialTarget, aerial);
                col += half3(0.35, 0.44, 0.62) * (_WeatherLightningFlash * 0.38);
                return half4(col, 1.0);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask 0
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vertD
            #pragma fragment fragD
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; };
            V vertD(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); return o; }
            half4 fragD(V i) : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex vertDN
            #pragma fragment fragDN
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/PackNormalsTexture.hlsl"
            struct A { float4 pos : POSITION; float3 n : NORMAL; };
            struct V { float4 pos : SV_POSITION; float3 nWS : TEXCOORD0; };
            V vertDN(A i) { V o; o.pos = TransformObjectToHClip(i.pos.xyz); o.nWS = TransformObjectToWorldNormal(i.n); return o; }
            half4 fragDN(V i) : SV_Target { return half4(PackNormalWSToTexture(normalize(i.nWS)), 0.0); }
            ENDHLSL
        }
    }
    FallBack Off
}
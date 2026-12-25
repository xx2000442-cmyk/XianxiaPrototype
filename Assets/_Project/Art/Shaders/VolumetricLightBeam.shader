Shader "Xianxia/URP/VolumetricLightBeam"
{
    Properties
    {
        _Color("Beam Color", Color) = (1.0, 0.90, 0.72, 0.14)
        _Softness("Edge Softness", Range(0.05, 0.5)) = 0.35
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "ForwardUnlit"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Softness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings vert(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                o.uv = input.uv;
                return o;
            }

            half4 frag(Varyings input) : SV_Target
            {
                half edgeX = smoothstep(0.0, _Softness, input.uv.x) * smoothstep(0.0, _Softness, 1.0 - input.uv.x);
                half edgeY = smoothstep(0.0, 0.25, input.uv.y) * smoothstep(0.0, 0.55, 1.0 - input.uv.y);
                half alpha = _Color.a * edgeX * edgeY;
                return half4(_Color.rgb, alpha);
            }
            ENDHLSL
        }
    }
}

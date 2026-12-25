Shader "Hidden/Xianxia/URP/InteractOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }

        Pass
        {
            Name "OutlineMask"
            ZTest Always
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertMask
            #pragma fragment FragMask
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings VertMask(Attributes input)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                return o;
            }

            half4 FragMask(Varyings input) : SV_Target { return half4(1, 1, 1, 1); }
            ENDHLSL
        }

        Pass
        {
            Name "OutlineComposite"
            ZTest Always
            ZWrite Off
            Cull Off
            ColorMask RGB
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex VertComp
            #pragma fragment FragComp
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D_X(_OutlineMaskTex);
            SAMPLER(sampler_OutlineMaskTex);
            float4 _OutlineTexelSize;
            half4 _OutlineColor;

            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings VertComp(uint vertexID : SV_VertexID)
            {
                Varyings o;
                o.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                o.uv = GetFullScreenTriangleTexCoord(vertexID);
                return o;
            }

            half4 FragComp(Varyings input) : SV_Target
            {
                half c = SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv).r;
                if (c > 0.5) clip(-1.0);

                float2 stepUV = _OutlineTexelSize.xy * 2.2;
                half n = 0.0;
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2( stepUV.x, 0)).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2(-stepUV.x, 0)).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2(0,  stepUV.y)).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2(0, -stepUV.y)).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2( stepUV.x,  stepUV.y) * 0.72).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2(-stepUV.x,  stepUV.y) * 0.72).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2( stepUV.x, -stepUV.y) * 0.72).r);
                n = max(n, SAMPLE_TEXTURE2D_X(_OutlineMaskTex, sampler_OutlineMaskTex, input.uv + float2(-stepUV.x, -stepUV.y) * 0.72).r);
                if (n < 0.5) clip(-1.0);
                return _OutlineColor;
            }
            ENDHLSL
        }
    }
    FallBack Off
}

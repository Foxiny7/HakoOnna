// 符纸烧掉时盖在纸面上的一层：火线（发亮的橙色边）和火线前面烤焦的一圈。
// 纸本身用 URP Lit + Alpha Clip，按同一张“先后顺序”贴图的 A 通道被吃掉；这一层只画还没烧到、但离火线很近的地方。
// 不受光、不受雾（只在烧的 2–3 秒里、近处看得到）。由 HakoOnna.Art.OfudaSeal 驱动 _Burn。
Shader "HakoOnna/BurnEdge"
{
    Properties
    {
        _BurnMap ("Burn order (A)", 2D) = "white" {}
        _Burn ("Burn", Range(-0.3, 1)) = 0
        _EmberWidth ("Ember width", Range(0.001, 0.2)) = 0.03
        _CharWidth ("Char width", Range(0.001, 0.4)) = 0.13
        [HDR] _EmberColor ("Ember", Color) = (4, 1.1, 0.15, 1)
        _CharColor ("Char", Color) = (0.02, 0.015, 0.01, 1)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" }

        Pass
        {
            Name "BurnEdge"
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Back
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BurnMap);
            SAMPLER(sampler_BurnMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BurnMap_ST;
                half4 _EmberColor;
                half4 _CharColor;
                half _Burn;
                half _EmberWidth;
                half _CharWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half order = SAMPLE_TEXTURE2D(_BurnMap, sampler_BurnMap, input.uv).a;
                half d = order - _Burn;                 // < 0：已经烧掉
                clip(d);
                half ember = 1.0h - smoothstep(0.0h, _EmberWidth, d);
                half charred = 1.0h - smoothstep(_EmberWidth, _CharWidth, d);
                half3 color = lerp(_CharColor.rgb, _EmberColor.rgb, ember * ember);
                return half4(color, saturate(max(charred * 0.92h, ember)));
            }
            ENDHLSL
        }
    }
    Fallback Off
}

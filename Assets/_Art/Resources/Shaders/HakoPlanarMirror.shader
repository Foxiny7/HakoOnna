// 镜子（PlanarReflections 运行时换上，原材质 MD_MirrorOld）。
// 正在做反射的那一面：按屏幕坐标取反射贴图（u 左右翻回来），乘上旧镜子贴图的斑。
// 别的镜面、太远的：暗色的旧玻璃。受雾。
Shader "HakoOnna/PlanarMirror"
{
    Properties
    {
        _BaseMap ("Old mirror (stains)", 2D) = "white" {}
        _Tint ("Reflection tint", Color) = (.86, .9, .88, 1)
        _Dark ("Unlit glass", Color) = (.018, .021, .024, 1)
        _Stain ("Stain strength", Range(0, 1)) = .55
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_HakoReflTex); SAMPLER(sampler_HakoReflTex);
        float4 _HakoReflPlane, _HakoReflCentre;
        float _HakoReflFade;

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _Tint, _Dark;
            half _Stain;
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
            float3 positionWS : TEXCOORD1;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
            return output;
        }

        // 这个像素在不在正在做反射的那一面上（0–1）。
        half OnActive(float3 positionWS)
        {
            float off = abs(dot(_HakoReflPlane.xyz, positionWS) + _HakoReflPlane.w);
            float reach = distance(positionWS, _HakoReflCentre.xyz);
            return (off < .03 && reach < _HakoReflCentre.w) ? saturate(_HakoReflFade) : 0;
        }
        ENDHLSL

        Pass
        {
            Name "Mirror"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            half4 Frag(Varyings input) : SV_Target
            {
                half3 stain = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                half clear = lerp(1, saturate(dot(stain, half3(.3333, .3333, .3333)) * 1.7), _Stain);
                float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
                half3 reflection = SAMPLE_TEXTURE2D(_HakoReflTex, sampler_HakoReflTex, float2(1 - screen.x, screen.y)).rgb;
                half shown = OnActive(input.positionWS);
                half3 colour = lerp(_Dark.rgb, reflection * _Tint.rgb, shown) * clear + _Dark.rgb * (1 - clear);
                float viewZ = -TransformWorldToView(input.positionWS).z;
                colour = MixFog(colour, ComputeFogFactorZ0ToFar(max(viewZ - _ProjectionParams.y, 0)));
                return half4(colour, 1);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth
            #pragma multi_compile_instancing
            half4 FragDepth(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragNormals
            #pragma multi_compile_instancing
            half4 FragNormals(Varyings input) : SV_Target
            {
                float3 normal = normalize(cross(ddy(input.positionWS), ddx(input.positionWS)));
                return half4(normal, 0);
            }
            ENDHLSL
        }
    }
}

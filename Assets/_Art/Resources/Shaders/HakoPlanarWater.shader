// 水面（PlanarReflections 运行时换上，原材质 MD_WaterDark：近乎全黑的光滑面，夜里没有东西可反射，看上去一团黑）。
// 正在做反射的那一面：反射贴图，取样的位置被很慢的水纹轻轻推开；越斜着看反射越强（菲涅尔），正着往下看也留三成多。
// 另外加月光（主光）在水纹上的碎高光。别的水面：深色的水加一点夜空的颜色。受雾。
Shader "HakoOnna/PlanarWater"
{
    Properties
    {
        _Deep ("Water colour", Color) = (.012, .02, .022, 1)
        _Sky ("Night sky on still water", Color) = (.03, .045, .07, 1)
        _Tint ("Reflection tint", Color) = (.8, .9, .92, 1)
        _Ripple ("Ripple strength", Range(0, .03)) = .006
        _Straight ("Reflection looking straight down", Range(0, 1)) = .34
        _Murk ("Murk lit by lamps", Color) = (.1, .15, .11, 1)
        _Glint ("Lamp glint", Range(0, 2)) = .6
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

        TEXTURE2D(_HakoReflTex); SAMPLER(sampler_HakoReflTex);
        float4 _HakoReflPlane, _HakoReflCentre;
        float _HakoReflFade;

        CBUFFER_START(UnityPerMaterial)
            half4 _Deep, _Sky, _Tint, _Murk;
            half _Ripple, _Straight, _Glint;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
            output.positionCS = TransformWorldToHClip(output.positionWS);
            return output;
        }

        half OnActive(float3 positionWS)
        {
            float off = abs(dot(_HakoReflPlane.xyz, positionWS) + _HakoReflPlane.w);
            float reach = distance(positionWS, _HakoReflCentre.xyz);
            return (off < .03 && reach < _HakoReflCentre.w) ? saturate(_HakoReflFade) : 0;
        }

        // 两层方向不同的慢水纹，合成水面法线在 xz 上的偏移。
        float2 Ripples(float2 at)
        {
            float t = _Time.y;
            float2 a = float2(cos(at.x * 3.1 + at.y * 1.7 + t * .45), sin(at.x * 1.3 - at.y * 2.9 + t * .38));
            float2 b = float2(sin(at.x * 7.3 - at.y * 5.1 - t * .6), cos(at.x * 6.1 + at.y * 8.3 + t * .52));
            return a * .65 + b * .35;
        }
        ENDHLSL

        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT

            half4 Frag(Varyings input) : SV_Target
            {
                float2 ripple = Ripples(input.positionWS.xz);
                float3 normal = normalize(float3(ripple.x * .06, 1, ripple.y * .06));
                float3 view = normalize(GetWorldSpaceViewDir(input.positionWS));
                half facing = saturate(dot(normal, view));
                half fresnel = lerp(_Straight, 1, pow(1 - facing, 3));

                float2 screen = GetNormalizedScreenSpaceUV(input.positionCS);
                float2 uv = float2(1 - screen.x, screen.y) + ripple * _Ripple;
                half3 reflection = SAMPLE_TEXTURE2D(_HakoReflTex, sampler_HakoReflTex, uv).rgb * _Tint.rgb;
                half shown = OnActive(input.positionWS);
                half3 mirrored = lerp(_Sky.rgb, reflection, shown);
                half3 colour = lerp(_Deep.rgb, mirrored, fresnel);

                // 月光在水纹上的碎高光。
                Light moon = GetMainLight();
                float3 halfway = normalize(moon.direction + view);
                colour += moon.color * pow(saturate(dot(normal, halfway)), 220) * .5;

                // 手电和灯照在水上：浑水被照亮一点（发绿），水纹上有灯的碎高光。
                #if defined(_ADDITIONAL_LIGHTS)
                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normal;
                inputData.viewDirectionWS = view;
                inputData.normalizedScreenSpaceUV = screen;
                uint pixelLightCount = GetAdditionalLightsCount();
                LIGHT_LOOP_BEGIN(pixelLightCount)
                    Light lamp = GetAdditionalLight(lightIndex, inputData.positionWS, half4(1, 1, 1, 1));
                    half3 lit = lamp.color * (lamp.distanceAttenuation * lamp.shadowAttenuation);
                    float3 between = normalize(lamp.direction + view);
                    colour += lit * (_Murk.rgb * (saturate(dot(normal, lamp.direction)) * .75 + .25)
                        + pow(saturate(dot(normal, between)), 320) * _Glint);
                LIGHT_LOOP_END
                #endif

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
            half4 FragNormals(Varyings input) : SV_Target { return half4(0, 1, 0, 0); }
            ENDHLSL
        }
    }
}

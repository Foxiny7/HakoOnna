// 钥匙的闪光（V1.4 §3.2）：钥匙铁的部分上方闪一个四角星。
// 2026-12-01 用户先选了“金属高光一闪”（整把钥匙的铁亮一下），看过预览以后改成：“能不能不钥匙全闪 闪一个 四角星就好了”。
// 一个朝着镜头的方片，星星在 shader 里画（十字两道细光 + 中间一个亮点 + 一圈很淡的光晕），不用贴图。加法混合。
// 大小：半径 _WorldSize 米，但在屏幕上不小于 _MinPixels、不大于 _MaxPixels（按 1080 高换算的半径像素），
// 所以 12 m 外也是一颗看得见的小星星（游戏里的雾很浓、bloom 很弱）。
// 往镜头方向提 _Lift + _LiftPerMetre × 距离 米，免得被钥匙和它前面的地面挡掉（12 m 处提 3.1 m）；
// 所以挡没挡住主要靠 KeyGlint 的射线判断（看的人、手电到星星之间有没有东西），这里的深度测试只挡离镜头更近的东西。
// 雾：亮点比普通表面更能穿雾，按雾透过率的 _FogPierce 次方衰减（12 m 处透过率 1.6%，星星还剩约 35%）。
// 方片的中心就是这个物体的原点（KeyGlint 放在钥匙铁的部分上方）。由 HakoOnna.Art.KeyGlint 用 MaterialPropertyBlock 驱动 _Strength、_Scale、_Angle。
Shader "HakoOnna/KeyGlint"
{
    Properties
    {
        [HDR] _GlintColor ("Glint", Color) = (1, 0.95, 0.85, 1)
        _Strength ("Strength", Range(0, 20)) = 0
        _Scale ("Scale (animation)", Range(0, 1.5)) = 1
        _Angle ("Angle (radians)", Float) = 0
        _WorldSize ("Radius in metres", Range(0.01, 0.3)) = 0.05
        _MinPixels ("Min radius (pixels at 1080p)", Range(1, 60)) = 13
        _MaxPixels ("Max radius (pixels at 1080p)", Range(4, 200)) = 50
        _RayWidth ("Ray width", Range(0.005, 0.2)) = 0.035
        _Lift ("Lift toward camera (m)", Range(0, 0.5)) = 0.1
        _LiftPerMetre ("Extra lift per metre of distance", Range(0, 0.5)) = 0.25
        _FogPierce ("Fog pierce (transmittance ^ this)", Range(0.1, 1)) = 0.25
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "KeyGlint"
            Tags { "LightMode" = "UniversalForward" }
            Blend One One
            ZWrite Off
            ZTest LEqual
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _GlintColor;
                half _Strength;
                half _Scale;
                float _Angle;
                float _WorldSize;
                float _MinPixels;
                float _MaxPixels;
                half _RayWidth;
                float _Lift;
                float _LiftPerMetre;
                half _FogPierce;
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
                float fogCoord : TEXCOORD1;
                float px : TEXCOORD2;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
                float3 centre = TransformObjectToWorld(float3(0.0, 0.0, 0.0));
                float3 toCam = _WorldSpaceCameraPos - centre;
                float dist = max(length(toCam), 1e-4);
                // 往镜头方向提：远处贴着地面看过去时，星星下半截在屏幕上压着的是更近的地面，提得不够会被挡掉
                centre += toCam / dist * min(_Lift + _LiftPerMetre * dist, dist * 0.5);
                float4 cs = TransformWorldToHClip(centre);
                // 半径（像素）：真实大小换成像素，夹在最小、最大之间，再乘动画的缩放
                float k = _ScreenParams.y / 1080.0;
                float px = _WorldSize * 0.5 * _ScreenParams.y * abs(UNITY_MATRIX_P._m11) / max(dist, 1e-4);
                px = clamp(px, _MinPixels * k, _MaxPixels * k) * _Scale;
                float2 corner = input.uv * 2.0 - 1.0;
                float s, c;
                sincos(_Angle, s, c);
                float2 r = float2(corner.x * c - corner.y * s, corner.x * s + corner.y * c);
                cs.xy += r * px * 2.0 / _ScreenParams.xy * cs.w;
                output.positionCS = cs;
                output.uv = corner;
                output.fogCoord = ComputeFogFactor(cs.z);
                output.px = max(px, 1.0);
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.uv;
                float2 a = abs(p);
                float rr = dot(p, p);
                // 十字两道光：中间粗、往两头变细变暗
                // 光线至少 1 个像素宽，远处的小星星不会断成点
                float w = max((float)_RayWidth, 0.9 / input.px);
                float rayX = exp(-(a.y * a.y) / (w * w * (1.0 - a.x) * (1.0 - a.x) + 1e-5)) * pow(saturate(1.0 - a.x), 1.6);
                float rayY = exp(-(a.x * a.x) / (w * w * (1.0 - a.y) * (1.0 - a.y) + 1e-5)) * pow(saturate(1.0 - a.y), 1.6);
                float core = exp(-rr / 0.006);
                float glow = exp(-rr / 0.05) * 0.35;
                float star = max(rayX, rayY) + core + glow;
                float fog = MixFogColor(float3(1.0, 1.0, 1.0), float3(0.0, 0.0, 0.0), input.fogCoord).r;
                float pierce = pow(max(saturate(fog), 1e-4), (float)_FogPierce);
                half3 color = _GlintColor.rgb * (half)(_Strength * star * pierce);
                return half4(color, 0.0h);
            }
            ENDHLSL
        }
    }
    Fallback Off
}

// Words that something has been eating (UI proposal 11.7): a UI Toolkit filter on the title, the headings and the
// words to choose. Patches of each are gone, with a soft bitten edge, and the patches breathe: a little more is
// lost, then it comes back. _Amount 1 is fully worn, 0 whole (the chosen entry heals), above 2 nothing is left
// (the logo starts there and prints in); _Seed gives each element
// its own patches and _Scale sizes them to its letters (small words get small bites, or they could not be read);
// _Phase is the time in seconds (GameMenu sets all four every frame).
Shader "Hidden/Hako/MenuErode"
{
    Properties
    {
        _MainTex ("Texture", 2D) = "white" {}
        _Phase ("Phase", Float) = 0
        _Amount ("Amount", Float) = 1
        _Seed ("Seed", Float) = 0
        _Scale ("Size of the patches (1 = for the title)", Float) = 1
        _Edge ("How much is eaten", Float) = 0.38
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always Blend Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _UIE_OUTPUT_LINEAR
            #include "UnityCG.cginc"
            #include "UnityUIEFilter.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Phase, _Amount, _Seed, _Scale, _Edge;

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float4 rect : TEXCOORD1;
            };

            v2f vert(FilterVertexInput v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.rect = GetFilterUVRect(GetFilterRectIndex(v));
                return o;
            }

            float hash(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p);
                f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x),
                            lerp(hash(i + float2(0, 1)), hash(i + float2(1, 1)), f.x), f.y);
            }

            float fbm(float2 p)
            {
                return noise(p) * .5 + noise(p * 2.03 + 17.1) * .3 + noise(p * 4.11 + 3.7) * .2;
            }

            float4 frag(v2f i) : SV_Target
            {
                float4 col = tex2D(_MainTex, i.uv);
                float2 size = max(i.rect.zw / _MainTex_TexelSize.xy, 1);
                float2 pixel = (i.uv - i.rect.xy) / i.rect.zw * size;
                // Lengths follow the screen's height, as the menu's own sizes do.
                float2 p = pixel / (_ScreenParams.y / 1080.0);
                float t = _Phase;

                float n = fbm(p * float2(.024, .04) / max(_Scale, .1) + float2(_Seed, _Seed * .37 + t * .012));
                float edge = _Edge + .04 * sin(t * 1.3 + _Seed);
                // Less worn = a lower edge: fewer and smaller bites, not fainter ones.
                float kept = saturate((n - (edge - (1 - clamp(_Amount, 0, 3)) * .5)) * 9);
                col *= kept;    // premultiplied: colour and alpha go together

                #if defined(_UIE_OUTPUT_LINEAR)
                col.rgb = GammaToLinearSpace(col.rgb);
                #endif
                return col;
            }
            ENDCG
        }
    }
}

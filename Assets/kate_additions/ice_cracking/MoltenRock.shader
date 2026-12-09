// Unlit URP shader with three states driven by two progress values:
//   _AppearProgress 0 -> 1 : transparent  -> black rock   (noisy dissolve-in)
//   _MeltProgress   0 -> 1 : black rock   -> molten rock  (glowing cracks, then spreading flowing lava)
// Driven by MoltenRockController.cs, where you set the start/end time of each transition.
Shader "Custom/MoltenRock"
{
    Properties
    {
        [Header(Black Rock)]
        _RockColor      ("Rock Color", Color) = (0.06, 0.055, 0.05, 1)
        _RockTex        ("Rock Texture (optional)", 2D) = "white" {}
        _RockVariation  ("Rock Variation", Range(0, 1)) = 0.5
        _NoiseScale     ("Pattern Scale", Float) = 2

        [Header(Appear Transparent to Rock)]
        _AppearSoftness ("Appear Softness (1 = plain fade)", Range(0.02, 1)) = 0.25
        [HDR] _AppearEdgeColor ("Appear Edge Glow", Color) = (0, 0, 0, 1)

        [Header(Molten)]
        [HDR] _LavaDark ("Lava Cool", Color) = (0.5, 0.03, 0.0, 1)
        [HDR] _LavaMid  ("Lava Warm", Color) = (2.0, 0.45, 0.02, 1)
        [HDR] _LavaHot  ("Lava Hot",  Color) = (3.0, 2.0, 0.6, 1)
        _CrackScale     ("Crack Density", Float) = 3
        _CrackWidth     ("Crack Width", Range(0.005, 0.3)) = 0.08
        _CrustAmount    ("Floating Crust", Range(0, 1)) = 0.5
        _FlowSpeed      ("Flow Speed", Float) = 0.15

        [Header(Set automatically by MoltenRockController)]
        _AppearProgress ("Appear Progress", Range(0, 1)) = 1
        _MeltProgress   ("Melt Progress", Range(0, 1)) = 0
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        Cull Back

        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_RockTex);
            SAMPLER(sampler_RockTex);

            CBUFFER_START(UnityPerMaterial)
                float4 _RockColor;
                float4 _RockTex_ST;
                float  _RockVariation;
                float  _NoiseScale;
                float  _AppearSoftness;
                float4 _AppearEdgeColor;
                float4 _LavaDark;
                float4 _LavaMid;
                float4 _LavaHot;
                float  _CrackScale;
                float  _CrackWidth;
                float  _CrustAmount;
                float  _FlowSpeed;
                float  _AppearProgress;
                float  _MeltProgress;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float3 positionOS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // ---------- noise helpers ----------
            float3 hash33(float3 p)
            {
                p = float3(dot(p, float3(127.1, 311.7,  74.7)),
                           dot(p, float3(269.5, 183.3, 246.1)),
                           dot(p, float3(113.5, 271.9, 124.6)));
                return frac(sin(p) * 43758.5453123);
            }

            float valueNoise(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3.0 - 2.0 * f);
                float n000 = hash33(i + float3(0,0,0)).x, n100 = hash33(i + float3(1,0,0)).x;
                float n010 = hash33(i + float3(0,1,0)).x, n110 = hash33(i + float3(1,1,0)).x;
                float n001 = hash33(i + float3(0,0,1)).x, n101 = hash33(i + float3(1,0,1)).x;
                float n011 = hash33(i + float3(0,1,1)).x, n111 = hash33(i + float3(1,1,1)).x;
                return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                            lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
            }

            float fbm(float3 p)
            {
                float v = 0.0, a = 0.5;
                [unroll] for (int o = 0; o < 4; o++)
                {
                    v += a * valueNoise(p);
                    p = p * 2.03 + 11.7;
                    a *= 0.5;
                }
                return v / 0.9375;   // normalise to roughly 0..1
            }

            float voronoiEdge(float3 x)
            {
                float3 n = floor(x);
                float3 f = frac(x);

                float3 mr = 0;
                float  md = 8.0;
                [unroll] for (int k = -1; k <= 1; k++)
                [unroll] for (int j = -1; j <= 1; j++)
                [unroll] for (int i = -1; i <= 1; i++)
                {
                    float3 g = float3(i, j, k);
                    float3 r = g + hash33(n + g) - f;
                    float  d = dot(r, r);
                    if (d < md) { md = d; mr = r; }
                }

                md = 8.0;
                [unroll] for (int k2 = -1; k2 <= 1; k2++)
                [unroll] for (int j2 = -1; j2 <= 1; j2++)
                [unroll] for (int i2 = -1; i2 <= 1; i2++)
                {
                    float3 g = float3(i2, j2, k2);
                    float3 r = g + hash33(n + g) - f;
                    float3 diff = r - mr;
                    if (dot(diff, diff) > 0.00001)
                        md = min(md, dot(0.5 * (mr + r), normalize(diff)));
                }
                return md;
            }

            float3 lavaRamp(float h)
            {
                return h < 0.5 ? lerp(_LavaDark.rgb, _LavaMid.rgb, h * 2.0)
                               : lerp(_LavaMid.rgb,  _LavaHot.rgb, h * 2.0 - 1.0);
            }

            // ---------- shader ----------
            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv         = TRANSFORM_TEX(v.uv, _RockTex);
                o.positionOS = v.positionOS.xyz;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 p = i.positionOS * _NoiseScale;
                float  t = _Time.y * _FlowSpeed;

                // ---- 1. appear: transparent -> rock (noisy dissolve, softness 1 = even fade) ----
                float s = max(_AppearSoftness, 0.02);
                float appearN = fbm(p * 0.8 + 3.1);
                float alpha = saturate((_AppearProgress * (1.0 + s) - appearN) / s);
                clip(alpha - 0.002);   // fully transparent pixels write nothing (no invisible occluder)

                // ---- 2. black rock ----
                float  rockN = fbm(p * 2.0);
                float3 rock  = _RockColor.rgb * lerp(1.0 - _RockVariation, 1.0 + _RockVariation, rockN)
                             * SAMPLE_TEXTURE2D(_RockTex, sampler_RockTex, i.uv).rgb;

                // ---- 3. molten ----
                float melt = saturate(_MeltProgress);

                // a) glowing cracks open first (0 -> ~0.35)
                float crackW    = _CrackWidth * saturate(melt * 3.0);
                float crackEdge = voronoiEdge(p * _CrackScale / _NoiseScale * 1.5);
                float cracks    = crackW > 0.0001 ? 1.0 - smoothstep(crackW * 0.5, crackW, crackEdge) : 0.0;

                // b) molten pools spread across the surface (~0.25 -> 1)
                float stage   = saturate((melt - 0.25) / 0.75);
                float meltN   = fbm(p * 1.2 + 7.1);
                float pools   = saturate((stage * 1.3 - meltN) / 0.3);

                // c) dark crust plates drifting on the lava, fading as it gets hotter
                float crustN  = fbm(p * 3.0 + float3(t * 0.6, t * 0.2, 0));
                float crust   = smoothstep(0.5, 0.62, crustN) * _CrustAmount * (1.0 - saturate((melt - 0.6) / 0.4));

                float molten  = saturate(max(cracks, pools * (1.0 - crust)));

                // flowing heat pattern, getting hotter overall as melt rises
                float flow = fbm(p * 1.5 + float3(0, -t, t * 0.5));
                float heat = saturate(flow * 0.8 + melt * 0.45 - 0.15 + cracks * 0.2);
                float3 lava = lavaRamp(heat);

                float3 col = lerp(rock, lava, molten);

                // optional glow on the dissolving edge while appearing
                float edge = (alpha > 0.0 && alpha < 1.0) ? 1.0 - abs(alpha * 2.0 - 1.0) : 0.0;
                col += _AppearEdgeColor.rgb * edge;

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}

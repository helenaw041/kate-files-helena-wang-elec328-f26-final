// Unlit URP ice-crack shader.
// Cracks spread outward from a world-space origin, a main fracture runs from the
// origin to the hole, and a jagged hole opens at a second world-space point.
// Driven by IceCrackController.cs (it sets the positions and progress values).
Shader "Custom/IceCrack"
{
    Properties
    {
        [Header(Base Material)]
        _BaseMap       ("Base Texture", 2D) = "white" {}
        _BaseColor     ("Base Color", Color) = (1, 1, 1, 1)
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull (Off = both sides)", Float) = 2

        [Header(Cracks)]
        [HDR] _CrackColor ("Crack Color", Color) = (0.75, 0.95, 1.6, 1)
        _CellScale     ("Crack Density (cells per metre)", Float) = 2
        _CrackWidth    ("Crack Width", Range(0.002, 0.2)) = 0.04
        _FineCracks    ("Fine Crack Amount", Range(0, 1)) = 0.6
        _EdgeNoise     ("Jagged Front", Range(0, 0.5)) = 0.15

        [Header(Main Fracture Origin to Hole)]
        _MainCrackWidth  ("Main Fracture Width (m)", Range(0, 0.3)) = 0.06
        _MainCrackWobble ("Main Fracture Wobble (m)", Range(0, 1)) = 0.25

        [Header(Hole)]
        _HoleRadius    ("Hole Radius (m)", Float) = 0.5
        _HoleNoise     ("Hole Jaggedness", Range(0, 1)) = 0.5
        _HoleRimWidth  ("Hole Rim Width (m)", Range(0, 0.5)) = 0.08
        [HDR] _HoleRimColor ("Hole Rim Color", Color) = (1, 1.3, 1.8, 1)

        [Header(Frost)]
        _FrostColor    ("Frost Tint", Color) = (0.8, 0.92, 1, 1)
        _FrostStrength ("Frost Strength", Range(0, 1)) = 0.35

        [Header(Set automatically by IceCrackController)]
        _CrackProgress ("Crack Progress", Range(0, 1)) = 0
        _HoleProgress  ("Hole Progress", Range(0, 1)) = 0
        _CrackOrigin   ("Crack Origin (world)", Vector) = (0, 0, 0, 0)
        _HoleCenter    ("Hole Center (world)", Vector) = (0, 0, 0, 0)
        _MaxRadius     ("Max Radius (world)", Float) = 5
    }

    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "RenderPipeline"="UniversalPipeline" "Queue"="AlphaTest" }
        Cull [_Cull]

        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _BaseColor;
                float  _Cull;
                float4 _CrackColor;
                float  _CellScale;
                float  _CrackWidth;
                float  _FineCracks;
                float  _EdgeNoise;
                float  _MainCrackWidth;
                float  _MainCrackWobble;
                float  _HoleRadius;
                float  _HoleNoise;
                float  _HoleRimWidth;
                float4 _HoleRimColor;
                float4 _FrostColor;
                float  _FrostStrength;
                float  _CrackProgress;
                float  _HoleProgress;
                float4 _CrackOrigin;
                float4 _HoleCenter;
                float  _MaxRadius;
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
                float3 positionWS : TEXCOORD1;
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

            // Distance to the nearest 3D Voronoi cell border (the crack lines)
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

            float crackLine(float dist, float width)
            {
                if (width <= 0.0001) return 0.0;
                return 1.0 - smoothstep(width * 0.5, width, dist);
            }

            // ---------- shader ----------
            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.uv         = TRANSFORM_TEX(v.uv, _BaseMap);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float3 p = i.positionWS;
                float3 A = _CrackOrigin.xyz;
                float3 H = _HoleCenter.xyz;

                // ---- hole: cut a jagged opening (discard pixels inside it) ----
                float holeR  = max(_HoleRadius, 1e-3);
                float holeOn = step(0.001, _HoleProgress);
                float dh = length(p - H)
                         + (valueNoise(p * (3.0 / holeR)) - 0.5) * _HoleNoise * holeR;
                float r  = holeR * _HoleProgress;
                clip(holeOn > 0.5 ? dh - r : 1.0);

                // ---- crack front spreading from the origin ----
                float d = length(p - A) / max(_MaxRadius, 1e-4);
                d += (valueNoise(p * _CellScale * 0.75) - 0.5) * _EdgeNoise;

                float front   = _CrackProgress * (1.0 + _EdgeNoise + 0.15);
                float reveal  = saturate((front - d) / 0.15);                     // main cracks
                float reveal2 = saturate((front - d - 0.2) / 0.2) * _FineCracks;  // fine cracks follow

                float3 q = p * _CellScale;
                float crack1 = crackLine(voronoiEdge(q),              _CrackWidth * reveal);
                float crack2 = crackLine(voronoiEdge(q * 3.0 + 17.0), _CrackWidth * 0.5 * reveal2);

                // ---- main fracture running from origin to the hole ----
                float3 AB = H - A;
                float  len2 = max(dot(AB, AB), 1e-6);
                float3 jitter = float3(valueNoise(p * 4.0),
                                       valueNoise(p * 4.0 + 31.7),
                                       valueNoise(p * 4.0 + 57.3)) - 0.5;
                float3 pj = p + jitter * _MainCrackWobble;
                float  t  = saturate(dot(pj - A, AB) / len2);
                float  dl = length(pj - (A + t * AB));
                float  mainCrack = crackLine(dl, _MainCrackWidth * saturate(reveal * 3.0));

                // ---- extra fractures and glowing rim around the hole ----
                float near   = holeOn * saturate(1.0 - (dh - r) / (holeR * 1.5));
                float crack3 = crackLine(voronoiEdge(q * 2.0 + 5.3), _CrackWidth * 0.8 * near);
                float rim    = holeOn * (1.0 - smoothstep(r, r + _HoleRimWidth, dh));

                float crack = saturate(crack1 + crack2 + crack3 + mainCrack);

                // ---- colour ----
                half4  baseCol = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv) * _BaseColor;
                float3 col = lerp(baseCol.rgb, _FrostColor.rgb, saturate(reveal + near) * _FrostStrength);
                col = lerp(col, _CrackColor.rgb, crack);
                col = lerp(col, _HoleRimColor.rgb, rim);

                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}

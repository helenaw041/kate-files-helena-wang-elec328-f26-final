// Unlit URP procedural backdrop for a Quad (UVs 0..1). Full sequence:
//   black -> sunrise over backlit mountains -> pan down to the ground -> transparent (live scene shows)
//   -> fade back in to the blue ground -> pan back up -> sunset -> black
// Driven by SunriseSceneController.cs.
Shader "Custom/SunriseScene"
{
    Properties
    {
        [Header(Sky Colors)]
        _NightColor  ("Night", Color) = (0, 0, 0, 1)
        _DawnLow     ("Dawn Horizon", Color) = (0.55, 0.12, 0.08, 1)
        _DawnHigh    ("Dawn Top", Color) = (0.12, 0.04, 0.22, 1)
        _GoldLow     ("Golden Horizon", Color) = (1.0, 0.55, 0.18, 1)
        _GoldHigh    ("Golden Top", Color) = (0.55, 0.30, 0.55, 1)
        _DayLow      ("Morning Horizon", Color) = (1.0, 0.85, 0.60, 1)
        _DayHigh     ("Morning Top", Color) = (0.45, 0.70, 0.95, 1)

        [Header(Sun)]
        [HDR] _SunColor ("Sun Color", Color) = (3.0, 1.8, 0.8, 1)
        _SunX        ("Sun X Position (0-1)", Range(0, 1)) = 0.55
        _SunSize     ("Sun Size", Range(0.01, 0.3)) = 0.07
        _SunRiseHeight ("Sun Final Height Above Ground", Range(0, 0.7)) = 0.35

        [Header(Mountains)]
        _FarMountain  ("Far Mountains", Color) = (0.28, 0.18, 0.35, 1)
        _NearMountain ("Near Mountains", Color) = (0.06, 0.04, 0.08, 1)
        [HDR] _RimColor ("Backlight Rim", Color) = (2.5, 1.2, 0.4, 1)
        _RimWidth     ("Rim Width", Range(0.001, 0.05)) = 0.012
        _MountainScale  ("Mountain Width Frequency", Float) = 3
        _MountainHeight ("Mountain Height", Range(0.05, 0.6)) = 0.3
        _MountainSeed   ("Mountain Shape Seed", Float) = 0

        [Header(Ground)]
        _GroundColor ("Ground Color", Color) = (0.337, 0.957, 0.980, 1)   // #56F4FA
        _GroundLevel ("Ground Level (0-1 up the quad)", Range(0, 0.8)) = 0.3
        _PanDistance ("Pan Distance", Range(0.1, 2)) = 0.75

        [Header(Set automatically by SunriseSceneController)]
        _Sunrise     ("Sun Amount", Range(0, 1)) = 0
        _Pan         ("Pan", Range(0, 1)) = 0
        _Fade        ("Fade to Transparent", Range(0, 1)) = 0
        _Black       ("Fade to Black", Range(0, 1)) = 0
        _Aspect      ("Aspect (width/height)", Float) = 1
    }

    SubShader
    {
        Tags { "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "Queue"="Transparent+100" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "Unlit"
            Tags { "LightMode"="UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _NightColor, _DawnLow, _DawnHigh, _GoldLow, _GoldHigh, _DayLow, _DayHigh;
                float4 _SunColor;
                float  _SunX, _SunSize, _SunRiseHeight;
                float4 _FarMountain, _NearMountain, _RimColor;
                float  _RimWidth, _MountainScale, _MountainHeight, _MountainSeed;
                float4 _GroundColor;
                float  _GroundLevel, _PanDistance;
                float  _Sunrise, _Pan, _Fade, _Black, _Aspect;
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
                UNITY_VERTEX_OUTPUT_STEREO
            };

            // ---------- 1D noise for mountain ridges ----------
            float hash11(float n) { return frac(sin(n * 127.1) * 43758.5453); }

            float noise1(float x)
            {
                float i = floor(x);
                float f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(hash11(i), hash11(i + 1.0), f);
            }

            float fbm1(float x)
            {
                float v = 0.0, a = 0.5;
                [unroll] for (int o = 0; o < 5; o++) { v += a * noise1(x); x = x * 2.07 + 13.1; a *= 0.5; }
                return v / 0.96875;
            }

            float ridged1(float x)
            {
                float v = 0.0, a = 0.5;
                [unroll] for (int o = 0; o < 5; o++)
                {
                    float n = 1.0 - abs(noise1(x) * 2.0 - 1.0);
                    v += a * n * n;
                    x = x * 2.03 + 7.7;
                    a *= 0.5;
                }
                return v / 0.96875;
            }

            // ---------- sky colour (s = 0 night ... 1 full morning) ----------
            float3 skyColor(float s, float t)
            {
                float3 low, high;
                if (s < 0.35)
                {
                    float k = s / 0.35;
                    low  = lerp(_NightColor.rgb, _DawnLow.rgb,  k);
                    high = lerp(_NightColor.rgb, _DawnHigh.rgb, k * k);
                }
                else if (s < 0.7)
                {
                    float k = (s - 0.35) / 0.35;
                    low  = lerp(_DawnLow.rgb,  _GoldLow.rgb,  k);
                    high = lerp(_DawnHigh.rgb, _GoldHigh.rgb, k);
                }
                else
                {
                    float k = (s - 0.7) / 0.3;
                    low  = lerp(_GoldLow.rgb,  _DayLow.rgb,  k);
                    high = lerp(_GoldHigh.rgb, _DayHigh.rgb, k);
                }
                return lerp(low, high, pow(saturate(t), 0.6));
            }

            Varyings vert (Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float s  = saturate(_Sunrise);
                float x  = i.uv.x;
                float sy = i.uv.y - saturate(_Pan) * _PanDistance;   // scene height; panning moves the view down
                float aa = max(fwidth(sy), 1e-4);
                float light = smoothstep(0.0, 0.6, s);

                // ---- sky ----
                float skyT = (sy - _GroundLevel) / max(1.0 - _GroundLevel, 1e-3);
                float3 col = skyColor(s, skyT);

                // ---- sun (rises as s goes up, sets as s goes down) ----
                float  sunY = lerp(_GroundLevel - 0.15, _GroundLevel + _SunRiseHeight, s);
                float2 d    = float2((x - _SunX) * _Aspect, sy - sunY);
                float  dist = length(d);
                float  disc = 1.0 - smoothstep(_SunSize * 0.9, _SunSize, dist);
                float  glow = exp(-dist * 6.0);
                col += _SunColor.rgb * (glow * 0.6 + disc) * smoothstep(0.05, 0.3, s);

                // ---- backlit mountains ----
                float mx    = x * _MountainScale + _MountainSeed * 17.3;
                float hFar  = _GroundLevel + 0.06 + _MountainHeight * 0.9  * fbm1(mx + 3.7);
                float hNear = _GroundLevel + 0.01 + _MountainHeight * 0.75 * ridged1(mx * 0.8 + 11.3);

                float farMask  = saturate((hFar  - sy) / aa);
                float nearMask = saturate((hNear - sy) / aa);

                float sunSide = saturate(1.0 - abs(x - _SunX) * _Aspect * 0.8);
                float rimFar  = farMask  * (1.0 - smoothstep(0.0, _RimWidth, hFar  - sy)) * sunSide * light * 0.5;
                float rimNear = nearMask * (1.0 - smoothstep(0.0, _RimWidth, hNear - sy)) * sunSide * light;

                col = lerp(col, _FarMountain.rgb  * light + _RimColor.rgb * rimFar,  farMask);
                col = lerp(col, _NearMountain.rgb * light + _RimColor.rgb * rimNear, nearMask);

                // ---- ground ----
                float groundMask  = saturate((_GroundLevel - sy) / aa);
                float groundLight = saturate(light * 0.25 + saturate(_Pan));
                col = lerp(col, _GroundColor.rgb * groundLight, groundMask);

                // ---- transparency, then black ----
                float alpha = 1.0 - saturate(_Fade);
                col   = lerp(col, 0.0, saturate(_Black));
                alpha = lerp(alpha, 1.0, saturate(_Black));

                return half4(col, alpha);
            }
            ENDHLSL
        }
    }
}
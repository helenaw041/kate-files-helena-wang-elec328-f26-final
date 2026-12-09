// Custom Function file for the Ice Crack Shader Graph.
// In the Custom Function node: Type = File, Source = this file, Name = IceCrack
// Inputs (in this order): PosOS (Vector3), Progress, CellScale, CrackWidth,
//                         FineCracks, EdgeNoise (Float), Center (Vector3), MaxRadius (Float)
// Outputs: Crack (Float), Reveal (Float)

#ifndef ICE_CRACK_NOISE_INCLUDED
#define ICE_CRACK_NOISE_INCLUDED

float3 IC_Hash33(float3 p)
{
    p = float3(dot(p, float3(127.1, 311.7,  74.7)),
               dot(p, float3(269.5, 183.3, 246.1)),
               dot(p, float3(113.5, 271.9, 124.6)));
    return frac(sin(p) * 43758.5453123);
}

float IC_ValueNoise(float3 p)
{
    float3 i = floor(p);
    float3 f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    float n000 = IC_Hash33(i + float3(0,0,0)).x, n100 = IC_Hash33(i + float3(1,0,0)).x;
    float n010 = IC_Hash33(i + float3(0,1,0)).x, n110 = IC_Hash33(i + float3(1,1,0)).x;
    float n001 = IC_Hash33(i + float3(0,0,1)).x, n101 = IC_Hash33(i + float3(1,0,1)).x;
    float n011 = IC_Hash33(i + float3(0,1,1)).x, n111 = IC_Hash33(i + float3(1,1,1)).x;
    return lerp(lerp(lerp(n000, n100, f.x), lerp(n010, n110, f.x), f.y),
                lerp(lerp(n001, n101, f.x), lerp(n011, n111, f.x), f.y), f.z);
}

// Distance to the nearest 3D Voronoi cell border (the crack lines)
float IC_VoronoiEdge(float3 x)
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
        float3 r = g + IC_Hash33(n + g) - f;
        float  d = dot(r, r);
        if (d < md) { md = d; mr = r; }
    }

    md = 8.0;
    [unroll] for (int k2 = -1; k2 <= 1; k2++)
    [unroll] for (int j2 = -1; j2 <= 1; j2++)
    [unroll] for (int i2 = -1; i2 <= 1; i2++)
    {
        float3 g = float3(i2, j2, k2);
        float3 r = g + IC_Hash33(n + g) - f;
        float3 diff = r - mr;
        if (dot(diff, diff) > 0.00001)
            md = min(md, dot(0.5 * (mr + r), normalize(diff)));
    }
    return md;
}

float IC_CrackLine(float edgeDist, float width)
{
    if (width <= 0.0001) return 0.0;
    return 1.0 - smoothstep(width * 0.5, width, edgeDist);
}

void IceCrack_float(float3 PosOS, float Progress, float CellScale, float CrackWidth,
                    float FineCracks, float EdgeNoise, float3 Center, float MaxRadius,
                    out float Crack, out float Reveal)
{
    float radius = max(MaxRadius, 1e-4);

    // Distance from the centre (0 = centre, 1 = edge of object), with a jagged front
    float d = length(PosOS - Center) / radius;
    d += (IC_ValueNoise(PosOS * 3.0 / radius) - 0.5) * EdgeNoise;

    // Crack front sweeps outward as Progress goes 0 -> 1
    float front   = Progress * (1.0 + EdgeNoise + 0.15);
    float reveal  = saturate((front - d) / 0.15);                    // main cracks
    float reveal2 = saturate((front - d - 0.2) / 0.2) * FineCracks;  // fine cracks follow

    float3 q = PosOS / radius;                                        // pattern scales with the object
    float crack1 = IC_CrackLine(IC_VoronoiEdge(q * CellScale),              CrackWidth * reveal);
    float crack2 = IC_CrackLine(IC_VoronoiEdge(q * CellScale * 3.0 + 17.0), CrackWidth * 0.5 * reveal2);

    Crack  = saturate(crack1 + crack2);
    Reveal = reveal;
}

void IceCrack_half(half3 PosOS, half Progress, half CellScale, half CrackWidth,
                   half FineCracks, half EdgeNoise, half3 Center, half MaxRadius,
                   out half Crack, out half Reveal)
{
    float c, r;
    IceCrack_float(PosOS, Progress, CellScale, CrackWidth, FineCracks, EdgeNoise, Center, MaxRadius, c, r);
    Crack = c; Reveal = r;
}

#endif

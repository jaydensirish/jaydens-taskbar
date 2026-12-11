// Liquid glass shape over a captured backdrop. ps_3_0, compiled at startup with D3DCompile.
// All lengths are in DIPs of the effect's input (C0.xy is its size).

sampler2D Input : register(s0); // blurred backdrop (the layer's own content)
sampler2D Sharp : register(s1); // sharp backdrop

float4 C0 : register(c0); // size.x, size.y, antialias width, sheen strength
float4 C1 : register(c1); // center.x, center.y, half.x, half.y
float4 C2 : register(c2); // corner radius, bevel width, refraction, blur mix
float4 C3 : register(c3); // tint rgb, tint amount
float4 C4 : register(c4); // light dir x, y, rim strength, sheen x
float4 C5 : register(c5); // glow rgb, glow strength
float4 C6 : register(c6); // ripple x, y, progress 0..1, strength
float4 C7 : register(c7); // shadow, opacity, saturation, chroma
float4 C8 : register(c8); // has backdrop (0/1)

float sdBox(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + r;
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

float2 boxNormal(float2 p, float2 b, float r)
{
    float2 q = abs(p) - b + r;
    float2 corner = normalize(max(q, 0.0001));
    float2 side = q.x > q.y ? float2(1.0, 0.0) : float2(0.0, 1.0);
    float2 n = (q.x > 0.0 && q.y > 0.0) ? corner : side;
    return n * (p < 0.0 ? -1.0 : 1.0);
}

float3 backdrop(float2 px, float2 dir, float off, float ch)
{
    float2 inv = 1.0 / C0.xy;
    float4 ur = float4((px + dir * (off + ch)) * inv, 0.0, 0.0);
    float4 ug = float4((px + dir * off) * inv, 0.0, 0.0);
    float4 ub = float4((px + dir * (off - ch)) * inv, 0.0, 0.0);
    float3 s = float3(tex2Dlod(Sharp, ur).r, tex2Dlod(Sharp, ug).g, tex2Dlod(Sharp, ub).b);
    float3 b = float3(tex2Dlod(Input, ur).r, tex2Dlod(Input, ug).g, tex2Dlod(Input, ub).b);
    return lerp(s, b, C2.w);
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 px = uv * C0.xy;
    float2 p = px - C1.xy;
    float r = min(C2.x, min(C1.z, C1.w));
    float d = sdBox(p, C1.zw, r);

    // outside: soft drop shadow plus the beat-glow halo
    float ds = max(sdBox(p - float2(0.0, 4.0), C1.zw, r), 0.0);
    float sf = saturate(1.0 - ds / 18.0);
    float sh = C7.x * sf * sf;
    float halo = C5.w * exp(-max(d, 0.0) / 9.0) * 0.55;
    float4 outside = float4(C5.rgb * halo, sh + halo - sh * halo);

    float aa = C0.z;
    if (d > aa) return outside * C7.y;

    float e = max(-d, 0.0);                  // depth inside the edge
    float t = saturate(1.0 - e / C2.y);      // 1 at the rim, 0 past the bevel
    float h = 1.0 - sqrt(1.0 - t * t);       // round bevel profile
    float2 n = boxNormal(p, C1.zw, r);       // outward normal

    // ripple ring
    float2 rp = px - C6.xy;
    float rl = length(rp) + 0.001;
    float rq = (rl - C6.z * 160.0) / 14.0;
    float ring = C6.w * (1.0 - C6.z) * exp(-rq * rq);

    // edge lensing pulls in what is just outside the shape
    float2 disp = n * (C2.z * h) + (rp / rl) * ring * 7.0;
    float dl = length(disp) + 0.0001;
    float2 dir = disp / dl;
    float ch = C7.w * h * 2.0 + ring * 1.5;

    float3 col = C3.rgb;
    if (C8.x > 0.5)
    {
        col = backdrop(px, dir, dl, ch);
        float l = dot(col, float3(0.299, 0.587, 0.114));
        col = lerp(float3(l, l, l), col, C7.z);
    }
    col = lerp(col, C3.rgb, C3.a);

    // light: bright rim facing the light, faint rim opposite, bevel shading, sheen band
    float facing = dot(n, C4.xy);
    float rimMask = saturate(1.0 - e / 1.6);
    float rim = rimMask * ((0.25 + 0.75 * saturate(facing)) + saturate(-facing) * 0.35) * C4.z;
    float bevel = h * (0.16 * saturate(facing) - 0.08 * saturate(-facing));
    float sx = (px.x - C4.w) / 70.0;
    float sheen = C0.w * exp(-sx * sx) * saturate(0.5 - p.y / (2.0 * C1.w)) * 0.22;
    col += rim + bevel + sheen + ring * 0.12;
    col += C5.rgb * C5.w * (rimMask * 0.9 + h * 0.35);

    float cover = saturate(0.5 - d / aa);
    float a = lerp(0.8, 1.0, C8.x);
    float4 inside = float4(saturate(col) * a, a);
    return lerp(outside, inside, cover) * C7.y;
}

// Glass-tinted icons: recolors an icon to one color, keeping its shading. ps_2_0.
sampler2D Input : register(s0);
float4 Tint : register(c0); // rgb = color, a = amount

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float4 c = tex2D(Input, uv);
    float3 s = c.rgb / max(c.a, 0.002);
    float l = dot(s, float3(0.299, 0.587, 0.114));
    float3 m = Tint.rgb * (0.65 + 0.35 * l);
    return float4(lerp(s, m, Tint.a) * c.a, c.a);
}

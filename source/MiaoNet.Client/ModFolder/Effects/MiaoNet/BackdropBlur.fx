#define DECLARE_TEXTURE(Name, index) \
    texture Name: register(t##index); \
    sampler Name##Sampler: register(s##index)

#define SAMPLE_TEXTURE(Name, texCoord) tex2D(Name##Sampler, texCoord)

uniform float2 TexelSize;
uniform float2 Direction;
uniform float Radius;

DECLARE_TEXTURE(text, 0);

float4 BlurPixelShader(float4 inColor : COLOR0, float2 uv : TEXCOORD0) : COLOR0
{
    float2 offset = TexelSize * Direction * Radius;
    float4 color = SAMPLE_TEXTURE(text, uv) * 0.2270270270;
    color += (SAMPLE_TEXTURE(text, uv + offset * 1.3846153846) + SAMPLE_TEXTURE(text, uv - offset * 1.3846153846)) * 0.3162162162;
    color += (SAMPLE_TEXTURE(text, uv + offset * 3.2307692308) + SAMPLE_TEXTURE(text, uv - offset * 3.2307692308)) * 0.0702702703;
    color *= inColor;
    return color;
}

technique Blur
{
    pass pass0
    {
        PixelShader = compile ps_3_0 BlurPixelShader();
    }
}

// PS1 look for the whole screen (URP Full Screen Pass): the image is cut into big pixels (a few hundred lines tall)
// and its colors reduced to a few levels per channel with an ordered dither, like the console's 15-bit output.
// Driven by globals set by the PS1Effect component (off when no scene sets them: _PS1Strength = 0)
Shader "AmidstDoubts/PS1Screen"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "PS1Screen"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            // 0 = off (image untouched), 1 = full effect
            float _PS1Strength;
            // Screen lines of the "console" resolution (240 on PS1)
            float _PS1Lines;
            // Levels per color channel (32 on PS1)
            float _PS1ColorSteps;
            // 0 = plain banding, 1 = full ordered dither between levels
            float _PS1Dither;

            // 4x4 Bayer matrix, 0..1
            float Bayer4(uint2 p)
            {
                const float m[16] = { 0, 8, 2, 10, 12, 4, 14, 6, 3, 11, 1, 9, 15, 7, 13, 5 };
                return (m[(p.y & 3) * 4 + (p.x & 3)] + 0.5) / 16.0;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                float4 original = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
                if (_PS1Strength <= 0.0)
                {
                    return original;
                }

                // Big pixels: every block of the screen takes the color at its center
                float2 screen = _BlitTexture_TexelSize.zw;
                float block = max(1.0, round(screen.y / max(_PS1Lines, 1.0)));
                float2 cell = floor(uv * screen / block);
                float2 blockUV = (cell + 0.5) * block / screen;
                float3 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, blockUV).rgb;

                // Fewer colors, in perceptual (sRGB) space, with the dither offset decided per big pixel
                float3 srgb = LinearToSRGB(saturate(color));
                float steps = max(_PS1ColorSteps - 1.0, 1.0);
                float dither = (Bayer4((uint2)cell) - 0.5) * _PS1Dither;
                srgb = floor(srgb * steps + 0.5 + dither) / steps;
                float3 result = SRGBToLinear(saturate(srgb));

                return float4(lerp(original.rgb, result, _PS1Strength), original.a);
            }
            ENDHLSL
        }
    }
}

// PS1 full-screen post-process (URP FullScreenPassRendererFeature, PS1Effect.mat).
// Keeps the property references of the old "PS1_PostProcess" shadergraph so the material keeps its values.
// Inspector labels use "Label|Tooltip" (drawn by PS1PostProcessGUI).

Shader "Hidden/Custom/PS1PostProcessHLSL"
{
    Properties
    {
        [Toggle] _EnableEffect              ("Enable Effect|Master switch. Off = clean image.", Float) = 1

        [Header(Pixelation and Warp)]
        _PixelSize                          ("Pixel Rows|Rows of the low-res grid (not the pixel size). Higher = less pixelated. 0 = off. The PS1 ran at 240.", Float) = 256
        _Softness                           ("Upscale Softness|How the low-res image is scaled to the screen. 0 = hard blocks, 1 = smooth like a composite TV.", Range(0, 1)) = 0
        _JitterResolution                   ("Coarse Pixel Grid|Second, static pixel grid applied before Pixel Rows (not a jitter). The lower of the two wins. 0 = off.", Float) = 0
        _WarpStrength                       ("Warp Strength|CRT tube bulge and horizontal wobble.", Range(0, 3)) = 0.1
        _WarpIntensity                      ("Warp Intensity|Amplitude of the horizontal wobble.", Range(0, 0.01)) = 0.0018
        [Toggle] _ClampWarpEdges            ("Clamp Warp Edges|Keeps the warp inside the frame. Off = edge pixels stretch.", Float) = 1

        [Header(Dither)]
        [Toggle] _EnableDither              ("Enable Dither", Float) = 1
        _DitherStrength                     ("Dither Strength|Blend between the clean image (0) and the full reduced palette (1).", Range(0, 1)) = 0.5
        _DitherLevels                       ("Color Levels|Levels per channel, with a 4x4 ordered dither. The PS1 had 32 (15-bit color).", Range(2, 32)) = 4

        [Header(Scanlines)]
        [Toggle] _EnableScanlines           ("Enable Scanlines", Float) = 1
        _ScanlineIntensity                  ("Scanline Intensity|Depth of the dark bands. Spec 6.10 asks for 0.06.", Range(0, 1)) = 0.06
        _ScanlineCount                      ("Scanline Count|Lines per screen height.", Float) = 240

        [Header(Chromatic Aberration)]
        [Toggle] _EnableChromaticAberration ("Enable Chromatic Aberration", Float) = 1
        _ChromaticAberrationOffset          ("CA Radial Offset|Radial R/B split in UV, zero at the center. GlitchController pulses this one.", Range(0, 0.02)) = 0
        _ChromaticAberrationPixels          ("CA Horizontal Pixels|Even horizontal R/B split, in pixels of a 1080p screen (scales with resolution).", Range(0, 20)) = 0
    }

    CustomEditor "PS1PostProcessGUI"

    HLSLINCLUDE
    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

    CBUFFER_START(UnityPerMaterial)
        float  _EnableEffect;
        float  _PixelSize;
        float  _WarpStrength;
        float  _WarpIntensity;
        float  _JitterResolution;
        float  _ClampWarpEdges;
        float  _Softness;

        float  _EnableDither;
        float  _DitherStrength;
        float  _DitherLevels;

        float  _EnableScanlines;
        float  _ScanlineIntensity;
        float  _ScanlineCount;

        float  _EnableChromaticAberration;
        float  _ChromaticAberrationOffset;
        float  _ChromaticAberrationPixels;
    CBUFFER_END

    static const float BayerMatrix4x4[16] =
    {
         0.0/16.0,  8.0/16.0,  2.0/16.0, 10.0/16.0,
        12.0/16.0,  4.0/16.0, 14.0/16.0,  6.0/16.0,
         3.0/16.0, 11.0/16.0,  1.0/16.0,  9.0/16.0,
        15.0/16.0,  7.0/16.0, 13.0/16.0,  5.0/16.0
    };

    // Indexed by PSX pixel, not screen pixel. "& 3" also handles the negative indices at the edges.
    float BayerSample(float2 pixelCoord)
    {
        int2 p = int2(floor(pixelCoord)) & 3;
        return BayerMatrix4x4[p.y * 4 + p.x];
    }

    float2 ApplyWarp(float2 uv)
    {
        float2 centered = uv - 0.5;
        float warp = 1.0 + dot(centered, centered) * _WarpStrength;
        centered.x += sin(uv.y * 100.0 + _Time.y) * _WarpIntensity * _WarpStrength;
        float2 warped = centered * warp + 0.5;
        return _ClampWarpEdges > 0.5 ? saturate(warped) : warped;
    }

    float2 ApplyCoarseGrid(float2 uv)
    {
        if (_JitterResolution < 0.001) return uv;
        float aspect = _ScreenParams.x / _ScreenParams.y;
        float2 res = float2(_JitterResolution * aspect, _JitterResolution);
        return floor(uv * res) / res;
    }

    // Ordered dither to N levels per channel. Levels are spaced in gamma 2.2 (linear spacing crushes
    // the darks to black); the pattern picks between the two neighbours by the LINEAR fraction, so the
    // average brightness is kept (picking in gamma makes the darks milky).
    half3 ApplyDither(half3 color, float2 psxPixel)
    {
        float steps = max(_DitherLevels, 2.0) - 1.0;
        float3 c = saturate((float3)color);
        float3 lo = floor(pow(c, 1.0 / 2.2) * steps) / steps;
        float3 hi = min(lo + 1.0 / steps, 1.0);
        float3 loLin = pow(lo, 2.2);
        float3 hiLin = pow(hi, 2.2);
        float3 t = saturate((c - loLin) / max(hiLin - loLin, 1e-5));
        float3 pick = step(BayerSample(psxPixel) + 0.5 / 16.0, t);
        half3 posterized = (half3)lerp(loLin, hiLin, pick);
        return lerp(color, posterized, _DitherStrength);
    }

    half3 ApplyChromaticAberration(float2 uv)
    {
        float2 offset = (uv - 0.5) * _ChromaticAberrationOffset;
        float aspect = _ScreenParams.x / _ScreenParams.y;
        offset.x += _ChromaticAberrationPixels / (1080.0 * aspect);

        half r = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv + offset).r;
        half g = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv).g;
        half b = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv - offset).b;
        return half3(r, g, b);
    }

    // One pixel of the low-res image: colour at its centre (with CA) + dither by its index.
    half3 SamplePsxPixel(float2 uv, float2 psxPixel)
    {
        half3 color;
        if (_EnableChromaticAberration > 0.5 && (_ChromaticAberrationOffset > 0.00001 || _ChromaticAberrationPixels > 0.01))
            color = ApplyChromaticAberration(uv);
        else
            color = SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv).rgb;

        if (_EnableDither > 0.5)
            color = ApplyDither(color, psxPixel);
        return color;
    }

    // Multiplier in [1 - intensity, 1], so highlights never clip.
    half ApplyScanlines(float2 uv)
    {
        float s = sin(uv.y * _ScanlineCount * 3.14159265);
        return 1.0 - _ScanlineIntensity * (0.5 - 0.5 * s);
    }

    half4 Frag(Varyings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        float2 uv = input.texcoord;

        if (_EnableEffect < 0.5)
            return SAMPLE_TEXTURE2D(_BlitTexture, sampler_LinearClamp, uv);

        uv = ApplyWarp(uv);
        uv = ApplyCoarseGrid(uv);

        // Low-res image scaled to the screen: nearest PSX pixel, or a blend of the 4 neighbours.
        half3 color;
        if (_PixelSize < 0.001)
        {
            color = SamplePsxPixel(uv, uv * _ScreenParams.xy);
        }
        else
        {
            float aspect = _ScreenParams.x / _ScreenParams.y;
            float2 grid = float2(_PixelSize * aspect, _PixelSize);
            float2 p = uv * grid - 0.5;
            float2 i = floor(p);
            float2 f = lerp(step(0.5, p - i), p - i, _Softness);

            if (_Softness < 0.001)
            {
                float2 cell = i + f;
                color = SamplePsxPixel((cell + 0.5) / grid, cell);
            }
            else
            {
                half3 c00 = SamplePsxPixel((i + float2(0.5, 0.5)) / grid, i);
                half3 c10 = SamplePsxPixel((i + float2(1.5, 0.5)) / grid, i + float2(1, 0));
                half3 c01 = SamplePsxPixel((i + float2(0.5, 1.5)) / grid, i + float2(0, 1));
                half3 c11 = SamplePsxPixel((i + float2(1.5, 1.5)) / grid, i + float2(1, 1));
                color = lerp(lerp(c00, c10, f.x), lerp(c01, c11, f.x), f.y);
            }
        }

        if (_EnableScanlines > 0.5 && _ScanlineIntensity > 0.001)
            color *= ApplyScanlines(input.texcoord);

        return half4(color, 1.0);
    }
    ENDHLSL

    SubShader
    {
        Tags
        {
            "RenderType"     = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
        }
        LOD 100
        ZWrite Off
        ZTest Always
        Cull Off

        Pass
        {
            Name "PS1PostProcessHLSL"

            HLSLPROGRAM
            #pragma vertex   Vert
            #pragma fragment Frag
            ENDHLSL
        }
    }

    Fallback Off
}

// Screen of a main menu monitor: a picture seen through a security feed. Near black and white with
// the monitor blue, a slight flicker and grain, and static while it switches. Nothing is written on
// it. The picture and the static come per renderer from MenuMonitorScreen (MaterialPropertyBlock).
// Scanlines are left to the PS1 pass.
Shader "WIRED/Environment/Menu Monitor Feed"
{
    Properties
    {
        _FeedTex ("Picture", 2D) = "black" {}
        _Tint ("Tint", Color) = (0.541, 0.706, 0.831, 1)
        _Colour ("Original colour kept", Range(0, 1)) = 0.08
        _Brightness ("Brightness", Range(0, 4)) = 1.35
        _Flicker ("Flicker", Range(0, 0.5)) = 0.07
        _Grain ("Grain", Range(0, 0.5)) = 0.07
        _CellGrid ("Grain cells (across, down)", Vector) = (72, 61, 0, 0)
        _ScreenUVOffset ("Screen UV offset (xy)", Vector) = (-1, 0, 0, 0)
        [Toggle] _FlipX ("Mirror horizontally", Float) = 0
        [Toggle] _FlipY ("Mirror vertically", Float) = 0
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _Tint;
            float _Colour;
            float _Brightness;
            float _Flicker;
            float _Grain;
            float4 _CellGrid;
            float4 _ScreenUVOffset;
            float _FlipX;
            float _FlipY;
        CBUFFER_END

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            float2 uv : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 normalWS : TEXCOORD1;
            float2 uv : TEXCOORD0;
        };

        Varyings Vert(Attributes input)
        {
            Varyings output;
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.uv = input.uv;
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "Feed"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            TEXTURE2D(_FeedTex);

            float _FeedStatic;
            float _FeedPhase;

            // Integer hash: the float one breaks into stripes once the frame counter grows.
            float Noise(uint2 cell, uint frame)
            {
                uint h = cell.x * 374761393u + cell.y * 668265263u + frame * 2246822519u;
                h = (h ^ (h >> 13)) * 1274126177u;
                return (float)((h ^ (h >> 16)) & 0xFFFFu) / 65535.0;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = saturate(input.uv + _ScreenUVOffset.xy);
                if (_FlipX > 0.5) uv.x = 1.0 - uv.x;
                if (_FlipY > 0.5) uv.y = 1.0 - uv.y;

                float3 picture = SAMPLE_TEXTURE2D(_FeedTex, sampler_LinearClamp, uv).rgb;
                float luma = dot(picture, float3(0.2126, 0.7152, 0.0722));
                float3 colour = lerp(luma * _Tint.rgb, picture, _Colour) * _Brightness;

                uint2 cell = (uint2)floor(uv * _CellGrid.xy);
                uint frame = (uint)(_Time.y * 12.0 + _FeedPhase * 97.0);
                float grain = Noise(cell, frame);

                colour += (grain - 0.5) * _Grain;
                colour *= 1.0 - _Flicker * Noise(uint2(0u, 0u), frame);
                colour = lerp(colour, grain * _Tint.rgb, _FeedStatic);

                return float4(colour, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragDepth

            float FragDepth(Varyings input) : SV_Target { return input.positionCS.z; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormalsOnly"
            Tags { "LightMode" = "DepthNormalsOnly" }

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragNormals

            float4 FragNormals(Varyings input) : SV_Target
            {
                return float4(NormalizeNormalPerPixel(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}

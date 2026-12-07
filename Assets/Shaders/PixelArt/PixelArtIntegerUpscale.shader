Shader "Hidden/PixelArt/IntegerUpscale"
{
    Properties
    {
        _Palette ("Scene palette", 2D) = "white" {}
        [PerRendererData] _MainTex ("Game Frame", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Overlay" "RenderPipeline"="UniversalPipeline" }
        Cull Off
        ZWrite Off
        ZTest Always
        Blend Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Assets/Shaders/PixelArt/PixelCommon.hlsl"
            #include "../Feedback/PixelDither.hlsl"

            TEXTURE2D(_MainTex); TEXTURE2D(_Palette);
            float _ScenePaletteFade;
            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = input.uv;
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half3 scene = SAMPLE_TEXTURE2D(_MainTex, sampler_PointClamp, input.uv).rgb;
                if (_ScenePaletteFade <= 0) return half4(scene, 1);
                // 장면 팔레트 페이드는 640×360 논리 칸마다 같은 4×4 순서 디더(PixelDither.hlsl)로 번진다.
                float rank = PixelDitherThreshold(floor(input.uv * float2(640,360)));
                half luminance = dot(scene, half3(.2126, .7152, .0722));
                half3 night = SAMPLE_TEXTURE2D(_Palette, sampler_PointClamp, PaletteUV(14, 7)).rgb;
                half3 ink = SAMPLE_TEXTURE2D(_Palette, sampler_PointClamp, PaletteUV(luminance > .36 ? 11 : 13, 7)).rgb;
                half3 tone = lerp(scene, ink, smoothstep(rank * .70, rank * .70 + .30, saturate(_ScenePaletteFade * 1.8)));
                return half4(lerp(tone, night, smoothstep(rank * .70, rank * .70 + .30, saturate((_ScenePaletteFade - .35) / .65))), 1);
            }
            ENDHLSL
        }
    }
}

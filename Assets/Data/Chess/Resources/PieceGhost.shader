// 幽灵预览（青蛙走棋预览：跳过去的青蛙、被舌头拖走的棋子）：半透明、不受光照、不投影子。
// 2D 贴图棋子（SpriteRenderer 自动把贴图塞进 _MainTex、颜色走顶点色）和 3D 模型（PieceView 把原材质的贴图、颜色抄过来）都能用。
// 先写一遍深度（不画颜色），再半透明地画颜色：模型自己前后重叠的面不会叠出深浅不一的花纹。
// 放在 Resources 里，打包时一定会带上（代码用 Resources.Load 取）。
Shader "Saturday/Piece Ghost"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _Alpha ("Alpha", Range(0, 1)) = 0.5
        _GhostColor ("Ghost Color", Color) = (0.85, 0.95, 1, 1)
        _GhostMix ("Ghost Color Mix", Range(0, 1)) = 0.2
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        struct Attributes
        {
            float4 positionOS : POSITION;
            float2 uv : TEXCOORD0;
            half4 color : COLOR;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv : TEXCOORD0;
            half4 color : COLOR;
        };

        TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            half4 _BaseColor;
            float _Alpha;
            half4 _GhostColor;
            float _GhostMix;
            float _Cutoff;
        CBUFFER_END

        Varyings vert(Attributes input)
        {
            Varyings output;
            output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
            output.uv = TRANSFORM_TEX(input.uv, _MainTex);
            output.color = input.color;
            return output;
        }

        half4 Sample(Varyings input)
        {
            half4 color = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv) * _BaseColor * input.color;
            clip(color.a - _Cutoff);
            return color;
        }
        ENDHLSL

        Pass
        {
            Name "GhostDepth"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment fragDepth
            half4 fragDepth(Varyings input) : SV_Target
            {
                Sample(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Ghost"
            Tags { "LightMode" = "UniversalForward" }
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            half4 frag(Varyings input) : SV_Target
            {
                half4 color = Sample(input);
                color.rgb = lerp(color.rgb, _GhostColor.rgb, _GhostMix);
                color.a = _Alpha;
                return color;
            }
            ENDHLSL
        }
    }
}

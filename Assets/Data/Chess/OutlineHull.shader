// 描边用的纯色外壳：模型复制一份放大一圈，只画背面（Cull Front），原模型挡住中间，露出来的边就是轮廓。
// 规则书鼠标悬停的高光轮廓用它（RuleBookFocus）。不受光照，颜色就是 _Color。
Shader "Saturday/Outline Hull"
{
    Properties
    {
        _Color ("Color", Color) = (1, 0.85, 0.35, 1)
        // 外壳的深度往后推多远（世界单位，只改深度不改画面上的位置）。
        // 棋子这种凹凸多、前后有好几层的模型，外壳会从正面戳出来变成一道道白线；推到模型后面去，就只在轮廓外面露出来
        _DepthPush ("Depth Push", Float) = 0
    }

    SubShader
    {
        Tags { "Queue" = "Geometry" "RenderType" = "Opaque" }
        Cull Front
        ZWrite On

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half4 _Color;
            float _DepthPush;

            float4 vert(float4 vertex : POSITION) : SV_POSITION
            {
                float3 viewPos = UnityObjectToViewPos(vertex.xyz);
                float4 clip = mul(UNITY_MATRIX_P, float4(viewPos, 1));
                // 相机看向 -Z：同一个点再往远处挪 _DepthPush，只借它的深度，xy 不变
                float4 pushed = mul(UNITY_MATRIX_P, float4(viewPos.xy, viewPos.z - _DepthPush, 1));
                clip.z = pushed.z / pushed.w * clip.w;
                return clip;
            }

            half4 frag() : SV_Target
            {
                return _Color;
            }
            ENDCG
        }
    }
    Fallback Off
}

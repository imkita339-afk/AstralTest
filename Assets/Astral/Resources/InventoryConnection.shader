Shader "Hidden/Astral/Inventory Connection"
{
    Properties { _MainTex ("Connection gradient", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _StrokeRect, _StrokeAxes, _StrokeTint;

            fixed4 frag(v2f_img input) : SV_Target
            {
                float2 offset = _StrokeRect.xy + input.uv * _StrokeRect.zw;
                float2 along = _StrokeAxes.xy;
                float2 across = float2(-along.y, along.x);
                float2 uv = float2(dot(offset, along) * _StrokeAxes.z, .5 - dot(offset, across) * _StrokeAxes.w);
                clip(float4(uv, 1 - uv));
                return tex2D(_MainTex, uv) * _StrokeTint;
            }
            ENDCG
        }
    }
}

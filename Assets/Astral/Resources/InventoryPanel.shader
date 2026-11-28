Shader "Hidden/Astral/Inventory Panel"
{
    Properties { _MainTex ("Painted nebula", 2D) = "white" {} }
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
            float4 _PanelUv, _PanelTint;
            float2 _Corner;

            fixed4 frag(v2f_img input) : SV_Target
            {
                // A continuous nine-slice lookup keeps the painted rim intact at fractional HUD scales.
                float2 uv = input.uv;
                float2 start = saturate(uv / _Corner);
                float2 middle = saturate((uv - _Corner) / (1 - 2 * _Corner));
                float2 end = saturate((uv - (1 - _Corner)) / _Corner);
                float2 painted = .25 * start + .5 * middle + .25 * end;
                return tex2D(_MainTex, _PanelUv.xy + painted * _PanelUv.zw) * _PanelTint;
            }
            ENDCG
        }
    }
}

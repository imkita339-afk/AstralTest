Shader "Astral/Karax/Energy"
{
    // Ribbons of force: the claw's wall, the dash strip, beams between projections, light columns.
    // uv.x runs along the ribbon in metres, uv.y across it (0..1). _Vertical 1: uv.y is height (fades to the top).
    // _Fill lights the part of the ribbon with uv.x below it (a strip filling up during a windup).
    Properties
    {
        _Tint("Tint",Color)=(1,1,1,1)
        _Glow("Glow",Float)=1
        _Speed("Flow speed",Float)=2
        _Vertical("Vertical",Float)=0
        _Fill("Fill (metres)",Float)=1000
        _Edge("Edge sharpness",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha One
            Offset -1,-1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint;float _Glow,_Speed,_Vertical,_Fill,_Edge;
            struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 color:COLOR;};
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o; }
            float4 frag(v2f i):SV_Target
            {
                float across=_Vertical>.5 ? 1-i.uv.y : 1-abs(i.uv.y*2-1);
                float edge=_Vertical>.5 ? pow(saturate(across),1.5) : smoothstep(0,.35/_Edge,across);
                float core=_Vertical>.5 ? exp(-i.uv.y*4) : pow(saturate(across),6);
                float x=i.uv.x;
                float t=_Time.y*_Speed;
                float bands=.55+.45*sin(x*2.1-t*3.1)*sin(x*.73+t*1.3+i.uv.y*3);
                float sparks=pow(saturate(sin(x*7.3-t*5+i.uv.y*11)*sin(x*3.1+t*2.2)),12);
                float fill=x<_Fill ? 1 : .18;
                float3 rgb=_Tint.rgb*_Glow*(edge*bands*.9+core*1.6+sparks*1.2)*fill;
                float a=saturate((edge*(.35+.4*bands)+core+sparks*.6)*_Tint.a*fill)*i.color.a;
                return float4(rgb*i.color.rgb,a);
            }
            ENDCG
        }
    }
    Fallback Off
}

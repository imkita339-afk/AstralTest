Shader "Astral/Cibarius/Ground"
{
    // Flat arena marks of Cibarius: mycelium strips, spore films, the running wave, the floor notches.
    // Vertex colour tints; uv.x runs along the mark in metres, uv.y across it (0..1) for soft edges.
    // _Pulse lights a band at uv.x == _Pulse (a wave running back along a strip).
    Properties
    {
        _Tint("Tint",Color)=(1,1,1,1)
        _Glow("Glow",Float)=1
        _Pulse("Pulse position",Float)=-100
        _PulseColor("Pulse colour",Color)=(1,.72,.3,1)
        _Veins("Veins",Float)=1
        _Flow("Flow speed",Float)=.4
    }
    SubShader
    {
        Tags {"Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            Offset -1,-1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Tint,_PulseColor;float _Glow,_Pulse,_Veins,_Flow;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;float3 world:TEXCOORD2;UNITY_FOG_COORDS(1)};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color*_Tint;o.uv=v.uv;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float across=abs(i.uv.y*2-1);
                float edge=1-smoothstep(.55,1,across);
                float2 w=i.world.xz;
                // Branching veins: two sheared sine fields, sharpened.
                float v1=abs(sin(w.x*1.7+sin(w.y*1.1)*1.6+_Time.y*_Flow));
                float v2=abs(sin(w.y*2.3+sin(w.x*.9)*1.9-_Time.y*_Flow*.7));
                float veins=pow(1-min(v1,v2),6)*_Veins;
                float3 rgb=i.color.rgb*(_Glow*(.7+veins*1.4));
                float pulse=exp(-pow((i.uv.x-_Pulse)/1.1,2));
                rgb+=_PulseColor.rgb*pulse*2.4;
                float a=saturate(i.color.a*edge*(.75+veins*.5)+pulse*edge*.8);
                float4 c=float4(rgb,a);
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}

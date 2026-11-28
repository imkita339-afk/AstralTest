Shader "Astral/Nebula Orbit"
{
    Properties{_RimColor("Color",Color)=(.55,.3,1,1) _Phase("Animation",Float)=0 _Opacity("Opacity",Float)=.65}
    SubShader
    {
        Tags{"RenderType"="Transparent" "Queue"="Transparent+20"}
        Blend SrcAlpha One
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "NebulaNoise.cginc"
            float4 _RimColor;float _Phase,_Opacity;
            struct input{float4 vertex:POSITION;float2 uv:TEXCOORD0;};
            struct v2f{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(input v)
            {
                v2f o;v.vertex.y+=sin(v.uv.x*37+_Phase*.4)*.018;
                o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float angle=i.uv.x*6.2831853;
                float n=nebulaFbm(float3(cos(angle)*4,sin(angle)*4,i.uv.y*3+_Phase*.15));
                float soft=pow(saturate(sin(i.uv.y*3.14159)),1.4);
                float filaments=pow(saturate(1-abs(n-.5)*7),3);
                float pulse=.7+.3*sin(angle*3-_Phase*.6);
                return float4(_RimColor.rgb*(.5+filaments*1.8),soft*(.12+n*.48+filaments*.4)*pulse*_Opacity);
            }
            ENDCG
        }
    }
}

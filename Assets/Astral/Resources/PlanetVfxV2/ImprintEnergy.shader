Shader "Astral/Imprint/Energy"
{
    Properties
    {
        _Ink ("Ink", Color) = (1,1,1,1)
        _Mode ("Ribbon / seal / quarry", Float) = 0
        _Life ("Age", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+15" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            struct Data { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; float4 color:COLOR; };
            float4 _Ink;
            float _Mode, _Life;
            Data vert(Input v)
            {
                Data o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv; o.color=v.color*_Ink;
                return o;
            }
            float stroke(float d,float w)
            {
                float aa=max(fwidth(d),.0014);
                return 1-smoothstep(w,w+aa,abs(d));
            }
            float4 frag(Data i) : SV_Target
            {
                float2 p=i.uv*2-1;
                float a,heat;
                if(_Mode<.5)
                {
                    float d=abs(p.y);
                    float pulse=pow(saturate(.5+.5*cos(i.uv.x*38-_Time.y*17)),8);
                    float vein=abs(p.y-.34*sin(i.uv.x*59-_Time.y*11));
                    float spine=exp2(-15*d*d);
                    heat=saturate(spine*(.75+.25*pulse)+.29*exp2(-40*vein*vein));
                    a=saturate(.70*exp2(-3.2*d*d)+.38*heat)*(1-smoothstep(.78,1,d));
                }
                else
                {
                    float r=length(p);
                    float angle=atan2(p.y,p.x);
                    if(_Mode<1.5)
                    {
                        float spin=angle+_Life*.50;
                        float cuts=smoothstep(.07,.30,abs(sin(spin*3)));
                        float rim=stroke(r-.80,.012)*cuts+stroke(r-.72,.008);
                        float ticks=step(.74,r)*step(r,.91)*stroke(sin(spin*12),.065);
                        float2 q=abs(float2(p.x*cos(.46)-p.y*sin(.46),p.x*sin(.46)+p.y*cos(.46)));
                        float lozenge=stroke(q.x+q.y-.46,.012)*step(.10,r);
                        heat=saturate(rim+ticks+lozenge);
                        a=saturate(heat+exp2(-28*abs(r-.77))*.36+exp2(-8*r)*.34);
                    }
                    else
                    {
                        float diamond=abs(p.x)+abs(p.y);
                        float outline=stroke(diamond-.65,.045)*(1-smoothstep(.03,.24,abs(p.x))*step(.42,abs(p.y)));
                        float glint=exp2(-170*dot(p,p));
                        heat=saturate(outline+glint);
                        a=saturate(heat+exp2(-12*abs(diamond-.65))*.40+.4*exp2(-9*r));
                    }
                }
                a*=i.color.a;
                float3 rgb=lerp(i.color.rgb,float3(1,.93,.84),heat*(_Mode<.5 ? .66 : .30));
                return float4(rgb*a*(1+heat*.32),a);
            }
            ENDCG
        }
    }
}

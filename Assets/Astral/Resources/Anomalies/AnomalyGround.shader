Shader "Astral/Anomaly/Ground"
{
    // Floor marks of the three anomalies. Each has its own shape, so they read apart in any light:
    //   0 seam    a jagged white tear with a dark throat        (uv.x metres along, uv.y 0..1 across)
    //   1 strip   the Maw's wide path, chevrons running its way (the same)
    //   2 line    the Watcher's narrow stroke                   (the same)
    //   3 ring    the Watcher's mark                            (uv -1..1 across the disc)
    //   4 pool    a dark pool a shadow sinks into               (uv -1..1)
    //   5 cut     the strip the Bent is about to slam           (as 0)
    //   6 curtain the light standing over a seam                (uv.y 0..1 up)
    //   7 thread  a taut thread between two of them             (uv.y 0..1 across)
    //   8 aim     where the Watcher looks before it strokes      (uv.x metres along, uv.y 0..1 across)
    //   9 bite    the ring of teeth about to close              (uv -1..1)
    //   10 puff   a torn puff of smoke   11 star   12 ribbon    (particles and trails, vertex colour)
    // _Lit: a seam is dark until the Watcher's line sets it alight. _Reveal: 0..1 how far it has been drawn.
    // _Fill: 0..1 how far a warning has run. _Length: metres.
    Properties
    {
        _Tint("Tint",Color)=(1,1,1,1)
        _Kind("Kind",Float)=0
        _Fill("Fill",Float)=1
        _Length("Length",Float)=6
        _Seed("Seed",Float)=0
        _Lit("Alight",Float)=1
        _Reveal("Drawn",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Transparent-12" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            Offset -1,-1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint;float _Kind,_Fill,_Length,_Seed,_Lit,_Reveal;
            struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 color:COLOR;};
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o; }
            float h1(float x) { return frac(sin(x*127.1+_Seed*3.7)*43758.5453); }
            float n1(float x) { float i=floor(x),f=frac(x);f=f*f*(3-2*f);return lerp(h1(i),h1(i+1),f); }
            float n2(float2 p) { float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(h1(i.x+i.y*57),h1(i.x+1+i.y*57),f.x),lerp(h1(i.x+(i.y+1)*57),h1(i.x+1+(i.y+1)*57),f.x),f.y); }
            // Premultiplied: light adds, body covers.
            float4 mix(float3 light,float body,float alpha) { return float4(light*alpha,saturate(body)*alpha); }
            float4 frag(v2f i):SV_Target
            {
                float2 uv=i.uv;float3 t=_Tint.rgb;float a=_Tint.a;float time=_Time.y;
                float y=uv.y*2-1;
                if(_Kind<.5)
                {
                    float x=uv.x;
                    float drawn=_Length*_Reveal;
                    float ends=smoothstep(0,.5,x)*smoothstep(0,.5,drawn-x+(_Reveal>.99 ? 0 : .35));
                    float centre=(n1(x*2.1)-.5)*.5+(n1(x*6.7)-.5)*.18;
                    float half_=(.16+.16*n1(x*3.3+9))*ends*_Fill;
                    float d=abs(y-centre)-half_;
                    float throat=smoothstep(.02,-.05,d+.07);
                    float edge=smoothstep(.075,0,abs(d));
                    float halo=exp(-max(d,0)*6)*ends*.5;
                    float spark=.85+.15*sin(time*9+x*5);
                    // Dark, it is a cold crack with a thin violet lip; alight, it burns white.
                    float3 cold=float3(.5,.36,1)*(edge*(1.1+.3*sin(time*2.2+x*1.5))+halo*.45);
                    float tip=_Reveal>.99 ? 0 : exp(-abs(drawn-x)*5)*exp(-abs(y)*4);
                    float3 hot=t*(edge*1.7*spark+halo*.75*spark);
                    return mix(lerp(cold,hot,_Lit)+t*tip*3,max(throat*.95,max(edge,halo*.35*_Lit)),a);
                }
                if(_Kind<1.5)
                {
                    float edge=smoothstep(.12,.02,1-abs(y));
                    float chevron=smoothstep(.42,.5,abs(frac(uv.x*.42+abs(y)*.55-time*1.2)-.5)*1.0+.12);
                    float run=uv.x/_Length;
                    float lit=step(run,_Fill);
                    float front=exp(-abs(run-_Fill)*18);
                    float fill=.16+.12*lit+chevron*.22*(.4+.6*lit);
                    float cap=smoothstep(0,.4,uv.x)*smoothstep(0,.25,_Length-uv.x);
                    return mix(t*(edge*1.25+fill+front*.55),max(edge*.75,fill*.75+.1),a*cap);
                }
                if(_Kind<2.5)
                {
                    float core=smoothstep(.5,.1,abs(y));
                    float edge=smoothstep(.18,0,abs(abs(y)-.8));
                    float run=uv.x/_Length;
                    float dash=step(.35,frac(uv.x*.8-time*2));
                    float lit=step(run,_Fill);
                    return mix(t*(core*(.25+1.1*lit)+edge*dash*.9),max(core*(.35+.5*lit),edge*dash*.6),a);
                }
                if(_Kind<3.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x);
                    float outer=smoothstep(.06,.015,abs(r-.9));
                    float inner=smoothstep(.04,.01,abs(r-.66))*step(.35,frac((ang+time*1.4)*8/6.28318));
                    float shrink=lerp(.9,.12,_Fill);
                    float closing=smoothstep(.035,0,abs(r-shrink));
                    float eye=smoothstep(.05,0,abs(abs(uv.y)-.16*(1-uv.x*uv.x*9)))*step(abs(uv.x),.333)+smoothstep(.07,.04,r);
                    float dark=smoothstep(1,.7,r)*.45;
                    float l=outer*1.5+inner*.9+closing*1.2+eye*1.1;
                    return mix(t*l,max(dark,saturate(l)),a);
                }
                if(_Kind<4.5)
                {
                    float r=length(uv)+(n2(uv*5+time*.6)-.5)*.3;
                    float pool=smoothstep(1,.55,r);
                    float rim=smoothstep(.12,0,abs(r-.82));
                    return mix(t*rim*.55,pool*.94,a);
                }
                if(_Kind<5.5)
                {
                    float edge=smoothstep(.14,.04,1-abs(y))*step(.4,frac(uv.x*1.1+time*.6));
                    float grow=step(abs(y),_Fill);
                    float front=smoothstep(.08,0,abs(abs(y)-_Fill));
                    float hatch=smoothstep(.3,.5,abs(frac((uv.x+y*1.2)*1.1)-.5)*2)*.2;
                    float caps=smoothstep(0,.2,uv.x)*smoothstep(0,.2,_Length-uv.x);
                    float l=edge*1.2+front*.9+grow*(.16+hatch);
                    return mix(t*l,l*.7,a*caps);
                }
                if(_Kind<6.5)
                {
                    float ends=smoothstep(0,.7,uv.x)*smoothstep(0,.7,_Length-uv.x);
                    float flame=n2(float2(uv.x*1.7,uv.y*2-time*1.3))*.6+n2(float2(uv.x*5,uv.y*4-time*2.3))*.4;
                    float up=1-uv.y;
                    float body=saturate(up*up*1.3+flame*up-.25)*ends;
                    float base_=exp(-uv.y*9)*ends;
                    return mix(t*(body*.55+base_*.8),body*.4,a);
                }
                if(_Kind<7.5)
                {
                float core=smoothstep(.45,0,abs(y+.35*sin(uv.x*1.4-time*9)*.6));
                float beads=smoothstep(.75,1,sin(uv.x*2.6-time*8)*.5+.5);
                return mix(t*(core*1.1+beads*core*1.4),core*.5,a*i.color.a);
                }
                if(_Kind<8.5)
                {
                    float dash=step(.45,frac(uv.x*1.1-time*3));
                    float core=smoothstep(.7,.1,abs(y));
                    return mix(t*core*(.35+dash*(.5+_Fill)),core*(.15+.3*dash),a*smoothstep(0,1.5,uv.x));
                }
                if(_Kind<9.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x)/6.28318;
                    float teeth=abs(frac(ang*18)-.5)*2;
                    float reach=lerp(.86,.3,_Fill);
                    float tooth=smoothstep(.03,-.03,(reach+teeth*.2)-r)*step(r,.95);
                    float rim=smoothstep(.05,.01,abs(r-.94));
                    float tip=smoothstep(.04,0,abs(reach+teeth*.2-r));
                    return mix(t*(rim*1.4+tip*1.1+tooth*.22),max(rim*.8,tooth*.6+.12),a);
                }
                if(_Kind<10.5)
                {
                    float2 p=uv*2-1;float r=length(p)+(n2(uv*4+time*.35)-.5)*.75;
                    float s=smoothstep(.95,.15,r);
                    return mix(i.color.rgb*s,s,a*i.color.a);
                }
                if(_Kind<11.5)
                {
                    float2 p=uv*2-1;float r=length(p);
                    float s=exp(-r*r*16)+exp(-abs(p.x)*22)*exp(-abs(p.y)*4)*.5+exp(-abs(p.y)*22)*exp(-abs(p.x)*4)*.5;
                    s*=smoothstep(1,.6,r);
                    return mix(i.color.rgb*s*1.8,s*.2,a*i.color.a);
                }
                float s=smoothstep(1,0,abs(y));s*=s;
                return mix(i.color.rgb*s*1.2,s*.2,a*i.color.a);
            }
            ENDCG
        }
    }
    Fallback Off
}

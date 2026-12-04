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
    // Delin strikes in white ink:
    //   13 blade  a flying brush stroke                          (uv.x 0..1 along, uv.y 0..1 to its edge)
    //   14 shrine the circle he fills with cuts   15 splat       (uv -1..1)   16 shard (a stretched particle)
    // Intuetur in black shadow with a violet edge:
    //   17 wall   shadow standing over a line                    (as 6)
    //   18 eye    stand still, _Lit 1: run, 2: turn away                       (uv -1..1)
    // Vorat in stars, ice and the abyss:
    //   19 rift   the sky left where it ran                      (as 0)
    //   20 ice    a crystal (uv.x its facet, uv.y up)
    //   21 whirl  what it draws in   22 wave  a running crest   23 deep  its shadow under the floor   24 cone (uv -1..1)
    // Their later attacks:
    //   25 half   half of the floor under ink, _Lit 1: struck    26 glare  the light that leaves only shadows (uv -1..1)
    //   27 shade  a shadow to hide in                            (as 0)
    //   28 haven  a place to be in   29 fall  where a star lands (uv -1..1)
    // _Dir: the cone's way (xy), its half angle (z) and the part of the radius near it that is safe (w).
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
        _Dir("Way",Vector)=(0,1,.4,.2)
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
            float4 _Tint;float _Kind,_Fill,_Length,_Seed,_Lit,_Reveal;float4 _Dir;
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
                if(_Kind<12.5)
                {
                    float s=smoothstep(1,0,abs(y));s*=s;
                    return mix(i.color.rgb*s*1.2,s*.2,a*i.color.a);
                }
                if(_Kind<13.5)
                {
                    // White at its edge, ragged black ink behind it; it dries from the thin end.
                    float shown=smoothstep(0,.06,_Fill*3.4-uv.x);
                    float hair=n2(float2(uv.x*5,uv.y*17))*.6+n2(float2(uv.x*19,uv.y*29))*.4;
                    float dry=smoothstep(.4,1,_Fill)*1.15+pow(1-uv.y,2)*.5;
                    float ink=smoothstep(dry-.08,dry+.06,hair+.12)*shown;
                    float lip=smoothstep(.3,.75,uv.y);
                    return mix(t*(lip*1.35+smoothstep(.86,1,uv.y)*1.4)*ink,ink*.92,a);
                }
                if(_Kind<14.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x)/6.28318+.5;
                    float brush=n2(float2(ang*46,r*30))*.6+.4*n2(float2(ang*150,r*8));
                    float drawn=step(ang,_Fill*1.15);
                    float rim=smoothstep(.055,.01,abs(r-.95+(brush-.5)*.04))*drawn*smoothstep(.2,.5,brush);
                    float l=0,k=0;
                    for(k=0;k<7;k++)
                    {
                        float w=h1(k*13.1)*6.28,o=(h1(k*7.7)-.5)*1.3;float2 d=float2(cos(w),sin(w));
                        float across=abs(dot(uv,float2(-d.y,d.x))-o),along=dot(uv,d);
                        l+=smoothstep(.016,.002,across)*step(along,_Fill*2.6-1.3)*step(.12,frac(along*3+h1(k)));
                    }
                    l=saturate(l)*smoothstep(.95,.85,r);
                    float veil=smoothstep(1,.6,r)*.26*_Fill;
                    return mix(t*(rim*1.5+l*(.35+.5*_Fill)),max(max(rim,l*.6),veil),a);
                }
                if(_Kind<15.5)
                {
                    float r=length(uv),ang=atan2(uv.y,uv.x);
                    float edge=.42+.34*n1(ang*2.1+20)+.22*n1(ang*7.3+50);
                    float blot=smoothstep(.04,-.02,r-edge);
                    float drops=step(.83,n2(uv*13))*smoothstep(1,.5,r);
                    float s=max(blot,drops)*smoothstep(0,.25,1-_Fill+n2(uv*9)*.3-.15);
                    return mix(t*s*(1.05+.5*smoothstep(.12,0,abs(r-edge))),s*.9,a);
                }
                if(_Kind<16.5)
                {
                    float2 p=uv*2-1;float s=smoothstep(.08,-.05,abs(p.y)-(1-abs(p.x))*.62);
                    float edge=smoothstep(.1,.3,(1-abs(p.x))*.62-abs(p.y));
                    return mix(i.color.rgb*s*(.5+1.2*edge),s*.9,a*i.color.a);
                }
                if(_Kind<17.5)
                {
                    float ends=smoothstep(0,.5,uv.x)*smoothstep(0,.5,_Length-uv.x);
                    float flame=n2(float2(uv.x*1.5,uv.y*2.2-time*2.6))*.62+n2(float2(uv.x*4.3,uv.y*5-time*4.4))*.38;
                    float top=(1-_Fill*_Fill)*(.45+.65*flame)*ends;
                    float body=smoothstep(.03,-.06,uv.y-top);
                    float edge=smoothstep(.12,0,abs(uv.y-top))*ends;
                    float base_=exp(-uv.y*13)*ends;
                    return mix(t*(edge*1.5+base_*1.2)*(1-_Fill*.5),max(body*.93,edge*.5),a);
                }
                if(_Kind<18.5)
                {
                    // It looks along _Dir.
                    uv=float2(dot(uv,float2(_Dir.y,-_Dir.x)),dot(uv,_Dir.xy));
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x);
                    float dark=smoothstep(1,.8,r)*.88;
                    float rim=smoothstep(.03,.005,abs(r-.95));
                    // The lid opens with _Reveal; what runs round the rim tells the two looks apart.
                    float lid=.44*_Reveal*saturate(1-uv.x*uv.x*1.9);
                    float white_=smoothstep(.02,-.02,abs(uv.y)-lid)*step(abs(uv.x),.72)*step(.2,_Reveal);
                    float brow=smoothstep(.035,.008,abs(abs(uv.y)-lid))*step(abs(uv.x),.72)+step(_Reveal,.2)*smoothstep(.014,.004,abs(frac(uv.x*5)-.5)*.2)*step(abs(uv.x),.6)*smoothstep(.02,0,abs(uv.y+.07)-.06);
                    float iris=smoothstep(.04,-.01,abs(length(uv)-.25)-.035)*white_,slit=smoothstep(.06,.02,abs(uv.x)*2.2+abs(uv.y)*.2)*white_;
                    float run=step(.5,frac((ang/6.28318)*9-time*2.2+r*1.4))*smoothstep(.78,.81,r)*smoothstep(.9,.87,r);
                    float still=smoothstep(.02,.005,abs(r-.82))+smoothstep(.02,.005,abs(r-lerp(.9,.72,_Fill)));
                    float count=step(ang/6.28318+.5,_Fill)*smoothstep(.05,.015,abs(r-.94));
                    // _Lit 2: turn away. Arrows lead away from it, and the eye is struck out.
                    float away=step(1.5,_Lit),arrow=abs(frac((uv.y+abs(uv.x)*.8)*4.5-time*2)-.5);
                    float turn=smoothstep(.2,.1,arrow)*step(abs(uv.x),.3)*smoothstep(.34,.4,uv.y+abs(uv.x)*.8)*smoothstep(.9,.8,r)+smoothstep(.035,.012,abs(uv.x*.75+uv.y))*smoothstep(.86,.8,r)*1.4;
                    float l=rim*.7+count*1.1+brow*1.5+iris*1.3+slit*1.6+lerp(lerp(still,run*1.7,saturate(_Lit)),turn,away)+white_*.1;
                    return mix(t*l,max(dark,saturate(l)),a);
                }
                if(_Kind<19.5)
                {
                    float ends=smoothstep(0,1,uv.x)*smoothstep(0,1,_Length-uv.x);
                    float wide=ends*(1-_Fill)*(.55+.45*n1(uv.x*1.9))+(n1(uv.x*5.1+4)-.5)*.14*ends;
                    float in_=smoothstep(.03,-.05,abs(y)-wide),edge=smoothstep(.16,0,abs(abs(y)-wide))*ends;
                    float2 q=float2(uv.x*3.1,y*4),id=floor(q);float h=frac(sin(dot(id,float2(41.3,289.1)))*43758.5);
                    float star=step(.62,h)*smoothstep(.22,0,length(frac(q)-.5-(h-.8)))*(1+sin(time*8+h*50)*.5);
                    float3 sky=float3(.02,.01,.06)+float3(.2,.06,.5)*n2(uv*float2(.9,2.2))*.8+t*star*2.4;
                    return mix(sky*in_+t*edge*1.1*(1-_Fill),max(in_*.96,edge*.5),a);
                }
                if(_Kind<20.5)
                {
                    float3 c=lerp(float3(.07,.04,.2),t,uv.y*.75+uv.x*.35);
                    float glint=smoothstep(.75,1,uv.x)*.5+smoothstep(.08,0,abs(frac(uv.y*2-time*.7+uv.x)-.5))*.35;
                    float body=.86*smoothstep(0,.3,1-_Fill+uv.y*-.2+.1);
                    return mix((c*.85+t*glint+pow(saturate(uv.y),4)*.7)*body,body,a);
                }
                if(_Kind<21.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x);
                    float arm=frac((ang+3.2*log(r+.06)+time*(2.2+3*_Fill))/6.28318*5);
                    float swirl=smoothstep(.5,.02,abs(arm-.5)*2)*smoothstep(1,.72,r)*smoothstep(.03,.2,r);
                    float2 q=float2(arm*5,r*11+time*2.4);float h=frac(sin(dot(floor(q),float2(41.3,289.1)))*43758.5);
                    float star=step(.8,h)*smoothstep(.3,0,length(frac(q)-.5))*smoothstep(1,.7,r);
                    float rim=smoothstep(.012,.003,abs(r-.985));
                    float dark=smoothstep(.75,0,r)*.75;
                    return mix(t*(swirl*(.16+.3*_Fill)+star*1.5+rim*.7),max(dark,swirl*.3),a);
                }
                if(_Kind<22.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x);
                    float d=r-_Fill*.92,jag=(n1(ang*9+30)-.5)*.05;
                    float crest=smoothstep(.055,.0,abs(d+jag)),wake=smoothstep(-.35,0,d)*step(d,0);
                    float grain=step(.55,n2(uv*34));
                    float out_=smoothstep(1,.86,r);
                    return mix(t*(crest*1.7+wake*grain*.6*_Lit)*out_,max(crest*.9,wake*lerp(.6,.3,_Lit))*out_,a);
                }
                if(_Kind<23.5)
                {
                    float ang=atan2(uv.y,uv.x),r=length(uv)+(n2(uv*3.2+time*.5)-.5)*.22;
                    float in_=smoothstep(.9,.74,r),rim=smoothstep(.09,0,abs(r-.82));
                    float2 q=uv*7+time*float2(.25,.1),id=floor(q);float h=frac(sin(dot(id,float2(41.3,289.1)))*43758.5);
                    float star=step(.7,h)*smoothstep(.2,0,length(frac(q)-.5))*(1+.6*sin(time*7+h*40));
                    float close_=smoothstep(.04,.01,abs(length(uv)-lerp(.98,.1,_Fill)))*step(.001,_Fill);
                    return mix(t*(rim*(.7+_Fill)+star*in_*1.6+close_*1.5)+float3(.08,.02,.22)*in_,max(in_*.95,max(rim*.6,close_)),a);
                }
                if(_Kind>24.5 && _Kind<25.5)
                {
                    // _Dir.xy points into the half, _Dir.z is how far the dividing line lies from the middle.
                    float r=length(uv);if(r>1) discard;
                    float in_=dot(uv,_Dir.xy)-_Dir.z,along=dot(uv,float2(_Dir.y,-_Dir.x));
                    if(in_<0) discard;
                    float brush=n2(float2(along*7,in_*34))*.65+n2(float2(along*31,in_*60))*.35;
                    float spread=_Lit>.5 ? 1 : step(in_,_Fill*2);
                    float stripe=smoothstep(.2,.3,abs(frac((in_+along*.35)*9-time*.3)-.5));
                    float hatch=stripe*smoothstep(.12,.4,brush)*(.55+.45*_Fill);
                    float front=exp(-abs(in_-_Fill*2)*26)*(1-_Lit);
                    float lip=exp(-in_*42),rim=smoothstep(.03,.005,abs(r-.985));
                    // _Dir.w: 1 for the half struck first, less for the one after it.
                    float warn=(hatch*.5*spread+front*.7+rim*.8)*_Dir.w+lip*1.4;
                    // Struck: black ink thrown across, white only along the edges of the strokes; it dries in patches.
                    float pull=n2(float2(along*5+3,in_*19+along*2)),ink=smoothstep(_Fill*1.05-.1,_Fill*1.05+.08,brush*.75+.3);
                    float streak=smoothstep(.09,.02,abs(frac(pull*3.2)-.5))*ink;
                    return mix(t*lerp(warn,streak*.95+lip*.7,_Lit),lerp(max((hatch*.5+.22)*spread*_Dir.w,saturate(lip)),ink*.88,_Lit),a*smoothstep(1,.97,r));
                }
                if(_Kind>25.5 && _Kind<26.5)
                {
                    // Light closing on the platform from its edge; the Watcher is at _Dir.xy.
                    float r=length(uv);if(r>1) discard;
                    float2 q=uv-_Dir.xy;float d=length(q),ang=atan2(q.y,q.x);
                    float rays=n1(ang*5.1+30+time*.35)*.55+n1(ang*13+60-time*.6)*.45;
                    float ray=smoothstep(.45,.8,rays)*smoothstep(0,.25,d);
                    float ring=smoothstep(.02,.004,abs(d-lerp(1.6,.12,_Fill)));
                    float2 p=uv*15;float2 cell=abs(frac(p)-.5);float grain=smoothstep(.1,.03,length(cell))*step(.5,n2(floor(p)));
                    float wash=.1+.2*_Fill;
                    return mix(t*(ray*(.16+.5*_Fill*_Fill)+ring*1.4+grain*.35*_Fill+wash*.6)*(1+_Lit*.35),saturate(wash+ray*.2+_Lit*.25),a*smoothstep(1,.96,r));
                }
                if(_Kind>26.5 && _Kind<27.5)
                {
                    float start=smoothstep(0,.6,uv.x),end_=smoothstep(0,1.2,_Length-uv.x);
                    float wave=(n1(uv.x*1.3-time*.8)-.5)*.16;
                    float in_=smoothstep(1,.86,abs(y)+abs(wave));
                    float edge=smoothstep(.1,.02,abs(abs(y)+wave*.5-.9));
                    float dash=step(.35,frac(uv.x*.55-time*.5));
                    return mix(t*edge*(1.1+.9*dash)*start+float3(.05,.02,.12)*in_,max(in_*.93*start,edge*.8*start),a*end_);
                }
                if(_Kind>27.5 && _Kind<28.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x)/6.28318;
                    float rim=smoothstep(.05,.015,abs(r-.93));
                    float way=frac(r*3.2+time*1.3);
                    float point_=abs(frac(ang*8)-.5)*2;
                    float arrows=smoothstep(.16,.05,abs(way-.25-point_*.45))*step(.28,r)*step(r,.86)*smoothstep(.75,.2,point_);
                    float clock=step(ang+.5,1-_Fill)*smoothstep(.05,.02,abs(r-.8));
                    float heart=exp(-r*r*26);
                    float l=rim*1.4+arrows*.95+clock*1.1+heart*1.5;
                    return mix(t*l,max(.2*smoothstep(1,.3,r),saturate(l)*.8),a);
                }
                if(_Kind>28.5)
                {
                    float r=length(uv);if(r>1) discard;
                    float ang=atan2(uv.y,uv.x);
                    float rim=smoothstep(.07,.02,abs(r-.92)),close_=smoothstep(.07,.01,abs(r-lerp(.9,.06,_Fill)));
                    float spikes=exp(-abs(sin(ang*2+.8*time))*9)*smoothstep(.9,.1,r);
                    float dark=smoothstep(1,.5,r)*.6;
                    return mix(t*(rim*1.2+close_*1.5+spikes*(.3+_Fill)+exp(-r*r*30)*_Fill*2),max(dark,max(rim*.8,close_)),a);
                }
                {
                    float r=length(uv);if(r>1 || r<_Dir.w) discard;
                    float off=abs(acos(clamp(dot(uv/max(r,1e-3),_Dir.xy),-1,1)));
                    float in_=smoothstep(.02,-.02,off-_Dir.z);
                    float edge=max(smoothstep(.02,.004,abs(off-_Dir.z)*r),smoothstep(.012,.003,abs(r-_Dir.w-.006)))*smoothstep(.03,0,off-_Dir.z);
                    float fire=n2(float2(off*9,r*9-time*9))*.6+n2(float2(off*24,r*20-time*16))*.4;
                    float2 q=float2(off*16,r*15-time*13);float h=frac(sin(dot(floor(q),float2(41.3,289.1)))*43758.5);
                    float star=step(.72,h)*smoothstep(.34,0,length(frac(q)-.5));
                    float far=smoothstep(1,.75,r);
                    float hint=in_*(.12+.16*step(.5,frac(r*9-time*1.5))*_Fill);
                    float burn=in_*far*smoothstep(.25,.7,fire+.15);
                    return mix(lerp(t*(hint+edge*.9),t*(burn*.75+edge*.5)+float3(1,1,1)*star*in_*far*1.6,_Lit),lerp(max(hint,edge*.6),max(burn*.6,in_*.35*far),_Lit),a);
                }
            }
            ENDCG
        }
    }
    Fallback Off
}

Shader "Astral/Cibarius/Blight"
{
    // Everything Cibarius draws on the floor and in the air. Spores are sickly green over rot, mycelium is pale lilac,
    // the bell is amber, his own weight is rust: the colour tells what to do about a strike before its shape does.
    //   Across a disc, uv -1..1:
    //   1 print   a fairy ring closing where a foot lands        2 ripple  what a ring of the bell leaves on the floor
    //   5 sweep   the ring of floor the thrown bell crosses      6 gills   the wedges the cap breathes down on
    //   7 shelter under a mushroom (_Lit: it is taken)           8 rain    the floor the spores fall on
    //   9 shadow  his cap coming down                            14 splat  rot that stays for a while
    //   17 bowl   a reflector                                    18 knot   how far a thread reaches
    //   Along a strip, uv.x metres and uv.y 0..1 across:
    //   0 strand  the mycelium strips    4 roots  a line about to split open    19 way  where the wave runs
    //   10 mould  a sector full of spores (uv.x metres from its inner edge)
    //   Standing, uv.x metres along and uv.y 0..1 up:
    //   3 hoop    a ring of the bell, as high as it must be jumped    15 curtain  spores thrown up
    //   11 puff, 12 mote, 13 chip (particles, vertex colour)   16 thread (a line)   20 orb (a card facing the camera)
    // _Fill: 0..1 how far it has run. _Lit: a second state. _Dir: what the kind needs.
    Properties
    {
        _Tint("Tint",Color)=(1,1,1,1)
        _Kind("Kind",Float)=0
        _Fill("Fill",Float)=1
        _Length("Length",Float)=6
        _Seed("Seed",Float)=0
        _Lit("Lit",Float)=0
        _Pulse("Pulse",Float)=-100
        _Dir("Way",Vector)=(0,1,0,0)
        _Holes("Shelters",Vector)=(9,9,9,9)
        _Holes2("Shelters",Vector)=(9,9,9,9)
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
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Tint,_Dir,_Holes,_Holes2;float _Kind,_Fill,_Length,_Seed,_Lit,_Pulse;
            struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float4 color:COLOR;float3 world:TEXCOORD1;};
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;o.world=mul(unity_ObjectToWorld,v.vertex).xyz;return o; }
            #define TAU 6.28318
            static const float3 Rot=float3(.055,.06,.025),Hypha=float3(.8,.68,1),Amber=float3(1,.62,.2);
            float h2(float2 p) { p=frac(p*float2(123.34,345.45)+_Seed*.013);p+=dot(p,p+34.345);return frac(p.x*p.y); }
            float n2(float2 p) { float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(h2(i),h2(i+float2(1,0)),f.x),lerp(h2(i+float2(0,1)),h2(i+1),f.x),f.y); }
            float fbm(float2 p) { return n2(p)*.55+n2(p*2.1+7)*.3+n2(p*4.3+19)*.15; }
            // Branching threads: the borders of warped cells.
            float veins(float2 p,float thin)
            {
                p+=float2(n2(p*.8),n2(p*.8+31))*1.3;
                float2 i=floor(p),f=frac(p);float a=9,b=9;
                for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++)
                {
                    float2 g=float2(x,y),o=float2(h2(i+g),h2(i+g+17));float d=length(g+o-f);
                    b=min(b,max(a,d));a=min(a,d);
                }
                return smoothstep(thin,thin*.2,b-a);
            }
            // Spots of a colony, denser as k grows.
            float colony(float2 p,float k)
            {
                float2 i=floor(p),f=frac(p);float r=h2(i);
                return step(1-k,r)*smoothstep(.5,.2,length(f-.5-(float2(h2(i+5),h2(i+9))-.5)*.4)/(.45+.55*r));
            }
            // Premultiplied: light adds, body covers.
            float4 mix(float3 light,float body,float alpha) { return float4(light*alpha,saturate(body)*alpha); }
            float4 frag(v2f i):SV_Target
            {
                float2 uv=i.uv;float3 t=_Tint.rgb;float a=_Tint.a,time=_Time.y,y=uv.y*2-1;float2 w=i.world.xz;
                int kind=(int)(_Kind+.5);
                float r=length(uv),ang=atan2(uv.x,uv.y);

                UNITY_BRANCH if(kind==0)
                {
                    // Thick strands in the middle, hair toward the edge; light runs along them.
                    float edge=smoothstep(1,.35,abs(y)+(n2(w*1.6)-.5)*.5);
                    float thick=veins(w*1.15,.13)*smoothstep(.9,.1,abs(y)),thin=veins(w*3.1+9,.1);
                    float flow=.5+.5*sin(uv.x*1.5-time*2.6+n2(w)*5);
                    float pulse=exp(-pow((uv.x-_Pulse)/1.25,2));
                    float web=saturate(thick+thin*.45)*edge;
                    return mix(t*web*(.4+.35*flow+1.6*_Lit)+Amber*pulse*edge*(1.2+2.2*web),max(web*.55,edge*.3)+pulse*edge*.4,a);
                }
                UNITY_BRANCH if(kind==1)
                {
                    if(r>1) discard;
                    float ragged=r+(n2(uv*6+_Seed)-.5)*.08;
                    float rim=smoothstep(.055,.012,abs(ragged-.93));
                    // Mould creeps inward and meets in the middle at the moment of the strike.
                    float creep=smoothstep(.12,-.06,(1-_Fill)*.96-ragged)*step(ragged,.95);
                    float fur=colony(uv*9+_Seed,.35+.5*_Fill)*creep;
                    float front=smoothstep(.07,0,abs(ragged-(1-_Fill)*.96))*step(.02,_Fill);
                    float beat=.75+.25*sin(time*(8+14*_Fill));
                    float3 c=t*(rim*1.35*beat+front*1.5+fur*.55)+Rot*creep*2;
                    return mix(c,max(max(rim*.8,front*.7),creep*.62+.14),a);
                }
                UNITY_BRANCH if(kind==2)
                {
                    if(r>1) discard;
                    float d=r-_Fill;
                    float lines_=smoothstep(.72,1,sin(d*95))*smoothstep(-.28,0,d)*step(d,.01);
                    float crest=smoothstep(.045,0,abs(d));
                    float out_=smoothstep(1,.9,r);
                    return mix(t*(crest*1.6+lines_*.7)*out_,(crest*.75+lines_*.35+smoothstep(-.3,0,d)*step(d,0)*.22)*out_,a);
                }
                UNITY_BRANCH if(kind==3)
                {
                    // Sound made solid: fine lines that tremble, brightest where it meets the floor.
                    float tremble=sin(uv.x*3.1+time*31)*.05+sin(uv.x*7.7-time*47)*.03;
                    float lines_=smoothstep(.35,1,sin((uv.y+tremble)*26-time*9)*.5+.5);
                    float up=1-uv.y,top=smoothstep(.07,.0,abs(uv.y-.93+tremble*.6));
                    return mix(t*(lines_*up*.9+exp(-uv.y*6)*1.3+top*1.2),up*.4+top*.4+exp(-uv.y*6)*.3,a);
                }
                UNITY_BRANCH if(kind==4)
                {
                    float run=uv.x/_Length,x=uv.x,open=step(run,_Fill);
                    float cap=smoothstep(0,.6,x)*smoothstep(0,.8,_Length-x);
                    // Three roots twisting round each other under the floor.
                    float b1=abs(y-.42*sin(x*1.7+time*1.5)),b2=abs(y-.42*sin(x*1.7+2.1+time*1.5)),b3=abs(y-.42*sin(x*1.7+4.2+time*1.5));
                    float braid=smoothstep(.17,.06,min(b1,min(b2,b3)));
                    float edge=smoothstep(.1,.02,abs(abs(y)-.88))*step(.3,frac(x*.9+sign(y)*.2-time*1.3));
                    float crack=smoothstep(.1,.02,abs(y-(n2(float2(x*2.2,3))-.5)*.5));
                    float head=exp(-abs(run-_Fill)*_Length*1.2);
                    float3 c=t*(edge*1.1+braid*(.3+.8*open)+head*.9)*(1-.6*_Lit)+Rot;
                    return mix(c+t*crack*_Lit*1.1,max(max(edge*.7,braid*.75),.24+.2*open),a*cap);
                }
                UNITY_BRANCH if(kind==5)
                {
                    float inner=_Dir.w;
                    if(r>1 || r<inner-.02) discard;
                    float far=smoothstep(.03,.006,abs(r-.985)),near=smoothstep(.028,.006,abs(r-inner));
                    // Grooves run the way the bell will go.
                    float turn=(ang-_Dir.y)*_Dir.x;
                    float start=frac(turn/TAU+1);
                    float groove=smoothstep(.55,.95,frac(start*9-time*1.1+r*.8))*smoothstep(1,.9,r)*smoothstep(inner,inner+.06,r);
                    float wound=step(start,_Fill);
                    float tip=exp(-abs(start-_Fill)*40)*step(.01,_Fill);
                    float3 c=t*(far*1.1+near*1.5+groove*(.22+.5*wound)+tip*.7+wound*.07);
                    return mix(c,max(max(far,near)*.7,.16+groove*.25+wound*.1),a);
                }
                UNITY_BRANCH if(kind==6)
                {
                    if(r>1) discard;
                    float wide=TAU/8,g=frac((ang-_Dir.x)/TAU+2)*8,id=floor(g),f=g-id;
                    float hot=step(frac((id+_Dir.y)*.5),.25);
                    float line_=min(f,1-f)*wide*r;
                    float rib=smoothstep(.016,.004,line_);
                    // Lamellae: fine plates fanning out from the trunk.
                    float plates=smoothstep(.25,.9,abs(sin(f*3.14159*7))+.15*n2(float2(f*40,r*20)));
                    float breath=.5+.5*sin(r*34-time*7);
                    float closing=smoothstep(.05,0,abs(r-_Fill))*step(.01,_Fill);
                    float out_=smoothstep(1,.965,r),rim=smoothstep(.016,.004,abs(r-.985));
                    float in_=smoothstep(.05,.1,r);
                    float3 hotter=t*(plates*(.14+.4*_Fill)+breath*.08+closing*1.1+rim+_Lit*(.6+plates))+Rot;
                    float3 c=lerp(Hypha*.05,hotter,hot)+Hypha*rib*.9;
                    return mix(c*out_*in_,max(hot*(.34+.28*plates*_Fill+.3*_Lit),rib*.7)*out_*in_,a);
                }
                UNITY_BRANCH if(kind==7)
                {
                    if(r>1) discard;
                    float3 c0=lerp(t,float3(1,.25,.16),_Lit);
                    float rim=smoothstep(.06,.015,abs(r-.94)),dots_=smoothstep(.45,.2,length(float2(frac(ang/TAU*20+time*.06)-.5,(r-.8)*6)));
                    float calm=smoothstep(1,.2,r)*(.16+.06*sin(time*2));
                    float cross_=smoothstep(.06,.02,min(abs(uv.x-uv.y),abs(uv.x+uv.y)))*step(r,.4)*_Lit;
                    return mix(c0*(rim*1.4+dots_*.9+calm+cross_*1.5),max(max(rim*.8,dots_*.6),calm+cross_),a);
                }
                UNITY_BRANCH if(kind==8)
                {
                    if(r>1) discard;
                    float safe=min(min(length(uv-_Holes.xy),length(uv-_Holes.zw)),min(length(uv-_Holes2.xy),length(uv-_Holes2.zw)));
                    float hole=smoothstep(_Dir.w,_Dir.w*1.12,safe),lip=smoothstep(.014,.002,abs(safe-_Dir.w*1.03));
                    float spread=smoothstep(.12,0,(1-_Fill)*1.1-fbm(w*.45)-.05);
                    float spots=colony(w*1.7,.3+.5*_Fill);
                    // Falling: every spore strikes a ring in the floor.
                    float2 q=w*.9+floor(time*4)*float2(7.1,3.3),id=floor(q);float k=frac(time*4);
                    float drop=smoothstep(.09,.0,abs(length(frac(q)-.5-(float2(h2(id),h2(id+3))-.5)*.3)-k*.4))*(1-k)*step(.45,h2(id+11));
                    float out_=smoothstep(1,.93,r);
                    float3 c=t*(spots*spread*.36+drop*_Lit*1.6)+Rot*spread*1.4;
                    return mix((c*hole+Hypha*lip*1.1)*out_,max((.2*_Fill+.34*spread+.2*_Lit)*hole,lip*.6)*out_,a);
                }
                UNITY_BRANCH if(kind==9)
                {
                    if(r>1) discard;
                    float ray=abs(sin(ang*24+time*.5)),in_=smoothstep(.97,.9,r);
                    float gills=smoothstep(.2,.8,ray)*smoothstep(.12,.3,r);
                    float rim=smoothstep(.045,.01,abs(r-.94)),lock_=smoothstep(.04,.01,abs(r-lerp(.94,.1,_Fill)))*step(.001,_Fill);
                    float3 c=t*(rim*(.8+.8*_Fill)+gills*in_*(.1+.22*_Fill)+lock_*1.4);
                    return mix(c,max(in_*(.5+.25*_Fill),max(rim*.7,lock_)),a);
                }
                UNITY_BRANCH if(kind==10)
                {
                    float edge=smoothstep(0,.06,uv.y)*smoothstep(1,.94,uv.y)*smoothstep(0,.8,uv.x-_Dir.x)*smoothstep(0,.9,_Dir.y-uv.x);
                    float grow=smoothstep(.0,.18,_Fill*1.15-fbm(w*.6));
                    float fur=colony(w*2.3,.55)+colony(w*5.1+3,.45)*.6;
                    float drift=fbm(w*.8+time*float2(.12,.08));
                    float web=veins(w*1.4,.09);
                    float3 c=t*(fur*.4+drift*.18+web*.25)+Rot*1.5;
                    return mix(c*edge*grow,(.42+fur*.3)*edge*grow,a);
                }
                UNITY_BRANCH if(kind==11)
                {
                    float2 p=uv*2-1;float q=length(p)+(fbm(uv*3.2+i.color.r*9+time*.2)-.5)*.95;
                    float s=smoothstep(.95,.1,q)*smoothstep(1,.75,length(p));
                    return mix(i.color.rgb*s*(.75+.5*fbm(uv*5)),s*.85,a*i.color.a);
                }
                UNITY_BRANCH if(kind==12)
                {
                    float2 p=uv*2-1;float q=length(p);
                    float core=smoothstep(.45,.2,q),halo=exp(-q*q*5)*smoothstep(1,.7,q);
                    return mix(i.color.rgb*(core+halo*.55),core*.6+halo*.12,a*i.color.a);
                }
                UNITY_BRANCH if(kind==13)
                {
                    float2 p=uv*2-1;float s=smoothstep(.1,-.02,abs(p.y)-(1-p.x*p.x)*(.5+.2*sin(p.x*6)));
                    return mix(i.color.rgb*s*(.55+.6*step(0,p.y)),s,a*i.color.a);
                }
                UNITY_BRANCH if(kind==14)
                {
                    float q=r+(fbm(uv*3.1+_Seed)-.5)*.9;
                    float dry=smoothstep(.3,1,_Fill)*.85;
                    float body=smoothstep(.72,.5,q+dry*.6)*smoothstep(1,.9,r);
                    float lip=smoothstep(.1,0,abs(q+dry*.6-.62))*smoothstep(1,.9,r);
                    float spots=colony(uv*7+_Seed,.4)*body;
                    float3 c=Rot*1.6*body+t*(spots*.5+lip*.55)*(1-_Fill);
                    return mix(c,body*.8+lip*.3*(1-_Fill),a*smoothstep(1,.75,_Fill));
                }
                UNITY_BRANCH if(kind==15)
                {
                    float ends=smoothstep(0,.5,uv.x)*smoothstep(0,.5,_Length-uv.x);
                    float smoke=fbm(float2(uv.x*1.1,uv.y*1.8-time*1.6))*.9+.1;
                    float top=(1-_Fill*_Fill)*(.35+.8*smoke);
                    float body=smoothstep(.12,-.25,uv.y-top)*ends;
                    float lip=smoothstep(.16,0,abs(uv.y-top+.06))*ends;
                    float dots_=colony(float2(uv.x*3,uv.y*5-time*4),.3)*body;
                    return mix(t*(lip*.7+dots_*1.2+body*.22)+Rot*body,body*.62+lip*.2,a*(1-_Fill*.4));
                }
                UNITY_BRANCH if(kind==16)
                {
                    // Three strands wound round each other; taut, they straighten and burn.
                    float wind=lerp(4.2,1.2,_Lit),d=9;
                    for(int k=0;k<3;k++) d=min(d,abs(y-.5*(1-_Lit*.5)*sin(uv.x*wind+k*2.094-time*3)));
                    float strand=smoothstep(.3,.08,d),bead=smoothstep(.8,1,sin(uv.x*2.3-time*9)*.5+.5);
                    float soft=smoothstep(1,0,abs(y));
                    return mix(t*(strand*(1+.9*_Lit)+bead*soft*.8+soft*.12),strand*.85+soft*.1,a*i.color.a);
                }
                UNITY_BRANCH if(kind==17)
                {
                    if(r>1) discard;
                    // Bronze grown through with gills. _Lit 1: somebody stands on it; _Dir.y 1: only whoever sent it on.
                    float rings_=smoothstep(.5,1,sin(r*44-time*(1+5*_Lit))*.5+.5);
                    float gills=smoothstep(.3,.9,abs(sin(ang*18)))*smoothstep(.25,.4,r)*smoothstep(.72,.6,r);
                    float rim=smoothstep(.05,.012,abs(r-.95)),inner=smoothstep(.03,.008,abs(r-.74));
                    float timer=step(frac(ang/TAU+1),_Fill)*smoothstep(.075,.04,abs(r-.845));
                    float marks=0;
                    for(int k=0;k<3;k++) if(k<_Dir.x) marks=max(marks,smoothstep(.085,.05,length(uv-float2((k-(_Dir.x-1)*.5)*.24,0))));
                    float3 c0=lerp(t,float3(1,.3,.2),_Dir.y);
                    float calm=smoothstep(1,.6,r);
                    float3 c=c0*(rim*1.15+inner*.5+gills*(.12+.4*_Lit)+rings_*calm*(.07+.35*_Lit)+timer*1.8)+lerp(c0,1,.5)*marks*1.6;
                    return mix(c,max(max(rim*.75,timer*.9),max(marks,calm*(.22+.2*_Lit)+gills*.2)),a);
                }
                UNITY_BRANCH if(kind==18)
                {
                    if(r>1) discard;
                    float rim=smoothstep(.014,.003,abs(r-.985))*step(.32,frac(ang/TAU*36+time*.12));
                    float way=smoothstep(.62,.92,frac(r*6-time*1.5))*smoothstep(1,.8,r)*smoothstep(.1,.4,r)*smoothstep(.9,1,cos(ang*12));
                    float web=veins(uv*9,.1)*smoothstep(.22,.05,r);
                    return mix(t*(rim*1.6+way*.5+web),max(rim*.8,way*.3+web*.6+.07*(1-r)),a);
                }
                UNITY_BRANCH if(kind==19)
                {
                    float cap=smoothstep(0,1,uv.x)*smoothstep(0,1,_Length-uv.x);
                    float at=_Fill*_Length,gone=step(uv.x,at);
                    float edge=smoothstep(.16,.03,abs(abs(y)-.8)),arrow=smoothstep(.55,.9,frac(uv.x*.5-abs(y)*-.35-time*1.6))*smoothstep(1,.5,abs(y));
                    float wake=exp(-max(0,at-uv.x)*.55)*gone*smoothstep(1,.1,abs(y));
                    return mix(t*(edge*.65*(1-gone)+arrow*.6*(1-gone)+wake*1.5),edge*.4*(1-gone)+arrow*.28+wake*.5+.06,a*cap);
                }
                {
                    float2 p=uv*2-1;float q=length(p),b=atan2(p.y,p.x);
                    float core=smoothstep(.36,.28,q),gills=abs(sin(b*9+time*5+q*7));
                    float halo=exp(-q*q*4.5)*smoothstep(1,.6,q),ring=smoothstep(.06,0,abs(q-.52-.05*sin(time*19)));
                    return mix(t*(core*(.8+.7*gills)+halo*.9+ring*.8)+core*.35,core*.8+halo*.2,a);
                }
            }
            ENDCG
        }
    }
    Fallback Off
}

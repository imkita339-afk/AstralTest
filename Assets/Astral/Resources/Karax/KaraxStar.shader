Shader "Astral/Karax/Star"
{
    // Karax's attacks: windows cut through the floor into deep space, drawn with lines of star light. Premultiplied,
    // so the dark body shows on a pale floor and the light on top of it glows.
    // _Kind: 0 a round mark (uv -1..1): orbits close in on the middle as _Fill goes 0..1; _Live flashes at the strike
    //        1 a strip (uv.x metres, uv.y across 0..1): _Fill 0..1 of its length is already taken
    //        2 a ring of Saturn (uv.x metres around, uv.y across, 1 = its front)
    //        3 a standing wall of bent space (uv.x metres, uv.y up)
    //        4 the floor around a black hole (uv -1..1): light winds into it, _Fill is how far it has closed
    //        5 the eclipse's light over the whole floor (uv -1..1), dark in the planets' shadows (_Umbra, _Sun)
    //        6 a black hole seen by the camera (a quad, uv -1..1): the sphere, its photon ring and the disc
    //        7 what is left on the floor (uv -1..1): a burnt constellation, _Fill its age
    //        8 a line of light (uv.x metres, uv.y across): the hand, beams, streams
    //        9 a corona (a quad, uv -1..1): rays around an open core
    //        10 a fan behind a turning line (uv.x metres from the middle, uv.y 0..1 from the line back)
    //        11 a round mark a group catches together: arrows run inward (uv -1..1)
    Properties
    {
        _Tint("Light",Color)=(1,.8,.4,1)
        _Deep("Deep",Color)=(.035,.02,.11,1)
        _Kind("Kind",Float)=0
        _Fill("Fill",Float)=0
        _Live("Live",Float)=0
        _Length("Length",Float)=1
        _Seed("Seed",Float)=0
        _Sun("Core",Vector)=(0,0,0,0)
        _Shade("Shadow half width, start",Vector)=(1.9,1.3,0,0)
        _Near("Reaches over things",Float)=4
    }
    SubShader
    {
        Tags {"Queue"="Transparent-12" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest [_Near] Blend One OneMinusSrcAlpha
            Offset -1,-1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Tint,_Deep,_Sun,_Shade;float _Kind,_Fill,_Live,_Length,_Seed;
            float4 _Umbra[8];
            struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 w:TEXCOORD1;float4 color:COLOR;};
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.w=mul(unity_ObjectToWorld,v.vertex).xyz;o.color=v.color;return o; }

            float hash(float2 p) { p=frac(p*float2(123.34,456.21));p+=dot(p,p+45.32);return frac(p.x*p.y); }
            float noise(float2 p)
            {
                float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y);
            }
            float line1(float d,float w) { return exp(-d*d/(w*w)); }
            // Stars on a plane: one in about a third of the cells.
            float stars(float2 p,float size)
            {
                float2 c=floor(p),f=frac(p)-.5;float h=hash(c);
                f-=(float2(hash(c+7.1),hash(c+3.7))-.5)*.6;
                float tw=.6+.4*sin(_Time.y*(1.5+h*4)+h*40);
                return step(.64,h)*exp(-dot(f,f)/(size*size))*tw;
            }
            // Deep space behind the floor at this point: it shifts with the eye, so the floor looks cut open.
            float3 space(float3 w,float3 tint)
            {
                float3 v=normalize(w-_WorldSpaceCameraPos);
                float2 slide=v.xz/max(.25,-v.y);
                float2 p=w.xz+slide*1.6,q=w.xz+slide*4;
                float cloud=noise(q*.35+_Time.y*.05)*noise(q*.9-_Time.y*.04);
                float3 c=_Deep.rgb*(.6+cloud*1.6)+float3(.16,.06,.34)*cloud*cloud*1.6+tint*cloud*cloud*.22;
                c+=float3(.9,.9,1)*(stars(p*1.3,.07)*.9+stars(q*2.1,.09)*.55);
                return c;
            }

            float4 frag(v2f i):SV_Target
            {
                float3 tint=_Tint.rgb*i.color.rgb;float alpha=_Tint.a*i.color.a;
                float2 p=i.uv;float t=_Time.y;
                float3 glow=0;float body=0;float3 deep=0;

                if(_Kind<.5 || (_Kind>10.5 && _Kind<11.5))
                {
                    float r=length(p);if(r>1) discard;
                    float a=atan2(p.y,p.x);bool together=_Kind>1;
                    float taken=smoothstep(_Fill+.02,_Fill-.02,r);
                    body=lerp(.42,.93,taken)*smoothstep(1,.965,r);
                    deep=space(i.w,tint);
                    float rim=line1(r-.955,.018)+.35*line1(r-.955,.06);
                    glow+=tint*rim*(1.1+.5*_Fill);
                    glow+=tint*line1(r-_Fill,.02)*1.2*step(.02,_Fill);
                    if(together)
                    {
                        // Arrows run to the middle.
                        float s=frac(a/6.28318*8+.5)-.5,m=frac(r*3+t*.9+abs(s)*1.4);
                        glow+=tint*smoothstep(.2,.05,abs(m-.5))*smoothstep(.42,.2,abs(s))*smoothstep(.12,.3,r)*smoothstep(.94,.8,r)*.9;
                    }
                    else for(int k=0;k<3;k++)
                    {
                        // Orbits close in, each with its planet.
                        float o=1-frac(_Fill*1.7+k/3.0);
                        float turn=t*(1.4+k*.7)+k*2.1+_Seed;
                        glow+=tint*line1(r-o,.009)*.75*smoothstep(0,.12,o);
                        float2 at=float2(cos(turn),sin(turn))*o;
                        glow+=lerp(tint,1,.6)*line1(length(p-at),.035)*1.5;
                        float behind=frac((turn-a)/6.28318);
                        glow+=tint*line1(r-o,.02)*pow(saturate(1-behind*2.2),2)*.8;
                    }
                    glow+=lerp(tint,1,.5)*_Live*(line1(r-1+_Live*.5,.12)*1.4+.5*(1-r));
                }
                else if(_Kind<1.5)
                {
                    float y=abs(p.y*2-1),x=p.x/max(.01,_Length);
                    float taken=smoothstep(_Fill+.015,_Fill-.015,x);
                    body=lerp(.36,.88,taken)*smoothstep(1,.94,y)*smoothstep(0,.015,x)*smoothstep(1,.97,x);
                    deep=space(i.w,tint);
                    glow+=tint*(line1(y-.95,.028)*1.1+line1(x-_Fill,.4/_Length)*1.4*step(y,.95));
                    // Chevrons of stars run along it.
                    float c=frac((p.x+y*1.1)*.42-t*2.2);
                    glow+=tint*smoothstep(.13,.02,abs(c-.5))*smoothstep(.95,.5,y)*(.28+.55*taken);
                    glow+=lerp(tint,1,.5)*_Live*smoothstep(1,0,y)*.7;
                }
                else if(_Kind<2.5)
                {
                    // Bands of ice and dust, dense at the front, with Cassini's gap.
                    float y=p.y;
                    float band=.5+.5*sin(y*38+sin(y*9)*2);
                    float gap=smoothstep(.015,.05,abs(y-.55));
                    float grain=noise(float2(p.x*2.6-t*1.2,y*16));
                    float edge=smoothstep(0,.12,y)*smoothstep(1,.96,y);
                    float3 ice=lerp(float3(.32,.2,.13),float3(1,.86,.6),band*.6+grain*.4);
                    body=edge*gap*(.72+.28*band);
                    deep=lerp(space(i.w,tint),ice*.72,.45+.4*band);
                    glow+=tint*(line1(y-.95,.035)*1.6+.3*line1(y-.95,.14))+lerp(tint,1,.4)*pow(grain,7)*2.2*edge*gap;
                }
                else if(_Kind<3.5)
                {
                    // A standing fold of space: its grid bends toward the crest.
                    float up=p.y;
                    float bend=sin(p.x*.55+t*.7)*.12*up;
                    float gx=abs(frac((p.x+sin(up*3.2+p.x*.4)*.5*up)*.62)-.5),gy=abs(frac((up+bend)*6-t*1.1)-.5);
                    float grid=smoothstep(.06,.0,gx-.0)*.7+smoothstep(.1,.0,gy)*.75;
                    float crest=line1(up-.93-bend*.4,.05);
                    float ends=smoothstep(0,.5,p.x)*smoothstep(0,.5,_Length-p.x);
                    body=(lerp(.97,.86,up)*smoothstep(1,.93,up))*ends;
                    deep=space(i.w+float3(0,0,0)+i.w.yyy*float3(.5,0,.5),tint);
                    glow+=tint*(grid*lerp(.5,.16,up)+crest*2.3+.5*line1(up-.9,.16)+exp(-up*9)*1.3)*ends;
                    glow+=float3(1,.95,.85)*stars(float2(p.x*1.6,up*5-t*.9),.1)*ends;
                }
                else if(_Kind<4.5)
                {
                    float r=length(p);if(r>1) discard;
                    float a=atan2(p.y,p.x);float mouth=_Length;   // radius of the mouth, share of the mark
                    float wind=a*3/6.28318+log(max(r,.02))*1.7+t*(.5+_Fill*1.1);
                    float arm=pow(.5+.5*sin(wind*6.28318),5);
                    float inner=smoothstep(mouth,mouth*.92,r);
                    float closing=lerp(1,mouth,_Fill);
                    body=smoothstep(1,.55,r)*.55+inner*.5;
                    deep=lerp(space(i.w,tint),0,smoothstep(mouth,mouth*.3,r));
                    glow+=tint*arm*smoothstep(1,.5,r)*smoothstep(mouth*.5,mouth,r)*(.35+.5*_Fill);
                    glow+=lerp(tint,1,.5)*stars(float2(a*4+r*3,log(max(r,.02))*5+t*(1.6+_Fill*2)),.12)*smoothstep(1,.6,r)*step(mouth*.6,r)*1.3;
                    glow+=tint*(line1(r-mouth,.012)*1.5+line1(r-closing,.008)*1.1);
                    glow+=lerp(tint,1,.6)*_Live*(line1(r-mouth*(1-_Live*.6),.08)*1.5);
                }
                else if(_Kind<5.5)
                {
                    float r=length(p);if(r>1) discard;
                    float2 o=i.w.xz-_Sun.xz;float far=length(o);
                    float shade=0,rim=0;
                    for(int k=0;k<8;k++)
                    {
                        if(_Umbra[k].w<.5) continue;
                        float2 d=_Umbra[k].xz-_Sun.xz;float m=length(d);d/=max(m,.01);
                        float along=dot(o,d)-(m-_Shade.y),side=abs(o.x*d.y-o.y*d.x);
                        float inside=smoothstep(_Shade.x+.12,_Shade.x-.12,side)*smoothstep(-.15,.15,along);
                        shade=max(shade,inside);
                        rim=max(rim,max(line1(side-_Shade.x,.1)*smoothstep(-.1,.2,along),line1(along,.1)*step(side,_Shade.x)));
                    }
                    float edge=smoothstep(1,.97,r);
                    // Light floods outward from his core: rays and a front that reaches the edge at the strike.
                    float a=atan2(o.y,o.x);
                    float rays=.5+.5*noise(float2(a*9,t*.6-far*.05));
                    float front=_Fill*_Length;
                    float lit=smoothstep(front+1.2,front-1.2,far)*(1-shade);
                    body=lerp(lit*(.3+.42*_Fill),.84,shade)*edge;
                    deep=lerp(tint*float3(1,.62,.25)*(.45+.5*_Fill)*rays,space(i.w,float3(.4,.7,1)),shade);
                    glow+=tint*lit*rays*_Fill*_Fill*.35*edge;
                    glow+=float3(.45,.85,1)*rim*1.3*edge;
                    glow+=tint*line1(far-front,.5)*(1-shade)*.8*edge;
                    glow+=float3(1,.55,.2)*_Live*(1-shade)*(.25+.35*rays)*edge;
                }
                else if(_Kind<6.5)
                {
                    float r=length(p);if(r>1) discard;
                    float hole=smoothstep(.36,.345,r);
                    float photon=line1(r-.385,.014)*1.6+line1(r-.41,.05)*.6;
                    // The disc: seen from above its plane, the far side bent over the hole.
                    float2 q=float2(p.x,p.y*3.4);float d=length(q);
                    float swirl=.55+.45*sin(atan2(q.y,q.x)*5-t*7+d*16)*noise(float2(d*14,atan2(q.y,q.x)*3-t*3));
                    float ring=smoothstep(.42,.52,d)*smoothstep(1,.62,d)*swirl;
                    float front=step(p.y,0);
                    float over=(line1(r-.47,.055)*smoothstep(-.1,.3,p.y))*.9;
                    float beam=1-.55*p.x;
                    float disc=ring*lerp(1-hole,1,front);
                    body=max(hole,saturate(disc*1.1))*smoothstep(1,.9,r);
                    deep=0;
                    glow+=(tint*disc*1.15+float3(1,.9,.7)*ring*ring*lerp(1-hole,1,front)*.6)*beam;
                    glow+=lerp(tint,1,.55)*(photon+over)*beam*lerp(1,.25,saturate(disc*2)*front);
                    glow*=smoothstep(1,.85,r);
                }
                else if(_Kind<7.5)
                {
                    float r=length(p);if(r>1) discard;
                    float left=1-_Fill;
                    float ragged=.62+.3*noise(p*4+_Seed);
                    body=smoothstep(ragged,ragged*.55,r)*.86*smoothstep(0,.5,left);
                    deep=space(i.w,tint);
                    // A constellation burnt into the floor: five stars joined by lines.
                    float2 last=0;
                    for(int k=0;k<6;k++)
                    {
                        float h=hash(float2(k,_Seed)),ang=k*2.4+_Seed;
                        float2 at=float2(cos(ang),sin(ang))*(.2+.5*h);
                        glow+=lerp(tint,1,.5)*(line1(length(p-at),.03)*1.5+.35*line1(length(p-at),.09))*left;
                        if(k>0)
                        {
                            float2 pa=p-last,ba=at-last;float m=saturate(dot(pa,ba)/dot(ba,ba));
                            glow+=tint*line1(length(pa-ba*m),.011)*left*.9;
                        }
                        last=at;
                    }
                    glow+=tint*line1(r-ragged,.05)*.5*left*left;
                }
                else if(_Kind<8.5)
                {
                    float y=abs(p.y*2-1);
                    float ends=smoothstep(0,.4,p.x)*smoothstep(0,.4,_Length-p.x);
                    body=smoothstep(1,.45,y)*.8*ends;
                    deep=_Deep.rgb;
                    float pulse=.7+.3*sin(p.x*1.9-t*9);
                    float core=line1(y,lerp(.1,.26,_Live));
                    glow+=(lerp(tint,1,.45*_Live)*core*(.6+1.1*_Live)*pulse+tint*line1(y-.62,.1)*.5)*ends;
                    // Stars sit on it like on a constellation's line.
                    float n=p.x/2.4;float2 c=float2((frac(n)-.5)*2.4,(p.y-.5)*2*_Sun.w);
                    if(_Sun.w>0) glow+=lerp(tint,1,.65)*exp(-dot(c,c)*14)*(.9+.8*_Live)*ends;
                }
                else if(_Kind<9.5)
                {
                    float r=length(p);if(r>1) discard;
                    float a=atan2(p.y,p.x);
                    float rays=noise(float2(a*5+3,t*.9+_Seed))*noise(float2(a*13,-t*1.4));
                    float soft=pow(1-r,2.2);
                    glow+=tint*(soft*.75+rays*pow(1-r,1.3)*1.5)+lerp(tint,1,.7)*line1(r,.13)*.8;
                    glow+=lerp(tint,1,.6)*_Live*soft*1.1;
                    body=soft*.4;deep=tint*float3(.4,.2,.5);
                }
                else
                {
                    float back=p.y;
                    body=pow(1-back,2)*.62*smoothstep(0,1,p.x)*smoothstep(0,.6,_Length-p.x);
                    deep=space(i.w,tint);
                    glow+=tint*pow(1-back,5)*.45*smoothstep(0,1,p.x);
                }
                body=saturate(body)*alpha;
                return float4(deep*body+glow*alpha,body);
            }
            ENDCG
        }
    }
    Fallback Off
}

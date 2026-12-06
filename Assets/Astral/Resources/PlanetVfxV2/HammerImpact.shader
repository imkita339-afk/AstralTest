Shader "Astral/VFX v2/Hammer impact"
{
    Properties
    {
        _Layer ("Contact / pressure / fracture / ground / chip / shield", Float) = 0
        _Emblem ("Irritation crystal", 2D) = "white" {}
        _Guard ("Shield response, strength, motion, opacity", Vector) = (0,0,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+12" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            struct Input { float4 vertex:POSITION; fixed4 color:COLOR; float4 uv:TEXCOORD0; };
            struct Varyings { float4 pos:SV_POSITION; fixed4 color:COLOR; float4 uv:TEXCOORD0; };
            sampler2D _Emblem;
            float _Layer;
            float4 _Guard;
            Varyings vert(Input v)
            {
                Varyings o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o;
            }
            float ridge(float d,float w) { return 1-smoothstep(w,w+max(fwidth(d),.0025),abs(d)); }
            float hash(float x) { return frac(sin(x*123.97+16.3)*4375.21); }
            float4 pigment(float3 rgb,float a) { a=saturate(a);return float4(rgb*a,a); }
            static const float Tau=6.2831853;
            static const float3 Hot=float3(1,.91,.69);

            float4 contact(float2 p,float t,float4 tint)
            {
                float r=length(p);
                float needle=abs(p.y)*lerp(11,26,t)+abs(p.x)*lerp(1,1.7,t);
                float spur=abs(p.x+p.y*.34)*7+abs(p.y)*2.8;
                float core=exp(-r*r*95)*(1-t);
                float cut=pow(saturate(1-min(needle,spur)),1.6);
                float rim=ridge(r-lerp(.10,.49,t),.012)*(1-smoothstep(.15,.83,abs(p.y)))*smoothstep(-.12,.3,p.x);
                float a=(core+cut*.95+rim*.62+exp(-r*9)*.35)*pow(1-t,1.35);
                return pigment(lerp(tint.rgb,Hot,saturate(core+cut*.87))*1.18,a*tint.a);
            }

            float4 pressure(float2 p,float t,float seed,float4 tint)
            {
                float a=atan2(p.y,p.x),r=length(p);
                float grit=sin(5*a+seed)*.009+sin(11*a-seed)*.005+sin(23*a+seed)*.002;
                float progress=1-pow(1-t,2.1);
                float d=r-(.065+.91*progress+grit*smoothstep(0,.35,t));
                float fade=(1-smoothstep(.63,1,t))*smoothstep(0,.05,t);
                float section=.18+.82*smoothstep(-.55,.55,sin(a*3+seed)+.58*sin(a*7-seed));
                float lip=ridge(d,.0045+.0035*section)*section;
                float shoulder=ridge(d+.017+.005*sin(15*a+seed),.006)*section;
                float echo=ridge(d+.061+.048*t+.012*sin(a*9+seed),.004)*smoothstep(-.35,.72,sin(5*a+seed))*smoothstep(.08,.27,t);
                float wake=exp(-abs(d+.045)*22)*(1-smoothstep(-.023,.01,d))*section;
                float inner=ridge(d+.16+.05*t,.0038)*smoothstep(.05,.72,sin(a*9+seed))*smoothstep(.13,.33,t);
                float3 color=lerp(tint.rgb,lerp(tint.rgb,Hot,.78),lip*.85);
                return pigment(color*(1+lip*.28),(lip+shoulder*.42+echo*.64+wake*.31+inner*.42)*fade*tint.a);
            }

            // Irregular rays share their first segment before branching near the outside.
            float faults(float2 p,float seed,float reach)
            {
                float r=length(p),a=atan2(p.y,p.x)/Tau+.5;
                float sector=floor(a*9),id=fmod(sector,9),u=frac(a*9)-.5;
                float h=hash(id+seed);
                float kink=(h-.5)*.49+sin(r*(8+h*6)+id)*.065+abs(sin(r*13+h*8))*.075;
                float dist=abs(u-kink)*max(.12,r);
                float fork=abs(u-kink-(r-.32)*(.64+h))*max(.12,r);
                float w=lerp(.013,.0025,saturate(r));
                float cut=max(ridge(dist,w),ridge(fork,w*.55)*smoothstep(.30,.46,r));
                return cut*(1-smoothstep(reach*(.58+.42*h)-.07,reach*(.58+.42*h),r))*smoothstep(.05,.18,r);
            }
            float4 fracture(float2 p,float t,float seed,float4 tint)
            {
                float r=length(p),impact=smoothstep(.085,.45,t),outward=1-pow(1-impact,2);
                float2 pieces=sign(p+float2(.21*p.y,-.13*p.x));
                float2 original=p-pieces*(.14*outward);
                float2 texcoord=original/(.67-.18*impact)+.5;
                float4 gem=tex2D(_Emblem,saturate(texcoord));
                float inside=step(0,min(texcoord.x,texcoord.y))*step(max(texcoord.x,texcoord.y),1);
                float2 side=pieces*float2(original.x+.21*original.y,original.y-.13*original.x);
                float fragment=smoothstep(-.004,.003,min(side.x,side.y));
                float jewel=gem.a*inside*fragment*(1-smoothstep(.24,.76,t));
                float veins=faults(p,seed,.24+.72*outward)*smoothstep(.08,.26,t)*(1-smoothstep(.45,1,t));
                float casing=ridge(r-(.39-.16*smoothstep(0,.19,t)),.006)*(1-smoothstep(.12,.27,t))*
                    smoothstep(-.2,.6,cos(atan2(p.y,p.x)*4+.4));
                float hotCore=exp(-r*r*42)*exp(-abs(t-.22)*11);
                float alpha=max(jewel,max(veins*.97,casing*.78))+hotCore*.65;
                float3 rgb=lerp(lerp(tint.rgb,Hot,veins*.74+hotCore*.24),gem.rgb,saturate(jewel));
                return pigment(rgb+Hot*hotCore*.52,alpha*tint.a);
            }
            float4 groundCracks(float2 p,float t,float seed,float4 tint)
            {
                float r=length(p),reach=.1+.9*(1-pow(1-saturate(t*2.7),2));
                float cut=faults(p,seed,reach);
                float veil=exp(-r*r*5)*.13*smoothstep(0,.15,t);
                float fade=1-smoothstep(.26,1,t);
                float3 rgb=lerp(tint.rgb,Hot,saturate(1-r)*fade*.82);
                return pigment(rgb,(cut+veil)*fade*tint.a);
            }
            float4 shard(float2 p,float t,float4 tint)
            {
                float edge=abs(p.x+.21*p.y)*2.2+abs(p.y)*.96;
                float mask=1-smoothstep(.93,1.02,edge);
                float facet=step(.02+.14*p.y,p.x);
                float bevel=smoothstep(.65,.96,edge)*saturate(.6-p.x);
                float3 color=lerp(tint.rgb*.42,lerp(tint.rgb,Hot,.49),facet)+Hot*bevel*.67;
                return pigment(color,mask*(1-smoothstep(.43,1,t))*tint.a);
            }
            float4 shield(float2 p)
            {
                float width=.93-.38*saturate((p.y-.35)/.65)-.72*saturate((-.29-p.y)/.71);
                float contour=min(width-abs(p.x),min(.91-p.y,p.y+.98));
                float aa=max(fwidth(contour),.007);
                float mask=smoothstep(-aa,aa,contour);
                float edge=(1-smoothstep(.018,.050+aa,contour))*mask;
                float seam=ridge(p.x+(p.y-.2)*.23,.009)*smoothstep(-.76,.18,p.y);
                float face=step(0,p.x+(p.y-.2)*.23);
                float glint=exp(-abs(p.y-lerp(-1.2,1.25,_Guard.x))*9)*_Guard.z;
                float3 skin=lerp(float3(.025,.20,.27),float3(.15,.68,.64),face*.64+glint*.28);
                float3 rim=lerp(float3(.33,1,.85),Hot,saturate(.32+p.y*.43+_Guard.x*.47));
                float density=.09+face*.065+_Guard.y*.08+glint*.15;
                return pigment(lerp(skin,rim,max(edge,seam*.58)),mask*(density+edge*.69+seam*.23)*_Guard.w);
            }
            float4 frag(Varyings i):SV_Target
            {
                float2 p=i.uv.xy*2-1;
                float t=saturate(i.uv.z),seed=i.uv.w*12.7;
                if(_Layer<.5) return contact(p,t,i.color);
                if(_Layer<1.5) return pressure(p,t,seed,i.color);
                if(_Layer<2.5) return fracture(p,t,seed,i.color);
                if(_Layer<3.5) return groundCracks(p,t,seed,i.color);
                if(_Layer<4.5) return shard(p,t,i.color);
                return shield(p);
            }
            ENDCG
        }
    }
    Fallback Off
}

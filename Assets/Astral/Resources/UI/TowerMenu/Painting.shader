Shader "Astral/UI/Tower Menu"
{
    Properties
    {
        [PerRendererData] _MainTex ("Painting atlas", 2D) = "white" {}
        _Clock ("Time", Float) = 0
        _Pointer ("Pointer", Vector) = (0,0,0,0)
        _ArtToClip ("Art pixel to clip space", Vector) = (0,0,0,0)
        _SceneTint ("Page tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Clock;
            float4 _Pointer, _ArtToClip, _SceneTint;
            struct Input
            {
                float4 vertex : POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 local : TEXCOORD1;
                float4 art : TEXCOORD2;
                float4 settings : TEXCOORD3;
            };
            struct Output
            {
                float4 pos : SV_POSITION;
                fixed4 color : COLOR;
                float2 uv : TEXCOORD0;
                float4 local : TEXCOORD1;
                float4 settings : TEXCOORD2;
                float effect : TEXCOORD3;
                float4 screen : TEXCOORD4;
            };
            float wave(float period,float phase) { return sin(_Clock*6.2831853/period+phase); }
            float bell(float phase,float center,float width)
            {
                float d=(phase-center)/width;
                return exp(-d*d);
            }
            float2 pose(float2 p,float phase,float gust)
            {
                float neck = 589+9*saturate((p.x-1221)/125);
                float hood=1-smoothstep(neck-8,neck+12,p.y);
                float chest=1-smoothstep(614,737,p.y);
                float left=smoothstep(651,679,p.y)*(1-smoothstep(1215,1239,p.x));
                float right=smoothstep(646,670,p.y)*smoothstep(1357,1381,p.x);
                float hem=smoothstep(627,676,p.y)*(1-smoothstep(693,711,p.y))*max(bell(p.x,1290,39),bell(p.x,1352,24));
                float breath=.72*wave(4.3,-.6)+.28*wave(4.9,.4);
                float glance=bell(phase,6.1,2.1)-.53*bell(phase,15.4,2.3);
                float wrist=bell(phase,6.95,1.8);
                float angle=.063*glance+.022*wave(8.7,.1);
                float2 joint=p-float2(1305,595);
                float2 offset=float2((1.85*wave(11.9,.7)-2.5*glance)*(1-smoothstep(656,736,p.y)),-3.8*chest*breath);
                offset+=hood*float2(-angle*joint.y-6.5*glance-.044*glance*joint.x,angle*joint.x-3.8*glance);
                offset+=left*float2(1.9*breath+1.6*glance,1.3*breath)-right*float2(1.6*breath+6.6*wrist,10*wrist+.9*breath);
                offset.x+=hem*(2.8*wave(5.8,.45)+1.4*gust);
                return offset;
            }
            Output vert(Input i)
            {
                Output o;
                o.pos=UnityObjectToClipPos(i.vertex); o.uv=i.uv; o.local=i.local; o.settings=i.settings;
                o.color=i.color; o.color.rgb*=_SceneTint.rgb;
                int effect=(int)i.art.w; o.effect=i.art.w;
                const float2 depths[7]={float2(1,.6),float2(3,2),float2(5,3),float2(8,4),float2(10,5),float2(13,7),float2(17,9)};
                float2 d=-_Pointer.xy*depths[(int)i.art.z];
                float phase=fmod(_Clock,21.0),gust=bell(phase,6.6,2)+.34*bell(phase,15,2.6);
                float4 s=i.settings;
                if(effect==1) d+=float2(s.x*wave(s.y,s.z),s.w*wave(s.y*.73,s.z+.5));
                if(effect==2) o.color.a*=s.x+s.y*bell(phase,s.z,s.w);
                if(effect==3) d.x+=s.x*(wave(5.8,s.y)+.3*wave(3.8,s.y+1)+.8*gust)*pow(saturate(1-i.local.y),1.6);
                if(effect==4) d+=pose(i.art.xy,phase,gust);
                if(effect==5 || effect==11)
                {
                    float life=frac(_Clock*s.z+s.w);
                    d+=float2(s.x*life+2*sin(5*life+s.w*6.28),-s.y*life);
                    o.color.a*=pow(saturate(sin(3.14159*life)),1.4);
                    if(effect==11) o.color.a*=bell(phase,9,2.5);
                }
                if(effect==7) o.color.a*=s.x+s.y*wave(s.z,s.w);
                if(effect==10)
                {
                    float above=(1-i.local.y)*i.local.w;
                    d+=float2(-s.x*above,(1+s.y)*above);
                }
                if(effect==12) d=0;
                o.pos.xy+=d*_ArtToClip.xy*float2(1,_ProjectionParams.x)*o.pos.w;
                o.screen=ComputeScreenPos(o.pos);
                return o;
            }
            fixed4 frag(Output i) : SV_Target
            {
                int effect=(int)(i.effect+.5);
                float2 uv=i.uv,local=i.local.xy;
                float4 s=i.settings;
                if(effect==12)
                {
                    float2 screen=i.screen.xy/i.screen.w;
                    float shade=.55*(1-smoothstep(.04,.62,screen.x))+.10*(1-smoothstep(0,.40,screen.y));
                    return fixed4(.034,.026,.057,shade*i.color.a);
                }
                float alpha=1;
                if(effect==6)
                {
                    float2 radii=2*local-1;
                    float edge=s.w>.5 ? saturate((1-dot(radii,radii))/.30) :
                        saturate(min(local.x,1-local.x)*7)*saturate(min(local.y,1-local.y)*9);
                    float sway=.75*wave(s.y,.8)+.24*wave(s.y*.61,1.3);
                    uv.y+=i.local.z*(.8*radii.x+.23*radii.x*radii.x-.13)*s.z*sway*bell(local.y,s.x,.24)*edge;
                    alpha=edge;
                }
                if(effect==8) alpha=s.x+s.y*bell(fmod(_Clock,21),s.z+(1-local.y)*2.1,s.w);
                if(effect==9) alpha=s.z*bell(local.x,.5+.47*wave(s.x,s.y)-.12*local.y,.23);
                fixed4 tex=tex2D(_MainTex,uv);
                if(effect==6)
                {
                    // The round porthole, narrow vertical gauge and oil slit have
                    // different aspect ratios. Keep the bubbles small and inside the fluid.
                    float aspect=s.w>.5 ? .96 : (s.x>.6 ? 3.3 : .15);
                    for(int n=0;n<3;n++)
                    {
                        float life=frac(_Clock*(.13+.021*n)+s.x+.413*n);
                        float2 center=float2(.32+n*.17+.03*sin(life*5+n),lerp(.87,s.x+.025,life));
                        float2 dist=(local-center)*float2(aspect,1);
                        float bubble=(1-smoothstep(.008,.028,length(dist)))*sin(3.14159*life)*alpha;
                        tex.rgb+=bubble*fixed3(.12,.14,.10);
                    }
                }
                if(effect==10) tex.rgb=1;
                return fixed4(tex.rgb*i.color.rgb,tex.a*i.color.a*alpha);
            }
            ENDCG
        }
    }
}

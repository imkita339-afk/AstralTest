Shader "Astral/Planets/Battle Matter"
{
    Properties
    {
        [PerRendererData] _PlanetTint ("Matter", Color) = (0.6, 0.8, 1, 1)
        [PerRendererData] _PlanetTimeline ("Form, Time, Seed, Gain", Vector) = (2, 0, 0, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent+21" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            UNITY_INSTANCING_BUFFER_START(Planet)
                UNITY_DEFINE_INSTANCED_PROP(float4, _PlanetTint)
                UNITY_DEFINE_INSTANCED_PROP(float4, _PlanetTimeline)
            UNITY_INSTANCING_BUFFER_END(Planet)

            struct Pose
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Pixel
            {
                float4 position : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float4 tint : TEXCOORD2;
                float4 timeline : TEXCOORD3;
                float4 screen : TEXCOORD4;
                float eye : TEXCOORD5;
            };
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            float _AstralSoftDepth;

            Pixel vert(Pose v)
            {
                UNITY_SETUP_INSTANCE_ID(v);
                Pixel o;
                o.position=UnityObjectToClipPos(v.vertex);
                o.uv=v.uv;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.tint=UNITY_ACCESS_INSTANCED_PROP(Planet,_PlanetTint);
                o.timeline=UNITY_ACCESS_INSTANCED_PROP(Planet,_PlanetTimeline);
                o.screen=ComputeScreenPos(o.position);
                o.eye=-UnityObjectToViewPos(v.vertex).z;
                return o;
            }

            float feather(float value,float width)
            {
                return 1-smoothstep(width*.64,width+fwidth(value),abs(value));
            }

            float lattice(float2 p)
            {
                float2 i=floor(p),f=frac(p);
                f=f*f*(3-2*f);
                float4 r=frac(sin(dot(i,float2(41.8,289.1))+float4(0,41.8,289.1,330.9))*43758.54);
                return lerp(lerp(r.x,r.y,f.x),lerp(r.z,r.w,f.x),f.y);
            }

            float4 frag(Pixel i) : SV_Target
            {
                float2 p=i.uv*2-1;
                float r=length(p);
                // Interpolation leaves 8 as 7.9999 on some pixels, which would pick another form there.
                float mode=round(i.timeline.x),t=i.timeline.y,seed=i.timeline.z;
                float3 tone=i.tint.rgb,white=lerp(tone,float3(1,.98,.92),.78);
                float bright=0,body=0,shade=0;
                float bounds=1-smoothstep(.94,1,r);
                if(mode<1.5 || mode>=8 && mode<12.5)
                {
                    // Long forms: keep soft edges on the actual world strip, with a tighter
                    // energetic centre. Wide effects follow the same footprint the server uses.
                    float travel=i.uv.y;
                    float endMask=smoothstep(0,.12,travel)*(1-smoothstep(.8,1,travel));
                    float oscillation=sin(travel*21-t*16+seed)*.10+sin(travel*43+t*9+seed)*.034;
                    float x=abs(p.x-oscillation);
                    if(mode>=7.5 && (mode<8.5 || mode>=11.5))
                    {
                        float spread=lerp(.09,1,travel);
                        float fanX=p.x/max(.07,spread);
                        float blade=feather(abs(frac((fanX+.02)*4.7+seed+travel*1.14)-.5),.09);
                        float wake=1-smoothstep(.70,1.04,abs(fanX));
                        float serration=smoothstep(.26,.65,lattice(float2(p.x*11,travel*12)-float2(seed,t*5.8)));
                        body=endMask*wake*(.13+.23*serration);
                        bright=endMask*wake*blade*(.27+.54*serration);
                        white=lerp(white,mode>=11.5 ? float3(.72,.93,1) : float3(1,.92,.72),.16);
                    }
                    else if(mode>=10.5)
                    {
                        float flow=.62+.38*sin(travel*37+t*22+seed);
                        body=endMask*feather(x,.96)*(.24+.20*flow);
                        bright=endMask*feather(x,.25)*(.64+.55*flow);
                    }
                    else if(mode>=9.5)
                    {
                        float rails=feather(x-.33,.07)+.65*feather(x-.63,.09);
                        float flow=smoothstep(.19,.74,lattice(float2(p.x*7,travel*12+t*5)+seed));
                        body=endMask*feather(x,.97)*(.22+.24*flow);
                        bright=endMask*rails*(.23+.6*flow);
                    }
                    else
                    {
                        float fork=feather(p.x-sin(travel*28+t*11+seed)*.31,.085)*.26;
                        float spine=feather(x,mode>=8.5 ? .115 : .19);
                        float run=.64+.36*sin(travel*24-t*19+seed);
                        body=endMask*feather(x,.99)*(.32+.14*run);
                        bright=endMask*(1.12*spine+fork)*(.7+.4*run);
                    }
                }
                else if(mode<2.5)
                {
                    // Contact: prismatic cross under a small soft halo.
                    float a=seed*.71,c=cos(a),s=sin(a);
                    float2 q=float2(c*p.x-s*p.y,s*p.x+c*p.y);
                    float crossShape=max(feather(q.x,.025)/(1+12*abs(q.y)),feather(q.y,.028)/(1+12*abs(q.x)));
                    body=exp2(-r*r*5.3)*.51*bounds;
                    bright=(exp2(-r*r*40)*1.30+crossShape*bounds*.52)*(1-.18*saturate(t*2));
                }
                else if(mode<3.5)
                {
                    float2 q=p*4.8+seed;
                    float n=lattice(q+t*.28);
                    float seams=abs(sin(q.x*1.9+n*4.1)+sin(q.y*2.7-n*6.2));
                    float fissure=feather(seams,.20);
                    body=bounds*(.18+.28*n);
                    shade=bounds*(.13+.22*(1-n));
                    bright=bounds*(fissure*.77+feather(r-.91,.031)*.55)*(.72+.28*sin(n*10+t*3));
                    white=lerp(white,float3(1,.59,.22),.28);
                }
                else if(mode<4.5)
                {
                    float angle=atan2(p.y,p.x);
                    float spiral=sin(angle*5.0-r*19+t*7+seed);
                    float folds=feather(spiral,.34);
                    float inner=feather(r-.39,.12)*(.6+.4*sin(angle*7-t*9));
                    body=bounds*(.23+.23*folds);
                    shade=bounds*(.12+.17*(1-r));
                    bright=bounds*(.36*folds+.54*inner+.67*feather(r-.91,.035));
                }
                else if(mode<5.5)
                {
                    float fog=lattice(p*3.4+float2(-t*1.3,t*.7)+seed);
                    float swirl=.51+.49*sin(atan2(p.y,p.x)*4-r*10+t*5+seed);
                    body=bounds*(1-r)*(.29+.45*fog);
                    bright=bounds*(.27*feather(r-.83,.10)*swirl+.38*exp2(-r*r*5)*(1-r));
                }
                else if(mode<6.5)
                {
                    float shell=sqrt(max(0,1-r*r));
                    float fresnel=pow(1-shell,2);
                    float interference=feather(sin(p.x*22+p.y*9+shell*9-t*3+seed),.25);
                    float caustic=feather(r-.91,.061);
                    body=bounds*(.12+.40*fresnel+.13*interference*fresnel);
                    bright=bounds*(.72*caustic+.36*interference*fresnel+.22*exp2(-dot(p+float2(.37,.2),p+float2(.37,.2))*19));
                }
                else if(mode<7.5)
                {
                    float angle=atan2(p.y,p.x);
                    float pulses=.58+.42*sin(angle*10-t*6+seed);
                    body=bounds*feather(r-.90,.097)*.39;
                    bright=bounds*feather(r-.933,.028)*(.62+.52*pulses);
                }
                else
                {
                    // Opaque-looking, very small three-dimensional prisms use real mesh normals.
                    float3 n=normalize(i.normal);
                    float key=saturate(dot(n,normalize(float3(-.43,.83,.33)))*.5+.5);
                    float rim=pow(saturate(1-abs(n.z)),4);
                    body=.66+key*.28;
                    bright=key*key*.46+rim*.36;
                    shade=(1-key)*.33;
                }
                // Arrival: ground forms announce themselves with one expanding ring of light.
                bool groundForm=mode>=2.5 && mode<5.5 || mode>=6.5 && mode<7.5;
                if(groundForm && t>0)
                {
                    float wave=saturate(t*3.6);
                    bright+=bounds*feather(r-wave,.055)*(1-wave)*1.6;
                    body+=bounds*(1-r)*(1-wave)*.12;
                }
                float opacity=i.tint.a*i.timeline.w;
                // Soft contact: fade where the sheet meets terrain, props or bodies instead of a hard cut.
                if(_AstralSoftDepth>.5)
                {
                    float scene=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
                    bool flat=groundForm || mode>=7.5 && mode<8.5 || mode>=9.5 && mode<10.5 || mode>=11.5 && mode<12.5;
                    opacity*=saturate((scene-i.eye)/(mode>=12.5 ? .05 : flat ? .035 : .22));
                }
                float alpha=saturate((body+shade+bright*.30)*opacity);
                float3 lighting=lerp(tone*.55,tone,body)+white*bright*1.45;
                float3 color=(lighting*(body+bright*.44)+tone*.16*shade)*opacity;
                return float4(color,alpha);
            }
            ENDCG
        }
    }
}

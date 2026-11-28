Shader "Astral/Cemetery/Cohesive Liquid"
{
    Properties
    {
        _Color("Liquid tint",Color)=(.095,.026,.215,1)
        _RimColor("Violet meniscus",Color)=(.36,.16,.62,1)
        _Phase("Material flow",Float)=0
        _Energy("Attack pressure",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Transparent-20" "RenderType"="Transparent"}
        Pass {ColorMask 0 ZWrite On Cull Back}
        Pass
        {
            Tags {"LightMode"="ForwardBase"}
            Blend One OneMinusSrcAlpha
            ZWrite Off ZTest LEqual Cull Back
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "StellarMatterNoise.cginc"
            float4 _Color,_RimColor,_Current;float3 _EmberCenter;float _Phase,_Energy;
            struct vary {float4 pos:SV_POSITION;float3 p:TEXCOORD0;float3 n:TEXCOORD1;float3 world:TEXCOORD2;UNITY_FOG_COORDS(3)};
            vary vert(appdata_base v)
            {
                vary o;o.pos=UnityObjectToClipPos(v.vertex);o.p=v.vertex.xyz;
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.n=UnityObjectToWorldNormal(v.normal);UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            // Fold the same stream around both shoulders. Sampling a second layer along the
            // optical ray gives it parallax and keeps the moving veins inside the liquid.
            float3 currentAt(float3 p,float clock,float2 axis)
            {
                float2 side=float2(-axis.y,axis.x);
                float along=dot(p.xz,axis),across=dot(p.xz,side);
                float3 q=float3(across*4.7,p.y*4.0,along*2.8)
                    -float3(dot(_Current.zw,side)*.66,clock*.035,dot(_Current.zw,axis)*.66);
                float cloud=matterCloud(q+float3(2.8,3.1,1.7));
                float bend=.22*sin(along*5.3+cloud*3.4)+.11*sin(across*7.1-along*3.8+clock*.20);
                float fold=(p.y*.82+across*.51+along*.28+bend+cloud*.25)*27.0-clock*.18;
                float crest=pow(saturate(.5+.5*cos(fold)),4.0);
                return float3(crest*(.40+.60*smoothstep(.22,.7,cloud)),cloud,-sin(fold)*(.35+.65*crest));
            }
            float specks(float2 p,float seed)
            {
                float2 g=p+seed,cell=floor(g);
                float pick=step(.91,matterHash(float3(cell,seed)));
                float2 offset=float2(matterHash(float3(cell,3.7)),matterHash(float3(cell,8.8)))*.52+.24;
                float r=length(frac(g)-offset);
                float footprint=length(fwidth(g));
                return pick*(1-smoothstep(.036,.087+min(.12,footprint*.32),r))*(1-smoothstep(.55,1.30,footprint));
            }
            float flecks(float3 p,float3 weights,float freq,float seed)
            {
                return dot(weights,float3(specks(p.yz*freq,seed),specks(p.xz*freq,seed+9),specks(p.xy*freq,seed+21)));
            }
            float4 frag(vary i):SV_Target
            {
                float3 n=normalize(i.n),eye=normalize(_WorldSpaceCameraPos-i.world);
                float3 ray=-normalize(mul((float3x3)unity_WorldToObject,eye));
                float facing=saturate(dot(n,eye)),rim=pow(1-facing,2.6);
                float3 p=i.p,under=p+ray*(.072+.10*facing);
                float2 axis=normalize(float2(.28,.94)+_Current.xy*.54);
                float3 skin=currentAt(p,_Phase,axis),volume=currentAt(under+float3(.052,.014,-.038),_Phase*.82,axis);
                float3 w=pow(abs(normalize(mul((float3x3)unity_WorldToObject,n))),3);w/=max(.001,w.x+w.y+w.z);
                float3 light=normalize(UnityWorldSpaceLightDir(i.world)+float3(.001,.001,0));
                float diffuse=saturate(dot(n,light))*.46+.46+saturate(n.y)*.17;
                float3 low=lerp(_Color.rgb*.70,float3(.176,.077,.252),volume.y);
                float3 tint=low*diffuse+float3(.095,.048,.159)*volume.x+float3(.098,.055,.167)*skin.x*(.4+.6*skin.y);
                float3 de=_EmberCenter-p;float depth=max(0,dot(de,ray));float3 off=de-depth*ray;
                float d2=dot(off,off);
                float haze=exp(-d2*44-depth*2.5)*(.45+volume.x*.68);
                float coal=exp(-d2*370-depth*3.1);
                tint+=float3(.51,.177,.074)*haze+float3(.60,.28,.095)*coal;
                // Use the slope of the flowing fold in material space so the wet reflection
                // stays continuous across the changing triangles of the liquid isosurface.
                float2 groundSlope=float2(-axis.y,axis.x)*.51+axis*.28;
                float3 slope=UnityObjectToWorldNormal(float3(groundSlope.x,.82,groundSlope.y));
                float3 wet=normalize(n-(slope-n*dot(n,slope))*skin.z*.32);
                float3 reflected=reflect(-eye,wet);
                float ribbon=pow(saturate(dot(reflected,normalize(float3(-.52,.82,.27)))),13);
                float softbox=exp(-13*(reflected.x+.36)*(reflected.x+.36)-47*(reflected.y-.84)*(reflected.y-.84))
                    *smoothstep(-.05,.27,reflected.z);
                float spec=pow(saturate(dot(wet,normalize(eye+light))),48);
                float3 glaze=float3(.74,.61,.88)*(spec*.58+ribbon*.19+softbox*.25)+_RimColor.rgb*rim*(.48+.45*skin.y);
                float points=flecks(under,w,29,7)*(.27+.55*volume.y)+flecks(p,w,16,33)*.55;
                float alpha=.87+.09*rim;
                float3 color=(tint+_RimColor.rgb*_Energy*.04)*alpha+glaze+float3(.87,.67,.96)*points;
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,unity_FogColor.rgb*alpha);return float4(color,alpha);
            }
            ENDCG
        }
    }
}

Shader "Astral/Cemetery/Fractured Basalt"
{
    Properties { _PlateSeat("Rock coordinates",Vector)=(0,0,0,0) }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        Pass
        {
            Tags {"LightMode"="ForwardBase"}
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            #include "StellarMatterNoise.cginc"
            float4 _PlateSeat;
            struct vary {float4 pos:SV_POSITION;float3 p:TEXCOORD0;float3 n:TEXCOORD1;float3 world:TEXCOORD2;UNITY_FOG_COORDS(3)};
            vary vert(appdata_base v)
            {
                vary o;o.pos=UnityObjectToClipPos(v.vertex);o.p=v.vertex.xyz+_PlateSeat.xyz;
                o.n=v.normal;o.world=mul(unity_ObjectToWorld,v.vertex).xyz;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float lineMask(float distance,float width,float aa) {return 1-smoothstep(width,width+aa,distance);}
            float fractureBend(float s,float seed)
            {
                float k=floor(s);return lerp(matterHash(float3(k,seed,3)),matterHash(float3(k+1,seed,3)),frac(s))-.5;
            }
            float facetTint(float2 uv,float key)
            {
                float2 q=uv*7.7;q.x+=q.y*.49;
                float2 tile=floor(q),f=frac(q);
                return matterHash(float3(tile,key+step(1,f.x+f.y)*3.37));
            }
            float jointLight(float3 p,float rough)
            {
                // Slab coordinates used by the native shell in build_cemetery_enemies_v2.
                // Light spills out along the actual recessed joint and dies across the stone.
                float3 a=abs(p);float2 uv;
                if(a.x>a.y && a.x>a.z) uv=float2(-sign(p.x)*p.z,p.y);
                else if(a.y>a.z) uv=float2(p.x,-sign(p.y)*p.z);
                else uv=float2(sign(p.z)*p.x,p.y);
                float2 gap=abs(uv-float2(-.245,-.15));
                float along=min(gap.x,gap.y);
                float edge=1-smoothstep(.006,.031,along);
                float source=.29+.71*exp(-dot(gap,gap)*11);
                return edge*source*(.52+.62*rough)*smoothstep(.415,.475,max(a.x,max(a.y,a.z)));
            }
            float4 frag(vary i):SV_Target
            {
                float3 p=i.p,n=normalize(i.n),a=abs(n);
                float2 uv;float face;
                if(a.x>a.y && a.x>a.z){uv=p.zy;face=2+sign(n.x);}
                else if(a.y>a.z){uv=p.xz;face=5+sign(n.y);}
                else{uv=p.xy;face=8+sign(n.z);}
                float seed=face+dot(_PlateSeat.xyz,float3(4.9,12.7,19.3));
                float bearing=matterHash(float3(seed,2,1))*5.2+.42;
                float2 axis=float2(cos(bearing),sin(bearing));
                float s=dot(uv,axis),h=dot(uv,float2(-axis.y,axis.x));
                float offset=fractureBend(s*10,seed)*.054+fractureBend(s*29,seed+1)*.011;
                float ridge=h+offset;
                float mainD=abs(frac(ridge*2.55+seed*.27)-.5)/2.55;
                float branch=s+.55*h+fractureBend(h*13,seed+8)*.042;
                float branchD=abs(frac(branch*3.2+seed*.39)-.5)/3.2;
                float aa=clamp(fwidth(ridge)*.65,.001,.011);
                float crack=max(lineMask(mainD,.0019,aa),lineMask(branchD,.0011,aa)*saturate(1-mainD*13));
                float rough=matterCloud(p*13+seed*.35);
                float facet=facetTint(uv,seed),grain=matterNoise(p*101);
                float3 stone=float3(.387,.323,.411)+(facet-.5)*float3(.044,.041,.053)
                    +(rough-.5)*float3(.078,.069,.085)+(grain-.5)*.031;
                stone+=smoothstep(.69,.86,grain)*float3(.039,.031,.036);
                float3 worldN=UnityObjectToWorldNormal(n),light=normalize(UnityWorldSpaceLightDir(i.world));
                float diffuse=.71+.38*saturate(dot(worldN,light))+.08*saturate(worldN.y);
                float3 localToHeart=float3(-.018,.01,.135)-p;
                float inward=saturate(dot(n,normalize(localToHeart))+.06);
                float distanceToSkin=.489-max(max(abs(p.x),abs(p.y)),abs(p.z));
                float innerRim=saturate(inward*2.4+smoothstep(.018,.074,distanceToSkin)*.49);
                float hot=innerRim*(.64+.55*rough)*saturate(1.45-length(localToHeart));
                float3 color=stone*diffuse*(1-.45*crack);
                float hotCrack=crack*smoothstep(.44,.77,rough)*(.19+.81*innerRim);
                float bevel=saturate((1-max(max(a.x,a.y),a.z))*7);
                color+=float3(.84,.35,.075)*hotCrack+float3(.86,.34,.089)*hot
                    +bevel*(.32+.68*rough)*float3(.16,.112,.12);
                float mouthEdge=length(max(abs(p.xy)-float2(.242,.158),0));
                float bounce=smoothstep(.39,.47,p.z)*(1-smoothstep(0,.062,mouthEdge))
                            *saturate(n.z+.15)*(.39+.61*rough);
                color+=float3(.44,.165,.043)*bounce+float3(.67,.284,.072)*jointLight(p,rough);
                float3 eye=normalize(_WorldSpaceCameraPos-i.world);
                color+=pow(1-saturate(dot(worldN,eye)),5)*float3(.15,.10,.16);
                UNITY_APPLY_FOG(i.fogCoord,color);return float4(color,1);
            }
            ENDCG
        }
        UsePass "Legacy Shaders/VertexLit/SHADOWCASTER"
    }
}

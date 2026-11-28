Shader "Astral/Cemetery/Stellar Furnace"
{
    Properties { _Chamber("Chamber lining",Float)=0 }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        Pass
        {
            Cull Off
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "StellarMatterNoise.cginc"
            float _Chamber;
            struct vary {float4 pos:SV_POSITION;float3 p:TEXCOORD0;float3 eye:TEXCOORD1;float3 n:TEXCOORD2;UNITY_FOG_COORDS(3)};
            vary vert(appdata_base v)
            {
                vary o;o.pos=UnityObjectToClipPos(v.vertex);o.p=v.vertex.xyz;o.eye=ObjSpaceViewDir(v.vertex);o.n=v.normal;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float stream(float3 p,float clock)
            {
                float2 axis=p.xy+float2(.13,-.08)*p.z;
                float ripple=matterNoise(p*4.2+float3(0,0,clock*.19));
                float turn=atan2(axis.y,axis.x)*2+length(axis)*12.4+p.z*3.2-clock+ripple*2.6;
                float thread=abs(sin(turn*.5));
                return (1-smoothstep(.035,.29,thread))*(.42+.58*ripple);
            }
            float4 frag(vary i):SV_Target
            {
                float3 color;
                if(_Chamber>.5)
                {
                    float3 p=i.p;float cloud=matterCloud(p*9+float3(0,0,_Time.y*.09));
                    float3 n=normalize(i.n);
                    float3 toCore=float3(-.014,.018,.14)-p;
                    float incidence=abs(dot(n,normalize(toCore)));
                    float heat=saturate(1.26-length(toCore)*2.72)*(.42+.58*incidence);
                    float bevel=1-smoothstep(.003,.027,abs(p.z-.365));
                    float fissure=abs(frac((p.x+p.y*.58+p.z*.72+cloud*.115)*5)-.5);
                    float seam=(1-smoothstep(.012,.060,fissure))*smoothstep(.37,.72,cloud);
                    color=lerp(float3(.214,.092,.087),float3(.93,.35,.083),heat*heat)
                         +float3(.56,.27,.073)*(bevel*(.33+.67*cloud)+seam*heat);
                    float outer=max(max(abs(p.x),abs(p.y)),-p.z);
                    float conduction=smoothstep(.36,.409,outer);
                    color=lerp(color,lerp(float3(.57,.18,.067),float3(1.08,.60,.16),
                               smoothstep(.26,.76,cloud+.11*incidence)),conduction);
                }
                else
                {
                    float3 p=normalize(i.p),v=normalize(i.eye);
                    float facing=saturate(dot(p,v)),travel=2*facing;
                    float clock=_Time.y*.52;
                    float hot=0,filament=0;
                    [unroll] for(int j=0;j<3;j++)
                    {
                        float3 q=p-v*(travel*((j+.5)/3));
                        float3 offset=q-float3(.10,-.06,.13);
                        hot+=exp(-dot(offset,offset)*8.5);
                        filament+=stream(q,clock)*(1-length(q)*.5);
                    }
                    float shell=stream(p-v*travel*.065,clock);
                    float grain=matterCloud(p*4.6+float3(0,clock*.15,0));
                    float amber=saturate(.39*facing+.19*grain+filament*travel*.26+shell*.71);
                    color=lerp(float3(.39,.083,.043),float3(1.02,.58,.13),amber)
                         +float3(.72,.77,.52)*hot*travel*.44;
                }
                UNITY_APPLY_FOG(i.fogCoord,color);return float4(color,1);
            }
            ENDCG
        }
    }
}

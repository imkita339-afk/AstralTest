Shader "Astral/Cemetery/Stellar Ray"
{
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
            struct vary {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 n:TEXCOORD1;float3 world:TEXCOORD2;UNITY_FOG_COORDS(3) float arm:TEXCOORD4;};
            vary vert(appdata_full v)
            {
                vary o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord;o.n=UnityObjectToWorldNormal(v.normal);
                o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.arm=v.color.r;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float4 frag(vary i):SV_Target
            {
                float heart=step(1.5,i.uv.x),t=i.uv.x-heart*2;
                float angle=i.uv.y*6.283185;
                float3 n=normalize(i.n),v=normalize(_WorldSpaceCameraPos-i.world);
                float3 light=normalize(UnityWorldSpaceLightDir(i.world)+float3(.08,.12,.04));
                float3 q=float3(t*4.8,cos(angle)*1.8,sin(angle)*1.8);
                float cloud=matterCloud(q+float3(_Time.y*.055,2.4,i.arm*2.7));
                float crest=pow(.5+.5*cos(angle*(heart>.5 ? 5 : 3)-t*(heart>.5 ? 6.2 : 8.8)+cloud*3.1),3);
                float violet=saturate((cloud-.27)*1.35+crest*.37);
                float3 color=lerp(float3(.15,.066,.238),float3(.40,.207,.55),violet)*(.72+.43*saturate(dot(n,light)));
                float fleck=matterNoise(q*4.1+float3(i.arm*12,.4,_Time.y*.036));
                float mineral=smoothstep(.42,.81,fleck)*(.25+.75*cloud);
                color+=float3(.12,.077,.17)*mineral;
                float rim=pow(1-saturate(dot(n,v)),3.4);
                color+=float3(.23,.15,.29)*rim+float3(.26,.21,.34)*pow(saturate(dot(n,normalize(light+v))),28);
                if(heart<.5)
                {
                    float channel=angle-(.53+1.04*sin(t*4.9+i.arm*.56)+cloud*1.6);
                    float branch=channel-.62*sin(t*12.3+.8)-.21;
                    float split=smoothstep(.20,.37,t)*(1-smoothstep(.63,.80,t))*smoothstep(.24,.57,cloud);
                    float d=abs(sin(channel)),secondary=abs(sin(branch));
                    float hot=max(1-smoothstep(.016,.15+min(fwidth(d),.05),d),
                                  split*(1-smoothstep(.012,.09+min(fwidth(secondary),.04),secondary)));
                    float taper=smoothstep(.06,.24,t)*(1-smoothstep(.76,.975,t));
                    float variation=.39+.61*smoothstep(.28,.72,cloud*.78+fleck*.22);
                    float corona=(1-smoothstep(.09,.52,d))*taper*variation;
                    color=lerp(color,float3(.79,.331,.134),corona*.87);
                    color=lerp(color,float3(1.04,.73,.40),hot*taper*variation);
                    float crease=.5+.5*cos(angle*3.0-t*8.2);
                    color+=float3(.13,.087,.18)*smoothstep(.86,.98,crease)*(.34+mineral*.66)*(1-hot*taper);
                    color+=float3(.14,.085,.19)*smoothstep(.79,1,t)*(.42+rim*.58);
                }
                else
                {
                    float outer=(t-.60)*23,inner=(t-.77)*42;
                    float lip=exp(-outer*outer)+.82*exp(-inner*inner);
                    float recess=smoothstep(.65,.70,t)*(1-smoothstep(.74,.78,t));
                    color=lerp(color*(1-recess*.48),float3(.98,.55,.22),saturate(lip));
                    color=lerp(color,float3(1.12,.63,.18)+float3(.30,.42,.63)*smoothstep(.82,1,t),smoothstep(.785,.85,t));
                }
                UNITY_APPLY_FOG(i.fogCoord,color);return float4(color,1);
            }
            ENDCG
        }
    }
}

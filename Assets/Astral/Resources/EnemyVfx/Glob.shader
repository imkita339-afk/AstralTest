Shader "Astral/Enemy VFX/Glob"
{
    // A living liquid projectile: churning inner glow, bright fresnel skin, dark veins.
    Properties {_Core("Core",Color)=(.6,1,.2,1) _Skin("Skin",Color)=(.9,1,.5,1) _Deep("Deep",Color)=(.05,.12,.02,1) _Churn("Churn",Float)=1 _Seed("Seed",Float)=0}
    SubShader
    {
        Tags {"Queue"="Transparent+3" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Core,_Skin,_Deep;float _Churn,_Seed;
            struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;};
            struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 view:TEXCOORD1;float3 local:TEXCOORD2;UNITY_FOG_COORDS(3)};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);
                o.view=normalize(WorldSpaceViewDir(v.vertex));o.local=v.vertex.xyz;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float t=_Time.y*_Churn+_Seed;
                float3 p=normalize(i.local+1e-5)*3.2;
                float n=sin(p.x*2.1+t*3.1)*sin(p.y*2.7-t*2.3)*sin(p.z*1.9+t*2.7);
                n+=.5*sin(p.x*5.3-t*4.1+p.z*3.1)*sin(p.y*4.7+t*3.3);
                float facing=saturate(dot(normalize(i.normal),normalize(i.view)));
                float rim=pow(1-facing,2.4);
                float inner=smoothstep(-.6,.9,n);
                float veins=smoothstep(.06,0,abs(n-.15))*.8;
                float3 color=lerp(_Deep.rgb,_Core.rgb,inner*(.45+.55*facing));
                color=lerp(color,_Deep.rgb*.6,veins*facing);
                color+=_Skin.rgb*rim*1.8;
                color+=_Core.rgb*exp(-pow(1-facing,2)*6)*.35;
                float alpha=saturate(.78+rim*.4);
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,float3(0,0,0));
                return float4(color*alpha,alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

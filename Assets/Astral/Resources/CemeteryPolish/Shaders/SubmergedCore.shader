Shader "Astral/Cemetery/Submerged Core"
{
    Properties {_Color("Cosmic core",Color)=(.3,.105,.045,1)}
    SubShader
    {
        Tags {"Queue"="Transparent-30" "RenderType"="Transparent"}
        Pass
        {
            Cull Back ZWrite Off Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            float4 _Color;
            struct v2f {float4 pos:SV_POSITION;float3 p:TEXCOORD0;float3 n:TEXCOORD1;float3 view:TEXCOORD2;UNITY_FOG_COORDS(3)};
            v2f vert(appdata_base v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.p=v.vertex.xyz;o.n=UnityObjectToWorldNormal(v.normal);
                o.view=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float3 n=normalize(i.n),v=normalize(i.view);
                float facing=saturate(dot(n,v));
                float radius=sqrt(saturate(1-facing*facing)),angle=atan2(i.p.z,i.p.x);
                float spiral=pow(saturate(.5+.5*cos(angle*2+radius*17-_Time.y*.12)),7)*exp(-radius*1.5);
                float heart=exp(-radius*radius*42);
                float glow=pow(facing,3)*(.25+spiral*.9+heart*2);
                float3 color=(_Color.rgb+float3(.9,.34,.055))*glow;
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,float3(0,0,0));return float4(color,0);
            }
            ENDCG
        }
    }
    Fallback Off
}

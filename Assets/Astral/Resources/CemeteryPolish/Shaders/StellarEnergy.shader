Shader "Astral/Cemetery/Stellar Energy"
{
    Properties {_Color("Energy",Color)=(.4,.2,1,.5) _Phase("Flow",Float)=0 _Energy("Pressure",Float)=0}
    SubShader
    {
        Tags {"Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Back ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Color;float _Phase,_Energy;
            struct v2f {float4 pos:SV_POSITION;float3 normal:TEXCOORD0;float3 view:TEXCOORD1;float2 uv:TEXCOORD2;fixed4 color:COLOR;UNITY_FOG_COORDS(3)};
            v2f vert(appdata_full v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.normal=UnityObjectToWorldNormal(v.normal);
                o.view=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;o.uv=v.texcoord.xy;o.color=v.color;UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float face=saturate(dot(normalize(i.normal),normalize(i.view)));
                float ribbon=.8+.2*sin(i.uv.y*17-_Phase*3);
                float a=_Color.a*i.color.a*pow(face,.65)*ribbon;
                float3 c=_Color.rgb*i.color.rgb*(.75+face*.6+_Energy*.3);
                c*=a;UNITY_APPLY_FOG_COLOR(i.fogCoord,c,float3(0,0,0));return float4(c,a);
            }
            ENDCG
        }
    }
    Fallback Off
}

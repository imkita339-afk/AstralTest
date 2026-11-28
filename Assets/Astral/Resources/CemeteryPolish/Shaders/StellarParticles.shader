Shader "Astral/Cemetery/Analytic Star Particles"
{
    Properties {_Color("Plasma",Color)=(.75,.6,1,.8)}
    SubShader
    {
        Tags {"Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_particles
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Color;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1)};
            v2f vert(appdata v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color*_Color;o.uv=v.uv;UNITY_TRANSFER_FOG(o,o.pos);return o;}
            float4 frag(v2f i):SV_Target
            {
                float2 p=i.uv*2-1;float r2=dot(p,p);
                float mask=(1-smoothstep(.18,1,r2))*(.72+.28*exp(-r2*3.3));
                float alpha=mask*i.color.a;
                float3 color=i.color.rgb*alpha*(.65+.5*pow(saturate(1-r2),3));
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,float3(0,0,0));return float4(color,alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

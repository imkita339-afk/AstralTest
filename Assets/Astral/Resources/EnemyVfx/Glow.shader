Shader "Astral/Enemy VFX/Glow"
{
    // Additive light: hot centre, soft falloff. Vertex colour (HDR via _Intensity) tints it.
    Properties {_Tint("Tint",Color)=(1,1,1,1) _Intensity("Intensity",Float)=1}
    SubShader
    {
        Tags {"Queue"="Transparent+6" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_particles
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Tint;float _Intensity;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1)};
            v2f vert(appdata v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color*_Tint;o.uv=v.uv;UNITY_TRANSFER_FOG(o,o.pos);return o;}
            float4 frag(v2f i):SV_Target
            {
                float2 p=i.uv*2-1;float r2=dot(p,p);
                float body=saturate(1-r2);
                float light=body*body*.55+exp(-r2*9)*1.1;
                float3 color=i.color.rgb*i.color.a*light*_Intensity*2.2;
                color+=exp(-r2*40)*i.color.a*_Intensity*.6;
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,float3(0,0,0));
                return float4(color,0);
            }
            ENDCG
        }
    }
    Fallback Off
}

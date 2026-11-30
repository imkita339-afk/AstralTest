Shader "Astral/Enemy VFX/Soft"
{
    // Alpha-blended puff (dust, smoke, spores, debris). A cheap lumpy edge keeps puffs from reading as discs.
    Properties {_Tint("Tint",Color)=(1,1,1,1)}
    SubShader
    {
        Tags {"Queue"="Transparent+4" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_particles
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Tint;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1)};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color*_Tint;o.uv=v.uv;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float2 p=i.uv*2-1;float r=length(p);float a=atan2(p.y,p.x);
                float s=1.7; // particles get a random start rotation, so each puff shows a different outline
                float lump=.78+.09*sin(a*3+s)+.07*sin(a*5-s*1.7)+.04*sin(a*9+s*2.3);
                float mask=1-smoothstep(lump*.45,lump,r);
                float shade=lerp(.8,1.05,saturate(.5-p.y*.5));
                float4 c=float4(i.color.rgb*shade,i.color.a*mask);
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
    Fallback Off
}

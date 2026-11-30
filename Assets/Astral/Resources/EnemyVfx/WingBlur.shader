Shader "Astral/Enemy VFX/Wing Blur"
{
    // The swept fan of a beating wing. uv.x: 0 at the root, 1 at the tip; uv.y: 0..1 across the stroke.
    // A wing dwells at the ends of its stroke, so the blur is densest there; a thin-film sheen drifts over it
    // and a brighter band follows the wing's actual position (_Phase, 0..1 across the stroke).
    Properties {_Tint("Tint",Color)=(1,1,1,1) _Intensity("Intensity",Float)=1 _Phase("Phase",Float)=0}
    SubShader
    {
        Tags {"Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One One
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            float4 _Tint;float _Intensity;float _Phase;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;UNITY_FOG_COORDS(1)};
            v2f vert(appdata v) {v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color*_Tint;o.uv=v.uv;UNITY_TRANSFER_FOG(o,o.pos);return o;}
            float3 Film(float t) {return .5+.5*cos(6.283*(t+float3(0,.33,.67)));}
            float4 frag(v2f i):SV_Target
            {
                float span=i.uv.x,sweep=i.uv.y;
                float ends=(pow(abs(sweep*2-1),3)*.6+.3)*smoothstep(0,.16,sweep)*smoothstep(1,.84,sweep);
                float lead=exp(-pow((sweep-saturate(_Phase))*6,2))*.7;
                float rootFade=smoothstep(.04,.45,span)*(1-smoothstep(.78,1,span));
                float veins=.82+.18*sin(span*38+sweep*3);
                float3 sheen=lerp(float3(1,1,1),Film(span*1.6+sweep*.7+_Time.y*.35),.55);
                float3 color=i.color.rgb*sheen*i.color.a*(ends+lead)*rootFade*veins*_Intensity;
                float tipLine=exp(-pow((span-.9)*20,2))*.45*i.color.a*_Intensity;
                color+=tipLine*i.color.rgb;
                UNITY_APPLY_FOG_COLOR(i.fogCoord,color,float3(0,0,0));
                return float4(color,0);
            }
            ENDCG
        }
    }
    Fallback Off
}

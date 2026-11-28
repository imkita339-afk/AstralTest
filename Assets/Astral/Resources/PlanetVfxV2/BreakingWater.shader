Shader "Astral/Planet/Breaking Water"
{
    Properties
    {
        _Tint("Water",Color)=(.32,.7,.99,1)
        _Seed("Fold",Float)=0
        _Motion("Motion",Float)=1
        [HideInInspector] _Mode("Mode",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+6" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; float2 uv:TEXCOORD0; fixed4 color:COLOR; };
            struct Vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; fixed alpha:COLOR; UNITY_FOG_COORDS(1) };
            fixed4 _Tint;
            float _Seed,_Motion;
            Vary vert(Input v)
            {
                Vary o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.alpha=v.color.a;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(Vary i):SV_Target
            {
                float u=i.uv.x,v=i.uv.y;
                float phase=u*15+_Seed+_Time.y*.7*_Motion;
                float lip=.78+.065*sin(phase)+.032*sin(phase*2.8);
                float foam=smoothstep(lip-.045,lip+.055,v);
                float fold=1-smoothstep(0,.018,abs(v-.43-.14*sin(phase*.72)));
                float3 body=lerp(float3(.035,.09,.17),_Tint.rgb,smoothstep(.08,.82,v));
                body+=fold*_Tint.rgb*.20;
                float3 color=lerp(body,lerp(_Tint.rgb,float3(.93,.99,1),.82),foam);
                float ends=saturate(min(u,1-u)*18);
                fixed4 result=fixed4(color,_Tint.a*i.alpha*ends*smoothstep(0,.10,v));
                UNITY_APPLY_FOG(i.fogCoord,result);return result;
            }
            ENDCG
        }
    }
}

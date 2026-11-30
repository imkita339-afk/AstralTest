// Liquid droplets and mist thrown from a wounded enemy (EnemyBloodVfx). A round drop with a
// darker rim and a small wet highlight; stretched particles read as flying streaks.
Shader "Astral/Blood Droplet"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" "PreviewType"="Plane" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; };
            struct v2f { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.color=v.color;
                o.uv=v.uv*2-1;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float r=length(i.uv);
                float body=1-smoothstep(.68,1,r);
                float rim=smoothstep(.3,.95,r);
                float shine=pow(saturate(1-length(i.uv-float2(-.32,.36))*2.4),3);
                float3 c=i.color.rgb*(1.08-.5*rim)+shine*.5*(.35+i.color.rgb);
                fixed4 col=fixed4(c,body*i.color.a);
                UNITY_APPLY_FOG(i.fogCoord,col);
                return col;
            }
            ENDCG
        }
    }
}

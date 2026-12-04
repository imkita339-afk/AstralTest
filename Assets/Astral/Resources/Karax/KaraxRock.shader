Shader "Astral/Karax/Rock"
{
    // Stones of Karax's strikes (particles drawn as meshes): flat facets lit from above, a rim of star light.
    SubShader
    {
        Tags {"Queue"="Geometry+10" "RenderType"="Opaque" "IgnoreProjector"="True"}
        Pass
        {
            Cull Back ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float3 n:TEXCOORD0;float3 w:TEXCOORD1;float4 color:COLOR;};
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.n=UnityObjectToWorldNormal(v.normal);o.w=mul(unity_ObjectToWorld,v.vertex).xyz;o.color=v.color;return o; }
            float4 frag(v2f i):SV_Target
            {
                clip(i.color.a-.05);
                float3 n=normalize(i.n),view=normalize(_WorldSpaceCameraPos-i.w);
                float light=.34+.62*saturate(dot(n,normalize(float3(.35,.85,.2))));
                float rim=pow(1-saturate(dot(n,view)),2.5);
                return float4(i.color.rgb*light+float3(1,.7,.32)*rim*.55,1);
            }
            ENDCG
        }
    }
    Fallback Off
}

Shader "Astral/Nebula Eyes"
{
    Properties { _Color("Starlight",Color)=(1,.94,1,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct v2f { float4 pos:SV_POSITION; float3 localNormal:TEXCOORD0; };
            v2f vert(appdata_base v)
            {
                v2f o; o.pos=UnityObjectToClipPos(v.vertex); o.localNormal=v.normal; return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float3 n=normalize(i.localNormal);
                float pearl=smoothstep(-.12,.83,dot(n,float3(-.23,.34,.91)));
                return float4(_Color.rgb*lerp(float3(.80,.74,.98),float3(1.06,1.07,1),pearl),1);
            }
            ENDCG
        }
    }
    Fallback "Unlit/Color"
}

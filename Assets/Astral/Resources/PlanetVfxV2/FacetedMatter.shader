Shader "Astral/VFX v2/Faceted Matter"
{
    Properties { _Tint("Matter",Color)=(.12,.08,.1,1) _Emission("Inlay",Float)=0 _Mode("Mode",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct app { float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0; };
            struct vary { float4 vertex:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float2 uv:TEXCOORD2; };
            float4 _Tint;float _Emission;
            vary vert(app v) { vary o;o.vertex=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.normal=UnityObjectToWorldNormal(v.normal);o.uv=v.uv;return o; }
            fixed4 frag(vary i):SV_Target
            {
                float3 n=normalize(i.normal),v=normalize(_WorldSpaceCameraPos-i.world),l=normalize(float3(-.45,.85,-.4));
                float diffuse=saturate(dot(n,l));float rim=pow(1-saturate(dot(n,v)),3);
                float grain=frac(sin(dot(floor(i.world*110),float3(12.3,47.1,8.7)))*43758.5);
                float spec=pow(saturate(dot(n,normalize(v+l))),36)*.3;
                float3 rgb=_Tint.rgb*(.45+diffuse*.8)*( .94+grain*.06)+float3(.45,.54,.65)*spec;
                rgb+=_Tint.rgb*_Emission+rim*float3(.22,.25,.31)*.22;
                return float4(rgb,_Tint.a);
            }
            ENDCG
        }
    }
}

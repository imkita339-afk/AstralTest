Shader "Astral/Sword Shadow Mist"
{
    Properties
    {
        _Opacity("Opacity",Range(0,1))=.8
        _Phase("Stroke phase",Range(0,1))=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            ZWrite Off Cull Back Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "NebulaNoise.cginc"
            float _Phase,_Opacity;
            struct v2f { float4 pos:SV_POSITION; float3 local:TEXCOORD0; float3 view:TEXCOORD1; float3 normal:TEXCOORD2; };
            v2f vert(appdata_base v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.local=v.vertex.xyz;
                o.normal=UnityObjectToWorldNormal(v.normal);
                o.view=_WorldSpaceCameraPos-mul(unity_ObjectToWorld,v.vertex).xyz;
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float limb=1-saturate(dot(normalize(i.normal),normalize(i.view)));
                float gas=nebulaFbm(i.local*float3(7,12,6)+float3(0,_Phase*.55,2));
                float thread=1-smoothstep(.014,.095,abs(gas-.52));
                float rim=smoothstep(.24,.95,limb)*(.37+.63*thread);
                float3 color=lerp(float3(.095,.047,.19),float3(.41,.25,.65),gas*.65);
                color+=rim*float3(.47,.32,.58);
                return float4(color,_Opacity*(.50+.24*gas+.22*rim));
            }
            ENDCG
        }
    }
}

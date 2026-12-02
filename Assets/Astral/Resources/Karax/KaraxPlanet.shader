Shader "Astral/Karax/Planet"
{
    // A planet over Karax's arena: its surface map lit from the arena's centre (the "sun" he devours), an
    // atmosphere rim in its colour and a glow that rises with the melody (_Glow). _Mode 1 draws a flat ring
    // (Saturn): uv.x is the radius across the ring 0..1, the bands come from _MainTex's first row.
    Properties
    {
        _MainTex("Surface",2D)="white"{}
        _Tint("Atmosphere",Color)=(1,1,1,1)
        _Glow("Glow",Float)=0
        _Sun("Sun position",Vector)=(0,0,0,0)
        _Mode("Mode",Float)=0
        _Alpha("Alpha",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Transparent-5" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite On ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;float4 _Tint,_Sun;float _Glow,_Mode,_Alpha;
            struct appdata {float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 n:TEXCOORD1;float3 w:TEXCOORD2;};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;
                o.n=UnityObjectToWorldNormal(v.normal);o.w=mul(unity_ObjectToWorld,v.vertex).xyz;return o;
            }
            float4 frag(v2f i):SV_Target
            {
                if(_Mode>.5)
                {
                    float r=i.uv.x;
                    float3 band=tex2D(_MainTex,float2(r,.5)).rgb;
                    float a=tex2D(_MainTex,float2(r,.5)).a*smoothstep(0,.08,r)*smoothstep(1,.9,r);
                    return float4(band*(1+_Glow*.8)+_Tint.rgb*_Glow*.4,a*.85*_Alpha);
                }
                float3 n=normalize(i.n);
                float3 toSun=normalize(_Sun.xyz-i.w);
                float3 view=normalize(_WorldSpaceCameraPos-i.w);
                float lambert=saturate(dot(n,toSun)*.85+.15);
                float3 surface=tex2D(_MainTex,i.uv).rgb;
                float rim=pow(1-saturate(dot(n,view)),3);
                float3 rgb=surface*(lambert*.95+.34)+_Tint.rgb*rim*(.7+_Glow*1.5)+_Tint.rgb*_Glow*.55+surface*_Glow*.35;
                return float4(rgb,_Alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

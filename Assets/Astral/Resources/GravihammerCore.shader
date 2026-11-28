Shader "Astral/GravihammerCore"
{
    Properties { _Color("Nebula",Color)=(.27,.045,.55,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION;float3 normal:NORMAL; };
            struct v2f { float4 vertex:SV_POSITION;float3 local:TEXCOORD0;float3 normal:TEXCOORD1;float3 view:TEXCOORD2; };
            fixed4 _Color;
            float hash(float3 p) { return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453); }
            float noise(float3 p) { float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+float3(1,1,1)),f.x),f.y),f.z); }
            v2f vert(appdata v) { v2f o;o.vertex=UnityObjectToClipPos(v.vertex);o.local=v.vertex.xyz;o.normal=UnityObjectToWorldNormal(v.normal);o.view=WorldSpaceViewDir(v.vertex);return o; }
            fixed4 frag(v2f i):SV_Target
            {
                float3 p=normalize(i.local);float3 warped=p+sin(p.yzx*6+_Time.y*.07)*.2;
                float cloud=noise(warped*4+float3(0,_Time.y*.035,0))*.7+noise(warped*11)*.3;
                float rim=pow(1-saturate(dot(normalize(i.normal),normalize(i.view))),3);
                float3 cell=floor(p*30),within=frac(p*30)-.5;
                float stars=(1-smoothstep(.03,.19,length(within)))*step(.987,hash(cell));
                float lane=1-smoothstep(.03,.33,abs(p.y+.38*p.x-.28*p.z+(cloud-.5)*1.3));
                float knot=smoothstep(.40,.72,cloud)*lane;
                float3 color=_Color.rgb*(.17+.84*cloud)+float3(.49,.25,.62)*knot;
                color+=rim*float3(.49,.26,.70)+stars*float3(1,.8,1);
                return float4(color,1);
            }
            ENDCG
        }
    }
}

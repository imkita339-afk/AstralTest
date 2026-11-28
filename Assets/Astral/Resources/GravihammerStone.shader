Shader "Astral/GravihammerStone"
{
    Properties { _Color("Basalt",Color)=(.12,.075,.18,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        fixed4 _Color;
        struct Input { float3 localPos; };
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.localPos=v.vertex.xyz;
        }
        float hash(float3 p) { return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453); }
        float noise(float3 p) { float3 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+float3(1,1,1)),f.x),f.y),f.z); }
        void surf(Input i,inout SurfaceOutputStandard o)
        {
            float3 p=i.localPos;
            float stratum=noise(p*4.6+float3(1,p.x*.7,0));
            float grit=noise(p*21);
            float fault=abs(stratum+.16*grit-.58);
            float width=max(.009,fwidth(fault));
            float seam=1-smoothstep(.002,.009+width,fault);
            half3 basalt=_Color.rgb+lerp(half3(.075,.052,.105),half3(.23,.175,.26),stratum);
            o.Albedo=basalt*(.81+.25*grit)*(1-seam*.35);
            o.Emission=basalt*.10;
            o.Metallic=.10;
            o.Smoothness=.22+.15*stratum;
        }
        ENDCG
    }
    FallBack "Standard"
}

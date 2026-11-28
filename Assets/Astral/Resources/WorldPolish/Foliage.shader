Shader "Astral/World Polish/Foliage"
{
    Properties
    {
        _Wind("Wind",Float)=.055
        _Glow("Glow",Float)=.015
        _Reduced("Reduced motion",Float)=0
        _DetailFade("Distance density",Range(0,1))=1
    }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert addshadow
        #pragma target 3.0
        float _Wind,_Glow,_Reduced,_DetailFade;
        struct Input {float4 color:COLOR;float2 densitySeed;};
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);o.color=v.color;o.densitySeed=v.texcoord.xy;
            float3 p=mul(unity_ObjectToWorld,v.vertex).xyz;
            float wave=sin(p.x*.41+p.z*.36+_Time.y*1.4)*.65+sin(p.x*.83-p.z*.23+_Time.y*.8)*.35;
            v.vertex.xz+=float2(wave,wave*.42)*_Wind*v.color.a*v.color.a*(1-_Reduced);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float grain=frac(sin(dot(floor(IN.densitySeed*63),float2(127.1,311.7)))*43758.5453);
            clip(_DetailFade-grain*.999);
            o.Albedo=IN.color.rgb;o.Metallic=0;o.Smoothness=.10;o.Occlusion=.92;
            o.Emission=IN.color.rgb*_Glow*IN.color.a;o.Alpha=1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

Shader "Astral/Cibarius/Fungus"
{
    // What grows out of the floor where Cibarius strikes: painted by vertex colour, alpha is its own light.
    // _Rot 0..1: it blackens, then crumbles away.
    Properties
    {
        _Rot("Rot",Float)=0
        _Glow("Glow",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Geometry" "RenderType"="Opaque"}
        Cull Off
        CGPROGRAM
        #pragma surface surf Lambert vertex:vert addshadow nolightmap nodynlightmap
        #pragma target 3.0
        float _Rot,_Glow;
        struct Input {float4 color:COLOR;float3 local;};
        void vert(inout appdata_full v,out Input o) { UNITY_INITIALIZE_OUTPUT(Input,o);o.local=v.vertex.xyz; }
        float h3(float3 p) { p=frac(p*.3183+.1);p*=17;return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
        float n3(float3 x)
        {
            float3 i=floor(x),f=frac(x);f=f*f*(3-2*f);
            return lerp(lerp(lerp(h3(i),h3(i+float3(1,0,0)),f.x),lerp(h3(i+float3(0,1,0)),h3(i+float3(1,1,0)),f.x),f.y),
                lerp(lerp(h3(i+float3(0,0,1)),h3(i+float3(1,0,1)),f.x),lerp(h3(i+float3(0,1,1)),h3(i+1),f.x),f.y),f.z);
        }
        void surf(Input i,inout SurfaceOutput o)
        {
            float n=n3(i.local*7)*.6+n3(i.local*17)*.4;
            float gone=_Rot*1.25-.25;
            clip(n-gone);
            float edge=smoothstep(.12,0,n-gone)*step(.02,_Rot);
            float3 c=i.color.rgb*(.72+.56*n);
            o.Albedo=lerp(c,float3(.07,.065,.035),saturate(_Rot*1.6));
            o.Emission=i.color.rgb*i.color.a*_Glow*(1-saturate(_Rot*1.5))+float3(.5,.8,.2)*edge*.7;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

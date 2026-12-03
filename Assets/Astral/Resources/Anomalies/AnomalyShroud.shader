Shader "Astral/Anomaly/Shroud"
{
    // The Maw does not end at its skin: seven shells of dark smoke stand on it, torn by noise, lit with ice at their
    // edges and dragged behind it as it moves (_Drag, metres).
    Properties
    {
        _MainTex("Albedo (teeth stay clear)",2D)="black" {}
        _Thick("Thickness",Float)=.8
        _Drag("Drag",Vector)=(0,0,0,0)
        _Ink("Smoke",Color)=(.035,.016,.1,1)
        _Edge("Edge light",Color)=(.35,.7,1,1)
        _Hunger("Hunger",Float)=0
        _Dissolve("Dissolve",Range(0,1))=0
    }
    CGINCLUDE
    #include "UnityCG.cginc"
    sampler2D _MainTex;float _Thick,_Hunger,_Dissolve;float4 _Drag,_Ink,_Edge;
    struct v2f { float4 pos:SV_POSITION;float3 rel:TEXCOORD0;float3 n:TEXCOORD1;float3 view:TEXCOORD2;float layer:TEXCOORD3;float skin:TEXCOORD4; };
    float hash(float3 p) { p=frac(p*.3183099+.1);p*=17;return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
    float noise(float3 x)
    {
        float3 i=floor(x),f=frac(x);f=f*f*(3-2*f);
        return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),
            lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+float3(1,1,1)),f.x),f.y),f.z);
    }
    v2f shell(appdata_base v,float l)
    {
        v2f o;
        float3 wp=mul(unity_ObjectToWorld,v.vertex).xyz,n=UnityObjectToWorldNormal(v.normal);
        float3 rel=wp-float3(unity_ObjectToWorld._m03,unity_ObjectToWorld._m13,unity_ObjectToWorld._m23);
        float k=noise(rel*1.3+float3(0,-_Time.y*1.1,_Time.y*.4));
        wp+=n*_Thick*l*(.25+k*1.1+_Hunger*.35)+_Drag.xyz*l*l*(.35+k)+float3(0,.35,0)*l*l*k;
        o.pos=mul(UNITY_MATRIX_VP,float4(wp,1));o.rel=rel;o.n=n;o.view=_WorldSpaceCameraPos-wp;o.layer=l;
        o.skin=smoothstep(.3,.12,dot(tex2Dlod(_MainTex,float4(v.texcoord.xy,0,3)).rgb,.3333));
        return o;
    }
    float4 frag(v2f i):SV_Target
    {
        float3 flow=float3(0,-_Time.y*.9,0);
        float w=noise(i.rel*2.2+flow)*.62+noise(i.rel*5.7+flow*1.7)*.38;
        float cut=.16+i.layer*.42+_Dissolve*.7;
        float body=smoothstep(cut,cut+.36,w)*i.skin;
        float facing=abs(dot(normalize(i.n),normalize(i.view)));
        // The middle of the body stays clear: the sky inside it shows; the smoke gathers along the outline.
        float a=body*(1-i.layer*.75)*lerp(.82,.03,smoothstep(.22,.68,facing));
        float edge=body*(1-i.layer)*pow(1-facing,2);
        float3 light=lerp(float3(.42,.16,1),_Edge.rgb,saturate(w*1.5-.35))*edge*(.24+.45*_Hunger);
        return float4(_Ink.rgb*a+light,a);
    }
    ENDCG
    SubShader
    {
        Tags {"Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Cull Back ZWrite Off Blend One OneMinusSrcAlpha
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,.1); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,.24); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,.38); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,.52); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,.66); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,.82); }
            ENDCG }
        Pass { CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            v2f vert(appdata_base v) { return shell(v,1); }
            ENDCG }
    }
    Fallback Off
}

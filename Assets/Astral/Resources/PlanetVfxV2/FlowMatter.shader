Shader "Astral/VFX v2/Flow Matter"
{
    Properties { _Tint("Matter",Color)=(.7,.7,1,1) _Mode("Veil / filament / front",Float)=0 _Motion("Motion",Float)=1 _Seed("Seed",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct app { float4 vertex:POSITION;float2 uv:TEXCOORD0;float4 color:COLOR; };
            struct vary { float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;float4 color:COLOR; };
            float4 _Tint;float _Mode,_Motion,_Seed;
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p) { float2 a=floor(p),b=frac(p);b=b*b*(3-2*b);return lerp(lerp(hash(a),hash(a+float2(1,0)),b.x),lerp(hash(a+float2(0,1)),hash(a+1),b.x),b.y); }
            vary vert(app v) { vary o;o.vertex=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.color=v.color;return o; }
            fixed4 frag(vary i):SV_Target
            {
                float clock=_Time.y*_Motion;float2 uv=i.uv;
                float n=noise(float2(uv.x*13-clock*.65+_Seed,uv.y*3+_Seed));
                n=n*.65+noise(float2(uv.x*29+clock*.35,uv.y*7+_Seed))*.35;
                float edge=pow(saturate(1-abs(uv.y*2-1)),.7);
                float end=smoothstep(0,.06,uv.x)*smoothstep(0,.10,1-uv.x);
                float strand=exp(-pow((uv.y-.5-(n-.5)*.13)*35,2));
                float a=_Mode<.5 ? smoothstep(.22,.72,n)*edge*.58 : _Mode<1.5 ? edge*(.38+n*.35)+strand*.35 : edge*smoothstep(.16,.72,n);
                float core=_Mode<.5 ? 0 : strand*.65;
                float3 rgb=lerp(_Tint.rgb*(.65+n*.5),float3(1,.96,.91),core);
                return float4(rgb,a*end*i.color.a*_Tint.a);
            }
            ENDCG
        }
    }
}

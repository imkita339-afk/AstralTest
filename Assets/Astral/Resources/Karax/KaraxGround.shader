Shader "Astral/Karax/Ground"
{
    // A round light mark: a planet's projection on the floor (or a camera-facing glyph). uv runs -1..1 across
    // the disc. _Rune draws a glyph in the middle: 1 comet, 2 ring, 3 spiral (abyss), 0 none.
    // _Flash lights it at a note of the melody; _Lit keeps it steady once the planet is lit; _Dim fades it.
    Properties
    {
        _Tint("Tint",Color)=(1,1,1,1)
        _RuneColor("Rune colour",Color)=(1,1,1,1)
        _Rune("Rune",Float)=0
        _Glow("Glow",Float)=1
        _Flash("Flash",Float)=0
        _Lit("Lit",Float)=0
        _Spin("Spin",Float)=0
        _Ring("Rim",Float)=1
        _Body("Dark body",Float)=0
    }
    SubShader
    {
        Tags {"Queue"="Transparent-15" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend One OneMinusSrcAlpha
            Offset -1,-1
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Tint,_RuneColor;float _Rune,_Glow,_Flash,_Lit,_Spin,_Ring,_Body;
            struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float2 uv:TEXCOORD0;};
            v2f vert(appdata v) { v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;return o; }
            float seg(float2 p,float2 a,float2 b) { float2 pa=p-a,ba=b-a;float h=saturate(dot(pa,ba)/dot(ba,ba));return length(pa-ba*h); }
            float2 rot(float2 p,float a) { float c=cos(a),s=sin(a);return float2(c*p.x-s*p.y,s*p.x+c*p.y); }
            float glyph(float2 p,float rune)
            {
                float d=10;
                if(rune<.5) return 10;
                if(rune<1.5)
                {
                    // Comet: a head and three trailing strokes.
                    float2 q=rot(p,.785);
                    d=length(q-float2(.26,0))-.17;
                    d=min(d,abs(length(q-float2(.26,0))-.27)-.025);
                    d=min(d,seg(q,float2(.1,0),float2(-.55,0))-.035);
                    d=min(d,seg(q,float2(.14,.12),float2(-.42,.22))-.028);
                    d=min(d,seg(q,float2(.14,-.12),float2(-.42,-.22))-.028);
                    return d;
                }
                if(rune<2.5)
                {
                    // Ring: a small globe crossed by a tilted ring.
                    float2 q=rot(p,-.42);
                    d=length(q)-.2;
                    float e=length(q*float2(1,2.6))-.48;
                    d=min(d,abs(e)-.035);
                    return d;
                }
                // Spiral: an arm winding in to the centre.
                float r=length(p),a=atan2(p.y,p.x)+_Spin*.6;
                float k=.13;
                float t=(r-k*(a+3.14159)/6.28318)/k;
                float band=abs(frac(t)-.5)*k;
                d=band-.028;
                d=max(d,r-.58);
                d=min(d,length(p)-.06);
                return d;
            }
            float4 frag(v2f i):SV_Target
            {
                float2 p=i.uv;float r=length(p);
                if(r>1) discard;
                float disc=smoothstep(1,.82,r);
                float rim=exp(-pow((r-.9)/.045,2))*_Ring;
                float ang=atan2(p.y,p.x)+_Spin;
                float ticks=step(.55,frac(ang*12/6.28318))*exp(-pow((r-.78)/.025,2))*_Ring;
                float fill=(1-r)*.45+.12;
                float g=glyph(p,_Rune);
                float glyphMask=smoothstep(.03,0,g);
                float glyphHalo=exp(-max(g,0)*14)*.5;
                float light=_Glow*(1+_Lit*1.2+_Flash*2.5);
                float3 rgb=_Tint.rgb*(fill*disc+rim*1.1+ticks*.6)*light;
                rgb+=_RuneColor.rgb*(glyphMask*1.6+glyphHalo)*(.8+_Lit+_Flash*2);
                rgb+=float3(1,1,1)*_Flash*disc*.35;
                float a=saturate((fill*disc*(.4+.5*_Lit+.8*_Flash)+rim+ticks*.5)*_Tint.a+(glyphMask+glyphHalo*.6)*_RuneColor.a);
                // _Body 0: pure light; above it the light lies on a dark disc of night, so it reads on a pale floor.
                float body=disc*_Body*_Tint.a*(1-.35*_Flash);
                return float4(rgb*a+float3(.035,.02,.1)*body,saturate(body));
            }
            ENDCG
        }
    }
    Fallback Off
}

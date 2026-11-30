Shader "Astral/Inventory Vortex"
{
    // A slow spiral whirlpool of gas, dust lanes and stars behind the inventory field.
    // Inner layers turn faster than outer ones, so the arms wind up very slowly over time.
    Properties { _MainTex("Unused",2D)="black"{} _Clock("Clock",Float)=0 _Motion("Motion",Float)=1 }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Clock,_Motion;
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p) { float2 a=floor(p),b=frac(p);b=b*b*(3-2*b);return lerp(lerp(hash(a),hash(a+float2(1,0)),b.x),lerp(hash(a+float2(0,1)),hash(a+1),b.x),b.y); }
            float fbm(float2 p)
            {
                float v=0,a=.5;
                for(int k=0;k<5;k++) { v+=a*noise(p);p=p*2.02+float2(13.7,7.1);a*=.5; }
                return v;
            }
            float2 swirl(float2 p,float angle) { float c=cos(angle),s=sin(angle);return float2(c*p.x-s*p.y,s*p.x+c*p.y); }
            fixed4 frag(v2f_img i):SV_Target
            {
                float2 p=(i.uv-.5)*2;
                float r=length(p);
                float t=_Clock*_Motion;
                float logr=log(max(r,.002));
                // Differential rotation: roughly one turn per minute and a half at mid radius.
                float spin=t*(.022+.05/(r+.32));
                float twist=2.6*logr;
                float2 q=swirl(p,spin-twist);
                float angle=atan2(p.y,p.x);
                // Two logarithmic arms, softened with noise so they never look mechanical.
                float armPhase=2*(angle-spin+twist*1.05);
                float arms=pow(saturate(.5+.5*cos(armPhase+fbm(q*2.2)*2.4)),2.2);
                float gas=fbm(q*2.6+float2(3.1,1.7));
                float wisps=fbm(q*6.5-float2(t*.004,0));
                float density=(arms*.75+.25)*smoothstep(.25,.85,gas)*(.65+.55*wisps);
                // Dark dust lanes trail just behind each arm.
                float lanes=pow(saturate(.5+.5*cos(armPhase-.9)),6)*smoothstep(.35,.7,fbm(q*4.1+5.3));
                density*=1-.55*lanes;
                float fade=smoothstep(1.02,.30,r);
                float core=exp(-r*r*16);
                float halo=exp(-r*r*3.2);
                float3 violet=float3(.36,.18,.66),magenta=float3(.78,.38,.92),blue=float3(.24,.46,1),warm=float3(1,.86,.96);
                float3 rgb=lerp(violet,blue,saturate(gas*1.3-.25));
                rgb=lerp(rgb,magenta,arms*smoothstep(.45,.8,wisps)*.7);
                float light=density*fade*1.15+halo*.22+core*.95;
                rgb=lerp(rgb,warm,saturate(core*1.4+arms*.12));
                // Stars ride the same rotation; a few of them twinkle.
                float2 grid=q*42;float2 cell=floor(grid);
                float h=hash(cell);
                float2 at=frac(grid)-.5-(float2(hash(cell+1.7),hash(cell+4.3))-.5)*.6;
                float star=step(.93,h)*smoothstep(.12,0,length(at))*(.55+.45*sin(t*(1.3+h*2.5)+h*40))*smoothstep(1,.2,r);
                rgb+=star*float3(.9,.92,1);
                float alpha=saturate(light+star*.9);
                return fixed4(rgb,alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

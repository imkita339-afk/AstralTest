Shader "Astral/VFX v2/Impact Matter"
{
    Properties { _Tint("Matter",Color)=(1,.7,.4,1) _Mode("Impact / smoke",Float)=0 _Motion("Motion",Float)=1 _Progress("Decay",Float)=0 _Seed("Seed",Float)=0 _Emission("Emission",Float)=0 }
    SubShader
    {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            float4 _Tint;float _Mode,_Motion,_Progress,_Seed,_Emission;
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p) { float2 a=floor(p),b=frac(p);b=b*b*(3-2*b);return lerp(lerp(hash(a),hash(a+float2(1,0)),b.x),lerp(hash(a+float2(0,1)),hash(a+1),b.x),b.y); }
            fixed4 frag(v2f_img i):SV_Target
            {
                float2 p=(i.uv-.5)*2;float r=length(p);float clock=_Time.y*_Motion;
                float n=noise(p*3+float2(_Seed,clock*.15));n=n*.65+noise(p*7-float2(clock*.3,_Seed))*.35;
                float cloud=pow(saturate(1-r),1.15)*smoothstep(.22,.7,n);
                float star=exp(-abs(p.x)*37-abs(p.y)*5)+exp(-abs(p.x)*6-abs(p.y)*43);
                star+=exp(-r*r*90)*.9;
                float a=_Mode<.5 ? saturate(star)*saturate(1-r) : cloud;
                float3 rgb=_Mode<.5 ? lerp(_Tint.rgb,float3(1,.97,.88),exp(-r*12)) : _Tint.rgb*(.65+n*.45);
                return float4(rgb*(1+_Emission*.15),a*_Tint.a);
            }
            ENDCG
        }
    }
}

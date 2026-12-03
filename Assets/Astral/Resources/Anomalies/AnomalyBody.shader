Shader "Astral/Anomaly/Body"
{
    // Body of an anomaly: the authored maps, a light contour, a partner's shadow lying on a part of it (_Shade), its
    // weak spot lighting up (_Weak), a hit flash, the pale shell of a borrowed guard and the dissolve of its death.
    Properties
    {
        _MainTex("Albedo",2D)="white" {}
        _Color("Tint",Color)=(1,1,1,1)
        [Normal]_BumpMap("Normal",2D)="bump" {}
        _MetalGloss("Metal (RGB) smoothness (A)",2D)="black" {}
        _Smooth("Smoothness scale",Range(0,1))=.8
        _EmissionMap("Emission",2D)="black" {}
        _GlowColor("Glow",Color)=(1,1,1,1)
        _Glow("Glow strength",Float)=1
        _RimColor("Contour",Color)=(.6,.7,1,1)
        _Rim("Contour strength",Float)=.5
        _RimPower("Contour sharpness",Float)=3
        _Shade("Shadow sphere",Vector)=(0,0,0,1)
        _ShadeAmount("Shadow amount",Range(0,1))=0
        _Weak("Weak spot sphere",Vector)=(0,0,0,1)
        _WeakColor("Weak spot colour",Color)=(1,.85,.6,1)
        _WeakAmount("Weak spot light",Float)=0
        _Flash("Hit flash",Float)=0
        _Guard("Borrowed guard",Float)=0
        _Dissolve("Dissolve",Range(0,1))=0
        _DissolveColor("Dissolve edge",Color)=(.7,.8,1,1)
    }
    SubShader
    {
        Tags {"RenderType"="Opaque" "Queue"="Geometry"}
        Cull Off
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        sampler2D _MainTex,_BumpMap,_MetalGloss,_EmissionMap;
        fixed4 _Color,_GlowColor,_RimColor,_WeakColor,_DissolveColor;
        float4 _Shade,_Weak;
        float _Smooth,_Glow,_Rim,_RimPower,_ShadeAmount,_WeakAmount,_Flash,_Guard,_Dissolve;
        struct Input { float2 uv_MainTex;float3 worldPos;float3 viewDir;float facing:VFACE; };

        float hash(float3 p) { p=frac(p*.3183099+.1);p*=17;return frac(p.x*p.y*p.z*(p.x+p.y+p.z)); }
        float noise(float3 x)
        {
            float3 i=floor(x),f=frac(x);f=f*f*(3-2*f);
            return lerp(lerp(lerp(hash(i),hash(i+float3(1,0,0)),f.x),lerp(hash(i+float3(0,1,0)),hash(i+float3(1,1,0)),f.x),f.y),
                lerp(lerp(hash(i+float3(0,0,1)),hash(i+float3(1,0,1)),f.x),lerp(hash(i+float3(0,1,1)),hash(i+float3(1,1,1)),f.x),f.y),f.z);
        }

        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float n=noise(IN.worldPos*2.3)*.65+noise(IN.worldPos*6.1)*.35;
            float gone=n-_Dissolve*1.08;
            clip(_Dissolve>.001 ? gone : 1);
            fixed4 c=tex2D(_MainTex,IN.uv_MainTex)*_Color;
            float4 mg=tex2D(_MetalGloss,IN.uv_MainTex);
            float3 nrm=UnpackNormal(tex2D(_BumpMap,IN.uv_MainTex));
            if(IN.facing<0) nrm.z=-nrm.z;
            o.Normal=nrm;
            o.Albedo=c.rgb;o.Metallic=mg.r*.6;o.Smoothness=mg.a*_Smooth;
            float3 emission=tex2D(_EmissionMap,IN.uv_MainTex).rgb*_GlowColor.rgb*_Glow;
            float facing=saturate(dot(normalize(IN.viewDir),o.Normal));
            float rim=pow(1-facing,_RimPower);
            emission+=_RimColor.rgb*rim*_Rim;
            // A partner's shadow: the light goes out of the covered part, a ragged edge creeps over it.
            float ds=distance(IN.worldPos,_Shade.xyz)/max(.01,_Shade.w);
            float shade=_ShadeAmount*smoothstep(1.05,.55,ds+(noise(IN.worldPos*3+float3(0,_Time.y*.8,0))-.5)*.5);
            o.Albedo=lerp(o.Albedo,float3(.008,.008,.014),shade);o.Smoothness*=1-shade;emission*=1-shade*.92;
            emission+=float3(.22,.2,.5)*shade*rim*.8;
            // The weak spot: warm light under the skin, beating.
            float dw=distance(IN.worldPos,_Weak.xyz)/max(.01,_Weak.w);
            float beat=.75+.25*sin(_Time.y*7);
            float weak=_WeakAmount*smoothstep(1,.15,dw);
            emission+=_WeakColor.rgb*weak*beat*(.35+.9*c.g+rim*.6);
            // The borrowed guard: a thin pale shell of running scales.
            float scales=smoothstep(.35,.5,abs(frac(IN.worldPos.y*1.7+noise(IN.worldPos*2)*.8-_Time.y*.5)-.5));
            emission+=float3(.35,.55,1)*_Guard*(rim*1.1+scales*.22);
            emission+=_Flash*float3(1,.92,.85)*(.12+rim*.5);
            if(_Dissolve>.001) emission+=_DissolveColor.rgb*smoothstep(.1,0,gone)*2.2;
            o.Emission=emission;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

Shader "Astral/World/BiomeLiquid"
{
    // A biome's pool liquid (SectorWorld.Liquids). uv.x runs from the centre (0) to the shore (1).
    // Surface: two scrolling noise layers give an animated normal; the sun leaves a moving
    // highlight, the fog-tinted sky is reflected at grazing angles (Fresnel), the centre reads
    // deeper and darker, a broken foam line hugs the shore, and the local hero leaves rings
    // where they wade (_AstralLiquidProbe, set by SectorWorld). Glow veins keep the biome
    // character: toxic slime, violet star matter, spore-green mire.
    Properties
    {
        _Color("Liquid",Color)=(.3,.5,.6,.8)
        _Glow("Glow",Color)=(.5,.8,1,1)
        _Style("Biome",Float)=0
        _Motion("Motion",Range(0,1))=1
    }
    SubShader
    {
        Tags{"Queue"="Transparent-30" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Tags{"LightMode"="ForwardBase"}
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            fixed4 _Color,_Glow;float _Style,_Motion;
            float4 _AstralLiquidProbe; // xyz local hero position, w seconds since they last moved in liquid
            struct appdata{float4 vertex:POSITION;float2 uv:TEXCOORD0;};
            struct v2f{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;UNITY_FOG_COORDS(2)};
            float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float noise(float2 p)
            {
                float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+float2(1,1)),f.x),f.y);
            }
            // Height of the moving surface (metres scale is tiny: it only shapes the normal).
            float waves(float2 p,float t)
            {
                float h=noise(p*.9+float2(t*.21,t*.13))*.55;
                h+=noise(p*2.1-float2(t*.31,-t*.17))*.3;
                h+=noise(p*4.7+float2(-t*.45,t*.38))*.15;
                return h;
            }
            float ripples(float3 world,float t)
            {
                float2 d=world.xz-_AstralLiquidProbe.xz;float r=length(d);
                float age=_AstralLiquidProbe.w;
                if(age>3 || r>4.5) return 0;
                // Rings travel outward from the hero and fade with distance and time.
                float ring=sin(r*7.5-t*6.5)*exp(-r*.85)*saturate(1-age/3);
                return ring;
            }
            v2f vert(appdata v)
            {
                v2f o;float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                float t=_Time.y*_Motion;
                // A slow swell, pinned at the shore so the edge never lifts off the bank.
                float pin=saturate((1-v.uv.x)*4);
                world.y+=(sin(world.x*.7+t*.9)*.5+sin(world.z*.9-t*.7)*.5)*.018*pin*_Motion;
                o.pos=UnityWorldToClipPos(world);o.uv=v.uv;o.world=world;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float t=_Time.y*_Motion;
                float2 p=i.world.xz*.55;
                // Animated normal from finite differences of the wave field, plus hero ripples.
                const float e=.06;
                float h0=waves(p,t),hx=waves(p+float2(e,0),t),hz=waves(p+float2(0,e),t);
                float r0=ripples(i.world,t),rx=ripples(i.world+float3(e,0,0),t),rz=ripples(i.world+float3(0,0,e),t);
                float strength=_Style==1 ? .22 : .32; // star matter is thicker and calmer
                float3 n=normalize(float3(-(hx-h0)/e*strength-(rx-r0)/e*.05,1,-(hz-h0)/e*strength-(rz-r0)/e*.05));
                float3 view=normalize(_WorldSpaceCameraPos-i.world);
                float3 light=normalize(_WorldSpaceLightPos0.xyz);
                float fresnel=.04+.96*pow(1-saturate(dot(n,view)),5);
                // Deep centre, shallow shore.
                float depth=1-i.uv.x;
                float3 body=lerp(_Color.rgb*1.35,_Color.rgb*.55,smoothstep(.1,.85,depth));
                float churn=noise(p*1.3+float2(t*.12,-t*.09));
                float veins=smoothstep(.6,.8,noise(p*1.4+churn*1.6+t*.05));
                float3 color=body*(.75+.35*churn)+_Glow.rgb*veins*(.35+.25*depth);
                // Sky reflection: the fog colour stands in for the nebula overhead.
                float3 sky=lerp(unity_FogColor.rgb*1.6,_Glow.rgb*.35,.25);
                color=lerp(color,sky,fresnel*.55);
                // Sun highlight on the moving surface.
                float3 halfway=normalize(light+view);
                float spec=pow(saturate(dot(n,halfway)),_Style==1 ? 90 : 140)*(_Style==1 ? .9 : 1.4);
                color+=_LightColor0.rgb*spec;
                // Diffuse lift so the surface reads in the light.
                color*=.8+.3*saturate(dot(n,light));
                // Foam / crust line at the shore, broken by noise and slowly crawling.
                float foamBand=smoothstep(.72,.9,i.uv.x)*(1-smoothstep(.93,1,i.uv.x));
                float foam=foamBand*smoothstep(.35,.7,noise(i.world.xz*3.1+float2(t*.2,-t*.15)));
                color=lerp(color,lerp(_Glow.rgb,float3(1,1,1),.45),foam*.55);
                // Bubbles for the slime and the toxic waste; spore specks for the mycelium.
                float specks=step(.986,hash(floor(i.world.xz*6)+floor(t*(_Style==1 ? .7 : 2.2))));
                color+=_Glow.rgb*specks*.55;
                // Hero rings catch a little light of their own.
                color+=_Glow.rgb*saturate(r0)*.25;
                float edge=smoothstep(1,.84,i.uv.x);
                float alpha=saturate((_Color.a+fresnel*.2+foam*.3+spec*.3)*edge);
                fixed4 c=fixed4(color,alpha);
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
}

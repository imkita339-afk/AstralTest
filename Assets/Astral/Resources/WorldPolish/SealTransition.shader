Shader "Astral/World Polish/Seal Transition"
{
    Properties
    {
        _Rim("Nebula tint",Color)=(.55,.33,.88,1)
        _FogTint("Fog tint",Color)=(.08,.06,.14,1)
        _Reveal("Visual lifetime",Range(0,1))=0
        _HalfWidth("Seal half width",Float)=21
        _Motion("Motion",Float)=1
    }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent"}
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Assets/Astral/Runtime/Presentation/Shaders/AstralSeeThrough.cginc"
            float4 _Rim,_FogTint; float _Reveal,_HalfWidth,_Motion;
            struct v2f {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;UNITY_FOG_COORDS(2) float4 screen:TEXCOORD3;float eye:TEXCOORD4;};
            v2f vert(appdata_base v)
            {
                v2f o;o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                float t=_Time.y*.22*_Motion;
                o.world.xz+=float2(sin(o.world.z*.23+o.world.y*.32+t),cos(o.world.x*.21-o.world.y*.27-t))*.045*_Motion*_Reveal;
                o.pos=UnityWorldToClipPos(o.world);o.uv=v.texcoord.xy;UNITY_TRANSFER_FOG(o,o.pos);
                o.screen=ComputeScreenPos(o.pos);o.eye=-UnityWorldToViewPos(o.world).z;return o;
            }
            float hash(float3 p) {p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
            float noise(float3 p)
            {
                float3 a=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(a),hash(a+float3(1,0,0)),f.x),lerp(hash(a+float3(0,1,0)),hash(a+float3(1,1,0)),f.x),f.y),
                  lerp(lerp(hash(a+float3(0,0,1)),hash(a+float3(1,0,1)),f.x),lerp(hash(a+float3(0,1,1)),hash(a+1),f.x),f.y),f.z);
            }
            fixed4 frag(v2f i):SV_Target
            {
                float time=_Time.y*.11*_Motion;
                float3 ray=normalize(i.world-_WorldSpaceCameraPos),light=0;
                float transmission=1;
                [unroll] for(int j=0;j<8;j++)
                {
                    float3 p=(i.world+ray*(j+.5)*1.75)*.19+float3(time*.18,-time*.32,time*.12);
                    float n=noise(p),f=noise(p*2.41);
                    float a=saturate((n*.72+f*.28-.38)*1.5);
                    light+=transmission*_Rim.rgb*(.10+f*.28)*a;transmission*=1-a*.45;
                }
                float field=(1-saturate(abs(i.uv.x)/max(1,_HalfWidth)))*.82+saturate(i.uv.y/14)*.12;
                field+=noise(i.world*.4)*.06;
                float progress=lerp(-.12,1.12,_Reveal);
                float coverage=1-smoothstep(progress-.12,progress+.12,field);
                float edge=1-saturate(abs(field-progress)/.12);
                // Translucent seal: a soft window instead of the dither.
                float alpha=saturate(_Reveal*coverage)*(1-AstralSeeThroughWindow(i.screen,i.eye)*.85);
                float3 rgb=light+float3(.009,.008,.025)*transmission+_Rim.rgb*edge*.30;
                rgb=lerp(rgb,_FogTint.rgb,1-exp(-max(0,i.uv.y-5)*.14));
                fixed4 result=fixed4(rgb*alpha,alpha);UNITY_APPLY_FOG_COLOR(i.fogCoord,result,fixed4(_FogTint.rgb*alpha,alpha));return result;
            }
            ENDCG
        }
    }
}

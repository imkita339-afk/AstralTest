Shader "Astral/Biome Veil Wall"
{
    Properties
    {
        _Color("Deep space",Color)=(.012,.01,.03,1)
        _Rim("Nebula light",Color)=(.45,.3,.65,1)
        _Density("Volume density",Range(.1,2))=.88
        _Depth("Cosmic depth",Range(2,30))=14
        _Style("Biome style",Float)=0
        _Seal("Combat seal",Range(0,1))=0
        _Motion("Motion",Range(0,1))=1
        _FogTint("Upper atmosphere",Color)=(.12,.1,.18,1)
    }
    SubShader
    {
        Tags {"Queue"="Geometry" "RenderType"="Opaque" "IgnoreProjector"="True"}
        ZWrite On
        ZTest LEqual
        Blend Off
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
            float4 _Color,_Rim,_FogTint;float _Density,_Depth,_Style,_Motion,_Seal;
            struct v2f {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;UNITY_FOG_COORDS(2) float4 screen:TEXCOORD3;float eye:TEXCOORD4;};
            v2f vert(appdata_base v)
            {
                v2f o;float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                float t=_Time.y*.22;
                float amplitude=lerp(.025,.16,saturate(v.texcoord.y/5))*_Motion;
                world.xz+=float2(sin(world.z*.23+world.y*.32+t),cos(world.x*.21-world.y*.27-t*.8))*amplitude;
                o.pos=UnityWorldToClipPos(world);o.world=world;o.uv=v.texcoord.xy;UNITY_TRANSFER_FOG(o,o.pos);
                o.screen=ComputeScreenPos(o.pos);o.eye=-UnityWorldToViewPos(world).z;return o;
            }
            float hash(float3 p)
            {p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
            float noise(float3 p)
            {
                float3 a=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(a),hash(a+float3(1,0,0)),f.x),lerp(hash(a+float3(0,1,0)),hash(a+float3(1,1,0)),f.x),f.y),
                            lerp(lerp(hash(a+float3(0,0,1)),hash(a+float3(1,0,1)),f.x),lerp(hash(a+float3(0,1,1)),hash(a+1),f.x),f.y),f.z);
            }
            fixed4 frag(v2f i):SV_Target
            {
                // A wall or combat seal between the camera and the hero opens the same window as props.
                AstralSeeThroughClip(i.screen,i.eye,.92);
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float time=_Time.y*.11*_Motion;
                float3 accumulated=0;float transmission=1;
                float3 tint=lerp(float3(.28,.18,.5),_Rim.rgb,.6);
                float depth=max(2,_Depth),stride=depth/18;
                [loop] for(int march=0;march<18;march++)
                {
                    // Sample actual 3D layers beyond the surface. Camera translation changes their parallax.
                    float d=(march+.5)*stride;
                    float3 p=(i.world+ray*d)*.19;
                    // Low-frequency flow bends the volume coherently, rather than flickering
                    // individual pixels. The physical, opaque wall remains continuous.
                    float3 flow=float3(sin(p.z*.7+time*.6),sin(p.x*.6-time*.5),cos(p.y*.65+time*.4));
                    p+=flow*.24*_Motion+float3(time*.18,-time*.32,time*.12);
                    float broad=noise(p+_Style*7.13);
                    float fine=noise(p*2.41+float3(time*.6,0,0));
                    float density=saturate((broad*.72+fine*.28-.38)*2.5)*_Density;
                    float absorption=1-exp(-density*stride*.38);
                    float filament=pow(saturate(1-abs(fine-.56)*6),3);
                    float3 light=lerp(tint*.1,tint*(.56+filament*.45),saturate(broad*.85+filament*.3));
                    float3 stars=floor(p*3.2),offset=frac(p*3.2)-.5;
                    float star=step(hash(stars+9.3),.055)*exp(-dot(offset,offset)*110);
                    light+=star*float3(.9,.84,1)*2;
                    accumulated+=transmission*(light*absorption+star*.16);
                    transmission*=1-absorption;
                }
                float3 deep=float3(.009,.008,.025)+_Color.rgb*.04;
                float3 color=deep*transmission+accumulated;
                float drift=(sin(i.world.x*.32+i.world.z*.27-time*.8)*.16+sin(i.world.z*.62+time*.55)*.07)*_Motion;
                float h=max(0,i.uv.y-drift);
                float rim=exp(-h*.65)*(.045+_Seal*.1);
                color+=tint*rim;
                // The opaque backing continues far above the camera. Height fog absorbs the
                // cosmic field gradually, while overlapping soft volumes break up its silhouette.
                float height=i.uv.y;
                float upper=1-exp(-max(0,height-5)*.14);
                color=lerp(color,_FogTint.rgb,upper);
                float contact=exp(-h*1.3)*(.45+noise(i.world*.38+float3(time*.2,0,-time*.3))*.55);
                float thread=exp(-abs(h-.82-drift)*5)*(.4+.6*noise(i.world*.5+time*.12));
                color+=tint*(contact*(.12+_Seal*.14)+thread*.055);
                // The backing is opaque even where the simulated volume is thin: the real world never shows through.
                fixed4 result=fixed4(color,1);UNITY_APPLY_FOG(i.fogCoord,result);result.a=1;return result;
            }
            ENDCG
        }
    }
}

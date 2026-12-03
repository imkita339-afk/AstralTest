Shader "Astral/Biome Veil Wall"
{
    // The edge of a floor is a window into living space (AstralCosmos.cginc). Vertex colour carries the biome
    // light and the second uv the upper haze, both blended along the wall, so neighbouring biomes have no seam.
    // Combat seals have neither: they use _Rim and _FogTint.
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
            #include "Assets/Astral/Runtime/Presentation/Shaders/AstralCosmos.cginc"
            float4 _Color,_Rim,_FogTint;float _Density,_Motion,_Seal;
            struct appdata {float4 vertex:POSITION;float4 texcoord:TEXCOORD0;float4 haze:TEXCOORD1;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float2 uv:TEXCOORD1;UNITY_FOG_COORDS(2) float4 screen:TEXCOORD3;float eye:TEXCOORD4;float3 rim:TEXCOORD5;float3 haze:TEXCOORD6;};
            v2f vert(appdata v)
            {
                v2f o;float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                float t=_Time.y*.22;
                float amplitude=lerp(.025,.16,saturate(v.texcoord.y/5))*_Motion;
                world.xz+=float2(sin(world.z*.23+world.y*.32+t),cos(world.x*.21-world.y*.27-t*.8))*amplitude;
                o.pos=UnityWorldToClipPos(world);o.world=world;o.uv=v.texcoord.xy;UNITY_TRANSFER_FOG(o,o.pos);
                o.screen=ComputeScreenPos(o.pos);o.eye=-UnityWorldToViewPos(world).z;
                o.rim=lerp(v.color.rgb,_Rim.rgb,_Seal);o.haze=lerp(v.haze.rgb,_FogTint.rgb,_Seal);return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                // A wall or combat seal between the camera and the hero opens the same window as props.
                AstralSeeThroughClip(i.screen,i.eye,.92);
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float time=_Time.y*_Motion+40;
                float3 light,companion;CosmosPalette(i.rim,light,companion);
                float3 color=CosmosDepths(i.world,ray,i.rim,i.uv.y,_Density,time,i.pos.xy,_Seal);
                // High above the camera the field sinks into the biome's own sky.
                color=lerp(color,i.haze,(1-exp(-max(0,i.uv.y-9)*.075))*.94);
                // The foot of the wall: the surf on the ground piles up here when it slides back.
                float wave;CosmosSurf(i.world.xz,time,wave);
                float h=i.uv.y-.65,ripple=cosmosNoise(float3(i.world.xz*1.3,time*.5))*.5+sin(i.world.x*1.1+i.world.z*.9+time*.8)*.07;
                float crest=.02+(1-wave)*.34+ripple*.4;
                float swell=saturate((crest-h)*2.2),foam=exp(-abs(h-crest)*8)*smoothstep(.16,.42,ripple);
                color+=light*(swell*.05+exp(-max(0,h)*1.1)*(.06+ripple*.16))+lerp(companion,1,.3)*foam*.16;
                color+=i.rim*_Seal*(exp(-max(0,i.uv.y)*.5)*.16+.035);
                fixed4 result=fixed4(color,1);UNITY_APPLY_FOG(i.fogCoord,result);result.a=1;return result;
            }
            ENDCG
        }
    }
}

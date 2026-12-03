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
            #include "Assets/Astral/Runtime/Presentation/Shaders/AstralCosmos.cginc"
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
            fixed4 frag(v2f i):SV_Target
            {
                // The same space as the closed seal, so it does not change when the transition hands over.
                float time=_Time.y*_Motion+40;
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float3 light=CosmosDepths(i.world,ray,_Rim.rgb,i.uv.y,.88,time,i.pos.xy,1);
                float field=(1-saturate(abs(i.uv.x)/max(1,_HalfWidth)))*.82+saturate(i.uv.y/14)*.12;
                field+=cosmosNoise(i.world*.4)*.06;
                float progress=lerp(-.12,1.12,_Reveal);
                float coverage=1-smoothstep(progress-.12,progress+.12,field);
                float edge=1-saturate(abs(field-progress)/.12);
                // Translucent seal: a soft window instead of the dither.
                float alpha=saturate(_Reveal*coverage)*(1-AstralSeeThroughWindow(i.screen,i.eye)*.85);
                float3 rgb=light+_Rim.rgb*(edge*.30+exp(-max(0,i.uv.y)*.5)*.16+.035);
                rgb=lerp(rgb,_FogTint.rgb,(1-exp(-max(0,i.uv.y-9)*.075))*.94);
                fixed4 result=fixed4(rgb*alpha,alpha);UNITY_APPLY_FOG_COLOR(i.fogCoord,result,fixed4(_FogTint.rgb*alpha,alpha));return result;
            }
            ENDCG
        }
    }
}

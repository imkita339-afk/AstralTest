Shader "Astral/World Polish/Cosmic Surf"
{
    // Where the floor meets the wall the nebula rolls onto the ground in waves: deep space with stars under a thin
    // film, glowing foam on the front, lace and glitter where it slides back.
    // uv.x: metres from the wall. Vertex colour: biome light.
    Properties {_Motion("Motion",Range(0,1))=1 _Width("Strip width",Float)=4.5}
    SubShader
    {
        // Under every ground telegraph and effect.
        Tags {"Queue"="Transparent-80" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Blend One OneMinusSrcAlpha
        ZWrite Off
        Cull Back
        Offset -1,-1
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Assets/Astral/Runtime/Presentation/Shaders/AstralCosmos.cginc"
            float _Motion,_Width;
            struct appdata {float4 vertex:POSITION;float2 uv:TEXCOORD0;fixed4 color:COLOR;};
            struct v2f {float4 pos:SV_POSITION;float3 world:TEXCOORD0;float d:TEXCOORD1;UNITY_FOG_COORDS(2) float3 rim:TEXCOORD3;};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.d=v.uv.x;o.rim=v.color.rgb;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float time=_Time.y*_Motion+40;
                float2 xz=i.world.xz;
                float wave,reach=CosmosSurf(xz,time,wave);
                float3 light,companion;CosmosPalette(i.rim,light,companion);
                // Fingers of the front, then finer ones running over them.
                float broad=cosmosNoise(float3(xz*.75,time*.16)),fine=cosmosNoise(float3(xz*2.6+broad*1.4,time*.34));
                float front=reach+(broad-.5)*1.5+(fine-.5)*.5,e=front-i.d;
                float film=smoothstep(0,.9,e),edge=saturate((_Width-i.d)*1.6);

                // Deep space under the film: it is sampled below the ground, so it has parallax of its own.
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);
                float2 below=xz+ray.xz/max(.22,-ray.y)*(.5+film*.9);
                float swirl=cosmosNoise(float3(below*.55+float2(time*.05,-time*.04),time*.07));
                float silk=cosmosNoise(float3(below*1.5+swirl*2.2,time*.1));
                float3 depth=float3(.008,.008,.022)+lerp(light,companion,saturate(swirl*2-.5))*(.06+swirl*swirl*.34+pow(saturate(1-abs(silk-.5)*5),3)*.34);
                float2 grid=below*2.6,cell=floor(grid),f=frac(grid)-.5;
                float pick=cosmosHash(float3(cell,5));
                depth+=step(.8,pick)*smoothstep(.17,0,length(f-(float2(cosmosHash(float3(cell,8)),cosmosHash(float3(cell,13)))-.5)*.6))*(.5+.5*sin(time*2.2+pick*80))*1.1;

                // Foam: a bright line on the front and a lace that thins out behind it.
                float lace=pow(saturate(1-abs(fine-.5)*7),2)+pow(saturate(1-abs(broad-.5)*9),3)*.5;
                float crest=exp(-abs(e)*9),trail=exp(-max(0,e)*1.7)*step(0,e);
                float foam=crest*(.55+lace*.6)+trail*lace*.5;
                // Wet ground just left by the wave keeps glittering.
                float wet=saturate(1+e/1.5)*step(e,0)*(1-wave)*saturate((3.2-i.d)*.8);
                float glint=wet*lace*(.4+.6*sin(time*3+fine*30));

                float alpha=film*lerp(.5,.93,exp(-i.d*.45))*edge;
                float3 rgb=depth*alpha+(lerp(light,1,.42)*foam*(.5+.35*wave)+companion*max(0,glint)*.28)*edge;
                fixed4 result=fixed4(rgb,saturate(alpha+foam*edge*.25));
                UNITY_APPLY_FOG_COLOR(i.fogCoord,result,fixed4(unity_FogColor.rgb*result.a,result.a));return result;
            }
            ENDCG
        }
    }
    Fallback Off
}

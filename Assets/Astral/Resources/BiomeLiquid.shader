Shader "Astral/World/BiomeLiquid"
{
    // A biome's pool liquid (SectorWorld.Liquids): a slowly churning, softly glowing surface. uv.x runs from the
    // centre (0) to the shore (1); the rim thins out so the edge meets the carved bank without a hard line.
    Properties
    {
        _Color("Liquid",Color)=(.3,.5,.6,.8)
        _Glow("Glow",Color)=(.5,.8,1,1)
        _Style("Biome",Float)=0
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
            #include "UnityCG.cginc"
            fixed4 _Color,_Glow;float _Style;
            struct appdata{float4 vertex:POSITION;float2 uv:TEXCOORD0;};
            struct v2f{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;UNITY_FOG_COORDS(2)};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.uv;o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
            float noise(float2 p)
            {
                float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+float2(1,1)),f.x),f.y);
            }
            fixed4 frag(v2f i):SV_Target
            {
                float t=_Time.y;
                float2 p=i.world.xz*.55;
                float churn=noise(p+float2(t*.18,-t*.11))*.6+noise(p*2.3-float2(t*.25,t*.2))*.4;
                float veins=smoothstep(.62,.8,noise(p*1.4+churn*1.6+t*.05));
                float3 view=normalize(_WorldSpaceCameraPos-i.world);
                float fresnel=pow(1-saturate(view.y),3);
                float3 color=_Color.rgb*(.7+.5*churn)+_Glow.rgb*(veins*.55+fresnel*.35);
                // Bubbles for the slime and the toxic waste; spore specks for the mycelium.
                float specks=step(.985,hash(floor(i.world.xz*6)+floor(t*(_Style==1 ? .7 : 2.2))));
                color+=_Glow.rgb*specks*.6;
                float edge=smoothstep(1,.82,i.uv.x);
                fixed4 c=fixed4(color,saturate(_Color.a*edge+fresnel*.15*edge));
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
}

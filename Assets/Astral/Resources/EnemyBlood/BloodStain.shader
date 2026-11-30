// Stains and pools left on the ground by EnemyBloodVfx. All stains share one dynamic mesh:
// one quad each, lying on the surface. The splat shape is procedural:
//   uv0  quad coordinates in -1..1
//   uv1  x seed, y glow (luminous star fluids), z spread 0..1 (a pool grows outward)
//   color  rgb fluid, a remaining opacity (fades out at the end of the stain's life)
Shader "Astral/Blood Stain"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -2, -2
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float4 data:TEXCOORD1; };
            struct v2f { float4 pos:SV_POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; float4 data:TEXCOORD1; UNITY_FOG_COORDS(2) };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.color=v.color;o.uv=v.uv;o.data=v.data;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            float hash(float n) { return frac(sin(n)*43758.5453); }
            fixed4 frag(v2f i):SV_Target
            {
                float2 p=i.uv;
                float seed=i.data.x,glow=i.data.y,spread=max(i.data.z,.001);
                float r=length(p),a=atan2(p.y,p.x);
                // Main splat: a lobed edge, different for every stain.
                float edge=.56*spread*(1+.11*sin(a*5+seed*17)+.07*sin(a*9+seed*31)+.05*sin(a*14+seed*7));
                float blob=1-smoothstep(edge-.03,edge+.015,r);
                // Satellite drops thrown past the edge.
                float drops=0;
                for(int k=0;k<6;k++)
                {
                    float h=hash(seed*91.7+k*13.13),h2=hash(seed*17.3+k*7.77);
                    float ang=h*6.2832,dist=(.64+.3*h2)*spread,rad=(.035+.065*hash(h*71.1))*spread;
                    float2 c=float2(cos(ang),sin(ang))*dist;
                    drops=max(drops,1-smoothstep(rad-.012,rad+.008,length(p-c)));
                }
                float shape=max(blob,drops);
                // A darker drying ring at the edge and a faint wet sheen inside.
                float ring=smoothstep(edge-.14,edge,r)*blob;
                float3 col=i.color.rgb*(1-.38*ring);
                float sheen=pow(saturate(1-length(p-float2(-.16,.2)*spread)/(.34*spread)),2)*.16*blob;
                col+=sheen*(.25+col);
                col+=i.color.rgb*glow*(1.1+.8*blob);
                fixed4 o=fixed4(col,shape*i.color.a*.94);
                UNITY_APPLY_FOG(i.fogCoord,o);
                return o;
            }
            ENDCG
        }
    }
}

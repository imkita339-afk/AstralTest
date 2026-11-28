Shader "Astral/Living Cosmic UI"
{
    Properties
    {
        _MainTex ("Painted nebula", 2D) = "white" {}
        _UVRect ("Atlas region", Vector) = (0,0,1,1)
        _Tint ("Resource tint", Color) = (0.1,0.8,0.4,1)
        _Clock ("Clock", Float) = 0
        _Motion ("Motion", Float) = 1
        _Resource ("Resource type", Float) = 0
        _Fill ("Fill height", Float) = 1
        _HealthHit ("Impact, previous fill height, low health", Vector) = (0,0,0,0)
        _KeepAlpha ("Keep rigid item silhouette", Float) = 0
        _Separated ("Separate resource artwork", Float) = 0
        _EmptyTex ("Empty painted cloud", 2D) = "black" {}
        _ShapeTex ("Original cloud silhouette", 2D) = "white" {}
    }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex,_EmptyTex,_ShapeTex;
            float4 _UVRect,_Tint,_HealthHit;
            float _Clock,_Motion,_Resource,_Fill,_KeepAlpha,_Separated;
            float coverage(float level,float y,float softness)
            {
                if(level<=0) return 0;
                if(level>=1) return 1;
                return 1-smoothstep(level-softness,level+softness,y);
            }
            float3 healthColor(float3 color,float3 full,float filled,float y,float softness)
            {
                // Illuminate the painted filaments in exactly the volume that was lost.
                float lost=saturate(coverage(_HealthHit.y,y,softness)-filled);
                float thread=sqrt(saturate(max(full.r,max(full.g,full.b))));
                float3 ember=float3(.07,.018,.022)+float3(.98,.46,.23)*thread;
                float accent=(_HealthHit.x*.57+_HealthHit.z*.47*filled)*thread;
                return lerp(color,ember,saturate(lost*.94+accent));
            }
            float4 frag(v2f_img input) : SV_Target
            {
                float2 uv=input.uv;
                bool hp=_Resource>.5 && _Resource<1.5;
                if(hp) uv=(uv-.5)*float2(1-.06*_Motion*_HealthHit.x,1+.13*_Motion*_HealthHit.x)+.5;
                float t=_Clock*_Motion;
                float2 drift=(float2(sin(uv.y*12+t*.8),cos(uv.x*14-t*.7))*.006+
                    float2(sin(uv.y*28-t*.43),sin(uv.x*25+t*.51))*.002)*_Motion;
                drift*=_Resource>.5 ? 1.75 : 1;
                float2 q=clamp(uv+drift,.002,.998);
                float4 art=tex2D(_MainTex,_UVRect.xy+q*_UVRect.zw);
                if(_Separated>.5)
                {
                    // All supplied layers share the complete canvas and pivot. Blend RGB only;
                    // the original shape alpha keeps a spent resource solid and its edge delicate.
                    float wave=_Motion*(sin(uv.x*11+t*.18)*.009+sin(uv.x*23-t*.13)*.004);
                    float filled=coverage(_Fill,uv.y+wave,.018);
                    float3 empty=tex2D(_EmptyTex,q).rgb;
                    float3 color=lerp(empty,art.rgb,filled);
                    if(hp) color=healthColor(color,art.rgb,filled,uv.y+wave,.018);
                    return float4(color,tex2D(_ShapeTex,q).a);
                }
                float alpha=_KeepAlpha>.5 ? tex2D(_MainTex,_UVRect.xy+uv*_UVRect.zw).a : art.a;
                float shimmer=1-_Motion*(_Resource>2.5 ? .12 : .04)*(.5+.5*sin(t*.9+uv.x*9+uv.y*6));
                float3 col=art.rgb*.92*shimmer;
                if(_Resource>.5)
                {
                    float wave=sin(uv.x*11+t*.18)*.014+sin(uv.x*25-t*.13+.8)*.008+sin(uv.x*5+1.4)*.012;
                    float filled=coverage(_Fill,uv.y+wave,.035);
                    float colored=_Resource<1.5 ? saturate((col.g-max(col.r,col.b))*10) :
                                  _Resource<2.5 ? saturate((col.g-col.r)*8)*saturate((col.b-col.r)*8) :
                                  saturate((col.r-max(col.g,col.b))*8);
                    // Preserve the painted cloud and its contour. State is carried by the gas
                    // itself: empty volume is visibly quieter, remaining volume stays saturated.
                    float depth=1-smoothstep(.045,.16,max(col.r,max(col.g,col.b)));
                    col*=lerp(.34,1.24,filled);
                    col*=lerp(1,.08,colored*(1-filled));
                    col*=lerp(1,.55,depth);
                    float surface=exp(-abs(uv.y+wave-_Fill)*75)*colored;
                    if(_Fill>0 && _Fill<1) col+=_Tint.rgb*surface*.12;
                    if(hp) col=healthColor(col,art.rgb,filled,uv.y+wave,.035);
                    alpha=saturate(alpha*1.35);
                }
                return float4(col,alpha);
            }
            ENDCG
        }
    }
}

Shader "Hidden/Astral/Post Processing"
{
    Properties { _MainTex("World",2D)="white" {} _BloomTex("Bloom",2D)="black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex,_BloomTex;
        float4 _MainTex_TexelSize,_BlurDirection,_DamageEdge;
        float _BloomStrength,_Threshold,_Vignette;
        float luminance(float3 c) { return dot(c,float3(.2126,.7152,.0722)); }
        float4 prefilter(v2f_img i):SV_Target
        {
            float2 d=abs(_MainTex_TexelSize.xy)*.75;
            float3 c=(tex2D(_MainTex,i.uv+d).rgb+tex2D(_MainTex,i.uv-d).rgb+
                tex2D(_MainTex,i.uv+float2(d.x,-d.y)).rgb+tex2D(_MainTex,i.uv+float2(-d.x,d.y)).rgb)*.25;
            float brightness=max(c.r,max(c.g,c.b));
            float knee=.22,soft=clamp(brightness-_Threshold+knee,0,2*knee);
            soft=soft*soft/(4*knee+.0001);
            c*=max(brightness-_Threshold,soft)/max(brightness,.0001);
            return float4(min(c,3),1);
        }
        float4 blur(v2f_img i):SV_Target
        {
            float2 d=_BlurDirection.xy;
            float3 c=tex2D(_MainTex,i.uv).rgb*.227027;
            c+=(tex2D(_MainTex,i.uv+d*1.384615).rgb+tex2D(_MainTex,i.uv-d*1.384615).rgb)*.316216;
            c+=(tex2D(_MainTex,i.uv+d*3.230769).rgb+tex2D(_MainTex,i.uv-d*3.230769).rgb)*.070270;
            return float4(c,1);
        }
        float4 composite(v2f_img i):SV_Target
        {
            float2 uv=i.uv,d=abs(_MainTex_TexelSize.xy);
            float4 scene=tex2D(_MainTex,uv);
            // Restrained edge smoothing; flat areas retain their texture detail.
            float3 n=tex2D(_MainTex,uv+float2(0,d.y)).rgb,s=tex2D(_MainTex,uv-float2(0,d.y)).rgb;
            float3 e=tex2D(_MainTex,uv+float2(d.x,0)).rgb,w=tex2D(_MainTex,uv-float2(d.x,0)).rgb;
            float l=luminance(scene.rgb),ln=luminance(n),ls=luminance(s),le=luminance(e),lw=luminance(w);
            float range=max(l,max(max(ln,ls),max(le,lw)))-min(l,min(min(ln,ls),min(le,lw)));
            float blend=smoothstep(.06,.24,range)*.22;
            float3 c=lerp(scene.rgb,(n+s+e+w)*.25,blend);
            float2 bloomUV=uv;
            #if UNITY_UV_STARTS_AT_TOP
            if(_MainTex_TexelSize.y<0) bloomUV.y=1-bloomUV.y;
            #endif
            c+=tex2D(_BloomTex,bloomUV).rgb*_BloomStrength;
            // Gentle cool shadows / warm highlights, with a soft shoulder for HDR peaks.
            float light=saturate(luminance(c));
            c*=lerp(float3(.985,.995,1.025),float3(1.018,1.006,.99),light);
            c=lerp(luminance(c).xxx,c,1.035);
            c=min(c,.8)+.2*(1-exp(-max(c-.8,0)*5));
            float2 p=uv*2-1;float vignette=smoothstep(.38,1.75,dot(p,p));
            c*=1-vignette*_Vignette;
            if(_DamageEdge.z>0)
            {
                float2 screen=bloomUV*2-1;
                float edge=smoothstep(.72,1,max(abs(screen.x),abs(screen.y)));
                float facing=dot(screen,_DamageEdge.xy)*rsqrt(max(.001,dot(screen,screen)));
                float arc=lerp(.34,smoothstep(.14,.9,facing),saturate(dot(_DamageEdge.xy,_DamageEdge.xy)));
                c=lerp(c,float3(.90,.24,.16),edge*arc*_DamageEdge.z*.38);
            }
            return float4(max(c,0),scene.a);
        }
        ENDCG
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment prefilter
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment blur
            ENDCG
        }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment composite
            ENDCG
        }
    }
    Fallback Off
}

Shader "Astral/Firearm VFX/Rift Lens"
{
    // Singularity tear for line renderers: bends the scene toward the line (gravitational lens),
    // a dark thread in the middle (vertex colour), a violet event-horizon rim. uv.y runs across the width.
    Properties {_Strength("Strength",Float)=.035 _Rim("Rim",Color)=(.62,.38,1,1)}
    SubShader
    {
        Tags {"Queue"="Transparent+5" "RenderType"="Transparent" "IgnoreProjector"="True"}
        GrabPass {"_AstralRiftGrab"}
        Pass
        {
            Cull Off ZWrite Off ZTest LEqual Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _AstralRiftGrab;float _Strength;float4 _Rim;
            struct appdata {float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;float4 grab:TEXCOORD1;};
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.color=v.color;o.uv=v.uv;o.grab=ComputeGrabScreenPos(o.pos);return o;
            }
            float4 frag(v2f i):SV_Target
            {
                float across=i.uv.y*2-1;float a=abs(across);
                float2 g=float2(ddx(i.uv.y),ddy(i.uv.y));
                float2 dir=g/max(length(g),1e-6);
                // Pixels near the thread sample the scene from further out: space is pulled into the tear.
                float bend=across*(1-a)*(1-a)*_Strength*i.color.a;
                float2 uv=i.grab.xy/i.grab.w+dir*bend;
                float3 scene=tex2D(_AstralRiftGrab,uv).rgb;
                float core=exp(-a*a*40);
                float rim=exp(-(a-.22)*(a-.22)*90);
                float3 color=lerp(scene,i.color.rgb,core*.92);
                color+=_Rim.rgb*rim*.9*i.color.a;
                float edge=1-smoothstep(.55,1,a);
                return float4(color,edge*saturate(i.color.a*1.4));
            }
            ENDCG
        }
    }
    Fallback Off
}

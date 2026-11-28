Shader "Astral/Particles/Moon Mote"
{
    Properties { _Color("White mote tint and lifecycle opacity",Color)=(1,1,1,1) }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Color;
            struct appdata { float4 vertex:POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0; };
            struct v2f { float4 position:SV_POSITION;fixed4 color:COLOR;float2 uv:TEXCOORD0; };
            v2f vert(appdata input)
            {
                v2f output;output.position=UnityObjectToClipPos(input.vertex);
                output.color=input.color*_Color;output.uv=input.uv;return output;
            }
            fixed4 frag(v2f input):SV_Target
            {
                // Billboard UVs define the soft particle; there is no sprite
                // texture, sampler or dependency on CosmicVisuals.Particles.
                float falloff=saturate(1-length(input.uv*2-1));
                return fixed4(input.color.rgb,input.color.a*falloff*falloff);
            }
            ENDCG
        }
    }
    Fallback Off
}

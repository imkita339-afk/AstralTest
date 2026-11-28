Shader "Hidden/Astral/Moon Soft Cookie"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Cull Off ZWrite Off ZTest Always Blend Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 frag(v2f_img input):SV_Target
            {
                // Native Built-in Spot sampling reads the alpha channel. The
                // circular mask is analytic GPU output, never a CPU raster asset.
                float radius=length(input.uv*2-1);
                float attenuation=1-smoothstep(.67,1,radius);
                return fixed4(1,1,1,attenuation);
            }
            ENDCG
        }
    }
    Fallback Off
}

Shader "Astral/World Polish/Moth"
{
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        struct Input {float4 color:COLOR;};
        void surf(Input IN,inout SurfaceOutputStandard o)
        { o.Albedo=IN.color.rgb;o.Metallic=0;o.Smoothness=.18;o.Emission=IN.color.rgb*.13;o.Alpha=1; }
        ENDCG
    }
    Fallback "Diffuse"
}

Shader "Astral/World/OcclusionDither"
{
    // A see-through copy of a world material while it hides the hero from the camera (CameraOcclusion):
    // the same texture, tint and normal map, lit as usual, with pixels dropped on an ordered 4x4 screen pattern.
    Properties
    {
        _Color("Tint",Color)=(1,1,1,1)
        _MainTex("Albedo",2D)="white"{}
        _BumpMap("Normal",2D)="bump"{}
        _EmissionColor("Emission",Color)=(0,0,0,1)
        _Glossiness("Smoothness",Range(0,1))=.25
        _Fade("Visible share",Range(0,1))=1
    }
    SubShader
    {
        Tags{"RenderType"="TransparentCutout" "Queue"="AlphaTest"}
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex,_BumpMap;
        fixed4 _Color,_EmissionColor;
        half _Glossiness,_Fade;
        struct Input { float2 uv_MainTex; float4 screenPos; float3 viewDir; };
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float2 pixel=IN.screenPos.xy/max(IN.screenPos.w,1e-4)*_ScreenParams.xy;
            int2 cell=int2(fmod(floor(pixel),4));
            const float bayer[16]={0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
            float threshold=(bayer[cell.y*4+cell.x]+.5)/16;
            clip(_Fade-threshold);
            fixed4 c=tex2D(_MainTex,IN.uv_MainTex)*_Color;
            o.Albedo=c.rgb;
            o.Normal=UnpackNormal(tex2D(_BumpMap,IN.uv_MainTex));
            o.Smoothness=_Glossiness;
            // A faint cool rim keeps the faded shape readable.
            float rim=1-saturate(dot(normalize(IN.viewDir),o.Normal));
            o.Emission=_EmissionColor.rgb+float3(.25,.3,.45)*rim*rim*(1-_Fade)*.6;
        }
        ENDCG
    }
    FallBack "Diffuse"
}

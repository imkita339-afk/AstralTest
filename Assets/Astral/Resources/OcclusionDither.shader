Shader "Astral/World/OcclusionDither"
{
    // A see-through copy of a Standard world material while it stands between the camera and the hero
    // (CameraOcclusion): the same maps and tint, lit as usual, except inside a soft window around the hero and
    // the reticle, where pixels in front of the hero drop out on an ordered 4x4 screen pattern.
    Properties
    {
        _Color("Tint",Color)=(1,1,1,1)
        _MainTex("Albedo",2D)="white"{}
        _Cutoff("Alpha cutoff",Range(0,1))=.5
        _AlphaClip("Alpha clip",Float)=0
        _BumpMap("Normal",2D)="bump"{}
        _BumpScale("Normal strength",Float)=1
        _MetallicGlossMap("Metallic",2D)="white"{}
        _MetallicMap("Has metallic map",Float)=0
        _Metallic("Metallic",Range(0,1))=0
        _Glossiness("Smoothness",Range(0,1))=.25
        _GlossMapScale("Smoothness scale",Range(0,1))=1
        _OcclusionMap("Occlusion",2D)="white"{}
        _OcclusionStrength("Occlusion strength",Range(0,1))=1
        _EmissionColor("Emission",Color)=(0,0,0,1)
        _EmissionMap("Emission map",2D)="white"{}
        _HasEmissionMap("Has emission map",Float)=0
        _Fade("Window strength",Range(0,1))=0
    }
    SubShader
    {
        Tags{"RenderType"="TransparentCutout" "Queue"="AlphaTest"}
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows vertex:vert
        #pragma target 3.0
        sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap,_EmissionMap;
        fixed4 _Color,_EmissionColor;
        half _Glossiness,_GlossMapScale,_Metallic,_BumpScale,_OcclusionStrength,_Cutoff,_AlphaClip,_MetallicMap,_HasEmissionMap,_Fade;
        // xy: the hero's viewport position, z: window radius (viewport heights), w: the hero's eye depth.
        float4 _AstralHole;
        // xy: the reticle, z: its window radius, w: aspect.
        float4 _AstralHoleReticle;
        struct Input { float2 uv_MainTex; float4 screenPos; float eyeDepth; };
        void vert(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.eyeDepth=-UnityObjectToViewPos(v.vertex).z;
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float2 uv=IN.screenPos.xy/max(IN.screenPos.w,1e-4);
            if(_Fade>.001 && IN.eyeDepth<_AstralHole.w)
            {
                float aspect=max(_AstralHoleReticle.w,.1);
                float2 toHero=(uv-_AstralHole.xy)*float2(aspect,1);
                float2 toReticle=(uv-_AstralHoleReticle.xy)*float2(aspect,1);
                float hero=1-smoothstep(_AstralHole.z*.55,_AstralHole.z,length(toHero));
                float reticle=1-smoothstep(_AstralHoleReticle.z*.5,_AstralHoleReticle.z,length(toReticle));
                float window=max(hero,reticle)*_Fade*.9;
                float2 pixel=uv*_ScreenParams.xy;
                int2 cell=int2(fmod(floor(pixel),4));
                const float bayer[16]={0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
                clip((bayer[cell.y*4+cell.x]+.5)/16-window);
            }
            fixed4 c=tex2D(_MainTex,IN.uv_MainTex)*_Color;
            if(_AlphaClip>.5) clip(c.a-_Cutoff);
            o.Albedo=c.rgb;
            o.Normal=UnpackScaleNormal(tex2D(_BumpMap,IN.uv_MainTex),_BumpScale);
            fixed4 mg=tex2D(_MetallicGlossMap,IN.uv_MainTex);
            o.Metallic=_MetallicMap>.5 ? mg.r : _Metallic;
            o.Smoothness=_MetallicMap>.5 ? mg.a*_GlossMapScale : _Glossiness;
            o.Occlusion=lerp(1,tex2D(_OcclusionMap,IN.uv_MainTex).g,_OcclusionStrength);
            o.Emission=_EmissionColor.rgb*(_HasEmissionMap>.5 ? tex2D(_EmissionMap,IN.uv_MainTex).rgb : 1);
        }
        ENDCG
    }
    FallBack "Diffuse"
}

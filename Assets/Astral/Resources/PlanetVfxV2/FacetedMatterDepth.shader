Shader "Astral/VFX v2/Depth Faceted Matter"
{
    // Explicit linear albedo. Only the layered Mars lance uses this material;
    // translucent vapor, crystals, other planets and their blend rules are unchanged.
    Properties { _Tint("Linear mineral albedo",Vector)=(.12,.08,.1,1) _Emission("Inlay",Float)=0 _Mode("Mode",Float)=0 }
    SubShader
    {
        Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" }
        ZWrite On ZTest LEqual Cull Back Blend Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct app { float4 vertex:POSITION;float3 normal:NORMAL;float2 uv:TEXCOORD0; };
            struct vary { float4 vertex:SV_POSITION;float3 normal:TEXCOORD0;float3 world:TEXCOORD1;float2 uv:TEXCOORD2; };
            float4 _Tint;float _Emission;
            vary vert(app v) { vary o;o.vertex=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;o.normal=UnityObjectToWorldNormal(v.normal);o.uv=v.uv;return o; }
            float bayer2(float2 pixel)
            {
                float2 cell=fmod(pixel,2);
                return cell.y<1 ? (cell.x<1 ? 0 : 2) : (cell.x<1 ? 3 : 1);
            }
            fixed4 frag(vary i):SV_Target
            {
                // Stable shared coverage lets the real foreground write depth while the
                // holes write nothing. No invisible depth blocker at friendly opacity0.
                // The same screen mask on all four parts avoids cumulative transparency.
                float2 pixel=floor(i.vertex.xy);
                float threshold=(4*bayer2(pixel)+bayer2(floor(pixel*.5))+.5)/16;
                clip(saturate(_Tint.a)-threshold);
                float3 n=normalize(i.normal),v=normalize(_WorldSpaceCameraPos-i.world),l=normalize(float3(-.45,.85,-.4));
                float diffuse=saturate(dot(n,l));float rim=pow(1-saturate(dot(n,v)),3);
                float grain=frac(sin(dot(floor(i.world*110),float3(12.3,47.1,8.7)))*43758.5);
                float spec=pow(saturate(dot(n,normalize(v+l))),36)*.3;
                float3 rgb=_Tint.rgb*(.45+diffuse*.8)*(.94+grain*.06)+float3(.45,.54,.65)*spec;
                rgb+=_Tint.rgb*_Emission+rim*float3(.22,.25,.31)*.22;
                #if defined(UNITY_COLORSPACE_GAMMA)
                rgb=LinearToGammaSpace(max(rgb,0));
                #endif
                return float4(rgb,1);
            }
            ENDCG
        }
    }
    Fallback Off
}

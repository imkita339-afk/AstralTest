Shader "Astral/Menu Nebula Flow"
{
    Properties
    {
        [PerRendererData] _MainTex ("Original panel artwork", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _Clock ("Unscaled menu clock", Float) = 0
        _Motion ("Decorative flow", Float) = 1
        _StencilComp ("Stencil Comparison", Float) = 8
        _Stencil ("Stencil ID", Float) = 0
        _StencilOp ("Stencil Operation", Float) = 0
        _StencilWriteMask ("Stencil Write Mask", Float) = 255
        _StencilReadMask ("Stencil Read Mask", Float) = 255
        _ColorMask ("Color Mask", Float) = 15
        [Toggle(UNITY_UI_ALPHACLIP)] _UseUIAlphaClip ("Use Alpha Clip", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "IgnoreProjector"="True" "RenderType"="Transparent" "PreviewType"="Plane" "CanUseSpriteAtlas"="False" }
        Stencil
        {
            Ref [_Stencil]
            Comp [_StencilComp]
            Pass [_StencilOp]
            ReadMask [_StencilReadMask]
            WriteMask [_StencilWriteMask]
        }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        ColorMask [_ColorMask]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_local _ UNITY_UI_CLIP_RECT
            #pragma multi_compile_local _ UNITY_UI_ALPHACLIP
            #include "UnityCG.cginc"
            #include "UnityUI.cginc"
            struct appdata { float4 vertex:POSITION; float4 color:COLOR; float2 uv:TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 vertex:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; float4 local:TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _MainTex;
            fixed4 _Color, _TextureSampleAdd;
            float4 _ClipRect, _MainTex_TexelSize;
            float _Clock, _Motion;
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.local = v.vertex; o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv; o.color = v.color * _Color;
                return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float2 uv = i.uv;
                float t = _Clock;
                // Body and rim use exactly the same advection. The artwork supplies the
                // organic shape; neither a geometric mask nor the UI layout is animated.
                float2 current = float2(
                    sin(uv.y * 7.0 - t * .28) + .42 * sin(uv.y * 17.0 + uv.x * 4.0 + t * .19),
                    cos(uv.x * 8.0 + t * .23) + .38 * sin(uv.x * 19.0 - uv.y * 3.0 - t * .16));
                float2 eddies = float2(
                    sin(uv.y * 31.0 + uv.x * 9.0 - t * .35),
                    cos(uv.x * 29.0 - uv.y * 7.0 + t * .31));
                // End the displacement before the PNG canvas edge, so no clamp streaks
                // appear. Interior darkness and the original palette stay untouched.
                float2 margin = smoothstep(0, .045, uv) * smoothstep(0, .045, 1 - uv);
                float2 drift = (current * float2(.010, .009) + eddies * .0022) * margin.x * margin.y * _Motion;
                float2 q = clamp(uv + drift, _MainTex_TexelSize.xy * .5, 1 - _MainTex_TexelSize.xy * .5);
                fixed4 color = (tex2D(_MainTex, q) + _TextureSampleAdd) * i.color;
                #ifdef UNITY_UI_CLIP_RECT
                color.a *= UnityGet2DClipping(i.local.xy, _ClipRect);
                #endif
                #ifdef UNITY_UI_ALPHACLIP
                clip(color.a - .001);
                #endif
                return color;
            }
            ENDCG
        }
    }
    Fallback "UI/Default"
}

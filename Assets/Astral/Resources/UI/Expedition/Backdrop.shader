Shader "Astral/Expedition Painting"
{
    Properties
    {
        [PerRendererData] _MainTex ("Painting", 2D) = "white" {}
        _Clock ("Unscaled time", Float) = 0
        _Loading ("Destination view", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Cull Off Lighting Off ZWrite Off ZTest [unity_GUIZTestMode]
        Blend SrcAlpha OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Input { float4 vertex : POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            struct Varyings { float4 vertex : SV_POSITION; float2 uv : TEXCOORD0; fixed4 color : COLOR; };
            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Clock, _Loading;
            Varyings vert(Input v)
            {
                Varyings o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.color = v.color;
                return o;
            }
            fixed4 frag(Varyings i) : SV_Target
            {
                float aspect = _ScreenParams.x / _ScreenParams.y;
                float source = _MainTex_TexelSize.z / _MainTex_TexelSize.w;
                float2 cover = min(1.0, float2(aspect / source, source / aspect));
                float2 drift = float2(sin(_Clock * .105), sin(_Clock * .071)) * .006;
                float2 uv = (i.uv - .5) * cover * .978 + .5 + drift;
                fixed3 art = tex2D(_MainTex, uv).rgb * i.color.rgb;
                float left = 1 - smoothstep(.04, .66, i.uv.x);
                float bottom = 1 - smoothstep(.08, lerp(.53, .68, _Loading), i.uv.y);
                float shade = lerp(.20 * left + .15 * bottom, .68 * bottom + .07 * left, _Loading);
                #ifndef UNITY_COLORSPACE_GAMMA
                    shade = 1 - pow(1 - shade, 2.2);
                #endif
                art = lerp(art, fixed3(.006,.007,.015), shade);
                return fixed4(art, i.color.a);
            }
            ENDCG
        }
    }
}

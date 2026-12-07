Shader "Astral/Karax/Carapace"
{
    Properties
    {
        _Motion ("Moving sheen", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Offset -1,-1
            Blend SrcAlpha OneMinusSrcAlpha

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            half _Motion;
            struct Varyings
            {
                float4 position : SV_POSITION;
                float3 world : TEXCOORD0;
                half3 normal : TEXCOORD1;
            };

            Varyings vert(appdata_base input)
            {
                Varyings o;
                o.position=UnityObjectToClipPos(input.vertex);
                o.world=mul(unity_ObjectToWorld,input.vertex).xyz;
                o.normal=UnityObjectToWorldNormal(input.normal);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                half3 view=normalize(UnityWorldSpaceViewDir(i.world));
                half rim=1-saturate(dot(normalize(i.normal),view));
                rim*=rim;
                half sheen=(.5+.5*cos(i.world.y*1.45-_Time.y*.85))*_Motion;
                half3 tint=lerp(half3(.39,.48,.83),half3(.72,.88,1),rim);
                half alpha=(.08+.22*rim)*lerp(.75,1,_Motion)+.035*sheen;
                return half4(tint,alpha);
            }
            ENDCG
        }
    }
    Fallback Off
}

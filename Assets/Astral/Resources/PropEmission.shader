Shader "Astral/Environment/Prop Emission"
{
    Properties { _Shape("Emission shape",Float)=0 }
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
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct Input { float4 vertex:POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; };
            struct Vary { float4 position:SV_POSITION; fixed4 color:COLOR; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            float _Shape;
            Vary vert(Input v)
            {
                Vary o;o.position=UnityObjectToClipPos(v.vertex);o.color=v.color;o.uv=v.uv;
                UNITY_TRANSFER_FOG(o,o.position);return o;
            }
            fixed4 frag(Vary i):SV_Target
            {
                float2 p=i.uv*2-1;
                float mask;float3 color=i.color.rgb;
                if(_Shape<.5)
                {
                    float spine=abs(p.y);
                    mask=1-smoothstep(.05,1,spine);
                    color=lerp(color,float3(.93,.87,1),.62*(1-spine));
                }
                else if(_Shape<1.5)
                {
                    float r=length(p*float2(1.16,.92));
                    mask=1-smoothstep(.54,.96,r);
                    float lit=1-smoothstep(.10,.68,length(p-float2(-.16,.21)));
                    color=lerp(color*.43,lerp(color,float3(1,.90,.66),.75),lit);
                }
                else
                {
                    float drift=.10*sin(5*p.x+3*p.y)+.05*sin(12*p.y-4*p.x);
                    float r=length(p*float2(.94,1.09))+drift;
                    mask=1-smoothstep(.34,1,r);
                    color=lerp(color*.52,lerp(color,float3(.75,.83,.72),.60),saturate(.37+.54*p.y+.25*drift));
                }
                fixed4 result=fixed4(color,mask*i.color.a);
                UNITY_APPLY_FOG(i.fogCoord,result);return result;
            }
            ENDCG
        }
    }
}

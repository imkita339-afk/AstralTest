Shader "Astral/Drifting Volume Mist"
{
    Properties { _Color("Tint",Color)=(1,1,1,1) }
    SubShader
    {
        Tags {"Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            struct appdata {float4 vertex:POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;};
            struct v2f {float4 pos:SV_POSITION;float4 color:COLOR;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;float4 screen:TEXCOORD2;};
            float hash(float3 p) {p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
            float noise(float3 p)
            {
                float3 a=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(lerp(hash(a),hash(a+float3(1,0,0)),f.x),lerp(hash(a+float3(0,1,0)),hash(a+float3(1,1,0)),f.x),f.y),lerp(lerp(hash(a+float3(0,0,1)),hash(a+float3(1,0,1)),f.x),lerp(hash(a+float3(0,1,1)),hash(a+1),f.x),f.y),f.z);
            }
            v2f vert(appdata v)
            {
                v2f o;o.pos=UnityObjectToClipPos(v.vertex);o.world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.uv=v.uv;o.color=v.color;o.screen=ComputeScreenPos(o.pos);COMPUTE_EYEDEPTH(o.screen.z);return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float2 uv=i.uv*2-1;float sphere=saturate(1-dot(uv,uv));
                float3 ray=normalize(i.world-_WorldSpaceCameraPos);float density=0;
                [unroll] for(int j=0;j<6;j++)
                {
                    float3 p=i.world*.65+ray*(j-2.5)*.3;
                    density+=max(0,noise(p)+noise(p*2.1)*.35-.34)*sphere/6;
                }
                float depth=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
                float contact=saturate((depth-i.screen.z)*.8);
                float alpha=(1-exp(-density*4))*sphere*i.color.a*contact;
                return fixed4(i.color.rgb*(.8+density*.3),alpha);
            }
            ENDCG
        }
    }
}

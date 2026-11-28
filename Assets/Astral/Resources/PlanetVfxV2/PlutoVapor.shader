Shader "Astral/Planet/Pluto Vapor"
{
    Properties
    {
        _Tint("Mineral vapor",Color)=(.65,.42,.77,1)
        _Motion("Motion",Float)=1
        _Seed("Lobe",Float)=0
        _Progress("Age",Float)=0
        [HideInInspector] _Mode("Mode",Float)=0
        [HideInInspector] _Emission("Emission",Float)=0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+3" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            struct Vary { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; UNITY_FOG_COORDS(1) };
            fixed4 _Tint;
            float _Motion,_Seed,_Progress;
            Vary vert(appdata_img v)
            {
                Vary o;o.pos=UnityObjectToClipPos(v.vertex);o.uv=v.texcoord;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            float hash(float2 p)
            { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p)
            {
                float2 cell=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash(cell),hash(cell+float2(1,0)),f.x),lerp(hash(cell+float2(0,1)),hash(cell+1),f.x),f.y);
            }
            fixed4 frag(Vary i):SV_Target
            {
                float2 p=(i.uv-.5)*2;
                float clock=_Progress*_Motion;
                float2 drift=float2(_Seed+.17*clock,.12*clock-_Seed*.47);
                float grain=noise(p*3.4+drift)*.68+noise(p*8.7-drift)*.32;
                // Several overlapping eddies form a low bank with an irregular upper lip.
                float left=length((p-float2(-.38,-.08))*float2(1.86,1.65));
                float middle=length((p-float2(.01,.14))*float2(1.98,1.55));
                float right=length((p-float2(.42,-.03))*float2(1.97,1.91));
                float depth=1-min(left,min(middle,right))+(grain-.5)*.48;
                float density=smoothstep(-.10,.30,depth)*smoothstep(-.95,-.38,p.y);
                float light=saturate(.41+.47*p.y+.74*(grain-.45));
                float silver=(1-smoothstep(.05,.36,abs(depth-.17)))*smoothstep(-.03,.64,p.y);
                float3 color=lerp(float3(.105,.056,.16),_Tint.rgb,light);
                color=lerp(color,float3(.83,.71,.89),silver*.66);
                fixed4 result=fixed4(color,density*_Tint.a);
                UNITY_APPLY_FOG(i.fogCoord,result);return result;
            }
            ENDCG
        }
    }
}

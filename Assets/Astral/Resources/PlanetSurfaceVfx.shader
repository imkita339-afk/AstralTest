Shader "Astral/Planet Surface Alpha Locked"
{
    Properties { _MainTex("Planet atlas",2D)="white"{} _Clock("Clock",Float)=0 _Motion("Motion",Float)=1 _Seed("Seed",Float)=0 _Identity("Identity",Float)=0 _Tile("Atlas tile",Vector)=(0,0,1,1) }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_TexelSize,_Tile;
            float _Clock,_Motion,_Seed,_Identity;
            float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
            float noise(float2 p) { float2 a=floor(p),b=frac(p);b=b*b*(3-2*b);return lerp(lerp(hash(a),hash(a+float2(1,0)),b.x),lerp(hash(a+float2(0,1)),hash(a+1),b.x),b.y); }
            fixed4 frag(v2f_img i):SV_Target
            {
                float2 local=i.uv;
                float2 uv=_Tile.xy+local*_Tile.zw;
                fixed4 original=tex2D(_MainTex,uv);
                float2 p=(local-.5)*2;
                float r=length(p),inside=1-smoothstep(.62,.82,r),clock=_Clock*_Motion;
                float n=noise(p*5+float2(clock*.05,_Seed));
                float fine=noise(p*12+float2(_Seed,-clock*.09));
                float gas=(_Identity==1 || _Identity==6 || _Identity==8) ? 1 : .24;
                float2 tangent=float2(-p.y,p.x);
                float2 flow=tangent*(n-.5)*.018*gas+float2(sin(p.y*12+clock*.18+_Seed),cos(p.x*9-clock*.14))*.003*gas;
                float2 animated=uv+flow*_Tile.zw*_Motion*inside;
                animated=clamp(animated,_Tile.xy+_MainTex_TexelSize.xy,_Tile.xy+_Tile.zw-_MainTex_TexelSize.xy);
                fixed4 shifted=tex2D(_MainTex,animated);
                float3 rgb=lerp(original.rgb,shifted.rgb,.8*inside*_Motion);
                float z=sqrt(saturate(1-r*r/.64));float3 normal=normalize(float3(p.x/.8,p.y/.8,z));
                float light=saturate(dot(normal,normalize(float3(-.4,.35,.85))));
                rgb*=.86+.27*light;
                float limb=pow(saturate(r/.8),7)*saturate(original.a);
                float aurora=smoothstep(.48,.80,n*.65+fine*.35)*inside;
                float3 atmosphere=float3(.30,.43,.58);float haze=.025;
                if(_Identity==1) { atmosphere=float3(.94,.58,.24);haze=.055; }
                else if(_Identity==2) { atmosphere=float3(.20,.65,.82);haze=.033; }
                else if(_Identity==3) { atmosphere=float3(.62,.72,.91);haze=.014; }
                else if(_Identity==4) { atmosphere=float3(1,.30,.09);haze=.045; }
                else if(_Identity==5) { atmosphere=float3(.64,.24,.40);haze=.03; }
                else if(_Identity==6) { atmosphere=float3(.22,.55,1);haze=.075; }
                else if(_Identity==7) { atmosphere=float3(.61,.42,.75);haze=.035; }
                else if(_Identity==8) { atmosphere=float3(.20,.95,.91);haze=.06; }
                rgb+=atmosphere*(limb*.08+aurora*haze);
                // The original circular matte is never distorted, thresholded or expanded.
                return fixed4(rgb,original.a);
            }
            ENDCG
        }
    }
    Fallback Off
}

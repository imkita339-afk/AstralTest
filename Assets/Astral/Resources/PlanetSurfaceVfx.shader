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
            float fbm(float2 p)
            {
                float v=0,a=.5;
                for(int k=0;k<4;k++) { v+=a*noise(p);p=p*2.03+float2(17.1,9.3);a*=.5; }
                return v;
            }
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

                // Sphere frame: disc radius .8 in p. Texture v runs upward, so +y is the top of the item.
                float rr=saturate(r/.8),z=sqrt(saturate(1-rr*rr));
                float3 normal=normalize(float3(p/.8,max(z,.001)));
                float3 L=normalize(float3(-.58+.07*sin(clock*.07+_Seed),.50,.66));
                float ndl=dot(normal,L);
                float day=smoothstep(-.34,.46,ndl);
                // Pseudo-spherical coordinates: detail compresses toward the limb like a real globe.
                float2 sp=p/(.42+.58*z);
                float drift=clock*.022;

                float3 atmosphere=float3(.30,.43,.58);float haze=.025,rim=.35,night=.40,specular=0;
                if(_Identity==1) { atmosphere=float3(.98,.66,.30);haze=.055;rim=.85;night=.50; }
                else if(_Identity==2) { atmosphere=float3(.30,.68,1);haze=.033;rim=.95;specular=.55; }
                else if(_Identity==3) { atmosphere=float3(.62,.72,.91);haze=.014;rim=.12; }
                else if(_Identity==4) { atmosphere=float3(1,.42,.18);haze=.045;rim=.45; }
                else if(_Identity==5) { atmosphere=float3(.64,.30,.40);haze=.03;rim=.10; }
                else if(_Identity==6) { atmosphere=float3(.26,.56,1);haze=.075;rim=1.05;night=.46;specular=.32; }
                else if(_Identity==7) { atmosphere=float3(.50,.62,1);haze=.035;rim=.55; }
                else if(_Identity==8) { atmosphere=float3(.20,.95,.91);haze=.06;rim=.9;night=.55; }

                float luminance=dot(original.rgb,float3(.299,.587,.114));
                if(_Identity==2)
                {
                    // Drifting cloud wisps, plus warm city lights where land falls into night.
                    float c=fbm(sp*3.4+float2(drift*1.6,_Seed));
                    float wisps=smoothstep(.56,.80,c)*inside;
                    rgb=lerp(rgb,float3(.97,.99,1),wisps*.42);
                    float land=saturate((original.g-original.b)*5+(original.r-original.b)*2.5);
                    float2 cell=floor(sp*58);
                    float city=step(.88,hash(cell+_Seed))*land*(1-wisps);
                    rgb+=float3(1,.72,.38)*city*(1-day)*.75*inside;
                    specular*=saturate((original.b-original.g)*4+.2);
                }
                else if(_Identity==1)
                {
                    float swirl=fbm(float2(sp.x*2.2+drift*1.3,sp.y*5.5)+fbm(sp*2+drift)*1.6);
                    rgb=lerp(rgb,float3(1,.88,.6),smoothstep(.45,.8,swirl)*.22*inside);
                }
                else if(_Identity==6)
                {
                    float wave=fbm(sp*2.6+float2(drift*2.2,0))*4;
                    float bands=sin(sp.y*17+wave);
                    rgb+=float3(.35,.70,1)*smoothstep(.82,1,bands)*.16*day*inside;
                    float storm=smoothstep(.73,.86,fbm(sp*4.2+float2(drift*3,3.7)));
                    rgb=lerp(rgb,float3(.85,.95,1),storm*.28*inside);
                }
                else if(_Identity==4)
                {
                    float dust=fbm(sp*2.4+float2(drift*1.4,_Seed));
                    rgb=lerp(rgb,float3(.95,.56,.32),smoothstep(.58,.84,dust)*.18*day*inside);
                }
                else if(_Identity==7)
                {
                    // Frozen nitrogen on the bright plain glitters, each crystal at its own pace.
                    float2 cell=floor(local*96);
                    float h=hash(cell+3.1);
                    float glint=step(.975,h)*pow(saturate(.5+.5*sin(clock*2.6+h*61)),6);
                    float ice=smoothstep(.62,.80,luminance);
                    rgb+=float3(.85,.92,1)*glint*ice*day*1.3*inside;
                }
                else if(_Identity==0 || _Identity==3 || _Identity==5)
                {
                    // Airless bodies: a crisp, slightly cool terminator and sunlit crater rims.
                    rgb*=1+.10*smoothstep(.55,.85,luminance)*day;
                }

                // Day and night: the night side keeps a coloured ambient so the art stays readable.
                float3 nightTint=lerp(float3(1,1,1),atmosphere*1.4,.35);
                rgb*=lerp(night*nightTint,float3(1.10,1.08,1.04),day);
                // Fresnel atmosphere inside the disc, brightest on the lit limb.
                float fresnel=pow(1-z,2.4);
                rgb+=atmosphere*fresnel*rim*(.22+.78*saturate(ndl*.5+.62))*original.a;
                // Ocean or cloud-top glint.
                float3 H=normalize(L+float3(0,0,1));
                rgb+=float3(1,.97,.9)*pow(saturate(dot(normal,H)),56)*specular*inside;

                float limb=pow(rr,7)*saturate(original.a);
                float aurora=smoothstep(.48,.80,n*.65+fine*.35)*inside;
                rgb+=atmosphere*(limb*.08+aurora*haze);
                // The original circular matte is never distorted, thresholded or expanded.
                return fixed4(rgb,original.a);
            }
            ENDCG
        }
    }
    Fallback Off
}

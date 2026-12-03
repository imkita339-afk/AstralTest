Shader "Astral/World/BiomeLiquid"
{
    // A biome's pool liquid (SectorWorld.Liquids). How deep the liquid is at a pixel comes from the camera's depth
    // texture: the visible shore is where the carved bank breaks the surface, which no mesh UV knows. That depth
    // drives the soft edge, the foam line and the darker middle. Over it: crossing ripples with a sun glint, a
    // drifting net of light, rising bubbles and the rings the local hero leaves (_AstralLiquidProbe).
    Properties
    {
        _Color("Liquid",Color)=(.3,.5,.6,.8)
        _Glow("Glow",Color)=(.5,.8,1,1)
        _Style("Biome",Float)=0
        _Motion("Motion",Range(0,1))=1
    }
    SubShader
    {
        Tags{"Queue"="Transparent-30" "RenderType"="Transparent" "IgnoreProjector"="True"}
        Pass
        {
            Tags{"LightMode"="ForwardBase"}
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Back
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma target 3.0
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            fixed4 _Color,_Glow;float _Style,_Motion,_AstralLiquidDepth;
            float4 _AstralLiquidProbe; // xyz local hero, w seconds since they last moved in liquid
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);
            struct appdata{float4 vertex:POSITION;float2 uv:TEXCOORD0;};
            struct v2f{float4 pos:SV_POSITION;float2 uv:TEXCOORD0;float3 world:TEXCOORD1;UNITY_FOG_COORDS(2) float4 screen:TEXCOORD3;float eye:TEXCOORD4;};
            float2 hash2(float2 p){return frac(sin(float2(dot(p,float2(127.1,311.7)),dot(p,float2(269.5,183.3))))*43758.5453);}
            float noise(float2 p)
            {
                float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);
                return lerp(lerp(hash2(i).x,hash2(i+float2(1,0)).x,f.x),lerp(hash2(i+float2(0,1)).x,hash2(i+float2(1,1)).x,f.x),f.y);
            }
            // Slope of four crossing ripple trains, bent by noise so no pattern repeats.
            float2 slope(float2 p,float t)
            {
                p+=(float2(noise(p*.7+t*.05),noise(p*.7+7.3-t*.04))-.5)*1.6;
                float2 s=0,d;
                d=float2(.92,.39);s+=d*cos(dot(p,d)*3.1+t*1.5)*.5;
                d=float2(-.35,.94);s+=d*cos(dot(p,d)*4.6+t*1.9)*.42;
                d=float2(.58,-.81);s+=d*cos(dot(p,d)*7.9+t*2.7)*.3;
                d=float2(-.9,-.43);s+=d*cos(dot(p,d)*12.7+t*3.6)*.2;
                return s;
            }
            // Light gathered into a moving net: the borders between drifting cells.
            float net(float2 p,float t)
            {
                float2 c=floor(p),f=frac(p);float a=8,b=8;
                for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++)
                {
                    float2 g=float2(x,y),h=hash2(c+g);
                    float d=length(g+.5+.42*sin(t+h*6.283)-f);
                    if(d<a) { b=a;a=d; } else if(d<b) b=d;
                }
                return 1-smoothstep(0,.16,b-a);
            }
            v2f vert(appdata v)
            {
                v2f o;float3 world=mul(unity_ObjectToWorld,v.vertex).xyz;
                o.pos=UnityWorldToClipPos(world);o.uv=v.uv;o.world=world;
                o.screen=ComputeScreenPos(o.pos);o.eye=-UnityWorldToViewPos(world).z;
                UNITY_TRANSFER_FOG(o,o.pos);return o;
            }
            fixed4 frag(v2f i):SV_Target
            {
                float t=_Time.y*_Motion*(_Style==1 ? .7 : 1);
                float3 view=normalize(_WorldSpaceCameraPos-i.world);
                // Vertical depth of liquid under this pixel.
                float depth=(1-i.uv.x)*.5;
                if(_AstralLiquidDepth>.5)
                {
                    float scene=LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture,UNITY_PROJ_COORD(i.screen)));
                    depth=max(0,scene-i.eye)*(length(_WorldSpaceCameraPos-i.world)/max(i.eye,.01))*abs(view.y);
                }
                float2 p=i.world.xz;
                float2 s=slope(p*1.25,t)*.15;
                float2 away=p-_AstralLiquidProbe.xz;float r=length(away);
                float ring=cos(r*9-_Time.y*7)*exp(-r*.9)*saturate(1-_AstralLiquidProbe.w/2.5);
                s+=away/max(r,.05)*ring*.55;
                float3 n=normalize(float3(-s.x,1,-s.y));

                float deep=saturate(depth/.42);
                float3 color=lerp(_Color.rgb*1.5+_Glow.rgb*.12,_Color.rgb*.5,deep);
                // The net lies on the bed: ripples bend it, the deep middle swallows it.
                color+=_Glow.rgb*net(p*1.15+s*1.6,t*.9)*lerp(.34,.1,deep);
                color*=.82+.5*saturate(dot(n,normalize(_WorldSpaceLightPos0.xyz)))-.25*saturate(s.x+s.y);
                float fresnel=.03+.97*pow(1-saturate(dot(n,view)),4);
                float3 sky=unity_FogColor.rgb*1.4+_Glow.rgb*.1;
                color=lerp(color,sky,saturate(fresnel)*.6);
                float spec=pow(saturate(dot(n,normalize(normalize(_WorldSpaceLightPos0.xyz)+view))),160);
                color+=_LightColor0.rgb*spec*1.1;

                // Bubbles swell, catch light on their rim and pop.
                float2 cell=floor(p*1.7),h=hash2(cell);
                float life=frac(t*(.16+.14*h.x)+h.y*7);
                float2 c=(cell+.25+.5*hash2(cell+floor(t*(.16+.14*h.x)+h.y*7)))/1.7;
                float size=.11*smoothstep(0,.75,life)*step(.45,h.x),d=length(p-c);
                float bubble=size>.01 && life<.96 ? smoothstep(size,size*.82,d)*(.25+.75*smoothstep(size*.45,size*.95,d)) : 0;
                color+=_Glow.rgb*bubble*.45;

                // Foam follows the real shoreline and breathes with the swell.
                float reach=.10+.035*sin(t*1.1+noise(p*.8)*6.3);
                float foam=(1-smoothstep(reach*.35,reach,depth))*smoothstep(.32,.62,noise(p*5+t*.25)+.18);
                color=lerp(color,lerp(_Glow.rgb,1,.35),foam*.6);
                float alpha=saturate(_Color.a*(.72+.28*deep)+fresnel*.2+foam*.2+spec)*smoothstep(0,.09,depth);
                fixed4 result=fixed4(color,alpha);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}

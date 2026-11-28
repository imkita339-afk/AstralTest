#ifndef ASTRAL_WASTE_TANK_OPTICS
#define ASTRAL_WASTE_TANK_OPTICS
#include "UnityCG.cginc"
#include "Lighting.cginc"

sampler2D _MainTex, _BumpMap;

float TankTime()
{
    return _Time.y + dot(unity_ObjectToWorld._m03_m23, float2(.47,.31));
}

float2 TankWavePhase(float2 p, float t)
{
    return float2(dot(p,float2(4.2,2.1)) + t*1.65, dot(p,float2(-2,5.7)) - t*1.14);
}

float TankSurfaceHeight(float2 p, float t)
{
    float radius = length(p);
    float angle = atan2(-p.y,p.x + .000001);
    float crest = (.023*sin(3*angle+.31) + .013*cos(2*angle-.74)) * dot(p,p)/(.6805*.6805);
    return 1.463 + crest + .034*smoothstep(.645,.6805,radius)
                 + dot(sin(TankWavePhase(p,t)),float2(.034,.019));
}

float TankCurrentAngle(float height, float t)
{
    return .31*sin(t*.61+height*3.2) + .24*sin(t*.38-height*4);
}

float2 TankRotate(float2 p, float angle)
{
    float s,c; sincos(angle,s,c);
    return float2(c*p.x-s*p.y,s*p.x+c*p.y);
}

struct TankVertex
{
    float4 pos : SV_POSITION;
    float3 vessel : TEXCOORD0;
    float3 world : TEXCOORD1;
    half3 normal : TEXCOORD2;
    float2 uv : TEXCOORD3;
    UNITY_FOG_COORDS(4)
    #ifdef TANK_REFRACTION
    float4 screen : TEXCOORD5;
    #endif
};

TankVertex TankVert(appdata_base v)
{
    TankVertex o;
    o.pos = UnityObjectToClipPos(v.vertex);
    o.vessel = v.vertex.xyz;
    o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
    o.normal = UnityObjectToWorldNormal(v.normal);
    o.uv = v.texcoord.xy;
    #ifdef TANK_REFRACTION
    o.screen = ComputeGrabScreenPos(o.pos);
    #endif
    UNITY_TRANSFER_FOG(o,o.pos);
    return o;
}

half3 TankEnvironment(half3 reflection)
{
    half4 encoded = UNITY_SAMPLE_TEXCUBE_LOD(unity_SpecCube0, reflection, 1);
    return DecodeHDR(encoded, unity_SpecCube0_HDR);
}
#endif

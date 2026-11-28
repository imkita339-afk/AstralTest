#ifndef ASTRAL_STELLAR_MATTER_NOISE
#define ASTRAL_STELLAR_MATTER_NOISE
float matterHash(float3 p)
{
    p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);
}
float matterNoise(float3 p)
{
    float3 cell=floor(p),f=frac(p);f=f*f*(3-2*f);
    return lerp(lerp(lerp(matterHash(cell),matterHash(cell+float3(1,0,0)),f.x),
                     lerp(matterHash(cell+float3(0,1,0)),matterHash(cell+float3(1,1,0)),f.x),f.y),
                lerp(lerp(matterHash(cell+float3(0,0,1)),matterHash(cell+float3(1,0,1)),f.x),
                     lerp(matterHash(cell+float3(0,1,1)),matterHash(cell+1),f.x),f.y),f.z);
}
float matterCloud(float3 p)
{
    return .65*matterNoise(p)+.35*matterNoise(p.yzx*2.13+8.7);
}
#endif
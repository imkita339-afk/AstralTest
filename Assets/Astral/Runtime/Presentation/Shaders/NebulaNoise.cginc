float nebulaHash(float3 p)
{
    p=frac(p*.3183099+float3(.17,.31,.53)); p*=17;
    return frac(p.x*p.y*p.z*(p.x+p.y+p.z));
}
float nebulaNoise(float3 p)
{
    float3 i=floor(p),f=frac(p); f=f*f*(3-2*f);
    return lerp(lerp(lerp(nebulaHash(i),nebulaHash(i+float3(1,0,0)),f.x),
                     lerp(nebulaHash(i+float3(0,1,0)),nebulaHash(i+float3(1,1,0)),f.x),f.y),
                lerp(lerp(nebulaHash(i+float3(0,0,1)),nebulaHash(i+float3(1,0,1)),f.x),
                     lerp(nebulaHash(i+float3(0,1,1)),nebulaHash(i+1),f.x),f.y),f.z);
}
float nebulaFbm(float3 p)
{
    float n=nebulaNoise(p)*.52;
    n+=nebulaNoise(p*2.07+3.1)*.26;
    n+=nebulaNoise(p*4.13+7.4)*.13;
    n+=nebulaNoise(p*8.21+11.7)*.065;
    return n;
}

// Coordinates across the camera-facing surface, in core radii. The same seam
// runs through the two mist layers and the denser gas beneath them.
float2 nebulaShellPlane(float3 local)
{
    float radius=.5*length(mul((float3x3)unity_ObjectToWorld,float3(1,0,0)));
    return mul((float3x3)UNITY_MATRIX_MV,local).xy/max(.001,radius);
}
float nebulaSeam(float2 plane,float opening,float gas)
{
    float2 axis=float2(.92,.392);
    float along=dot(plane,axis);
    float across=dot(plane,float2(-axis.y,axis.x))-.11*sin(along*3.6);
    float halfWidth=.025+opening*opening*.99;
    float2 q=float2(along/(.14+opening*1.23),across/halfWidth);
    return (length(q)-1)*halfWidth+(gas-.5)*.15;
}

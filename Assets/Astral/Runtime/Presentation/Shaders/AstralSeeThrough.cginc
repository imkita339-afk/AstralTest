#ifndef ASTRAL_SEE_THROUGH_INCLUDED
#define ASTRAL_SEE_THROUGH_INCLUDED
// The see-through window that CameraOcclusion opens around the hero and the reticle
// (globals set every frame). Props use it through Astral/World/OcclusionDither; custom
// world surfaces (veil walls, combat seals) include this file directly. Only fragments
// closer to the camera than the hero are affected, so a wall behind the hero stays whole.
float4 _AstralHole;          // xy hero viewport, z radius, w hero eye depth
float4 _AstralHoleReticle;   // xy reticle viewport, z radius, w aspect

float AstralSeeThroughWindow(float4 screen,float eyeDepth)
{
    if(_AstralHole.w<=0 || eyeDepth>=_AstralHole.w) return 0;
    float2 uv=screen.xy/max(screen.w,1e-4);
    float aspect=max(_AstralHoleReticle.w,.1);
    float2 toHero=(uv-_AstralHole.xy)*float2(aspect,1);
    float2 toReticle=(uv-_AstralHoleReticle.xy)*float2(aspect,1);
    float hero=1-smoothstep(_AstralHole.z*.55,_AstralHole.z,length(toHero));
    float reticle=1-smoothstep(_AstralHoleReticle.z*.5,_AstralHoleReticle.z,length(toReticle));
    // Fade the window in over the first metre in front of the hero, so a wall the hero
    // is touching does not flicker between whole and cut.
    float nearHero=saturate((_AstralHole.w-eyeDepth)/1.0);
    return max(hero,reticle)*nearHero;
}

// Opaque surfaces: the same 4x4 screen-door dither as the props.
void AstralSeeThroughClip(float4 screen,float eyeDepth,float strength)
{
    float window=AstralSeeThroughWindow(screen,eyeDepth)*strength;
    if(window<=0) return;
    float2 pixel=screen.xy/max(screen.w,1e-4)*_ScreenParams.xy;
    int2 cell=int2(fmod(floor(pixel),4));
    const float bayer[16]={0,8,2,10,12,4,14,6,3,11,1,9,15,7,13,5};
    clip((bayer[cell.y*4+cell.x]+.5)/16-window);
}
#endif

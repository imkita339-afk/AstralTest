#ifndef ASTRAL_COSMOS_INCLUDED
#define ASTRAL_COSMOS_INCLUDED
// The living space behind the edge of a floor: a deep nebula, aurora curtains, stars and rare comets.
// Shared by the walls, the combat seals and the surf that rolls from the walls onto the ground, so all
// three are one substance. Everything is a function of world position and view ray: no seams between strips.

float cosmosHash(float3 p)
{p=frac(p*.1031);p+=dot(p,p.yzx+33.33);return frac((p.x+p.y)*p.z);}
float cosmosNoise(float3 p)
{
    float3 a=floor(p),f=frac(p);f=f*f*(3-2*f);
    return lerp(lerp(lerp(cosmosHash(a),cosmosHash(a+float3(1,0,0)),f.x),lerp(cosmosHash(a+float3(0,1,0)),cosmosHash(a+float3(1,1,0)),f.x),f.y),
                lerp(lerp(cosmosHash(a+float3(0,0,1)),cosmosHash(a+float3(1,0,1)),f.x),lerp(cosmosHash(a+float3(0,1,1)),cosmosHash(a+1),f.x),f.y),f.z);
}

// Two lights out of one biome colour: the colour itself, richer, and a cool companion from deep space.
void CosmosPalette(float3 rim,out float3 light,out float3 companion)
{
    float mean=dot(rim,float3(.333,.333,.333));
    light=max(.02,mean*.9+(rim-mean)*2.2);
    companion=max(.02,lerp(light,float3(.2,.4,.86)*mean*2,.6));
}

// Stars at infinity: a cube-face grid over the view ray.
float CosmosStars(float3 ray,float grid,float rarity,float size,float time)
{
    float3 a=abs(ray);float2 uv;float face;
    if(a.x>=a.y && a.x>=a.z) { uv=ray.yz/a.x;face=ray.x>0 ? 1 : 2; }
    else if(a.y>=a.z) { uv=ray.xz/a.y;face=ray.y>0 ? 3 : 4; }
    else { uv=ray.xy/a.z;face=ray.z>0 ? 5 : 6; }
    uv*=grid;float2 cell=floor(uv),f=frac(uv)-.5;
    float3 id=float3(cell,face*17+grid);
    float pick=cosmosHash(id+3.7);
    float2 offset=float2(cosmosHash(id+11.1),cosmosHash(id+23.9))*.6-.3;
    float d=length(f-offset),bright=frac(pick*91.7);
    float star=smoothstep(size*(.55+bright),0,d)+smoothstep(size*4.5,0,d)*.12*bright;
    return star*step(rarity,pick)*(.35+bright)*(.72+.28*sin(time*(1.2+bright*3)+pick*97));
}

// A shooting star crosses the far sky now and then.
float3 CosmosComets(float3 ray,float3 tint,float time)
{
    float azimuth=atan2(ray.x,ray.z),elevation=ray.y;float3 light=0;
    [unroll] for(int k=0;k<3;k++)
    {
        float clock=time*.085+k*.37,turn=floor(clock),t=frac(clock)*4.6;
        if(t>1.25) continue;
        float3 id=float3(turn,k*5+1,7);
        float from=cosmosHash(id)*6.28318-3.14159,height=.12+cosmosHash(id+4.1)*.34,way=cosmosHash(id+9.3)>.5 ? 1 : -1;
        float2 head=float2(from+way*t*.62,height-t*.13),p=float2(azimuth,elevation)-head;
        p.x-=6.28318*round(p.x/6.28318);
        float2 back=normalize(float2(-way*.62,.13));
        float along=dot(p,back),across=abs(p.x*back.y-p.y*back.x);
        float shown=saturate(t*6)*saturate((1.2-t)*3);
        float tail=step(0,along)*exp(-along*9)*exp(-across*lerp(900,260,saturate(along*4)));
        float core=exp(-dot(p,p)*26000);
        light+=shown*(tail*lerp(tint,1,.45)*1.1+core*2);
    }
    return light;
}

// height: metres above the foot of the wall. Returns the light of everything behind the surface.
float3 CosmosDepths(float3 world,float3 ray,float3 rim,float height,float density,float time,float2 pixel,float seal)
{
    float3 light,companion;CosmosPalette(rim,light,companion);
    float dither=frac(52.9829*frac(dot(pixel,float2(.06711056,.00583715))));
    float3 sum=0;float clear=1;
    const int STEPS=12;
    [loop] for(int k=0;k<STEPS;k++)
    {
        // Near layers are thin and drift fast, far ones are broad: the view moves through real depth.
        float s=(k+.2+dither*.6)/STEPS,d=.35+s*s*17+s*3,stride=(.25+2.83*s)+.29;
        float3 q=world+ray*d,p=q*.17;
        float3 flow=float3(sin(p.z*.8+time*.11),sin(p.x*.7-time*.09),cos(p.y*.7+time*.08));
        p+=flow*.34+float3(time*.018,-time*.026,time*.012);
        float broad=cosmosNoise(p),fine=cosmosNoise(p*2.7+flow.zxy*.6+5.3);
        float cloud=saturate((broad*.7+fine*.36-.44)*2.6)*density;
        float absorb=1-exp(-cloud*stride*.42);
        float vein=pow(saturate(1-abs(fine-.54)*5.5),4);
        float3 hue=lerp(light,companion,saturate(broad*2.4-.75+sin(q.x*.07+q.z*.09)*.35));
        sum+=clear*absorb*hue*(.05+broad*broad*.5+vein*.75*cloud);
        // Aurora: vertical sheets that fold with the volume.
        float fold=sin(q.x*.21+sin(q.z*.16+time*.13)*1.5+time*.07)+sin(q.z*.19-sin(q.x*.13-time*.1)*1.4);
        float h=height+ray.y*d,sheet=exp(-fold*fold*13)*smoothstep(1.2,4.5,h)*exp(-max(0,h-5)*.085);
        [branch] if(sheet>.03)
        {
            float rays=cosmosNoise(float3(q.x*1.5,q.y*.07-time*.12,q.z*1.5));
            sum+=clear*sheet*stride*lerp(companion*1.25,light,saturate((h-4)*.07))*(.015+rays*rays*rays*.4);
        }
        clear*=1-absorb;
    }
    float3 sky=float3(.006,.006,.02)+rim*.022;
    float stars=CosmosStars(ray,34,.8,.085,time)+CosmosStars(ray,15,.86,.06,time*.7)*1.6;
    sum+=clear*(sky+stars*lerp(float3(.85,.88,1),light+.5,.25)*(1-seal*.5));
    if(seal<.5) sum+=clear*CosmosComets(ray,light,time);
    // A soft shoulder: bright curtains keep their colour instead of burning out.
    return 1-exp(-sum*1.15);
}

// How far the nebula has rolled out of the wall here and now, in metres, and the phase of its wave (0..1).
float CosmosSurf(float2 xz,float time,out float wave)
{
    float coast=sin(xz.x*.11+sin(xz.y*.07)*1.7)+sin(xz.y*.13-sin(xz.x*.05)*1.9);
    float p=frac(time*.115+coast*.17);
    // It rushes in and slides back slowly.
    wave=p<.28 ? smoothstep(0,.28,p) : 1-smoothstep(.28,1,p);
    return .75+2.35*wave;
}
#endif

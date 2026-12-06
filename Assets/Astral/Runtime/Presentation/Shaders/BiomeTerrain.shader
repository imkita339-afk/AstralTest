Shader "Astral/Layered Biome Terrain"
{
    Properties
    {
        _BaseTex("Base surface",2D)="white"{}
        _RockTex("Rock and slopes",2D)="white"{}
        _PatchTex("Secondary surface",2D)="white"{}
        _GrassTex("Grass cover",2D)="gray"{}
        _ShrubTex("Shrub litter",2D)="gray"{}
        _BaseNormal("Base normal",2D)="bump"{}
        _RockNormal("Rock normal",2D)="bump"{}
        _PatchNormal("Secondary normal",2D)="bump"{}
        _GrassNormal("Grass normal",2D)="bump"{}
        _ShrubNormal("Shrub litter normal",2D)="bump"{}
        _GroundCover("Ground cover strength",Range(0,1))=0
        _Scale("World texture scale",Float)=.22
        _BumpStrength("Surface relief",Range(0,1))=.45
        _Metallic("Metal content",Range(0,1))=0
        _SurfaceTint("Surface exposure and tint",Color)=(1,1,1,1)
        _PathTint("Worn path tint",Color)=(.5,.4,.3,1)
        _PathGlow("Stardust path light",Range(0,.5))=0
        _GlintStrength("Sparse mineral glints",Range(0,.5))=0
        _GlintColor("Mineral reflection tint",Color)=(.92,.84,.73,1)
        _GlintDensity("Reflective grain fraction",Range(0,.1))=.025
        _ReducedEffects("Reduced effects",Range(0,1))=0
        _BiomeStyle("Biome micro surface (0 sand, 1 mycelium, 2 grit)",Float)=0
        _ZoneBlend("Mixed-floor zone dither (vertex B share, A side)",Range(0,1))=0
        _ZoneSeam("Zone border contact light",Color)=(.8,.7,1,1)
    }
    SubShader
    {
        Tags {"RenderType"="Opaque"}
        LOD 250
        CGPROGRAM
        // Keep ForwardAdd: Moon's real ForcePixel Spot Light illuminates the
        // actual terrain through Unity attenuation/cookie, without a fake ring.
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        sampler2D _BaseTex,_RockTex,_PatchTex,_BaseNormal,_RockNormal,_PatchNormal;
        // Share samplers within each pair; Unity's lighting and meta passes can strip normals independently.
        UNITY_DECLARE_TEX2D(_GrassTex);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_ShrubTex);
        UNITY_DECLARE_TEX2D(_GrassNormal);
        UNITY_DECLARE_TEX2D_NOSAMPLER(_ShrubNormal);
        float _GroundCover;
        float _Scale,_BumpStrength,_Metallic,_PathGlow,_BiomeStyle,_ZoneBlend;float4 _ZoneSeam;
        float _GlintStrength,_GlintDensity,_ReducedEffects;float4 _PathTint,_GlintColor,_SurfaceTint;
        struct Input {float3 worldPos;float3 worldNormal;float4 color:COLOR;INTERNAL_DATA};
        float hash(float2 p) {return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
        float noise(float2 p)
        {
            float2 a=floor(p),f=frac(p);f=f*f*(3-2*f);
            return lerp(lerp(hash(a),hash(a+float2(1,0)),f.x),lerp(hash(a+float2(0,1)),hash(a+1),f.x),f.y);
        }
        fixed4 tri(sampler2D tex,float3 p,float3 weights)
        {return tex2D(tex,p.zy)*weights.x+tex2D(tex,p.xz)*weights.y+tex2D(tex,p.xy)*weights.z;}
        float MineralGlints(float3 position,float3 normal)
        {
            // Fixed mineral grains, never time noise: turning the camera reveals a few soft reflections.
            float2 grain=position.xz*18;
            float2 cell=floor(grain),local=frac(grain)-.5;
            float chance=hash(cell+41.7);
            float selected=step(1-_GlintDensity,chance);
            float footprint=max(length(ddx(grain)),length(ddy(grain)));
            float distanceFade=1-smoothstep(.6,1.7,footprint);
            // Individual crystal faces span grazing angles as well as the terrain normal.
            float3 facet=normalize(normal+float3(hash(cell+3.1)-.5,0,hash(cell+9.7)-.5)*3);
            float3 view=normalize(_WorldSpaceCameraPos-position);
            float3 light=normalize(_WorldSpaceLightPos0.xyz-position*_WorldSpaceLightPos0.w);
            float3 halfDirection=normalize(view+light);
            float alignment=saturate(dot(facet,halfDirection));
            float reflection=pow(alignment,80+chance*80);
            float spot=exp(-dot(local,local)*20);
            return selected*spot*reflection*distanceFade*saturate(normal.y)*_GlintStrength*(1-_ReducedEffects);
        }
        float StoneJoint(float2 uv)
        {
            // Two nearest stone centres define an irregular, recessed joint network.
            float2 tile=floor(uv), local=frac(uv);
            float first=8, second=8;
            [unroll] for (int y=-1; y<=1; y++)
            [unroll] for (int x=-1; x<=1; x++)
            {
                float2 cell=float2(x,y);
                float2 delta=cell+.2+.6*float2(hash(tile+cell),hash(tile+cell+8.3))-local;
                float dist=dot(delta,delta);
                second=min(second,max(first,dist));
                first=min(first,dist);
            }
            return 1-smoothstep(.015,.055+fwidth(second),second-first);
        }
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            // Mixed endless floors: two zone meshes overlap across the passage band. Each keeps
            // the complementary half of one shared world noise, so the ground interleaves in
            // organic drifts instead of a straight seam, and never double-draws a pixel.
            float zoneEdge=1;
            if (_ZoneBlend > .5)
            {
                float2 zxz=IN.worldPos.xz;
                float drift=noise(zxz*.21)*.6+noise(zxz*.67+7.3)*.28+noise(zxz*2.1+3.1)*.12-.5;
                drift*=IN.color.a>.5 ? 1 : -1;
                float keep=IN.color.b+drift*.86-.5;
                clip(keep);
                zoneEdge=smoothstep(0,.05,keep)+step(.999,IN.color.b);
            }
            float3 n=normalize(WorldNormalVector(IN,float3(0,0,1)));
            float3 w=pow(abs(n),4);w/=max(.001,w.x+w.y+w.z);
            float3 p=IN.worldPos*_Scale;
            float macro=noise(IN.worldPos.xz*.085)+.35*noise(IN.worldPos.xz*.21);
            float rock=smoothstep(.1,.42,1-abs(n.y));
            float patch=smoothstep(.58,.96,macro)*(.45+.4*IN.color.r)*(1-rock);
            fixed4 a=tri(_BaseTex,p,w),b=tri(_RockTex,p,w),c=tri(_PatchTex,p*.8,w);
            fixed4 surface=lerp(lerp(a,c,patch),b,rock);
            float variation=.88+.2*noise(IN.worldPos.xz*.018);
            float fine=noise(IN.worldPos.xz*1.45),grain=noise(IN.worldPos.xz*6.2);
            float fungus=1-step(.5,abs(_BiomeStyle-1)),waste=step(1.5,_BiomeStyle);
            float track=smoothstep(.07,.92,IN.color.g+(fine-.5)*.17+(macro-.65)*.19);
            float3 ground=surface.rgb*variation*_SurfaceTint.rgb;
            float luma=dot(ground,float3(.28,.52,.20));
            float3 worn=_PathTint.rgb;
            if (_BiomeStyle < .5)
            {
                float2 xz=IN.worldPos.xz;
                float ripple=sin(dot(xz,float2(5.1,2.25))+.95*sin(xz.y*.53)+2.8*noise(xz*.19));
                float lee=saturate(.48+n.x*1.6+n.z*.8);
                ground=lerp(float3(.29,.245,.43),float3(.63,.53,.72),saturate(luma*.70+lee*.52));
                float fineSand=dot(tex2D(_BaseTex,p.xz*2.15).rgb,float3(.28,.52,.20));
                ground*=.62+.44*luma+.38*fineSand;
                ground=lerp(ground,b.rgb*_SurfaceTint.rgb*.82,rock);
                float2 grains=float2(dot(xz,float2(.89,.45)),dot(xz,float2(-.45,.89)))*21;
                float2 cell=floor(grains);
                float2 speck=frac(grains)-.23-.54*float2(hash(cell+7.5),hash(cell-9.2));
                float glimmer=step(.94,hash(cell+17))*exp(-24*dot(speck,speck))*(1-smoothstep(.3,1,length(fwidth(grains))));
                ground*=.97+.048*ripple+.09*(fine-.5);
                ground+=float3(.23,.19,.25)*glimmer*(1-rock);
                worn*=.68+.16*lee+.24*fineSand;
                ground=lerp(ground,worn,track*.60);
            }
            else if (fungus > .5)
            {
                // Moss gives way to exposed warm stone and reclaims the edges of the trail.
                float moss=smoothstep(.28,.78,macro-.55*track+.12*(fine-.5));
                ground=lerp(ground*.72+float3(.045,.057,.012),ground*float3(.91,1.04,.82),moss);
                float2 stones=IN.worldPos.xz*float2(.90,1.36)+.22*noise(IN.worldPos.xz*.73);
                float joint=StoneJoint(stones);
                float mineral=dot(b.rgb,float3(.28,.52,.20));
                worn*=.49+.51*mineral+.17*fine;
                worn=lerp(worn,ground*.64,joint*(.51+.24*moss));
                ground=lerp(ground,worn,track*(.89-.22*moss));
            }
            else
            {
                float2 xz=IN.worldPos.xz;
                float2 units=float2(dot(xz,float2(.943,.333))/3.3,dot(xz,float2(-.333,.943))/4.7);
                units.x+=.5*fmod(abs(floor(units.y)),2);
                float2 edges=.5-abs(frac(units)-.5);
                float seam=min(edges.x*3.3,edges.y*4.7);
                float joint=1-smoothstep(.008,.025+fwidth(seam),seam);
                float wear=noise(xz*.85);
                float abrasion=dot(b.rgb,float3(.28,.52,.20));
                float3 plate=worn*(.54+.38*abrasion+.19*luma+.15*hash(floor(units))+.16*(wear-.5));
                plate=lerp(plate,c.rgb*.82,smoothstep(.50,.84,macro)*.29);
                plate*=1-.36*joint;
                float paint=(1-smoothstep(.012,.034,abs(edges.x-.063)))*step(.73,hash(floor(units)+6.3));
                plate=lerp(plate,float3(.58,.39,.16),paint*smoothstep(.39,.63,wear)*.65);
                ground=lerp(ground*.81,plate,track*.91);
            }
            float3 bump=lerp(UnpackNormal(tex2D(_BaseNormal,p.xz)),UnpackNormal(tex2D(_PatchNormal,p.xz*.8)),patch);
            bump=lerp(bump,UnpackNormal(tex2D(_RockNormal,p.xz)),rock);
            float cover=0;
            if (_GroundCover > 0)
            {
                float clusters=lerp(noise(IN.worldPos.xz*.18+float2(13.7,21.8)),IN.color.r,.55)+(fine-.5)*.12;
                cover=_GroundCover*smoothstep(.40,.59,clusters)*smoothstep(.85,.96,n.y)*(1-smoothstep(.12,.72,track));
                // Vertex red also guides the distribution of upright shrubs in WorldVegetationPatch.
                float shrubs=smoothstep(.43,.64,IN.color.r+(fine-.5)*.12);
                float2 grassUV=p.xz*1.85, shrubUV=p.xz*1.52+float2(.37,.63);
                float3 grass=UNITY_SAMPLE_TEX2D(_GrassTex,grassUV).rgb;
                float3 litter=UNITY_SAMPLE_TEX2D_SAMPLER(_ShrubTex,_GrassTex,shrubUV).rgb;
                ground=lerp(ground,lerp(grass,litter,shrubs)*variation*_SurfaceTint.rgb,cover);
                float3 grassBump=UnpackNormal(UNITY_SAMPLE_TEX2D(_GrassNormal,grassUV));
                float3 litterBump=UnpackNormal(UNITY_SAMPLE_TEX2D_SAMPLER(_ShrubNormal,_GrassNormal,shrubUV));
                bump=lerp(bump,lerp(grassBump,litterBump,shrubs),cover);
            }
            float seam=1-saturate(zoneEdge);
            o.Albedo=ground*(1+(grain-.5)*.036)*(1-.28*seam);
            o.Emission=_PathTint.rgb*track*_PathGlow
                +_GlintColor.rgb*MineralGlints(IN.worldPos,n)*(1-rock)*(1-patch*.65)*(1-cover)
                +_ZoneSeam.rgb*seam*.07*(1-_ReducedEffects*.5);
            o.Normal=normalize(lerp(float3(0,0,1),bump,_BumpStrength*(1-rock*.8)*(1-track*.55)));
            // Generated albedos are opaque; their alpha must not turn dust into polished plastic.
            o.Smoothness=lerp(lerp(.1,.2,rock)+_Metallic*.12+fungus*patch*.035,.12,cover);
            o.Metallic=_Metallic*(.25+.75*patch)*(1-cover);o.Occlusion=.95;
        }
        ENDCG
    }
    Fallback "Diffuse"
}

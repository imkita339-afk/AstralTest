using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // The Shadow of the III katana: smoke where it rises, a dark rift along its blink, a cold
    // wake behind it and a flash where it dissolves. Presentation of the replicated echoes only.
    public sealed partial class NebulaHeroVisual
    {
        static readonly Color ShadowSmoke=new Color(.32f,.15f,.58f), ShadowEdge=new Color(.86f,.62f,1f);
        readonly Dictionary<int,ShadowFx> shadowFx=new Dictionary<int,ShadowFx>();
        readonly List<int> staleShadowFx=new List<int>();

        sealed class ShadowFx
        {
            public bool Risen,Cut,Faded;
            public float NextWisp;
            public double Seen;
        }

        void PresentShadowEcho(SwordStroke echo,float phase,Vector3 chest,double now,bool reduced,float visibility)
        {
            if(!shadowFx.TryGetValue(echo.Sequence,out var fx))
            {
                if(shadowFx.Count>16) PruneShadowFx(now);
                shadowFx[echo.Sequence]=fx=new ShadowFx();
            }
            fx.Seen=now;
            Color smoke=ShadowSmoke,edge=ShadowEdge;
            smoke.a=visibility;edge.a=visibility;
            if(!fx.Risen)
            {
                // The Shadow rises out of the ground where the hero stood.
                fx.Risen=true;
                CosmicVisuals.Burst(echo.Origin+Vector3.up*.7f,smoke,1.2f);
                AttackImpactVfx.Shock(echo.Origin+Vector3.up*.05f,1.15f,smoke);
            }
            if(echo.Blink && !fx.Cut && phase>=SwordMotion.BlinkPhase)
            {
                fx.Cut=true;
                if(echo.StopAt>.05f) WeaponSwingVfx.Blink(echo.Origin,echo.BlinkDestination,SwordMotion.BlinkCutRadius,smoke,edge,visibility*.85f);
                CosmicVisuals.Burst(echo.BlinkDestination+Vector3.up*.8f,edge,1);
            }
            if(!reduced && phase<.88f && Time.time>=fx.NextWisp)
            {
                fx.NextWisp=Time.time+.055f;
                CosmicVisuals.Burst(chest+Random.insideUnitSphere*.28f,smoke,.3f);
            }
            if(!fx.Faded && phase>=.86f)
            {
                fx.Faded=true;
                CosmicVisuals.Burst(chest,edge,.75f);
            }
        }

        void PruneShadowFx(double now)
        {
            staleShadowFx.Clear();
            foreach(var pair in shadowFx) if(now-pair.Value.Seen>3) staleShadowFx.Add(pair.Key);
            foreach(int key in staleShadowFx) shadowFx.Remove(key);
            if(shadowFx.Count>16) shadowFx.Clear();
        }
    }
}

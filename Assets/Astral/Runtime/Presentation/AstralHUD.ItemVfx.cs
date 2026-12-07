using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Inventory light: halos, diffraction spikes, energy along links, activation waves and the
    // opening bloom. Everything is circular and additive around the item; the item art itself
    // is never scaled, squashed or tinted out of its round silhouette. Reduced effects keeps
    // only static halos. Alphas stay low so the field, dashed radii and links remain readable.
    public sealed partial class AstralHUD
    {
        float bloomAt=-10;
        bool bloomArmed;
        float storageLandingAt=-10;
        Color storageLandingTint=Color.white;
        readonly Dictionary<int,(float seen,float arrived)> storageSeen=new Dictionary<int,(float,float)>();
        const float BloomDuration=1.15f;

        static float Hash01(int value)
        {
            float h=Mathf.Sin(value*12.9898f+78.233f)*43758.5453f;return h-Mathf.Floor(h);
        }
        void HaloAt(Vector2 point,float size,Color color)
        {
            if(color.a<=.002f || size<=.5f) return;
            var before=GUI.color;GUI.color=before*color;
            GUI.DrawTexture(new Rect(point.x-size*.5f,point.y-size*.5f,size,size),art.Halo);GUI.color=before;
        }
        void SpikesAt(Vector2 point,float size,float degrees,Color color)
        {
            if(color.a<=.002f || size<=1) return;
            var matrix=GUI.matrix;var before=GUI.color;
            GUIUtility.RotateAroundPivot(degrees,point);GUI.color=before*color;
            GUI.DrawTexture(new Rect(point.x-size*.5f,point.y-size*.5f,size,size),art.Spikes);
            GUI.color=before;GUI.matrix=matrix;
        }
        void SoftRingAt(Vector2 point,float radius,Color color)
        {
            if(color.a<=.002f || radius<=1) return;
            var before=GUI.color;GUI.color=before*color;radius/=.86f;
            GUI.DrawTexture(new Rect(point.x-radius,point.y-radius,radius*2,radius*2),art.SoftRing);GUI.color=before;
        }

        // Behind the item: a ray-free halo that breathes with the item's own phase.
        void DrawItemAura(Vector2 p,InventoryItem item,float radius,bool onBoard,float corona,float linkPulse)
        {
            if(Event.current.type!=EventType.Repaint) return;
            Color tint=StarColor(item);
            float time=Time.unscaledTime,phase=Hash01(item.InstanceId)*6.283f;
            float breath=Gentle ? 0 : Mathf.Sin(time*1.3f+phase);
            if(item.IsPlanet)
            {
                Color atmosphere=Color.Lerp(tint,PlanetVfxStyle.Color(PlanetVfxStyle.Identity(item.Spec.Id)),.5f);
                bool active=item.OnField && Player && VisualBuild.ActivePlanets.Contains(item.InstanceId);
                atmosphere.a=(active ? .2f : .1f)*(onBoard ? 1 : .8f)*(1+.15f*breath);
                HaloAt(p,radius*(onBoard ? 2.9f : 3.1f)*corona,atmosphere);
                // Scattered sunlight: a soft lobe on the lit (upper-left) limb, matching the surface shader.
                Color scatter=Color.Lerp(atmosphere,Color.white,.25f);
                scatter.a=(active ? .16f : .08f)*(onBoard ? 1 : .7f);
                HaloAt(p+new Vector2(-.30f,-.26f)*radius,radius*1.9f*corona,scatter);
                // Rare planets carry a faint second, wider corona of their own colour.
                if(item.Spec.Rarity>=3)
                {
                    Color rare=atmosphere;rare.a=(.035f+.012f*item.Spec.Rarity)*(1+.3f*breath);
                    HaloAt(p,radius*(4.2f+.25f*item.Spec.Rarity)*corona,rare);
                }
                return;
            }
            int quality=Mathf.Clamp(Mathf.RoundToInt(item.Spec.Power),1,3);
            Color glow=Color.Lerp(tint,Color.white,.15f);
            glow.a=(onBoard ? .16f : .22f)+.04f*quality+.14f*linkPulse;
            HaloAt(p,radius*(onBoard ? 2.7f+.55f*linkPulse : 3.4f)*corona,glow);
        }

        void DrawNeighborMark(Vector2 center,float radius,bool active,float opacity)
        {
            if(Event.current.type!=EventType.Repaint || opacity<=0) return;
            float unit=Mathf.Clamp(radius*.18f,4,9);
            var p=new Vector2(center.x,center.y+radius*.59f);
            var before=GUI.color;
            GUI.color*=new Color(1,1,1,opacity);
            var rect=new Rect(p.x-2.8f*unit,p.y-1.6f*unit,5.6f*unit,3.2f*unit);
            GUI.DrawTexture(rect,active ? art.LinkedPlanets : art.OpenPlanetLink);
            GUI.color=before;
        }

        // In front: diffraction spikes with rare twinkles for stars, a lit rim for planets.
        void DrawItemSparkle(Vector2 p,InventoryItem item,float radius,bool onBoard)
        {
            if(Event.current.type!=EventType.Repaint) return;
            Color tint=StarColor(item);
            float time=Time.unscaledTime,seed=Hash01(item.InstanceId*31+7);
            if(item.IsPlanet)
            {
                if(radius<9) return;
                bool active=item.OnField && Player && VisualBuild.ActivePlanets.Contains(item.InstanceId);
                Color rim=Color.Lerp(PlanetVfxStyle.Color(PlanetVfxStyle.Identity(item.Spec.Id)),Color.white,.35f);
                float breath=Gentle ? 0 : .5f+.5f*Mathf.Sin(time*.9f+seed*6.283f);
                rim.a=(active ? .32f : .14f)+(active ? .12f : .05f)*breath;
                // A thin atmosphere ring hugging the disc: light, not a changed silhouette.
                SoftRingAt(p,radius*1.06f,rim);
                if(Gentle) return;
                // A slow glint travels around the limb, like sunlight catching the atmosphere edge.
                float orbit=time*(.35f+.15f*seed)+seed*6.283f;
                Vector2 glint=p+new Vector2(Mathf.Cos(orbit),Mathf.Sin(orbit))*radius*1.04f;
                float lit=.5f+.5f*Mathf.Cos(orbit-3.93f); // brightest near the upper-left, the lit side
                Color spark=Color.Lerp(rim,Color.white,.55f);spark.a=(active ? .55f : .25f)*lit*lit;
                HaloAt(glint,radius*(.45f+.15f*lit),spark);
                if(!active) return;
                // An active planet breathes out slow, faint ripples of its own light.
                float beat=Mathf.Repeat(time/2.6f+seed,1);
                Color ripple=rim;ripple.a=.22f*(1-beat)*(1-beat);
                SoftRingAt(p,radius*Mathf.Lerp(1.08f,1.85f,1-(1-beat)*(1-beat)),ripple);
                return;
            }
            float size=radius*(onBoard ? 1.75f : 2.6f);
            int quality=Mathf.Clamp(Mathf.RoundToInt(item.Spec.Power),1,3);
            float twinkle=0,turn=seed*90;
            if(!Gentle)
            {
                // Mostly calm: a twinkle is a short, rare peak, unique per item.
                float wave=Mathf.Sin(time*(.55f+seed*.35f)+seed*40);
                twinkle=Mathf.Pow(Mathf.Clamp01(wave),14);
                turn+=time*(4+seed*5);
            }
            Color light=Color.Lerp(tint,Color.white,.55f);
            light.a=(onBoard ? .28f : .36f)+.55f*twinkle;
            SpikesAt(p,size*(1+.35f*twinkle),turn,light);
            if(quality>=2)
            {
                Color second=light;second.a*=.45f+.1f*quality;
                SpikesAt(p,size*.62f*(1+.25f*twinkle),turn+45,second);
            }
            if(twinkle>.02f) HaloAt(p,radius*.9f,new Color(1,1,1,.35f*twinkle));
        }

        // Activation: one expanding wave of the planet's own light, then the quiet signature.
        void DrawActivationWave(Vector2 p,InventoryItem item,float radius,Color tint)
        {
            if(Gentle || Event.current.type!=EventType.Repaint || !planetLitAt.TryGetValue(item.InstanceId,out var at)) return;
            float u=(Time.unscaledTime-at)/.75f;if(u<0 || u>=1) return;
            float ease=1-(1-u)*(1-u);
            Color wave=Color.Lerp(tint,Color.white,.3f);wave.a=.55f*(1-u)*(1-u);
            SoftRingAt(p,radius*Mathf.Lerp(1.02f,1.9f,ease),wave);
            Color inner=wave;inner.a*=.5f;
            SoftRingAt(p,radius*Mathf.Lerp(1.0f,1.45f,Mathf.Clamp01(ease*1.3f-.1f)),inner);
        }

        // Energy feeding a planet: small glints travel from the star along the contact line.
        void DrawLinkFlow(Vector2 start,Vector2 end,InventoryItem a,InventoryItem b,int seed,float markings)
        {
            if(Event.current.type!=EventType.Repaint || markings<=0) return;
            Vector2 delta=end-start;float length=delta.magnitude;if(length<6) return;
            Color from=Color.Lerp(StarColor(a),Color.white,.4f),to=Color.Lerp(StarColor(b),Color.white,.4f);
            // The contact itself glows softly where the two bodies meet.
            float pulse=Gentle ? .5f : .5f+.5f*Mathf.Sin(Time.unscaledTime*2.2f+Hash01(seed)*6.283f);
            Color contact=to;contact.a=(.2f+.16f*pulse)*markings;
            HaloAt(end,b.IsPlanet ? 16 : 11,contact);
            if(a.IsPlanet) { Color back=from;back.a=contact.a;HaloAt(start,16,back); }
            if(Gentle) return;
            int count=length>120 ? 2 : 1;
            for(int i=0;i<count;i++)
            {
                float t=Mathf.Repeat(Time.unscaledTime*(42/Mathf.Max(30,length))+Hash01(seed+i*17)+i*.5f,1);
                float fade=Mathf.Sin(t*Mathf.PI);
                Color glint=Color.Lerp(from,to,t);glint.a=.75f*fade*markings;
                HaloAt(start+delta*t,7+3*fade,glint);
            }
        }

        // The field "ignites" when the inventory opens: one soft wave, light gathering in from
        // the rim, and each item flaring once in order of distance from the centre.
        void DrawOpeningBloom(IReadOnlyList<InventoryItem> items)
        {
            if(!boardOpen) { bloomArmed=false;return; }
            if(!bloomArmed && FieldSurfaceOpacity>.02f) { bloomArmed=true;bloomAt=Time.unscaledTime; }
            if(Gentle || Event.current.type!=EventType.Repaint) return;
            float age=Time.unscaledTime-bloomAt;if(age<0 || age>BloomDuration) return;
            Vector2 center=BoardRect.center;float half=BoardRect.width*.5f;
            Color violet=new Color(.78f,.66f,1,1);
            for(int wave=0;wave<2;wave++)
            {
                float u=Mathf.Clamp01((age-wave*.14f)/.85f);if(u<=0 || u>=1) continue;
                float ease=1-Mathf.Pow(1-u,3);
                Color c=violet;c.a=(wave==0 ? .5f : .28f)*(1-u)*(1-u);
                SoftRingAt(center,half*Mathf.Lerp(.12f,1.28f,ease),c);
            }
            float core=Mathf.Clamp01(1-age/.5f);
            HaloAt(center,half*1.1f*(1+.3f*(1-core)),new Color(.7f,.6f,1,.22f*core*core));
            // Motes spiral inward from the rim; colours borrow from the field's own items.
            int motes=24;
            for(int i=0;i<motes;i++)
            {
                float delay=Hash01(i*13+3)*.25f,u=Mathf.Clamp01((age-delay)/.75f);if(u<=0 || u>=1) continue;
                float ease=u*u*(3-2*u),angle=i*2.399963f+ease*1.1f;
                float distance=half*Mathf.Lerp(1.75f,.95f+.25f*Hash01(i),ease);
                Vector2 point=center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*distance;
                Color tint=items.Count>0 ? Color.Lerp(StarColor(items[i%items.Count]),Color.white,.45f) : violet;
                tint.a=.7f*Mathf.Sin(u*Mathf.PI);
                HaloAt(point,5+4*Hash01(i+5),tint);
            }
        }
        void DrawIgnition(Vector2 p,InventoryItem item,Vector2 offset)
        {
            if(Gentle || Event.current.type!=EventType.Repaint) return;
            float distance=Mathf.Clamp01(new Vector2(item.X,item.Y).magnitude/Mathf.Max(.01f,logicalHalf));
            float u=(Time.unscaledTime-bloomAt-.1f-.32f*distance)/.6f;if(u<0 || u>=1) return;
            float radius=NodeRadius(item),fade=(1-u)*(1-u);
            Color tint=Color.Lerp(StarColor(item),Color.white,.5f);tint.a=.55f*fade;
            HaloAt(p,radius*(2.2f+1.4f*u),tint);
            if(!item.IsPlanet) SpikesAt(p,radius*(2.4f+1.2f*u),u*40+Hash01(item.InstanceId)*90,new Color(1,1,1,.6f*fade));
            else SoftRingAt(p,radius*Mathf.Lerp(1.05f,1.6f,u),new Color(tint.r,tint.g,tint.b,.45f*fade));
        }

        // Storage: new arrivals (and every item when the panel appears) flare once, in rows.
        void DrawStorageArrival(Vector2 p,InventoryItem item)
        {
            if(Event.current.type!=EventType.Repaint) return;
            float now=Time.unscaledTime;
            if(!storageSeen.TryGetValue(item.InstanceId,out var seen) || now-seen.seen>.5f)
                seen=(now,now+p.y/46f*.05f);
            storageSeen[item.InstanceId]=(now,seen.arrived);
            if(Gentle) return;
            float u=(now-seen.arrived)/.55f;if(u<0 || u>=1) return;
            float radius=item.IsPlanet ? 11 : 8+3*(item.Spec.Power-1);
            Color tint=Color.Lerp(StarColor(item),Color.white,.45f);tint.a=.5f*(1-u)*(1-u);
            HaloAt(p,radius*(2.4f+2*u),tint);
            SoftRingAt(p,radius*Mathf.Lerp(1.1f,2.2f,u),new Color(tint.r,tint.g,tint.b,tint.a*.7f));
        }
        void DrawStorageLanding(Rect bag)
        {
            if(Gentle || Event.current.type!=EventType.Repaint) return;
            float u=(Time.unscaledTime-storageLandingAt)/.6f;if(u<0 || u>=1) return;
            Color tint=Color.Lerp(storageLandingTint,Color.white,.4f);tint.a=.45f*(1-u)*(1-u);
            SoftRingAt(bag.center,Mathf.Lerp(10,60,1-(1-u)*(1-u)),tint);
            HaloAt(bag.center,40*(1-u)+14,new Color(tint.r,tint.g,tint.b,tint.a*.6f));
        }
    }
}

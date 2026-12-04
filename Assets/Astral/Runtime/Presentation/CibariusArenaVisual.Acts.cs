using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The look of every attack, read from the same data the server strikes with (CibariusActs). The colour tells what it
    // is: green spores, pale mycelium, the amber bell, rust where his own weight comes down.
    public sealed partial class CibariusArenaVisual
    {
        static readonly Color Gas=new Color(.36f,.45f,.12f,.5f),Earth=new Color(.2f,.17f,.1f,.6f);
        const int Parts=20;
        readonly double[,] seen=new double[CibariusMoves.Slots,Parts];
        readonly int[,] grown=new int[CibariusMoves.Slots,4];
        readonly List<Transform> pods=new List<Transform>();
        readonly List<LineRenderer> threads=new List<LineRenderer>();Material threadMaterial;
        int podCount,threadCount;float trailDebt,rainDebt,cloudDebt,bellDebt;

        bool First(int slot,int part,double at,double now) => Once(ref seen[slot,part],at,now);

        void DrawActs(AstralEnemy enemy,in CibariusMoves acts,double now,float dt,CibariusRig rig)
        {
            podCount=threadCount=0;trailDebt+=dt;bool trail=trailDebt>.035f;if(trail) trailDebt=0;
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];if(!m.On) continue;
                if(First(i,19,m.At,now+m.Warn)) for(int k=0;k<4;k++) grown[i,k]=0;
                switch(m.Kind)
                {
                    case CibariusAct.Stomp: DrawStomp(i,m,now,rig);break;
                    case CibariusAct.Mortar: DrawMortar(i,m,now,dt,trail);break;
                    case CibariusAct.Roots: DrawRoots(i,m,now);break;
                    case CibariusAct.Toll: DrawToll(i,m,now,rig);break;
                    case CibariusAct.Swing: DrawSwing(i,m,now,dt,rig);break;
                    case CibariusAct.Gills: DrawGills(i,m,now);break;
                    case CibariusAct.Shade: DrawShade(i,m,now,dt);break;
                    case CibariusAct.Bond: DrawBond(i,m,now);break;
                    case CibariusAct.Leap: DrawLeap(i,m,now,enemy);break;
                }
            }
            for(int i=podCount;i<pods.Count;i++) pods[i].gameObject.SetActive(false);
            for(int i=threadCount;i<threads.Count;i++) threads[i].enabled=false;
        }

        // A fairy ring comes up around the place, mould closes over it, thorns burst out of the middle.
        void DrawStomp(int slot,in CibariusMove m,double now,CibariusRig rig)
        {
            for(int k=0;k<m.Count;k++)
            {
                if(!m.Aimed(k)) break;
                double at=CibariusActs.StrikeAt(m,k);Vector3 p=m.Point(k);
                if(grown[slot,0]<=k) { grown[slot,0]=k+1;Grow(CibariusFungi.Kind.Ring,p,new Vector3(CibariusActs.StompRadius,2.2f,CibariusActs.StompRadius)*.97f,(float)(at-now)+.9f,0,.35f); }
                if(now<at) Disc(Use(Print,Rust,Mathf.Clamp01(CibariusActs.Warned(m,k,now)*8),CibariusActs.Warned(m,k,now)),p,CibariusActs.StompRadius*1.05f,.13f+k*.01f);
                if(!First(slot,k,at,now)) continue;
                Grow(CibariusFungi.Kind.Burst,p,new Vector3(2.1f,2.3f,2.1f),1.1f,0,.09f);Stain(p,CibariusActs.StompRadius*1.25f,2.6f);Dust(p,30,7);Cloud(p+Vector3.up*.5f,7,4,Gas,2);
                // The crack that ran there from under his foot.
                if(rig!=null) { Vector3 from=OnFloor(m.From+Flat(p-m.From).normalized*2);if(Flat(p-from).magnitude>1.5f) Leave(Roots,Rust,.7f,x=>{ Strip(x,from,p,1,.11f); },.9f); }
                CibariusAudio.At(CibariusAudio.Thud,p+Vector3.up,.95f,1+k*.06f);CibariusAudio.At(CibariusAudio.Roots,p+Vector3.up,.5f,1.4f);CibariusAudio.Shake(.12f,.28f,p,14);
            }
        }

        // Puffballs thrown out of the cap; where they burst the air stays bad.
        void DrawMortar(int slot,in CibariusMove m,double now,float dt,bool trail)
        {
            if(First(slot,0,m.At,now)) { CibariusAudio.At(CibariusAudio.Burst,m.From+Vector3.up*7,1,.62f);Cloud(m.From+Vector3.up*7,16,6,Gas,2.4f);Motes(m.From+Vector3.up*7,50,8,Spore,1.5f);CibariusAudio.Shake(.07f,.25f,m.From,22); }
            if(!m.Aimed(0)) return;
            cloudDebt+=dt;bool breathe=cloudDebt>(Reduced ? .3f : .07f);if(breathe) cloudDebt=0;
            for(int i=0;i<m.Count;i++)
            {
                double land=CibariusActs.BombAt(m,i)+CibariusActs.BombFlight;Vector3 p=OnFloor(CibariusActs.Bomb(m,i));
                float u=(float)((now-CibariusActs.BombAt(m,i))/CibariusActs.BombFlight),age=(float)(now-land);
                if(u<1) Disc(Use(Print,Spore,Mathf.Clamp01(u*5+.35f),Mathf.Clamp01(u)),p,CibariusActs.BombRadius*1.05f,.12f);
                if(u>0 && u<1)
                {
                    Vector3 at=CibariusActs.BombPath(m,i,now);Pod(at,.42f+.1f*u,i);
                    if(trail) { Mote(at,Random.insideUnitSphere*.5f,Spore,Random.Range(.1f,.28f),Random.Range(.3f,.8f));if((i&1)==0) Puff(at,Vector3.zero,new Color(.36f,.45f,.12f,.28f),.8f,.7f); }
                }
                if(age<0 || age>CibariusActs.CloudTime) continue;
                var bad=Use(Rain,Spore,Mathf.Clamp01((CibariusActs.CloudTime-age)*2)*.95f,1);Disc(bad,p,CibariusActs.CloudRadius*1.04f,.1f);
                bad.Material.SetVector(HolesId,Vector4.one*9);bad.Material.SetVector(Holes2Id,Vector4.one*9);
                if(breathe) Puff(p+new Vector3(Random.Range(-1f,1f),Random.Range(.2f,.9f),Random.Range(-1f,1f)),Vector3.up*.35f+Random.insideUnitSphere*.3f,new Color(.42f,.54f,.13f,.42f),Random.Range(1.2f,2),Random.Range(.8f,1.4f));
                if(age<.5f && grown[slot,i&3]<=i>>2)
                {
                    grown[slot,i&3]=(i>>2)+1;
                    Cloud(p+Vector3.up*.5f,6,4.5f,Gas,1.7f);Chips(p+Vector3.up*.4f,10,6,new Color(.5f,.62f,.2f));Motes(p+Vector3.up*.6f,12,5,Spore);Stain(p,CibariusActs.BombRadius,CibariusActs.CloudTime);
                    Grow(CibariusFungi.Kind.Patch,p,Vector3.one*.55f,CibariusActs.CloudTime);CibariusAudio.At(CibariusAudio.Burst,p+Vector3.up,.55f,Random.Range(.95f,1.35f));CibariusAudio.Shake(.04f,.14f,p,8);
                }
            }
        }
        void Pod(Vector3 at,float size,int spin)
        {
            if(podCount>=pods.Count)
            {
                var go=new GameObject("Cibarius puffball"){layer=2};go.transform.SetParent(root.transform,false);go.AddComponent<MeshFilter>().sharedMesh=CibariusFungi.Shape(CibariusFungi.Kind.Pod,pods.Count);
                go.AddComponent<MeshRenderer>().sharedMaterial=CibariusFungi.Material;pods.Add(go.transform);
            }
            var pod=pods[podCount++];pod.gameObject.SetActive(true);pod.SetPositionAndRotation(at,Quaternion.Euler(Time.time*260+spin*50,spin*71,Time.time*190));pod.localScale=Vector3.one*size;
        }

        // Roots wind under the floor toward the mark, then the line splits open and stays full of thorns.
        void DrawRoots(int slot,in CibariusMove m,double now)
        {
            bool aimed=m.Aimed(0);float front=now<m.At ? 0 : CibariusActs.RootFront(m,now),stands=CibariusActs.RootLength/CibariusActs.RootSpeed+CibariusActs.ThornTime;
            if(First(slot,0,m.At,now))
            {
                CibariusAudio.At(CibariusAudio.Roots,m.From+Vector3.up,1,.85f);CibariusAudio.At(CibariusAudio.Thud,m.From+Vector3.up,.9f,.9f);CibariusAudio.Shake(.13f,.35f,m.From,20);Dust(m.From+CibariusActs.Ahead(m.Turn)*2,24,6);
            }
            if(!aimed) return;
            for(int i=0;i<m.Count;i++)
            {
                Vector3 d=CibariusActs.Line(m,i),a=m.From+d*1.4f,b=m.From+d*CibariusActs.RootLength;
                float left=(float)(m.At+stands-now);
                if(now<m.At) Strip(Use(Roots,Rust,1,CibariusActs.Warned(m,now)),a,b,CibariusActs.RootHalf*2,.12f+i*.008f);
                else Strip(Use(Roots,Rust,Mathf.Clamp01(left*2)*.8f,front/CibariusActs.RootLength,1),a,b,CibariusActs.RootHalf*2,.12f+i*.008f);
                for(int line=grown[slot,i];now>=m.At && front>=1.6f+line*1.75f && 1.6f+line*1.75f<CibariusActs.RootLength;line=++grown[slot,i])
                {
                    Vector3 p=m.From+d*(2.2f+line*1.75f);
                    Grow(CibariusFungi.Kind.Thorns,p,new Vector3(CibariusActs.ThornHalf,1.05f,1),Mathf.Max(.5f,left+.1f),0,.08f,Mathf.Atan2(d.x,d.z)*Mathf.Rad2Deg);
                    Chips(p+Vector3.up*.2f,8,6,new Color(.3f,.2f,.13f));Cloud(p+Vector3.up*.2f,2,2.5f,Earth,1.4f);
                }
            }
        }

        // The bell draws the sound in, then lets it go: rings as high as they must be jumped.
        void DrawToll(int slot,in CibariusMove m,double now,CibariusRig rig)
        {
            float reach=m.Turn;
            for(int k=0;k<m.Count;k++)
            {
                double at=CibariusActs.StrikeAt(m,k);float lead=k==0 ? m.Warn : Mathf.Min(m.Step,.8f),before=(float)(at-now);
                if(before>0 && before<lead)
                {
                    float u=1-before/lead;Disc(Use(Ripple,Amber,u*.9f,.92f*(1-u)+.06f),m.From,4.6f,.15f);
                    Round(Use(Hoop,Amber,u*.55f),m.From,1.3f+.15f*Mathf.Sin(Time.time*30),CibariusActs.RingTop+.1f);
                }
                if(First(slot,k,at,now))
                {
                    Vector3 bell=rig!=null ? rig.BellCenter : m.From+Vector3.up*3;
                    CibariusAudio.At(CibariusAudio.Bell,bell,1,m.Hurt<1 ? 1.18f : .74f+k*.06f);Chips(bell,14,5,Amber);Motes(bell,20,4,Amber);Cloud(m.From+Vector3.up*.2f,8,6,Earth,1.6f);CibariusAudio.Shake(.07f,.22f,m.From,18);
                }
                float front=CibariusActs.RingFront(m,k,now);
                if(front>0 && front<=reach) RingOf(m.From,front,reach,CibariusActs.RingTop+.12f,Amber);
            }
        }

        // The floor the thrown bell will cross, grooved the way it goes; under the cap there is none.
        void DrawSwing(int slot,in CibariusMove m,double now,float dt,CibariusRig rig)
        {
            int k=CibariusActs.SwingOf(m,now),next=0;while(next<m.Count-1 && now>=CibariusActs.StrikeAt(m,next)+CibariusActs.SwingTime) next++;
            double at=CibariusActs.StrikeAt(m,next);
            if(k<0 && now>=at) return;
            float side=(next&1)==0 ? m.Side : -m.Side,lead=next==0 ? m.Warn : CibariusActs.SwingPause;
            float run=k>=0 ? Mathf.Clamp01((float)(now-at)/CibariusActs.SwingTime) : 0;
            var area=Use(Sweep,Amber,k>=0 ? 1-.5f*run : Mathf.Clamp01((1-(float)(at-now)/lead)*6),k>=0 ? Mathf.Abs(Mathf.DeltaAngle(0,0))+run : 0);
            Disc(area,m.From,CibariusActs.SwingOut+.4f,.12f);
            area.Material.SetVector(DirId,new Vector4(side,(m.Turn+180)*Mathf.Deg2Rad,0,(CibariusActs.SwingIn-.2f)/(CibariusActs.SwingOut+.4f)));
            if(First(slot,next,at,now)) { CibariusAudio.At(CibariusAudio.Swing,m.From+Vector3.up*2,1,.95f+next*.08f);CibariusAudio.Shake(.06f,.5f,m.From,16); }
            if(k<0 || rig==null) return;
            // The bell drags sparks and dust after it.
            Vector3 bell=rig.BellCenter,d=CibariusActs.Ahead(CibariusActs.SwingYaw(m,k,now)),along=Vector3.Cross(Vector3.up,d)*side;
            bellDebt+=dt*(Reduced ? 14 : 70);
            for(;bellDebt>=1;bellDebt--)
            {
                Vector3 p=m.From+d*Random.Range(CibariusActs.SwingIn+1,CibariusActs.SwingOut)+Vector3.up*Random.Range(.3f,1.6f);
                if(Random.value<.2f) Puff(OnFloor(p,.3f),along*3+Vector3.up,Earth,Random.Range(.9f,1.7f),Random.Range(.4f,.8f));
                else Mote(Random.value<.5f ? bell+Random.insideUnitSphere*.6f : p,along*Random.Range(1f,6f)+Random.insideUnitSphere,Amber,Random.Range(.08f,.26f),Random.Range(.25f,.6f));
            }
        }

        // Eight gills of the cap on the floor: every other one is breathed on, and they change places with every beat.
        void DrawGills(int slot,in CibariusMove m,double now)
        {
            int next=0;while(next<m.Count && now>=CibariusActs.StrikeAt(m,next)) next++;
            if(next<m.Count) Wedges(Use(Gills,Spore,Mathf.Clamp01(CibariusActs.Warned(m,next,now)*6),CibariusActs.Warned(m,next,now)),m,next,.13f);
            if(next==0) return;
            int k=next-1;float age=(float)(now-CibariusActs.StrikeAt(m,k));
            if(age<CibariusActs.GillBurst) Wedges(Use(Gills,Spore,1-age/CibariusActs.GillBurst,1,1),m,k,.16f);
            if(!First(slot,k,CibariusActs.StrikeAt(m,k),now)) return;
            for(int g=0;g<CibariusActs.Gills;g++)
            {
                if(((g+k+m.Side)&1)!=0) continue;
                float wide=360f/CibariusActs.Gills;Vector3 d=CibariusActs.Ahead(m.Turn+(g+.5f)*wide);
                for(int e=0;e<2;e++) { Vector3 side=CibariusActs.Ahead(m.Turn+(g+.12f+.76f*e)*wide);Spray(m.From+side*1.6f,m.From+side*CibariusActs.GillReach,2.6f,.75f,Spore); }
                for(int n=1;n<5;n++) Cloud(OnFloor(m.From+d*n*2.9f,.4f),2,3,Gas,1.1f+n*.45f);
                Motes(OnFloor(m.From+d*7,.6f),Reduced ? 3 : 14,5,Spore,3);
            }
            CibariusAudio.At(CibariusAudio.Burst,m.From+Vector3.up*4,1,.8f+k*.1f);CibariusAudio.At(CibariusAudio.Thud,m.From+Vector3.up,.5f,1.3f);CibariusAudio.Shake(.08f,.22f,m.From,22);
        }
        static void Wedges(Mark mark,in CibariusMove m,int beat,float lift)
        {
            Disc(mark,m.From,CibariusActs.GillReach,lift);mark.Material.SetVector(DirId,new Vector4(m.Turn*Mathf.Deg2Rad,beat+m.Side,0,0));
        }

        // The floor sickens, mushrooms come up to stand under, and then it pours.
        void DrawShade(int slot,in CibariusMove m,double now,float dt)
        {
            float warned=CibariusActs.Warned(m,now),after=(float)(now-m.At);bool raining=after>=0;
            var floor=Use(Rain,Spore,Mathf.Clamp01(warned*5)*Mathf.Clamp01((CibariusActs.ShadeRain-after)*3),warned,raining ? 1 : 0);
            Disc(floor,m.From,CibariusActs.ShadeReach,.08f);
            Vector4 a=Vector4.one*9,b=a;
            for(int i=0;i<m.Count && i<4;i++)
            {
                Vector3 p=OnFloor(CibariusActs.Shelter(m,i)),o=(p-m.From)/CibariusActs.ShadeReach;
                if(i==0) { a.x=o.x;a.y=o.z; } else if(i==1) { a.z=o.x;a.w=o.z; } else if(i==2) { b.x=o.x;b.y=o.z; } else { b.z=o.x;b.w=o.z; }
                if(grown[slot,i]==0)
                {
                    grown[slot,i]=1;Grow(CibariusFungi.Kind.Shelter,p,new Vector3(CibariusActs.ShelterRadius*1.04f,2.2f,CibariusActs.ShelterRadius*1.04f),(float)(m.At-now)+CibariusActs.ShadeRain+.9f,i*.12f,.5f);
                    Motes(p+Vector3.up,14,3,Hypha,1);CibariusAudio.At(CibariusAudio.Roots,p+Vector3.up,.45f,1.3f);
                }
                // In a group it covers one hero: red while two crowd under it.
                int under=0;foreach(var hero in RunDirector.Players) if(hero && hero.Health.Value>0 && Flat(hero.transform.position-p).magnitude<=CibariusActs.ShelterRadius) under++;
                Disc(Use(Shelter,Hypha,Mathf.Clamp01(warned*4)*Mathf.Clamp01((CibariusActs.ShadeRain-after)*3),1,under>1 ? 1 : 0),p,CibariusActs.ShelterRadius,.15f);
            }
            floor.Material.SetVector(HolesId,a);floor.Material.SetVector(Holes2Id,b);floor.Material.SetVector(DirId,new Vector4(0,0,0,CibariusActs.ShelterRadius/CibariusActs.ShadeReach));
            if(First(slot,0,m.At,now)) { CibariusAudio.At(CibariusAudio.Rain,m.From+Vector3.up*4,1,.9f);CibariusAudio.At(CibariusAudio.Burst,m.From+Vector3.up*7,1,.5f);CibariusAudio.Shake(.12f,.9f,m.From,30); }
            rainDebt+=dt*(Reduced ? .25f : 1)*(raining ? 620*Mathf.Clamp01((CibariusActs.ShadeRain-.25f-after)*8) : 45*warned*warned);
            for(;rainDebt>=1;rainDebt--)
            {
                Vector2 o=Random.insideUnitCircle*CibariusActs.ShadeReach;Vector3 p=m.From+new Vector3(o.x,0,o.y);bool dry=false;
                for(int i=0;i<m.Count;i++) dry|=Flat(p-CibariusActs.Shelter(m,i)).magnitude<CibariusActs.ShelterRadius;
                float high=dry ? 3.4f : 0,top=Random.Range(6.5f,9f);
                Mote(OnFloor(p,top),Vector3.down*(top-high)/.42f,Color.Lerp(Spore,new Color(.85f,1,.5f),Random.value),Random.Range(.1f,.3f),.42f);
            }
        }

        // A thread of mycelium: to a knot in the floor, or to somebody else. Run until it frays.
        void DrawBond(int slot,in CibariusMove m,double now)
        {
            float warned=CibariusActs.Warned(m,now),left=1-Mathf.Clamp01((float)(now-m.At)/.35f);
            for(int k=0;k<m.Count;k++)
            {
                AstralPlayer a=Hero(m.Hero(k*2)),b=Hero(m.Hero(k*2+1));bool knot=m.Hero(k*2+1)==0;
                if(!a || !knot && !b) continue;
                Vector3 from=a.transform.position+Vector3.up*1.05f,to=knot ? OnFloor(m.P0,.15f) : b.transform.position+Vector3.up*1.05f;
                float far=Flat(from-to).magnitude/CibariusActs.BondBreak;bool free=far>=1;
                Color tint=free ? Hypha : Color.Lerp(Rust,Amber,far);
                if(knot) Disc(Use(Knot,tint,Mathf.Clamp01(warned*5)*left),m.P0,CibariusActs.BondBreak,.12f);
                else
                {
                    // The hero at this screen sees the circle to leave around the other one.
                    var other=a.IsOwner ? b : b.IsOwner ? a : null;
                    if(other) Disc(Use(Knot,tint,Mathf.Clamp01(warned*5)*left),other.transform.position,CibariusActs.BondBreak,.12f);
                }
                if(now<m.At) Line(from,to,free ? .16f : Mathf.Lerp(.55f,.3f,far),tint,free ? .35f : 1,free ? 0 : Mathf.Max(far*far,warned*warned*warned));
                if(!free && now<m.At) Disc(Use(Print,Rust,.8f*warned,warned),a.transform.position,1.3f,.17f);
                if(!free && !knot && now<m.At) Disc(Use(Print,Rust,.8f*warned,warned),b.transform.position,1.3f,.17f);
                if(!First(slot,k,m.At,now)) continue;
                CibariusAudio.At(CibariusAudio.Snap,from,1,free ? 1.3f : .8f);
                for(int i=0;i<10;i++) Motes(Vector3.Lerp(from,to,i/9f),3,2.5f,tint,.2f);
                if(free) continue;
                foreach(var hit in new[]{a,b}) if(hit) { Vector3 p=hit.transform.position;Grow(CibariusFungi.Kind.Burst,p,new Vector3(1.2f,1.7f,1.2f),1,0,.08f);Dust(p,18,6);Stain(p,1.8f,2); }
                CibariusAudio.At(CibariusAudio.Roots,from,.9f,1.1f);CibariusAudio.Shake(.12f,.3f,from,9);
            }
            if(First(slot,8,m.At-m.Warn,now)) CibariusAudio.At(CibariusAudio.Snap,m.From+Vector3.up*3,.7f,.55f);
        }
        static AstralPlayer Hero(uint id)
        {
            if(id!=0) foreach(var p in RunDirector.Players) if(p && p.NetworkObjectId==id) return p;
            return null;
        }
        void Line(Vector3 a,Vector3 b,float width,Color tint,float alpha,float taut)
        {
            if(threadCount>=threads.Count)
            {
                var l=new GameObject("Cibarius thread"){layer=2}.AddComponent<LineRenderer>();l.transform.SetParent(root.transform,false);l.useWorldSpace=true;l.textureMode=LineTextureMode.Tile;l.positionCount=16;
                l.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;l.receiveShadows=false;l.sharedMaterial=Blight(Thread,Hypha);materials.Add(l.sharedMaterial);threads.Add(l);
            }
            var line=threads[threadCount++];line.enabled=true;line.widthMultiplier=width;tint.a=alpha*fade;line.sharedMaterial.SetColor(TintId,tint);line.sharedMaterial.SetFloat(LitId,taut);
            float sag=Mathf.Max(0,1-taut)*.6f;
            for(int i=0;i<16;i++) { float u=i/15f;line.SetPosition(i,Vector3.Lerp(a,b,u)+Vector3.up*(-sag*Mathf.Sin(u*Mathf.PI)+.05f*taut*Mathf.Sin(u*19+Time.time*47))); }
        }

        // His shadow looks for a hero, stops, and he comes down on it; what he lands on runs outward.
        void DrawLeap(int slot,in CibariusMove m,double now,AstralEnemy enemy)
        {
            double up=m.At-m.Warn+CibariusActs.LeapCrouch;
            if(First(slot,0,up,now)) { Vector3 p=enemy.transform.position;Dust(p,36,8);Grow(CibariusFungi.Kind.Crown,p,new Vector3(2.4f,1.6f,2.4f),1.4f);Stain(p,3.2f,3);CibariusAudio.At(CibariusAudio.Thud,p,.9f,1.2f);CibariusAudio.At(CibariusAudio.Breath,p+Vector3.up*3,.9f,1.3f);CibariusAudio.Shake(.13f,.3f,p,18); }
            if(now>=up && now<m.At)
            {
                float air=Mathf.Clamp01((float)((now-up)/.5f)),locked=1-Mathf.Clamp01((float)(m.At-now)/CibariusActs.LeapLock);
                Vector3 under=locked>0 ? m.From : enemy.transform.position;
                Disc(Use(Shadow,Rust,air,locked),under,CibariusActs.LeapRadius*1.06f,.14f);
                if(Random.value<Time.deltaTime*30) Mote(under+Vector3.up*Random.Range(3,9)+Random.insideUnitSphere*2,Vector3.down*2,Spore,.14f,1.2f);
            }
            if(First(slot,1,m.At,now))
            {
                Vector3 p=m.From;Grow(CibariusFungi.Kind.Crown,p,new Vector3(CibariusActs.LeapRadius,4,CibariusActs.LeapRadius),1.7f,0,.1f);Grow(CibariusFungi.Kind.Crown,p,new Vector3(2.6f,3,2.6f),1.4f,.05f,.1f);
                Stain(p,CibariusActs.LeapRadius*1.4f,4);Dust(p,70,12);Cloud(p+Vector3.up*.5f,22,9,Gas,2.8f);Leave(Ripple,Rust,.5f,x=>Disc(x,p,CibariusActs.LeapRadius*1.5f,.17f));
                CibariusAudio.At(CibariusAudio.Thud,p+Vector3.up,1.15f,.62f);CibariusAudio.At(CibariusAudio.Bell,p+Vector3.up*3,.7f,.5f);CibariusAudio.Shake(.28f,.5f,p,30);
            }
            float run=now<m.At ? 0 : (float)(now-m.At)/CibariusActs.LeapRunTime*CibariusActs.LeapRun;
            if(run>1.5f && run<=CibariusActs.LeapRun) RingOf(m.From,run,CibariusActs.LeapRun,CibariusActs.RingTop+.12f,Rust);
        }
    }
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Reviews of Cibarius: a hero who fights him the way a player would. He moves through the hero's own motor (run,
    // sprint, jump, dash) and knows only what is drawn on the floor, so a fight he gets through has a way out.
    internal sealed class CibariusPilot : MonoBehaviour
    {
        internal AstralPlayer Hero;internal AstralEnemy Boss;
        // Stands still and takes it.
        internal bool Idle;
        // Where he would rather be (none: near the boss).
        internal Vector3? Post;
        internal int Jumps,Dashes;internal string Why="";
        const float Run=7,Sprint=9.8f;
        float reactAt,jumpUntil;Vector3 goal;
        // It takes him a moment to see and to decide.
        const float Reaction=.24f;readonly System.Collections.Generic.Queue<(float at,Vector3 goal)> decided=new System.Collections.Generic.Queue<(float,Vector3)>();

        void Update()
        {
            if(!Hero || !Hero.IsSpawned || !Boss || !Boss.IsSpawned || Hero.Health.Value<=0 || !SectorWorld.Instance) return;
            var catalog=AstralSession.Instance.Catalog;var input=new MotorInput();
            if(Idle) { decided.Clear();goal=Hero.transform.position; }
            else
            {
                var s=Boss.Cibarius.Value;var acts=Boss.CibariusActing.Value;double now=Boss.CibariusNow;
                if(Time.time>=reactAt) { reactAt=Time.time+.1f;decided.Enqueue((Time.time+Reaction,Choose(s,acts,now))); }
                while(decided.Count>0 && Time.time>=decided.Peek().at) goal=decided.Dequeue().goal;
                Vector3 way=goal-Hero.transform.position;way.y=0;
                if(way.magnitude>.25f) input.Move=way.normalized*Mathf.Clamp01(way.magnitude/.8f);
                input.Sprint=way.magnitude>2.5f;
                if(Hero.Motor.Grounded && MustJump(s,acts,now,Hero.transform.position+Hero.Motor.Velocity*.15f)) { input.JumpPressed=true;jumpUntil=Time.time+.35f;Jumps++; }
                input.JumpHeld=Time.time<jumpUntil;
                // The dash is kept for what cannot be outrun.
                if(Hero.DashRemaining<=0 && way.magnitude>3 && Late(acts,now)) { input.DashPressed=true;Dashes++; }
            }
            Hero.Motor.Tick(input,catalog.MoveSpeed,catalog.SprintMultiplier,catalog.JumpHeight,catalog.DashSpeed,catalog.DashCooldown,Time.deltaTime);
        }
        static float Flat(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }

        bool MustJump(in CibariusState s,in CibariusMoves acts,double now,Vector3 at)
        {
            const float ahead=.26f;
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];float r=Flat(at,m.From);
                if(m.Kind==CibariusAct.Toll)
                    for(int k=0;k<m.Count;k++) { float t=(r-CibariusActs.RingFront(m,k,now))/CibariusActs.RingSpeed;if(t>0 && t<ahead && r<m.Turn+.5f) return true; }
                if(m.Kind==CibariusAct.Leap && now>m.At)
                { float speed=CibariusActs.LeapRun/CibariusActs.LeapRunTime,t=(r-(float)(now-m.At)*speed)/speed;if(t>0 && t<ahead && r<CibariusActs.LeapRun+.8f && r>CibariusActs.LeapRadius-.8f) return true; }
                // Thorns in the way.
                if(m.Kind==CibariusAct.Roots && now>m.At+.3 && Flat(goal,at)>.6f)
                    for(int k=0;k<m.Count;k++) { float off=Off(m,k,at,out float along);if(along>0 && along<CibariusActs.RootLength && off>CibariusActs.ThornHalf && off<1.5f && Off(m,k,at+(goal-at).normalized*1.4f,out _)<CibariusActs.ThornHalf) return true; }
            }
            if(s.Mode!=CibariusMode.Ring || now<s.StrikeFirst || s.Hop!=0) return false;
            float run=CibariusArena.WaveStart+(float)(now-s.StrikeFirst)*CibariusArena.WaveSpeed,far=Flat(at,s.Home),wait=(far-run)/CibariusArena.WaveSpeed;
            return wait>0 && wait<ahead && Flat(at,CibariusArena.Reflector(Boss.CibariusAnchor,s.First))>CibariusArena.ReflectorReach;
        }
        static float Off(in CibariusMove m,int line,Vector3 p,out float along)
        {
            Vector3 d=CibariusActs.Line(m,line),o=p-m.From;o.y=0;along=Vector3.Dot(o,d);return Mathf.Abs(Vector3.Dot(o,Vector3.Cross(Vector3.up,d)));
        }
        bool Late(in CibariusMoves acts,double now)
        {
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];
                if(m.Kind==CibariusAct.Leap && m.At-now<.5 && m.At>now && Flat(Hero.transform.position,m.From)<CibariusActs.LeapRadius-1) return true;
                if(m.Kind==CibariusAct.Shade && m.At-now<.6 && m.At>now && Flat(Hero.transform.position,goal)>3.5f) return true;
                if(m.Kind==CibariusAct.Bond && m.At-now<.5 && m.At>now) return true;
            }
            return false;
        }

        Vector3 Choose(in CibariusState s,in CibariusMoves acts,double now)
        {
            Vector3 me=Hero.transform.position,home=Wish(s,now,me);float best=float.MaxValue;Vector3 pick=me;
            bool urgent=s.Mode==CibariusMode.Ring && Flat(home,me)>1;
            for(int ring=0;ring<=8;ring++)
                for(int k=0;k<(ring==0 ? 1 : 20);k++)
                {
                    float r=ring<5 ? ring*1.1f : 4.4f+(ring-4)*2;
                    Vector3 p=me+Quaternion.Euler(0,k*18+ring*7,0)*Vector3.forward*r;
                    if(Flat(p,s.Home)>CibariusArena.ReflectorRadius+1.8f || Flat(p,Boss.transform.position)<1.9f && CibariusActs.Height(acts,now)<1) continue;
                    float cost=Danger(s,acts,now,p,r)+r*.12f+Flat(p,home)*(urgent ? 2 : .3f);
                    if(cost<best) { best=cost;pick=p; }
                }
            if(urgent && Danger(s,acts,now,home,Flat(home,me))<1) pick=home;
            return pick;
        }
        // Where the fight wants him when nothing is about to hit him.
        Vector3 Wish(in CibariusState s,double now,Vector3 me)
        {
            if(s.Mode==CibariusMode.Rest || s.Mode==CibariusMode.Ring)
            {
                // Heroes take the reflectors of a series in turn.
                var team=RunDirector.Players.Where(p=>p && p.Health.Value>0).OrderBy(p=>p.NetworkObjectId).ToList();
                int mine=team.IndexOf(Hero),order=s.Hop==CibariusState.Homeward ? 9 : s.Hop;
                if(s.Mode==CibariusMode.Rest || order==9) return Post ?? me;
                int take=-1;for(int k=order;k<=CibariusRules.Hops(s.Phase) && take<0;k++) if(team.Count<=1 || k%team.Count==mine) take=k;
                if(take<0) return Post ?? me;
                Why="reflector "+take;
                Vector3 to=CibariusArena.Reflector(Boss.CibariusAnchor,s.Sector(take));
                // Round the spores of the last puzzle, along the clean rim.
                if(s.Phase>=3 && Flat(me,to)>7 && Flat(me,s.Home)>9)
                {
                    Vector3 from=me-s.Home,d=to-s.Home;from.y=d.y=0;
                    return s.Home+Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(from,d,Vector3.up),-28,28),Vector3.up)*from.normalized*CibariusArena.ReflectorRadius;
                }
                return to;
            }
            if(Post.HasValue) return Post.Value;
            if(s.Mode==CibariusMode.Window) { Vector3 bell=Boss.CibariusLowBell(s),o=bell-Boss.transform.position;o.y=0;return bell+o.normalized*1.9f; }
            Vector3 away=me-Boss.transform.position;away.y=0;
            return Boss.transform.position+(away.sqrMagnitude>.1f ? away.normalized : Vector3.forward)*4;
        }

        // What standing there would cost, from the marks on the floor.
        float Danger(in CibariusState s,in CibariusMoves acts,double now,Vector3 p,float run)
        {
            float bad=0,eta=run/Run;
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];if(!m.On) continue;float r=Flat(p,m.From);
                switch(m.Kind)
                {
                    case CibariusAct.Stomp:
                        for(int k=0;k<m.Count;k++) if(m.Aimed(k) && now<CibariusActs.StrikeAt(m,k)+.1 && Flat(p,m.Point(k))<CibariusActs.StompRadius+.5f) bad+=60;
                        break;
                    case CibariusAct.Mortar:
                        if(!m.Aimed(0)) break;
                        for(int k=0;k<m.Count;k++)
                        {
                            double lands=CibariusActs.BombAt(m,k)+CibariusActs.BombFlight;float d=Flat(p,CibariusActs.Bomb(m,k));
                            if(now>lands+CibariusActs.CloudTime) continue;
                            if(d<(now<lands ? CibariusActs.BombRadius : CibariusActs.CloudRadius)+.35f) bad+=now<lands ? 45 : 14;
                        }
                        break;
                    case CibariusAct.Roots:
                        if(!m.Aimed(0)) break;
                        for(int k=0;k<m.Count;k++)
                        { float off=Off(m,k,p,out float along);if(along>0 && along<CibariusActs.RootLength+.6f && off<(now<m.At+.7 ? CibariusActs.RootHalf+.5f : CibariusActs.ThornHalf+.3f)) bad+=now<m.At+.7 ? 55 : 22; }
                        break;
                    case CibariusAct.Swing:
                        if(r>CibariusActs.SwingIn-.35f && r<CibariusActs.SwingOut+.4f) bad+=70;
                        break;
                    case CibariusAct.Gills:
                        for(int k=0;k<m.Count;k++)
                        {
                            if(now>CibariusActs.StrikeAt(m,k)+.02) continue;
                            if(CibariusActs.InGill(m,k,p)) bad+=60;
                            else for(int a=0;a<4;a++) if(CibariusActs.InGill(m,k,p+Quaternion.Euler(0,a*90,0)*Vector3.forward*.4f)) { bad+=12;break; }
                            break;
                        }
                        break;
                    case CibariusAct.Shade:
                        if(now>m.At+.1) break;
                        float near=99;
                        for(int k=0;k<m.Count;k++)
                        {
                            Vector3 at=CibariusActs.Shelter(m,k);bool taken=false;
                            if(!CibariusRules.SharedShelter(Standing)) foreach(var other in RunDirector.Players) if(other && other!=Hero && other.Health.Value>0 && Flat(other.transform.position,at)<Flat(Hero.transform.position,at)-.05f && Flat(other.transform.position,at)<5) taken=true;
                            if(!taken) near=Mathf.Min(near,Flat(p,at));
                        }
                        bad+=near<CibariusActs.ShelterRadius-.5f ? near : 60+near*6;
                        break;
                    case CibariusAct.Bond:
                        if(now>m.At) break;
                        for(int k=0;k<m.Count;k++)
                        {
                            uint mine=(uint)Hero.NetworkObjectId,a=m.Hero(k*2),b=m.Hero(k*2+1);if(a!=mine && b!=mine) continue;
                            Vector3 knot=m.P0;uint other=a==mine ? b : a;
                            if(other!=0) foreach(var h in RunDirector.Players) if(h && (uint)h.NetworkObjectId==other) knot=h.transform.position;
                            float d=Flat(p,knot);if(d<CibariusActs.BondBreak+.7f) bad+=40+(CibariusActs.BondBreak+.7f-d)*9;
                        }
                        break;
                    case CibariusAct.Leap:
                        if(now<m.At+.15 && now>m.At-m.Warn+CibariusActs.LeapCrouch*.5 && r<CibariusActs.LeapRadius+.6f) bad+=50+(CibariusActs.LeapRadius-r)*9;
                        break;
                }
            }
            for(int i=0;i<3;i++)
                if(CibariusArena.SporeLevel(s,i,now+eta)>.15f && CibariusArena.SectorOf(Boss.CibariusAnchor,p,out float far)==i && far>CibariusArena.SporeInner-.5f && far<CibariusArena.SporeOuter+.5f &&
                    !(CibariusArena.PathClear(s,i,now) && CibariusArena.PathOffset(Boss.CibariusAnchor,i,p)<CibariusArena.PathHalfWidth-.4f)) bad+=16;
            return bad;
        }
        static int Standing => RunDirector.Players.Count(p=>p && p.Health.Value>0);
    }
}
#endif

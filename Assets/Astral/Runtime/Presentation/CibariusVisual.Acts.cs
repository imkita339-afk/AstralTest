using Astral.Core;
using UnityEngine;

namespace Astral
{
    // The windup, strike and recovery of every attack of his, the ring puzzle and the window.
    public sealed partial class CibariusVisual
    {
        readonly double[,] seen=new double[CibariusMoves.Slots,8],legAt=new double[CibariusMoves.Slots,8];
        readonly int[,] legs=new int[CibariusMoves.Slots,8];
        readonly Vector3[] liftedFrom=new Vector3[3];readonly double[] liftedAt=new double[3];
        double seenRing;

        bool Hit(int slot,int part,double at,double now)
        {
            if(now<at || seen[slot,part]==at) return false;
            seen[slot,part]=at;return now-at<.4;
        }
        // The support on that side, another one each time; it stays chosen while he turns.
        int LegFor(int slot,int k,double at,Vector3 point)
        {
            if(legAt[slot,k]==at) return legs[slot,k];
            legAt[slot,k]=at;int last=k>0 ? legs[slot,k-1] : -1,best=0;float most=-9;Vector3 d=Toward(point);
            for(int i=0;i<3;i++) { float dot=Vector3.Dot(d,rig.SectorDirection(i))-(i==last ? 1.2f : 0);if(dot>most) { most=dot;best=i; } }
            return legs[slot,k]=best;
        }

        // A foot goes up, hangs for a moment and comes down at `at`; it stays there while the weight rolls over it.
        void Stamp(int leg,Vector3 point,double now,double start,double at,float high,float stay)
        {
            if(now<start || now>at+stay) return;
            if(liftedAt[leg]!=at) { liftedAt[leg]=at;liftedFrom[leg]=gait.Foot[leg]; }
            Vector3 boss=enemy.transform.position,d=Toward(point);
            Vector3 down=CibariusArenaVisual.OnFloor(boss+d*Mathf.Clamp(Flat(point-boss).magnitude,1.8f,3.5f)),top=Vector3.Lerp(liftedFrom[leg],down,.5f)+Vector3.up*high;
            float u=Mathf.Clamp01((float)((now-start)/System.Math.Max(.05,at-start)));
            if(now<at)
            {
                const float fall=.15f;float up=Ease(u/(1-fall-.12f));Vector3 p;
                if(u<1-fall) p=Vector3.Lerp(liftedFrom[leg],top,up)+Vector3.up*(.18f*Mathf.Sin(u*40)*Ease((u-.6f)*4));
                else { float v=(u-1+fall)/fall;p=Vector3.Lerp(top,down,v*v); }
                gait.Hold(leg,p,false);
                // He sits back on the other two, then throws himself after the foot.
                float back=u<1-fall ? up : 1-(u-1+fall)/fall;
                lean-=d*8*back;shift-=d*.35f*back;shift.y+=.18f*back;rim[leg]-=14*back;trunk.y+=12*up;bulge[leg]+=.2f*up;glow[leg+1]+=2*up;
                if(u>=1-fall) { lean+=d*9;shift+=d*.35f; }
            }
            else
            {
                float over=Mathf.Exp(-(float)(now-at)*3.6f);gait.Hold(leg,down,true);
                lean+=d*13*over;shift+=d*.55f*over;shift.y-=.5f*over;rim[leg]+=12*over;skew+=d*6*over;
            }
        }

        // ------------------------------------------------------------------ the ring puzzle
        void PoseRing(in CibariusState s,double now)
        {
            if(s.Mode!=CibariusMode.Ring || s.First>2) return;
            Vector3 d=rig.SectorDirection(s.First);
            Stamp(s.First,enemy.transform.position+d*3.6f,now,s.ModeAt+.25,s.StrikeFirst,3.1f,.7f);
            if(now<s.StrikeFirst) { glow[s.First+1]+=2.6f*Ease((float)((now-s.ModeAt)/(s.StrikeFirst-s.ModeAt)));rattle=Mathf.Max(rattle,4*Ease((float)(now-s.StrikeFirst+.8)/.8f)); }
            if(now>=s.StrikeFirst && seenRing!=s.StrikeFirst) { seenRing=s.StrikeFirst;Jolt(1.6f,d); }
            // He turns his cap after the wave.
            if(s.Hop>0 && s.Hop!=CibariusState.Homeward && s.Sector(s.Hop)<3)
            {
                float k=Mathf.Clamp01((float)((now-s.HopFrom)/System.Math.Max(.05,s.HopDue-s.HopFrom)));
                skew+=Toward(CibariusArena.Rim(enemy.CibariusAnchor,s.Sector(s.Hop-1),s.Sector(s.Hop),k))*7;
            }
            // The last puzzle: one support drags.
            if(s.Phase==3 && s.DragLeg<3) { Vector3 g=rig.SectorDirection(s.DragLeg);lean+=g*5;shift.y-=.25f;bulge[s.DragLeg]+=.3f+.12f*Mathf.Sin(Time.time*1.7f);glow[s.DragLeg+1]*=.6f+.4f*Mathf.PerlinNoise(Time.time*6,1); }
        }

        // ------------------------------------------------------------------ attacks
        void PoseActs(in CibariusMoves acts,double now)
        {
            height=CibariusActs.Height(acts,now);lower=Mathf.MoveTowards(lower,0,Time.deltaTime*2.6f);
            for(int i=0;i<CibariusMoves.Slots;i++)
            {
                var m=acts[i];if(!m.On) continue;
                float u=CibariusActs.Warned(m,now),e=Ease(u),after=(float)(now-m.At),left=after<0 ? 0 : Mathf.Exp(-after*3.2f);bool before=after<0;
                Vector3 d=CibariusActs.Ahead(m.Turn);
                switch(m.Kind)
                {
                    case CibariusAct.Stomp:
                        for(int k=0;k<m.Count;k++)
                        {
                            if(!m.Aimed(k)) break;
                            double at=CibariusActs.StrikeAt(m,k),from=at-CibariusActs.Lead(m,k);
                            if(now<at+.34 && now>=from) Stamp(LegFor(i,k,at,m.Point(k)),m.Point(k),now,from,at,2.9f,.34f);
                            if(Hit(i,k,at,now)) Jolt(1.25f,Toward(m.Point(k)));
                        }
                        break;
                    case CibariusAct.Mortar:
                        // He draws breath through the gills, the cap fills, and he coughs the puffballs out one by one.
                        if(before) { shift.y-=.75f*e;lean-=d*7*e;cap+=new Vector3(-30*e,13*e,0);rim-=Vector3.one*18*e;trunk.y+=40*e;glow[0]+=3*e*e;skew+=new Vector3(Mathf.Sin(Time.time*37),0,Mathf.Cos(Time.time*31))*2.5f*u*u; }
                        else
                        {
                            float cough=Mathf.Clamp01(1-(after-m.Count*m.Step)*3),kick=cough*(.5f+.5f*Mathf.Cos(after/m.Step*Mathf.PI*2));
                            shift.y+=.3f*kick;lean+=d*8*cough;cap+=new Vector3(34*kick+12*cough,-7*cough,0);rim+=Vector3.one*(16*cough-10*kick);trunk.y+=20*cough;glow[0]+=2*kick;
                        }
                        if(Hit(i,0,m.At-m.Warn,now)) CibariusAudio.At(CibariusAudio.Breath,enemy.transform.position+Vector3.up*6,.9f,1/Mathf.Max(.6f,m.Warn));
                        if(Hit(i,1,m.At,now)) { Jolt(.9f,d);capping.V+=new Vector3(500,-160,0); }
                        break;
                    case CibariusAct.Roots:
                        // One foot is driven into the floor.
                        if(m.Aimed(0) && now<m.At+.6) { Vector3 line=CibariusActs.Line(m,0);Stamp(LegFor(i,0,m.At,m.From+line*3),m.From+line*3.4f,now,m.At-CibariusActs.RootLock(m),m.At,3.2f,.6f); }
                        else if(before) { shift.y-=.5f*Ease(u*2);trunk.x+=14*Mathf.Sin(Time.time*21)*u;lean-=d*4; }
                        if(Hit(i,0,m.At,now)) Jolt(1.7f,d);
                        if(!before) { shift.y-=.4f*left;trunk.x+=10*Mathf.Sin(after*34)*left; }
                        break;
                    case CibariusAct.Toll: PoseToll(i,m,now);break;
                    case CibariusAct.Swing: PoseSwing(i,m,now);break;
                    case CibariusAct.Gills:
                        // The cap opens wide and claps shut on every beat.
                        for(int k=0;k<m.Count;k++)
                        {
                            double at=CibariusActs.StrikeAt(m,k);float since=(float)(now-at);
                            if(since<0)
                            {
                                if(k>0 && now<CibariusActs.StrikeAt(m,k-1)+.25) break;
                                float w=CibariusActs.Warned(m,k,now),o=Ease(w*1.3f);rim-=Vector3.one*24*o;cap+=new Vector3(34*o,5*o,0);shift.y+=.25f*o;trunk.x+=(k&1)==0 ? 12*o : -12*o;glow[0]+=2*w*w;break;
                            }
                            if(since<.25f) { float c=1-since/.25f;rim+=Vector3.one*30*c;cap.x-=40*c;shift.y-=.6f*c; }
                            if(Hit(i,k,at,now)) { Jolt(1.1f,Vector3.zero);rims.V+=Vector3.one*320; }
                        }
                        break;
                    case CibariusAct.Shade: PoseShade(i,m,now,u,after);break;
                    case CibariusAct.Bond:
                        // The chest opens, threads come out of it; then he tears them back.
                        if(before) { lean+=d*9*e*(1-u*u*u);trunk.y+=55*e;shift+=d*.3f*e;shift.y-=.35f*e;glow[0]+=2.2f*e;trunk.x+=5*Mathf.Sin(Time.time*9)*u; }
                        else { lean-=d*18*left;shift-=d*.6f*left;trunk.x+=26*left;trunk.y+=30*left; }
                        if(Hit(i,0,m.At,now)) { Jolt(.7f,-d);skewing.V-=d*160; }
                        break;
                    case CibariusAct.Leap: PoseLeap(i,m,now);break;
                }
            }
        }

        // The bell is drawn back on its cord and let go against the trunk.
        void PoseToll(int slot,in CibariusMove m,double now)
        {
            if(lying) { float hum=CibariusActs.Warned(m,now);rattle=Mathf.Max(rattle,now<m.At ? 5*hum : 0);glow[4]+=2*hum;return; }
            Vector3 side=rig.BellSide;
            for(int k=0;k<m.Count;k++)
            {
                double at=CibariusActs.StrikeAt(m,k);float lead=k==0 ? m.Warn : Mathf.Min(m.Step-.1f,.8f),before=(float)(at-now);
                if(before>0 && before<lead)
                {
                    float u=1-before/lead,away=u<.82f ? Ease(u/.82f) : 1-Mathf.Pow((u-.82f)/.18f,2);
                    bellHold=1;bellHeld=side*(.72f*away);lean-=side*9*away;shift-=side*.3f*away;trunk.x+=7*away;glow[4]+=3.5f*u;skew+=side*5*away;
                }
                if(Hit(slot,k,at,now)) { Jolt(.8f,-side);bellSpeed=side*2.6f;rims.V+=new Vector3(160,-140,150);supportFlash[0]=supportFlash[1]=supportFlash[2]=.5f; }
                float after=-before;if(after>=0 && after<.6f) { float ring=Mathf.Exp(-after*6);rattle=Mathf.Max(rattle,14*ring);glow[4]+=5*ring;trunk.x+=Mathf.Sin(after*60)*5*ring; }
            }
        }

        // The bell is thrown round him on its cord; he leans against its pull.
        void PoseSwing(int slot,in CibariusMove m,double now)
        {
            int k=0;while(k<m.Count-1 && now>=CibariusActs.StrikeAt(m,k)+CibariusActs.SwingTime+CibariusActs.SwingPause*.5f) k++;
            double at=CibariusActs.StrikeAt(m,k),end=CibariusActs.StrikeAt(m,m.Count-1)+CibariusActs.SwingTime;
            Vector3 d=CibariusActs.Ahead(CibariusActs.SwingYaw(m,k,now));float side=(k&1)==0 ? m.Side : -m.Side;
            float run=Mathf.Clamp01((float)(now-at)/CibariusActs.SwingTime);bool round=now>=at && run<1;
            if(now<m.At-.55)
            {
                // Winding up: it goes round him, still close.
                float u=Ease((float)(now-(m.At-m.Warn))/Mathf.Max(.2f,m.Warn-.55f));
                bellHold=1;bellHeld=CibariusActs.Ahead(m.Turn+180-side*(1-u)*200)*.6f*u;shift.y-=.5f*u;lean-=bellHeld*12;trunk.x-=side*26*u;glow[4]+=2*u;return;
            }
            float reach=Ease(1-(float)(m.At-.05-now)/.5f)*(1-Ease((float)(now-end)/.6f));
            float far=CibariusActs.SwingOut-.7f-(round ? 0 : 2.2f*(1-run));
            Vector3 center=CibariusArenaVisual.OnFloor(m.From+d*far)+Vector3.up*(round ? 1.1f : 1.7f);
            lowTilt=Quaternion.FromToRotation(Vector3.down,(d+Vector3.down*.22f).normalized);lowTop=center-d*(rig.BellLength*.5f);lower=reach;
            lean-=d*11*reach;shift-=d*.55f*reach;shift.y-=.45f*reach;skew-=d*5*reach;trunk.x+=side*Mathf.Lerp(-30,34,run)*reach;glow[4]+=4*reach;
            if(Hit(slot,k,at,now)) { leaning.V-=d*60;rims.V+=Vector3.one*90; }
            if(k==m.Count-1 && Hit(slot,6,end,now)) Jolt(.6f,d);
        }

        // He kneels and shakes until everything he carries comes off.
        void PoseShade(int slot,in CibariusMove m,double now,float u,float after)
        {
            bool before=after<0;float t=Time.time,shake=before ? u*u : Mathf.Clamp01((CibariusActs.ShadeRain-after)*2),down=before ? Ease(u*3) : Mathf.Clamp01((CibariusActs.ShadeRain+.2f-after)*2.5f);
            shift.y-=1.1f*down;lean+=new Vector3(Mathf.Sin(t*2.4f),0,Mathf.Cos(t*2.4f))*7*down;
            skew+=new Vector3(Mathf.Sin(t*(before ? 23 : 33)),0,Mathf.Cos(t*(before ? 21 : 29)))*(2+8*shake)*down;
            for(int r=0;r<3;r++) rim[r]+=(before ? -6*u : 14)*down+Mathf.Sin(t*31+r*2.1f)*(3+12*shake)*down;
            cap+=new Vector3(before ? -20*u : 26*shake,before ? 9*u : 0,0);glow[0]+=3.5f*shake;
            if(Hit(slot,0,m.At,now)) { Jolt(1.2f,Vector3.zero);capping.V+=new Vector3(420,0,0); }
        }

        // Crouch, spring, hang under the open cap, come down with everything he weighs.
        void PoseLeap(int slot,in CibariusMove m,double now)
        {
            double up=m.At-m.Warn+CibariusActs.LeapCrouch;Vector3 boss=enemy.transform.position;
            if(now<up)
            {
                float u=Mathf.Clamp01((float)((now-(m.At-m.Warn))/CibariusActs.LeapCrouch)),down=u<.85f ? Ease(u/.85f) : 1-(u-.85f)/.15f*1.4f;
                shift.y-=1.35f*down;cap+=new Vector3(-34*down,7*down,0);rim+=Vector3.one*12*down;bulge+=Vector3.one*.3f*down;lean+=enemy.transform.forward*4*down;glow[0]+=u*2;return;
            }
            if(now<m.At)
            {
                float t=(float)((now-up)/(m.At-up)),rise=Mathf.Clamp01(1-t*2.2f),fall=Mathf.Clamp01((t-.55f)*2.4f);
                for(int i=0;i<3;i++)
                {
                    // Legs trail behind him going up and reach for the floor coming down.
                    Vector3 d=rig.SectorDirection(i),hang=CibariusArenaVisual.OnFloor(boss+d*Mathf.Lerp(1.5f,2.5f,fall))+Vector3.up*(height+Mathf.Max(0,Mathf.Lerp(.9f-rise,0,fall)));
                    gait.Hold(i,t<.1f ? Vector3.Lerp(gait.Foot[i],hang,t/.1f) : hang,false);
                }
                // The air fills the cap like a sail.
                rim+=Vector3.one*(18*rise-32*fall);cap+=new Vector3(-30*rise+40*fall,4+6*fall,0);bulge+=Vector3.one*.35f*(1-fall);skew-=travel*1.6f;glow[0]+=1+2*fall;return;
            }
            float after=(float)(now-m.At),heavy=Mathf.Exp(-after*2.6f);
            if(Hit(slot,0,m.At,now)) { gait.Place(rig.Rest);Jolt(3.2f,Vector3.zero);capping.V+=new Vector3(-700,120,0); }
            if(after<.3f) for(int i=0;i<3;i++) gait.Hold(i,gait.Foot[i],true);
            shift.y-=1.25f*heavy;rim+=Vector3.one*16*heavy;bulge+=Vector3.one*.35f*heavy;
        }

        // ------------------------------------------------------------------ the window
        void PoseWindow(in CibariusState s,double now)
        {
            lying=s.Mode==CibariusMode.Sag || s.Mode==CibariusMode.Window || s.Mode==CibariusMode.Rise;
            if(!lying) return;
            float since=(float)(now-s.ModeAt),t=Time.time,down=1;
            if(s.Mode==CibariusMode.Sag)
            {
                // It falls, and bounces once on its cord.
                float u=since/(CibariusArena.SagTime*.5f);down=u<1 ? u*u : 1-.16f*Mathf.Sin(Mathf.Clamp01((u-1)/.7f)*Mathf.PI);
                if(Hit(0,7,s.ModeAt+CibariusArena.SagTime*.5,now)) { Vector3 b=enemy.CibariusLowBell(s);CibariusAudio.At(CibariusAudio.Bell,b,1,.66f);arena?.Dust(b+Vector3.down,24,5);CibariusAudio.Shake(.1f,.3f,b,18);Jolt(1.2f,Toward(b)); }
            }
            else if(s.Mode==CibariusMode.Rise) down=1-Ease((since-CibariusArena.RiseTime*.35f)/(CibariusArena.RiseTime*.6f));
            int sector=Mathf.Min(s.WindowSector,(byte)2);Vector3 center=enemy.CibariusLowBell(s),toward=Toward(center);
            if(s.Cracked!=0)
            {
                Vector3 along=Quaternion.AngleAxis(22,Vector3.up)*CibariusArena.Direction(enemy.transform,sector);
                lowTilt=Quaternion.AngleAxis(90,Vector3.Cross(Vector3.down,along).normalized);lowTop=center-along*(rig.BellLength*.5f);
            }
            else { lowTilt=Quaternion.identity;lowTop=center+Vector3.up*(rig.BellLength*.5f); }
            lower=down;
            // He has sat down away from it, cap thrown back, breathing hard: the bell lies open.
            float breath=Mathf.Sin(t*3.1f);
            lean-=toward*(13+2*breath)*down;skew-=toward*13*down;shift-=toward*.7f*down;shift.y-=(.85f+.1f*breath)*down;
            for(int i=0;i<3;i++) rim[i]+=(i==sector^s.Cracked!=0 ? 16+3*breath : -15+2*breath)*down;trunk.y+=(30+8*breath)*down;cap.x-=10*down;
            glow[4]=2.6f+.6f*Mathf.Sin(t*5)+hitFlash*3;if(s.Cracked!=0) glow[4]*=.55f+.45f*Mathf.PerlinNoise(t*9,1);
            if(hitFlash>0) rattle=Mathf.Max(rattle,hitFlash*8);
        }
    }
}

using System;

namespace Astral.Core
{
    // The three anomalies of the Waste Chute: the rules of their fight that need no engine (AstralEnemy.Anomalies
    // runs them). Each has its own health bar; the three bars are kept close together, quarter by quarter.
    public enum AnomalyKind : byte { Bent, Watcher, Maw }

    // Who carries whose guard: one bit per anomaly (1 << kind).
    public struct AnomalyBalance
    {
        public bool Linked;      // the spread is wide: the healthiest lend their guard to the most wounded
        public byte Open;        // the healthiest: their weak spots are bare
        public byte Guarded;     // the most wounded: they take GuardShare of the damage
    }

    public static class AnomalyRules
    {
        public const int Phases=4,Count=3;
        public const float LinkAt=15,ReleaseAt=10,GuardShare=.2f,Last=.05f;
        const float Tie=.05f;

        // The health share a phase holds every bar at: 75%, 50%, 25%, 5%.
        public static float Floor(int phase) => phase>=Phases ? Last : 1-.25f*Math.Max(1,phase);

        // Health in percent. Linked past a spread of 15, released at 10 or less; everyone tied for the top is open
        // and everyone tied for the bottom is guarded.
        public static AnomalyBalance Balance(bool linked,float a,float b,float c)
        {
            float high=Math.Max(a,Math.Max(b,c)),low=Math.Min(a,Math.Min(b,c)),spread=high-low;
            var result=new AnomalyBalance{Linked=linked ? spread>ReleaseAt+1e-3f : spread>LinkAt+1e-3f};
            if(!result.Linked) return result;
            for(int i=0;i<Count;i++)
            {
                float v=i==0 ? a : i==1 ? b : c;
                if(v>=high-Tie) result.Open|=(byte)(1<<i);
                if(v<=low+Tie) result.Guarded|=(byte)(1<<i);
            }
            return result;
        }

        // How much of a hit reaches the bar: never past the phase's floor.
        public static float Clamp(float health,float cap,int phase,float amount) =>
            Math.Max(0,Math.Min(amount,health-cap*Floor(phase)));
        public static bool AtFloor(float health,float cap,int phase) => health<=cap*Floor(phase)+Math.Max(.01f,cap*1e-4f);

        public static int SeamsIn(int phase) => phase>=3 ? 2 : 1;
        // Charges a cycle gives: the third phase tears its two seams one by one.
        public static int ChargesIn(int phase) => phase==3 ? 2 : 1;

        // Lines the Watcher has for lighting the dark seams before the Maw runs anyway.
        public static int Volleys(int phase) => phase==1 ? 6 : phase==3 ? 7 : 5;

        // Does the charge (a band around from..to) cross the seam a..b? Flat coordinates.
        public static bool Crosses(float fx,float fz,float tx,float tz,float ax,float az,float bx,float bz,float half)
        {
            float dx=tx-fx,dz=tz-fz,length=(float)Math.Sqrt(dx*dx+dz*dz);
            if(length<1e-3f) return false;
            dx/=length;dz/=length;
            // The seam's ends in the charge's frame: along it and across it.
            float au=(ax-fx)*dx+(az-fz)*dz,av=(ax-fx)*-dz+(az-fz)*dx;
            float bu=(bx-fx)*dx+(bz-fz)*dz,bv=(bx-fx)*-dz+(bz-fz)*dx;
            // The part of the seam inside the band.
            float t0=0,t1=1;
            float dv=bv-av;
            if(Math.Abs(dv)<1e-4f) { if(Math.Abs(av)>half) return false; }
            else
            {
                float p=(-half-av)/dv,q=(half-av)/dv;
                t0=Math.Max(t0,Math.Min(p,q));t1=Math.Min(t1,Math.Max(p,q));
                if(t0>t1) return false;
            }
            float u0=au+(bu-au)*t0,u1=au+(bu-au)*t1;
            return Math.Max(u0,u1)>=0 && Math.Min(u0,u1)<=length;
        }
    }
}

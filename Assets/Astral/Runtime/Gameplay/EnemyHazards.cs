using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    // Short-lived enemy attack objects that outlive the attack state machine: straight bolts, lobbed blobs,
    // lingering clouds, delayed ground blasts, expanding shockwaves and breath cones. The server owns the
    // simulation and the damage (EnemyHazards); every client draws the same hazard from the same
    // replicated description and server clock (EnemyHazardVfx). Hazards keep going if their enemy dies.
    public enum HazardKind : byte { Bolt, Lob, Cloud, Blast, Wave, Cone }

    public struct EnemyHazard : INetworkSerializeByMemcpy
    {
        public HazardKind Kind;
        // The enemy archetype that made it: picks the palette and the look on clients.
        public byte Style;
        // Bolt: launch point and unit direction. Lob: launch point and landing (Target). Cloud/Blast/Wave: ground centre.
        // Cone: apex and unit direction.
        public Vector3 Origin,Direction,Target;
        // Server time the hazard starts (a bolt leaves, a lob is thrown, a marker appears, a cloud forms).
        public double At;
        // Bolt: life. Lob: flight time. Cloud: life. Blast: unused. Wave: expansion time. Cone: visual life.
        public float Duration;
        // Blast: time from the marker to the burst. Cloud: damage tick interval.
        public float Delay;
        // Bolt: hit radius. Lob/Blast/Cloud: damage radius. Wave: final radius. Cone: length.
        public float Radius;
        // Bolt: speed. Lob: arc height. Wave: ring width. Cone: full angle in degrees.
        public float Speed;
        // Bolt: splash radius on impact (0: none).
        public float Splash;
        // Per hit (per tick for a cloud).
        public float Damage;
        // Blasts of one volley (non-zero): a hero takes at most one of them.
        public uint Group;

        public double EndsAt => Kind switch
        {
            HazardKind.Blast => At+Delay,
            _ => At+Duration
        };
    }

    internal static class EnemyHazards
    {
        const int WorldMask=~(1<<2);
        const float PlayerRadius=.38f;

        sealed class Live
        {
            public EnemyHazard Hazard;
            public Vector3 Last;
            public bool Started,Done;
            public float PreviousRing;
            public SectorWorld World;
            public readonly HashSet<ulong> Struck=new HashSet<ulong>();
            public readonly Dictionary<ulong,double> NextTick=new Dictionary<ulong,double>();
        }
        static readonly List<Live> live=new List<Live>();
        static readonly RaycastHit[] hits=new RaycastHit[8];
        static AstralPlayer[] players=new AstralPlayer[0];
        // Volleys whose blasts hit only once per hero: (group, hero) -> when the volley's hit landed.
        static readonly Dictionary<(uint,ulong),double> groupHits=new Dictionary<(uint,ulong),double>();
        static readonly List<(uint,ulong)> staleGroupHits=new List<(uint,ulong)>();

        internal static int Count => live.Count;

        internal static void Add(EnemyHazard hazard)
        {
            live.Add(new Live{Hazard=hazard,Last=hazard.Origin,World=SectorWorld.Instance});
            Driver.Ensure();
        }
        internal static void Clear() { live.Clear();groupHits.Clear(); }

        static void Tick()
        {
            if(live.Count==0) return;
            var network=NetworkManager.Singleton;
            if(!network || !network.IsServer || !network.IsListening || !RunDirector.Instance || RunDirector.Ended(RunDirector.Instance.Phase.Value)) { live.Clear();return; }
            if(AstralSession.SimulationPaused) return;
            double now=network.ServerTime.Time;
            players=RunDirector.Players;
            for(int i=live.Count-1;i>=0;i--)
            {
                var h=live[i];
                if(h.Done || h.World!=SectorWorld.Instance || !h.World) { live.RemoveAt(i);continue; }
                if(now<h.Hazard.At) continue;
                switch(h.Hazard.Kind)
                {
                    case HazardKind.Bolt: TickBolt(h,now);break;
                    case HazardKind.Lob: if(now>=h.Hazard.At+h.Hazard.Duration) { DamageArea(h.Hazard.Target,h.Hazard.Radius,h.Hazard.Damage);h.Done=true; } break;
                    case HazardKind.Cloud: TickCloud(h,now);break;
                    case HazardKind.Blast: if(now>=h.Hazard.At+h.Hazard.Delay) { DamageArea(h.Hazard.Origin,h.Hazard.Radius,h.Hazard.Damage,h.Hazard.Group,now);h.Done=true; } break;
                    case HazardKind.Wave: TickWave(h,now);break;
                    case HazardKind.Cone: DamageCone(h.Hazard);h.Done=true;break;
                }
                if(h.Done) live.RemoveAt(i);
            }
            if(groupHits.Count>0)
            {
                staleGroupHits.Clear();
                foreach(var pair in groupHits) if(now-pair.Value>3) staleGroupHits.Add(pair.Key);
                foreach(var key in staleGroupHits) groupHits.Remove(key);
            }
        }

        internal static Vector3 BoltPosition(in EnemyHazard h,double now) => h.Origin+h.Direction*(h.Speed*Mathf.Max(0,(float)(now-h.At)));

        static void TickBolt(Live h,double now)
        {
            var b=h.Hazard;
            float age=(float)(now-b.At);
            Vector3 from=h.Started ? h.Last : b.Origin;
            Vector3 to=BoltPosition(b,Mathf.Min(age,b.Duration)+b.At);
            h.Started=true;
            Vector3 travel=to-from;float length=travel.magnitude;
            float stop=length;Vector3 impact=to;bool wall=false;
            if(length>1e-4f && TryWall(from,travel/length,length,Mathf.Min(.15f,b.Radius),out var hit))
            { stop=hit.distance;impact=hit.point;wall=true; }
            Vector3 end=length>1e-4f ? from+travel/length*stop : to;
            foreach(var player in players)
            {
                if(!player || player.Health.Value<=0) continue;
                Vector3 center=player.transform.position+Vector3.up*.9f;
                if(SegmentDistance(center,from,end)>b.Radius+PlayerRadius) continue;
                if(player.TryVelumProjectile(center)) { h.Done=true;return; }
                if(b.Splash>0) DamageArea(PredictGround(center),b.Splash,b.Damage);
                else player.ReceiveDamage(b.Damage,from);
                h.Done=true;return;
            }
            h.Last=end;
            if(wall) { if(b.Splash>0) DamageArea(impact,b.Splash,b.Damage);h.Done=true;return; }
            if(age>=b.Duration) { if(b.Splash>0) DamageArea(end,b.Splash,b.Damage);h.Done=true; }
        }

        // The nearest solid surface along a path. Characters (players, enemies) are not walls.
        internal static bool TryWall(Vector3 from,Vector3 direction,float length,float radius,out RaycastHit wall)
        {
            wall=default;float best=float.PositiveInfinity;
            int count=Physics.SphereCastNonAlloc(from,radius,direction,hits,length,WorldMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.distance<=0 && hit.point==Vector3.zero) continue;   // started inside: not a wall in front
                if(hit.collider.GetComponentInParent<AstralPlayer>() || hit.collider.GetComponentInParent<AstralEnemy>()) continue;
                if(hit.distance<best) { best=hit.distance;wall=hit; }
            }
            return best<float.PositiveInfinity;
        }

        static void TickCloud(Live h,double now)
        {
            var c=h.Hazard;
            if(now>=c.At+c.Duration) { h.Done=true;return; }
            foreach(var player in players)
            {
                if(!player || player.Health.Value<=0) continue;
                Vector3 feet=player.transform.position;
                Vector3 delta=feet-c.Origin;
                bool inside=new Vector2(delta.x,delta.z).magnitude<=c.Radius+.2f && delta.y>-1.2f && delta.y<2.6f;
                ulong id=player.NetworkObjectId;
                if(!inside) { h.NextTick.Remove(id);continue; }
                // Stepping in gives a short beat before the first tick; staying keeps ticking.
                if(!h.NextTick.TryGetValue(id,out double next)) { h.NextTick[id]=now+.25;continue; }
                if(now<next) continue;
                h.NextTick[id]=now+Mathf.Max(.2f,c.Delay);
                player.ReceiveDamage(c.Damage,c.Origin);
            }
        }

        static void TickWave(Live h,double now)
        {
            var w=h.Hazard;
            float progress=Mathf.Clamp01((float)(now-w.At)/Mathf.Max(.05f,w.Duration));
            float ring=w.Radius*progress,previous=h.PreviousRing,half=w.Speed*.5f+PlayerRadius;
            foreach(var player in players)
            {
                if(!player || player.Health.Value<=0 || h.Struck.Contains(player.NetworkObjectId)) continue;
                Vector3 feet=player.transform.position;
                Vector3 delta=feet-w.Origin;
                float distance=new Vector2(delta.x,delta.z).magnitude;
                if(distance<previous-half || distance>ring+half) continue;
                // The wave runs along the ground: a jump clears it.
                float ground=h.World.HeightAt(feet);
                if(feet.y-ground>.55f || Mathf.Abs(feet.y-w.Origin.y)>2.2f) continue;
                h.Struck.Add(player.NetworkObjectId);
                player.ReceiveDamage(w.Damage,w.Origin);
            }
            h.PreviousRing=ring;
            if(progress>=1) h.Done=true;
        }

        static void DamageCone(in EnemyHazard c)
        {
            Vector3 forward=new Vector3(c.Direction.x,0,c.Direction.z);
            foreach(var player in players)
            {
                if(!player || player.Health.Value<=0) continue;
                Vector3 center=player.transform.position+Vector3.up*.9f;
                Vector3 delta=center-c.Origin;
                Vector3 flat=new Vector3(delta.x,0,delta.z);
                if(flat.magnitude>c.Radius+PlayerRadius || Mathf.Abs(delta.y)>2.4f) continue;
                if(flat.sqrMagnitude>.25f && Vector3.Angle(forward,flat)>c.Speed*.5f) continue;
                if(Physics.Linecast(c.Origin,center,WorldMask,QueryTriggerInteraction.Ignore)) continue;
                player.ReceiveDamage(c.Damage,c.Origin);
            }
        }

        static void DamageArea(Vector3 point,float radius,float damage,uint group=0,double now=0)
        {
            foreach(var player in players)
            {
                if(!player || player.Health.Value<=0) continue;
                if(group!=0 && groupHits.ContainsKey((group,player.NetworkObjectId))) continue;
                Vector3 feet=player.transform.position;
                Vector3 delta=feet-point;
                if(new Vector2(delta.x,delta.z).magnitude>radius+PlayerRadius) continue;
                if(Mathf.Abs(delta.y)>Mathf.Max(2.2f,radius*.8f)) continue;
                if(Physics.Linecast(point+Vector3.up*.4f,feet+Vector3.up*.8f,WorldMask,QueryTriggerInteraction.Ignore)) continue;
                if(group!=0) groupHits[(group,player.NetworkObjectId)]=now;
                player.ReceiveDamage(damage,point);
            }
        }

        static Vector3 PredictGround(Vector3 point) => SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point) : point;

        static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
        { var ab=b-a;return Vector3.Distance(p,a+ab*Mathf.Clamp01(Vector3.Dot(p-a,ab)/Mathf.Max(.0001f,ab.sqrMagnitude))); }

        sealed class Driver : MonoBehaviour
        {
            static Driver instance;
            internal static void Ensure()
            {
                if(instance) return;
                var go=new GameObject("Enemy hazards (server)"){hideFlags=HideFlags.HideInHierarchy};
                DontDestroyOnLoad(go);instance=go.AddComponent<Driver>();
            }
            void Update() => Tick();
        }
    }
}

using System;
using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public enum ImprintBranch : byte { None, Threshold, Decoy }
    public enum ImprintMarkKind : byte { Seal, Line, Gate, Decoy, Backup }

    // One marker on the ground, replicated to the whole squad. The server owns the list.
    // Seal: State 0 waiting, 1 triggered. Gate: State 0 waiting for a partner, 1 paired (Partner = other Id).
    public struct ImprintMark : INetworkSerializable, IEquatable<ImprintMark>
    {
        public int Id, Partner;
        public ImprintMarkKind Kind;
        public byte State;
        public Vector3 Position, Direction;
        public double Began, Ends;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T:IReaderWriter
        {
            s.SerializeValue(ref Id);s.SerializeValue(ref Partner);s.SerializeValue(ref Kind);s.SerializeValue(ref State);
            s.SerializeValue(ref Position);s.SerializeValue(ref Direction);s.SerializeValue(ref Began);s.SerializeValue(ref Ends);
        }
        public bool Equals(ImprintMark o) => Id==o.Id && Partner==o.Partner && Kind==o.Kind && State==o.State &&
            Position==o.Position && Direction==o.Direction && Began==o.Began && Ends==o.Ends;
        public override bool Equals(object obj) => obj is ImprintMark o && Equals(o);
        public override int GetHashCode() => Id*397^(int)Kind;
    }

    // Печатник · работа с пространством (Docs/Concepts/Weapons/Firearm-And-Arsenal-v1/DESIGN.md).
    // ЛКМ ставит печать на всех ступенях; ПКМ на II–III — линия Порога / парный Переход или Муляж / Маскарад.
    public sealed partial class AstralPlayer
    {
        public NetworkList<ImprintMark> ImprintMarks;
        public readonly NetworkVariable<ImprintBranch> ImprintPath=new NetworkVariable<ImprintBranch>();
        public readonly NetworkVariable<double> HasteUntil=new NetworkVariable<double>();
        public readonly NetworkVariable<double> ImprintReadyAt=new NetworkVariable<double>();
        // Passage: the first gate waiting for its partner. Masquerade: the chain end while a backup can still be marked.
        public readonly NetworkVariable<double> ImprintOpenUntil=new NetworkVariable<double>();

        public static readonly DamageFormula SealFormula=new DamageFormula(12,gravis:.5f,lux:.5f);
        const int ImprintBranchCode=-7;
        const int ImprintWorldMask=~(1<<2);
        ImprintAsset imprintDefinition;
        public ImprintAsset ImprintSpec
        {
            get
            {
                if(!imprintDefinition) imprintDefinition=Catalog.Weapon(WeaponForm.Imprint) as ImprintAsset;
                return imprintDefinition;
            }
        }
        public bool HasImprint => Form.Value==WeaponForm.Imprint && Evolution.Value>=1;
        public bool ImprintPassage => HasImprint && ImprintPath.Value==ImprintBranch.Threshold && Evolution.Value>=3;
        public bool ImprintMasquerade => HasImprint && ImprintPath.Value==ImprintBranch.Decoy && Evolution.Value>=3;
        public float ImprintHasteFactor => HasteUntil.Value>CombatTime ? 1+(ImprintSpec ? ImprintSpec.HasteBonus : .25f) : 1;

        public static string ImprintStageLabel(int tier,ImprintBranch branch) =>
            tier<=1 || branch==ImprintBranch.None ? "I · Печатник" :
            branch==ImprintBranch.Threshold ? (tier>=3 ? "III · Переход" : "II · Порог") : (tier>=3 ? "III · Маскарад" : "II · Муляж");
        public string ImprintLabel => ImprintStageLabel(Evolution.Value,ImprintPath.Value);
        public string ImprintSecondaryHint => Evolution.Value<2 ? "ПКМ — блок." :
            ImprintPath.Value==ImprintBranch.Threshold
                ? (Evolution.Value>=3 ? "ПКМ дважды — парный проход до 7 м. E у печати — перенос." : "ПКМ — линия: союзник при пересечении +25% скорости.")
                : (Evolution.Value>=3 ? "ПКМ — муляж, второй ПКМ — запасной в 4 м." : "ПКМ — муляж: два ближайших врага бьют по нему.");

        public void ChooseImprintBranch(ImprintBranch branch) => EvolveServerRpc(ImprintBranchCode,(int)branch);

        // ---------------------------------------------------------------- input (owner)
        void ReadImprintInput()
        {
            var spec=ImprintSpec;if(!spec) return;
            if(Input.GetMouseButton(0) && Time.time>=nextAttack)
            {
                nextAttack=Time.time+spec.Interval/((1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint)*PlanetOrdinaryRate);
                Vector3 point=ImprintAimPoint(spec.SealRange);
                if(heroVisual) heroVisual.WeaponGesture(point-transform.position,-3.5f,.14f);
                ApplyFormWeight(point-transform.position,false);
                ImprintSealServerRpc(point);
            }
            if(Input.GetMouseButtonDown(1))
            {
                if(Evolution.Value<2 || ImprintPath.Value==ImprintBranch.None) { GuardServerRpc();return; }
                float range=ImprintPath.Value==ImprintBranch.Threshold ? (Evolution.Value>=3 ? spec.GateRange : spec.LineRange) :
                    ImprintOpenUntil.Value>CombatTime && Evolution.Value>=3 ? spec.DecoyRange+spec.BackupRange : spec.DecoyRange;
                ImprintSecondaryServerRpc(ImprintAimPoint(range),orbitCamera ? orbitCamera.Forward : transform.forward);
            }
        }
        // The ground under the reticle, clamped to the reach of the stage. Runs on the owner;
        // the server repeats the range and ground checks.
        Vector3 ImprintAimPoint(float range)
        {
            var camera=orbitCamera ? orbitCamera.GetComponent<Camera>() : Camera.main;
            Vector3 hero=transform.position;
            Vector3 forward=orbitCamera ? orbitCamera.Forward : transform.forward;forward.y=0;
            if(forward.sqrMagnitude<.01f) forward=transform.forward;
            forward.Normalize();
            Vector3 point=hero+forward*range;
            if(camera)
            {
                var ray=camera.ViewportPointToRay(new Vector3(.5f,.5f));
                if(Physics.Raycast(ray,out var hit,80,ImprintWorldMask,QueryTriggerInteraction.Ignore)) point=hit.point;
                else point=ray.GetPoint(Vector3.Distance(camera.transform.position,hero)+range);
            }
            return ImprintClamp(hero,point,range);
        }
        static Vector3 ImprintClamp(Vector3 hero,Vector3 point,float range)
        {
            Vector3 flat=point-hero;flat.y=0;
            flat=Vector3.ClampMagnitude(flat,range);
            return ImprintGround(hero+flat,hero.y);
        }
        static Vector3 ImprintGround(Vector3 point,float reference)
        {
            float top=Mathf.Max(point.y,reference)+2.5f;
            if(Physics.Raycast(new Vector3(point.x,top,point.z),Vector3.down,out var hit,top-Mathf.Min(point.y,reference)+6,ImprintWorldMask,QueryTriggerInteraction.Ignore))
                return hit.point;
            return SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(point) : point;
        }
        bool ImprintVisible(Vector3 point) =>
            !Physics.Linecast(transform.position+Vector3.up*1.1f,point+Vector3.up*.45f,ImprintWorldMask,QueryTriggerInteraction.Ignore);

        // ---------------------------------------------------------------- server: placement
        float serverNextSeal;
        int imprintMarkIds;
        int pendingGate,chainDecoy;
        double chainEnds;
        readonly Dictionary<int,HashSet<ulong>> gateUsers=new Dictionary<int,HashSet<ulong>>();
        readonly Dictionary<int,Dictionary<ulong,float>> lineSides=new Dictionary<int,Dictionary<ulong,float>>();
        readonly Dictionary<int,HashSet<ulong>> lineCrossed=new Dictionary<int,HashSet<ulong>>();
        readonly Dictionary<int,List<ulong>> decoyLured=new Dictionary<int,List<ulong>>();
        readonly HashSet<(int,ulong)> decoyCommitted=new HashSet<(int,ulong)>();
        readonly Dictionary<int,PlanetAttack> sealPlanetAttacks=new Dictionary<int,PlanetAttack>();

        bool ImprintServerReady(Vector3 point)
        {
            return HasImprint && ImprintSpec && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value) &&
                float.IsFinite(point.x) && float.IsFinite(point.y) && float.IsFinite(point.z);
        }
        int NewImprintId() => ++imprintMarkIds+(int)OwnerClientId*1000000;
        int MarkIndex(int id) { for(int i=0;i<ImprintMarks.Count;i++) if(ImprintMarks[i].Id==id) return i;return -1; }
        void RemoveMarks(ImprintMarkKind kind)
        {
            for(int i=ImprintMarks.Count-1;i>=0;i--) if(ImprintMarks[i].Kind==kind) ForgetMark(i);
        }
        void ForgetMark(int index)
        {
            int id=ImprintMarks[index].Id;
            gateUsers.Remove(id);lineSides.Remove(id);lineCrossed.Remove(id);decoyLured.Remove(id);
            sealPlanetAttacks.Remove(id);
            decoyCommitted.RemoveWhere(c=>c.Item1==id);
            ImprintMarks.RemoveAt(index);
        }

        [ServerRpc] void ImprintSealServerRpc(Vector3 point)
        {
            var spec=ImprintSpec;
            if(!ImprintServerReady(point) || Time.time<serverNextSeal) return;
            serverNextSeal=Time.time+spec.Interval/((1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint)*PlanetOrdinaryRate)-.05f;
            point=ImprintClamp(transform.position,point,spec.SealRange);
            // Markers of one stage from one player are replaced on a new placement.
            RemoveMarks(ImprintMarkKind.Seal);
            double now=CombatTime;
            int id=NewImprintId();
            ImprintMarks.Add(new ImprintMark{Id=id,Kind=ImprintMarkKind.Seal,Position=point,Direction=transform.forward,Began=now,Ends=now+spec.SealLifetime});
            sealPlanetAttacks[id]=BeginPlanetAttack(false,point-transform.position);
            MarkAction();
            PlayerSoundClientRpc(GameSound.Inventory,point);
        }

        [ServerRpc] void ImprintSecondaryServerRpc(Vector3 point,Vector3 facing)
        {
            var spec=ImprintSpec;
            if(!ImprintServerReady(point) || Evolution.Value<2) return;
            double now=CombatTime;
            if(ImprintPath.Value==ImprintBranch.Threshold)
            {
                if(Evolution.Value>=3) PlaceGate(spec,point,now);
                else PlaceLine(spec,point,facing,now);
            }
            else if(ImprintPath.Value==ImprintBranch.Decoy) PlaceDecoy(spec,point,now);
        }

        void PlaceLine(ImprintAsset spec,Vector3 point,Vector3 facing,double now)
        {
            if(now<ImprintReadyAt.Value || Flow.Value<spec.LineCost) return;
            point=ImprintClamp(transform.position,point,spec.LineRange);
            facing.y=0;if(facing.sqrMagnitude<.01f) facing=transform.forward;
            Flow.Value-=spec.LineCost;ImprintReadyAt.Value=now+spec.LineCooldown;
            BeginPlanetAttack(true,facing,spec.LineCost);
            RemoveMarks(ImprintMarkKind.Line);
            ImprintMarks.Add(new ImprintMark{Id=NewImprintId(),Kind=ImprintMarkKind.Line,Position=point,Direction=facing.normalized,Began=now,Ends=now+spec.LineLifetime});
            MarkAction();EffectClientRpc(point+Vector3.up*.3f,new Color(.45f,.7f,1),1);
        }

        void PlaceGate(ImprintAsset spec,Vector3 point,double now)
        {
            int first=pendingGate!=0 && ImprintOpenUntil.Value>now ? MarkIndex(pendingGate) : -1;
            if(first<0)
            {
                if(now<ImprintReadyAt.Value || Flow.Value<spec.GateCost) return;
                point=ImprintClamp(transform.position,point,spec.GateRange);
                if(!ImprintVisible(point)) return;
                RemoveMarks(ImprintMarkKind.Gate);
                pendingGate=NewImprintId();ImprintOpenUntil.Value=now+spec.GatePairWindow;
                ImprintMarks.Add(new ImprintMark{Id=pendingGate,Kind=ImprintMarkKind.Gate,Position=point,Began=now,Ends=now+spec.GatePairWindow});
                MarkAction();EffectClientRpc(point+Vector3.up*.4f,new Color(.35f,.85f,.95f),.8f);
                return;
            }
            var a=ImprintMarks[first];
            point=ImprintClamp(transform.position,point,spec.GateRange);
            // The second point: visible, within 7 m of the first and on the same reachable ground.
            Vector3 span=point-a.Position;span.y=0;
            if(span.magnitude>spec.GateRange) point=ImprintGround(a.Position+Vector3.ClampMagnitude(span,spec.GateRange),a.Position.y);
            if(!ImprintVisible(point) || Mathf.Abs(point.y-a.Position.y)>3.5f || Vector3.Distance(point,a.Position)<1.2f) return;
            if(Flow.Value<spec.GateCost) return;
            Flow.Value-=spec.GateCost;ImprintReadyAt.Value=now+spec.GateCooldown;ImprintOpenUntil.Value=0;
            BeginPlanetAttack(true,span,spec.GateCost);
            int second=NewImprintId();
            a.Partner=second;a.State=1;a.Began=now;a.Ends=now+spec.GateLifetime;ImprintMarks[first]=a;
            ImprintMarks.Add(new ImprintMark{Id=second,Partner=a.Id,State=1,Kind=ImprintMarkKind.Gate,Position=point,Began=now,Ends=now+spec.GateLifetime});
            gateUsers[Mathf.Min(a.Id,second)]=new HashSet<ulong>();
            pendingGate=0;
            MarkAction();EffectClientRpc(point+Vector3.up*.4f,new Color(.35f,.85f,.95f),1.2f);
        }

        void PlaceDecoy(ImprintAsset spec,Vector3 point,double now)
        {
            bool masquerade=Evolution.Value>=3;
            int live=chainDecoy!=0 ? MarkIndex(chainDecoy) : -1;
            if(masquerade && live>=0 && now<chainEnds && ImprintOpenUntil.Value>now)
            {
                // Second ПКМ: the backup mask, within 4 m of the first decoy. Free inside the chain.
                Vector3 origin=ImprintMarks[live].Position;
                Vector3 offset=point-origin;offset.y=0;
                point=ImprintGround(origin+Vector3.ClampMagnitude(offset,spec.BackupRange),origin.y);
                RemoveMarks(ImprintMarkKind.Backup);
                ImprintMarks.Add(new ImprintMark{Id=NewImprintId(),Kind=ImprintMarkKind.Backup,Position=point,Began=now,Ends=chainEnds});
                ImprintOpenUntil.Value=0;
                MarkAction();EffectClientRpc(point+Vector3.up*.6f,new Color(.95f,.62f,.85f),.8f);
                return;
            }
            float cost=masquerade ? spec.MasqueradeCost : spec.DecoyCost;
            if(now<ImprintReadyAt.Value || Flow.Value<cost) return;
            point=ImprintClamp(transform.position,point,spec.DecoyRange);
            Flow.Value-=cost;ImprintReadyAt.Value=now+(masquerade ? spec.MasqueradeCooldown : spec.DecoyCooldown);
            BeginPlanetAttack(true,point-transform.position,cost);
            RemoveMarks(ImprintMarkKind.Decoy);RemoveMarks(ImprintMarkKind.Backup);
            chainEnds=now+(masquerade ? spec.ChainLifetime : spec.DecoyLifetime);
            ImprintOpenUntil.Value=masquerade ? chainEnds : 0;
            chainDecoy=SpawnDecoy(spec,point,now,Math.Min(now+spec.DecoyLifetime,chainEnds));
            MarkAction();
        }

        int SpawnDecoy(ImprintAsset spec,Vector3 point,double now,double ends)
        {
            int id=NewImprintId();
            ImprintMarks.Add(new ImprintMark{Id=id,Kind=ImprintMarkKind.Decoy,Position=point,Direction=transform.forward,Began=now,Ends=ends});
            // The two nearest ordinary enemies within 3 m may aim their next attack at it.
            var near=new List<(float Distance,ulong Id)>();
            foreach(var enemy in AstralEnemy.Snapshot)
                if(enemy && enemy.CanBeLured && FlatDistance(enemy.transform.position,point)<=spec.DecoyLure)
                    near.Add((FlatDistance(enemy.transform.position,point),enemy.NetworkObjectId));
            near.Sort((a,b)=>a.Distance.CompareTo(b.Distance));
            var lured=new List<ulong>();
            for(int i=0;i<near.Count && lured.Count<2;i++) lured.Add(near[i].Id);
            decoyLured[id]=lured;
            EffectClientRpc(point+Vector3.up*.9f,new Color(1,.6f,.35f),1);
            return id;
        }
        static float FlatDistance(Vector3 a,Vector3 b) { a.y=b.y=0;return Vector3.Distance(a,b); }

        // ---------------------------------------------------------------- server: decoys and enemies
        // Called by an enemy that is choosing its next attack. Bosses never reach here.
        internal static bool TryImprintLure(AstralEnemy enemy,out Vector3 point,out AstralPlayer owner,out int decoy)
        {
            point=default;owner=null;decoy=0;
            foreach(var player in RunDirector.Players)
            {
                if(!player || !player.IsSpawned || player.ImprintMarks==null) continue;
                var spec=player.ImprintSpec;if(!spec) continue;
                double now=player.CombatTime;
                for(int i=0;i<player.ImprintMarks.Count;i++)
                {
                    var mark=player.ImprintMarks[i];
                    if(mark.Kind!=ImprintMarkKind.Decoy || now>=mark.Ends) continue;
                    if(FlatDistance(enemy.transform.position,mark.Position)>spec.DecoyLure+.5f) continue;
                    if(!player.decoyLured.TryGetValue(mark.Id,out var lured)) continue;
                    if(!lured.Contains(enemy.NetworkObjectId))
                    {
                        // A slot left empty at placement is taken by the next enemy to step close.
                        if(lured.Count>=2 || FlatDistance(enemy.transform.position,mark.Position)>spec.DecoyLure) continue;
                        lured.Add(enemy.NetworkObjectId);
                    }
                    if(player.decoyCommitted.Contains((mark.Id,enemy.NetworkObjectId))) continue;
                    point=mark.Position;owner=player;decoy=mark.Id;return true;
                }
            }
            return false;
        }
        internal void CommitImprintLure(int decoy,AstralEnemy enemy) => decoyCommitted.Add((decoy,enemy.NetworkObjectId));

        // A lured attack reached the decoy: it breaks. A Masquerade backup takes its place once.
        internal void StrikeImprintDecoy(int decoy)
        {
            if(!IsServer) return;
            int index=MarkIndex(decoy);if(index<0) return;
            var mark=ImprintMarks[index];
            double now=CombatTime;
            EffectClientRpc(mark.Position+Vector3.up*.9f,new Color(1,.55f,.4f),1.3f);
            ForgetMark(index);
            if(decoy!=chainDecoy) return;
            chainDecoy=0;
            int backup=-1;
            for(int i=0;i<ImprintMarks.Count;i++) if(ImprintMarks[i].Kind==ImprintMarkKind.Backup) backup=i;
            if(backup<0 || now>=chainEnds || !ImprintSpec) return;
            Vector3 point=ImprintMarks[backup].Position;
            ForgetMark(backup);
            ImprintOpenUntil.Value=0;
            // A new decoy: enemies have to pick their direction again.
            chainDecoy=SpawnDecoy(ImprintSpec,point,now,chainEnds);
        }

        // ---------------------------------------------------------------- server: tick
        void TickImprint()
        {
            if(ImprintMarks==null || ImprintMarks.Count==0) return;
            var spec=ImprintSpec;
            double now=CombatTime;
            for(int i=ImprintMarks.Count-1;i>=0;i--)
            {
                var mark=ImprintMarks[i];
                if(now>=mark.Ends || !spec || Form.Value!=WeaponForm.Imprint)
                {
                    if(mark.Id==pendingGate) { pendingGate=0;ImprintOpenUntil.Value=0; }
                    ForgetMark(i);continue;
                }
                if(mark.Kind==ImprintMarkKind.Seal && mark.State==0 && now>=mark.Began+spec.SealArming) TriggerSeal(spec,i,mark,now);
                else if(mark.Kind==ImprintMarkKind.Line) TickLine(spec,mark,now);
            }
        }
        void TriggerSeal(ImprintAsset spec,int index,ImprintMark mark,double now)
        {
            AstralEnemy victim=null;float best=float.MaxValue;
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy || !enemy.IsSpawned || enemy.Health.Value<=0) continue;
                float reach=spec.SealRadius+enemy.Spec.BodySize*.25f;
                float distance=FlatDistance(enemy.transform.position,mark.Position);
                if(distance>reach || Mathf.Abs(enemy.transform.position.y-mark.Position.y)>2.2f || distance>=best) continue;
                victim=enemy;best=distance;
            }
            if(!victim) return;
            float damage=SealFormula.Evaluate(Stats);
            mark.State=1;mark.Ends=now+.45f;ImprintMarks[index]=mark;
            ImprintBurstClientRpc(mark.Position,spec.SealRadius);
            sealPlanetAttacks.TryGetValue(mark.Id,out var planetAttack);
            if(victim.TakeWeaponDamage(damage,this,DamageMove.Seal,mark.Position,planetAttack,victim.CombatCenter)>0)
            {
                Flow.Value=Mathf.Min(MaxFlow,Flow.Value+3);
            }
        }
        void TickLine(ImprintAsset spec,ImprintMark mark,double now)
        {
            if(!lineSides.TryGetValue(mark.Id,out var sides)) lineSides[mark.Id]=sides=new Dictionary<ulong,float>();
            if(!lineCrossed.TryGetValue(mark.Id,out var crossed)) lineCrossed[mark.Id]=crossed=new HashSet<ulong>();
            Vector3 across=Vector3.Cross(Vector3.up,mark.Direction);
            foreach(var player in RunDirector.Players)
            {
                if(!player || player.Health.Value<=0) continue;
                Vector3 delta=player.transform.position-mark.Position;
                float side=Vector3.Dot(delta,mark.Direction),along=Vector3.Dot(delta,across);
                ulong id=player.NetworkObjectId;
                bool onLine=Mathf.Abs(along)<=spec.LineLength*.5f+.4f && Mathf.Abs(delta.y)<2.5f;
                if(sides.TryGetValue(id,out float previous) && onLine && !crossed.Contains(id) &&
                    (Mathf.Sign(previous)!=Mathf.Sign(side) || Mathf.Abs(side)<.25f))
                {
                    crossed.Add(id);
                    player.HasteUntil.Value=now+spec.HasteSeconds;
                    player.EffectClientRpc(player.transform.position+Vector3.up*.5f,new Color(.45f,.8f,1),.9f);
                }
                sides[id]=Mathf.Abs(side)<.01f ? .01f : side;
            }
        }

        // ---------------------------------------------------------------- passage
        public bool NearImprintGate(out AstralPlayer owner,out int gate)
        {
            owner=null;gate=0;float best=1.9f;
            foreach(var player in RunDirector.Players)
            {
                if(!player || player.ImprintMarks==null) continue;
                foreach(var mark in player.ImprintMarks)
                {
                    if(mark.Kind!=ImprintMarkKind.Gate || mark.State!=1) continue;
                    float distance=Vector3.Distance(mark.Position,transform.position);
                    if(distance<best) { best=distance;owner=player;gate=mark.Id; }
                }
            }
            return owner;
        }
        [ServerRpc] void UseImprintGateServerRpc(ulong ownerObject,int gate)
        {
            if(Health.Value<=0 || !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(ownerObject,out var found)) return;
            var owner=found.GetComponent<AstralPlayer>();if(!owner) return;
            owner.PassGate(this,gate);
        }
        void PassGate(AstralPlayer traveller,int gate)
        {
            int index=MarkIndex(gate);if(index<0) return;
            var mark=ImprintMarks[index];
            if(mark.State!=1 || Vector3.Distance(mark.Position,traveller.transform.position)>2.4f) return;
            int other=MarkIndex(mark.Partner);if(other<0) return;
            var key=Mathf.Min(mark.Id,mark.Partner);
            if(!gateUsers.TryGetValue(key,out var used)) gateUsers[key]=used=new HashSet<ulong>();
            if(!used.Add(traveller.NetworkObjectId)) return;      // each player passes once
            Vector3 exit=ImprintMarks[other].Position+Vector3.up*.08f;
            traveller.MarkAction();
            traveller.TeleportOwnerClientRpc(exit);
            ImprintBurstClientRpc(mark.Position,.9f);ImprintBurstClientRpc(exit,.9f);
        }

        [ClientRpc] void ImprintBurstClientRpc(Vector3 point,float radius)
        {
            Color tint=new Color(.74f,.5f,1);
            if(!IsOwner) tint.a*=Catalog.FriendlyEffectOpacity;
            AttackImpactVfx.Shock(point,radius,tint);
            CosmicVisuals.Burst(point+Vector3.up*.3f,tint,radius*.8f);
        }

        void ResetImprint()
        {
            if(!IsServer || ImprintMarks==null) return;
            while(ImprintMarks.Count>0) ForgetMark(ImprintMarks.Count-1);
            pendingGate=chainDecoy=0;ImprintOpenUntil.Value=0;ImprintReadyAt.Value=0;serverNextSeal=0;
        }

        public bool TryAdminEquipImprint(int tier,ImprintBranch branch,out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции.";return false; }
            if(!ImprintSpec || tier<1 || tier>3 || tier>1 && branch==ImprintBranch.None) { message="Эта ступень Печатника недоступна.";return false; }
            if(Form.Value==WeaponForm.Heavy) CancelHammerCombat();
            if(HasSword) ResetSwordCombat();
            ResetImprint();
            Technique.Value=WeaponTechnique.Strike;
            Form.Value=WeaponForm.Imprint;
            ImprintPath.Value=tier>1 ? branch : ImprintBranch.None;
            Evolution.Value=tier;
            serverNextAttack=0;
            message="Экипировано: "+ImprintStageLabel(tier,ImprintPath.Value)+". Закрой F1 для боя.";
            return true;
        }
    }
}

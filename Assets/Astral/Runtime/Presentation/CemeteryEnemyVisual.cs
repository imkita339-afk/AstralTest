using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Presents replicated phases and actual root displacement. Never edits damage or the collider.
    public sealed class CemeteryEnemyVisual : MonoBehaviour
    {
        static readonly Dictionary<string,GameObject> Prefabs=new Dictionary<string,GameObject>();
        Transform visualRoot;
        CohesiveSlimeVisual slime;
        CemeterySlimeSwarmVisual swarmVisual;
        DyingStarVisual star;
        CemeteryCubeVisual cube;
        EnemyArchetype archetype;
        EnemyAttackPhase previousPhase;
        Vector3 previousWorld,starVelocity;
        float size,hover,kick;
        bool phaseKnown;
        public CohesiveSlimeVisual Slime => slime;
        public CemeteryCubeVisual Cube => cube;
        public DyingStarVisual Star => star;
        internal Transform ImpactBody(int clot) => clot<0 ? visualRoot : swarmVisual ? swarmVisual.ClotBody(clot) : null;

        public bool Configure(EnemyArchetype kind,float bodySize,float hoverHeight)
        {
            string id=kind==EnemyArchetype.FlyingStar ? "flying-star" : kind==EnemyArchetype.EnergyCube ? "energy-cube" : kind==EnemyArchetype.StarSlime ? "star-slime" : null;
            if(id==null) { Clear();return false; }
            size=bodySize;hover=hoverHeight;
            if(visualRoot && archetype==kind) { ResetRoot();return true; }
            Clear();archetype=kind;
            GameObject prefab=null;
            if(kind==EnemyArchetype.EnergyCube && !Prefabs.TryGetValue(id,out prefab))
            {
                prefab=Resources.Load<GameObject>("CemeteryEnemies/"+id);
                if(prefab) Prefabs[id]=prefab;
            }
            if((kind==EnemyArchetype.EnergyCube && !prefab) || !CemeteryPolishGeometry.Material("LaserEnergy"))
            { Debug.LogError("Missing cemetery polish package: "+id,this);return false; }
            visualRoot=new GameObject("Living cemetery - "+id){layer=2}.transform;visualRoot.SetParent(transform,false);ResetRoot();
            if(kind==EnemyArchetype.StarSlime) {slime=visualRoot.gameObject.AddComponent<CohesiveSlimeVisual>();swarmVisual=visualRoot.gameObject.AddComponent<CemeterySlimeSwarmVisual>();swarmVisual.Initialize(slime);}
            else if(kind==EnemyArchetype.EnergyCube) { cube=visualRoot.gameObject.AddComponent<CemeteryCubeVisual>();cube.Initialize(prefab); }
            else { star=visualRoot.gameObject.AddComponent<DyingStarVisual>();star.Initialize(); }
            previousWorld=transform.position;starVelocity=Vector3.zero;kick=0;phaseKnown=false;
            return true;
        }
        void ResetRoot()
        {
            visualRoot.localPosition=Vector3.up*hover;
            if(archetype==EnemyArchetype.StarSlime) visualRoot.rotation=Quaternion.identity;
            else visualRoot.localRotation=Quaternion.identity;
            visualRoot.localScale=(archetype==EnemyArchetype.StarSlime ? new Vector3(1.14f,.87f,1.17f) : Vector3.one)*size;
        }
        public void Present(EnemyAttackState state,double now,float windup,float travelTime,CemeteryLaserState shot=default,SlimeSwarmState swarm=default)
        {
            if(!visualRoot) return;
            float dt=Mathf.Min(Time.deltaTime,.1f);
            Vector3 displacement=transform.position-previousWorld;previousWorld=transform.position;
            if(phaseKnown && previousPhase!=state.Phase && state.Phase==EnemyAttackPhase.Recovery &&
                (previousPhase==EnemyAttackPhase.Windup || previousPhase==EnemyAttackPhase.Executing)) kick=1;
            previousPhase=state.Phase;phaseKnown=true;kick=Mathf.Max(0,kick-dt*3.1f);
            float chargeTime=star && state.CemeteryShot>1 ? AstralEnemy.CemeteryFollowupWindup : windup;
            float charge=state.Phase==EnemyAttackPhase.Windup ? Mathf.Clamp01(1-(float)(state.At-now)/Mathf.Max(.01f,chargeTime)) : 0;
            charge=charge*charge*(3-2*charge);
            bool executing=state.Phase==EnemyAttackPhase.Executing;
            float execute=executing ? Mathf.Clamp01((float)(now-state.At)/Mathf.Max(.01f,travelTime)) : 0;
            bool reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            ResetRoot();
            if(swarmVisual)
            {
                var enemy=GetComponent<AstralEnemy>();
                Vector3 velocity=displacement.sqrMagnitude<9
                    ? visualRoot.InverseTransformVector(displacement)/Mathf.Max(.001f,Time.deltaTime) : Vector3.zero;
                swarmVisual.Present(swarm,now,dt,velocity,charge,kick,reduced,enemy ? enemy.SlimeClotAttackRadius : 1.4f);
            }
            if(star)
            {
                Vector3 velocity=displacement.sqrMagnitude<9
                    ? transform.InverseTransformDirection(displacement)/Mathf.Max(.001f,Time.deltaTime) : Vector3.zero;
                starVelocity=Vector3.Lerp(starVelocity,Vector3.ClampMagnitude(velocity,9),1-Mathf.Exp(-12*dt));
                star.Present(dt,starVelocity,charge,kick,now,shot,reduced);
            }
            if(cube) cube.Present(dt,displacement.sqrMagnitude<9 ? visualRoot.InverseTransformVector(displacement) : Vector3.zero,
                charge,execute,executing,kick,state.Phase==EnemyAttackPhase.Windup);
        }
        // Hands the live visual to the death remnant. A split slime gives its separate clots.
        internal Transform DetachForDeath(bool split,List<Transform> parts)
        {
            if(!visualRoot) return null;
            var root=visualRoot;
            if(split && swarmVisual)
                for(int i=0;i<3;i++) { var clot=swarmVisual.ClotBody(i);if(clot) parts.Add(clot); }
            if(parts.Count==0) parts.Add(root);
            visualRoot=null;slime=null;swarmVisual=null;cube=null;star=null;
            return root;
        }
        void Clear()
        {
            // Laser nodes use the unscaled network root. Their component destroys them on removal.
            if(visualRoot) { visualRoot.gameObject.SetActive(false);Destroy(visualRoot.gameObject); }
            visualRoot=null;slime=null;swarmVisual=null;cube=null;star=null;
        }
        void OnDestroy() { Clear(); }
    }
}

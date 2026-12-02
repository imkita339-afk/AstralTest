using UnityEngine;

namespace Astral
{
    // Persistent states still come from the existing NetworkVariables, including late joiners.
    sealed class AstralPlanetOwnerVisual : MonoBehaviour
    {
        public AstralPlayer Owner;
        PlanetOwnerMatter view;
        NeptuneChargeView neptune;
        Transform root;
        bool hadAura,hadSpeed,wasAlive;
        int revision=-1;
        Vector3 previousPosition,travel;
        void LateUpdate()
        {
            bool alive=Owner && Owner.IsSpawned && Owner.Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);
            bool aura=alive && Owner.VenusAuraActive.Value,speed=alive && Owner.MercuryMoveBonus.Value>0;
            int current=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            byte charge=alive ? Owner.NeptuneReadiness.Value : (byte)0;
            if(charge>0 && neptune==null) neptune=new NeptuneChargeView(transform);
            neptune?.Draw(charge,PlanetVfxStyle.Opacity(Owner));
            if((aura || speed) && view==null)
            {
                var go=new GameObject("Planet v2 / owner matter"){layer=2};root=go.transform;root.SetParent(transform,false);view=new PlanetOwnerMatter(root);
            }
            if(current!=revision) { revision=current;hadAura=hadSpeed=false;travel=Vector3.zero;previousPosition=transform.position;if(view!=null) view.Reset(transform.position); }
            Vector3 delta=transform.position-previousPosition;delta.y=0;
            if(delta.sqrMagnitude<4) travel=Vector3.Lerp(travel,delta/Mathf.Max(.001f,Time.deltaTime),1-Mathf.Exp(-12*Time.deltaTime));
            else { travel=Vector3.zero;if(view!=null) view.Reset(transform.position); }
            previousPosition=transform.position;
            float opacity=PlanetVfxStyle.Opacity(Owner);
            Color gold=PlanetVfxStyle.Color(PlanetVfxIdentity.Venus);gold.a=opacity;
            Color silver=PlanetVfxStyle.Color(PlanetVfxIdentity.Mercury);silver.a=opacity;
            if(aura && !hadAura) PlanetContactVfx.Play(transform.position+Vector3.up*.12f,Vector3.up,gold,.65f,true,transform);
            if(speed && !hadSpeed) PlanetContactVfx.Play(transform.position+Vector3.up*.3f,Vector3.up,silver,.45f,false,transform);
            hadAura=aura;hadSpeed=speed;
            if(view!=null)
            {
                root.SetPositionAndRotation(transform.position,Quaternion.identity);
                view.Draw(transform.position,transform.forward,travel,aura,speed,Time.time,opacity,Owner.VenusAuraRadius.Value);
            }
            if(!alive && wasAlive) ClearTransient();wasAlive=alive;
        }
        void ClearTransient()
        {
            foreach(var effect in GetComponentsInChildren<AstralPlanetEffect>(true)) Destroy(effect.gameObject);
            foreach(var effect in GetComponentsInChildren<PlanetContactVfx>(true)) Destroy(effect.gameObject);
        }
        void OnDisable()
        {
            ClearTransient();hadAura=hadSpeed=false;if(root) root.gameObject.SetActive(false);neptune?.Draw(0,0);
        }
        void OnEnable() { if(root) root.gameObject.SetActive(true); }
        void OnDestroy() { if(root) Destroy(root.gameObject); }
    }
}

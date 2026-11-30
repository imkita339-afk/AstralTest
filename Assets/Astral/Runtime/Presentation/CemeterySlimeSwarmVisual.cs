using UnityEngine;

namespace Astral
{
    // Three local presentation instances, one replicated enemy. No per-clot NetworkObject/HP.
    public sealed class CemeterySlimeSwarmVisual : MonoBehaviour
    {
        readonly CohesiveSlimeVisual[] clots=new CohesiveSlimeVisual[3];
        readonly LineRenderer[] warnings=new LineRenderer[3];
        readonly Vector3[] previous=new Vector3[3];
        CohesiveSlimeVisual mass;
        bool initialized;
        public void Initialize(CohesiveSlimeVisual whole) {mass=whole;}
        internal Transform ClotBody(int index) => clots[index] && clots[index].gameObject.activeSelf ? clots[index].transform : null;
        void Create()
        {
            if(initialized) return;initialized=true;
            for(int i=0;i<3;i++)
            {
                var go=new GameObject("Living slime clot "+i){layer=2};go.transform.SetParent(transform,false);go.transform.localScale=Vector3.one*.55f;
                clots[i]=go.AddComponent<CohesiveSlimeVisual>();
                go.SetActive(false);
                warnings[i]=CosmicVisuals.Line("Clot "+i+" locked landing warning",transform,new Color(1,.27f,.12f),.09f);warnings[i].useWorldSpace=true;warnings[i].enabled=false;
            }
        }
        public void Present(SlimeSwarmState state,double now,float dt,Vector3 velocity,float charge,float contact,bool reduced,float attackRadius)
        {
            bool split=state.Phase!=SlimeBodyPhase.Cohesive;
            bool fusing=state.Phase==SlimeBodyPhase.Fusing;
            mass.SetShown(!split || fusing);
            if(!split)
            {
                mass.SetFusion(Vector3.zero,Vector3.zero,Vector3.zero,1);
                mass.Present(dt,velocity,charge,contact,reduced);
                if(initialized) for(int i=0;i<3;i++) {clots[i].gameObject.SetActive(false);warnings[i].enabled=false;}
                return;
            }
            Create();
            if(fusing)
            {
                // The parent NetworkTransform can still be interpolating its previous
                // centroid. Anchor the bounded fusion field to the replicated reunion point.
                transform.position=state.MergePoint;
                float t=Mathf.Clamp01((float)(now-state.At)/AstralEnemy.SlimeFusionSeconds);
                mass.SetFusion(transform.InverseTransformPoint(state.A.Position),transform.InverseTransformPoint(state.B.Position),transform.InverseTransformPoint(state.C.Position),t);
                mass.Present(dt,Vector3.zero,0,0,reduced);
            }
            for(int i=0;i<3;i++)
            {
                var c=state.Clot(i);var clot=clots[i];bool wasActive=clot.gameObject.activeSelf;
                clot.gameObject.SetActive(!fusing);warnings[i].enabled=AstralEnemy.ShowAttackTelegraphs && !fusing && (c.Phase==SlimeClotPhase.Windup || c.Phase==SlimeClotPhase.Attacking);
                if(fusing) continue;
                Vector3 position=wasActive ? Vector3.Lerp(clot.transform.position,c.Position,1-Mathf.Exp(-25*dt)) : c.Position;
                clot.transform.position=position;clot.transform.rotation=Quaternion.identity;
                Vector3 motion=wasActive ? clot.transform.InverseTransformVector(position-previous[i])/Mathf.Max(.001f,Time.deltaTime) : Vector3.zero;previous[i]=position;
                float pressure=c.Phase==SlimeClotPhase.Windup ? Mathf.Clamp01((float)(now-c.At)/Mathf.Max(.01f,c.Duration)) : 0;
                float landing=c.Phase==SlimeClotPhase.Recovery ? Mathf.Clamp01(1-(float)(now-c.At)/.2f) : 0;
                clot.Present(dt,motion,pressure,landing,reduced);
                if(warnings[i].enabled)
                {
                    var line=warnings[i];line.positionCount=49;
                    for(int k=0;k<49;k++)
                    {float a=k*Mathf.PI*2/48;Vector3 p=c.Point+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*attackRadius;line.SetPosition(k,SectorWorld.Instance ? SectorWorld.Instance.SurfacePoint(p,.08f) : p+Vector3.up*.08f);}
                }
            }
        }
        void OnDestroy() {foreach(var warning in warnings) if(warning) {Destroy(warning.sharedMaterial);Destroy(warning.gameObject);}}
    }
}

using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed class BiomeEnemyVisual : MonoBehaviour
    {
        Transform model,head,drill,brush;
        internal Transform ImpactBody => kind==EnemyArchetype.InfectedWyrm || kind==EnemyArchetype.DrillWorm ? head : model;
        readonly Transform[] legs=new Transform[6],wings=new Transform[2];
        Transform[] segments;
        readonly Quaternion[] legRest=new Quaternion[6];
        EnemyArchetype kind;
        float phase;
        Vector3 lastPosition;
        readonly Vector3[] spine=new Vector3[96];
        int newest;
        float distanceSinceSample;
        bool spineReady;
        Vector3 lastHead;
        Quaternion headRotation;
        internal int WormRegionCount => model && segments!=null ? segments.Length+1 : 0;

        internal void WormRegion(int index,out Vector3 center,out float radius)
        {
            head.localPosition=Vector3.up*.35f;
            if(!spineReady || (head.position-lastHead).sqrMagnitude>.000001f)
                FollowHead(Time.deltaTime,kind==EnemyArchetype.DrillWorm);
            if(index==0)
            {
                center=head.position;
                radius=model.lossyScale.x*.38f;
                return;
            }
            var segment=segments[index-1];
            center=segment.position;
            radius=segment.lossyScale.x*(kind==EnemyArchetype.DrillWorm ? .29f : .33f);
        }

        public bool Configure(EnemyArchetype archetype,float size,float hover)
        {
            if(model && kind!=archetype) {model.gameObject.SetActive(false);Destroy(model.gameObject);model=null;segments=null;}
            kind=archetype;
            if(kind<EnemyArchetype.InfectedWyrm || kind>EnemyArchetype.CleanerCrab) return false;
            if(!model)
            {
                model=new GameObject(archetype.ToString()){layer=2}.transform;
                model.SetParent(transform,false);
                lastPosition=transform.position;
                if(kind==EnemyArchetype.DrillWorm || kind==EnemyArchetype.InfectedWyrm)
                    MakeWorm(kind==EnemyArchetype.DrillWorm);
                else MakeWalker(kind==EnemyArchetype.CleanerCrab);
            }
            if(!Mathf.Approximately(model.localScale.x,size)) spineReady=false;
            model.localScale=Vector3.one*size;
            model.localPosition=Vector3.up*hover;
            return true;
        }
        void MakeWorm(bool metal)
        {
            spineReady=false;
            segments=new Transform[metal ? 8 : 13];
            head=EncounterMeshes.Part(model,metal ? "Gearbox" : "Crowned head",Vector3.zero);
            if(metal) drill=EncounterMeshes.Part(head,"Auger",new Vector3(0,0,.25f));
            for(int i=0;i<segments.Length;i++)
            {
                string part=metal ? "Drive sleeve" : i==1 || i==4 || i==8 ? "Mycelium" : "Scales";
                segments[i]=EncounterMeshes.Part(model,part,Vector3.zero);
            }
        }
        void MakeWalker(bool crab)
        {
            head=EncounterMeshes.Part(model,crab ? "Service chassis" : "Thorax",Vector3.up*.44f);
            for(int i=0;i<legs.Length;i++)
            {
                int sign=i%2==0 ? -1 : 1;
                legs[i]=EncounterMeshes.Part(head,crab ? "Strut" : "Tarsus",new Vector3(sign*.23f,-.06f,(1-i/2)*.22f));
                legs[i].localRotation=Quaternion.Euler(0,(i/2-1)*24*sign+(sign<0 ? 180 : 0),0);
                legRest[i]=legs[i].localRotation;
            }
            for(int i=0;i<2;i++)
            {
                float sign=i==0 ? -1 : 1;
                if(crab) wings[i]=EncounterMeshes.Part(head,i==0 ? "Gripper" : "Broom arm",new Vector3(sign*.29f,-.03f,.31f));
                else
                {
                    var cover=EncounterMeshes.Part(head,i==0 ? "Infected elytron" : "Clean elytron",new Vector3(sign*.16f,.08f,.11f));
                    cover.localRotation=Quaternion.Euler(-32,sign*-30,0);
                    wings[i]=EncounterMeshes.Part(head,"Hindwing",new Vector3(sign*.18f,.03f,.06f));
                }
            }
            if(crab) brush=EncounterMeshes.Part(wings[1],"Brush",new Vector3(.08f,-.22f,.39f));
        }
        public void Present(EnemyAttackState attack,float charge,float dt)
        {
            if(!model) return;
            model.localRotation=Quaternion.identity;
            Vector3 travel=transform.position-lastPosition;lastPosition=transform.position;travel.y=0;
            phase+=Mathf.Min(travel.magnitude/model.localScale.x,.45f)*5;
            if(kind==EnemyArchetype.InfectedWyrm || kind==EnemyArchetype.DrillWorm)
            {
                bool metal=kind==EnemyArchetype.DrillWorm;
                head.localPosition=Vector3.up*.35f;
                if(drill) drill.Rotate(Vector3.forward,(100+charge*620+(attack.Phase==EnemyAttackPhase.Executing ? 1080 : 0))*dt,Space.Self);
                FollowHead(dt,metal);
                return;
            }
            bool beetle=kind==EnemyArchetype.InfectedBeetle;
            float flight=Time.time*10;
            head.localPosition=Vector3.up*(.43f+(beetle ? Mathf.Sin(flight*.58f)*.047f : Mathf.Cos(phase*2)*.014f)-charge*.065f);
            head.localRotation=Quaternion.Euler(-charge*(beetle ? 18 : 8),0,beetle ? Mathf.Sin(flight*.36f)*5 : 0);
            for(int i=0;i<legs.Length;i++)
            {
                float step=Mathf.Sin(phase+(i%2+i/2)*Mathf.PI);
                legs[i].localRotation=legRest[i]*Quaternion.Euler(0,step*(beetle ? 9 : 19),Mathf.Max(0,step)*12+charge*7);
            }
            for(int i=0;i<2;i++)
            {
                int sign=i==0 ? -1 : 1;
                wings[i].localRotation=beetle ? Quaternion.Euler(0,sign*64,sign*(12+Mathf.Sin(flight*2.4f)*25)) :
                    Quaternion.Euler(-charge*22,sign*(charge*27+(attack.Phase==EnemyAttackPhase.Recovery ? -12 : 0)),0);
            }
            if(brush) brush.Rotate(Vector3.right,(65+charge*230)*dt,Space.Self);
        }

        void FollowHead(float dt,bool metal)
        {
            // Store the head's path at equal distances. Tail speed and spacing then
            // stay consistent while diving, turning, or receiving sparse network samples.
            Vector3 tip=head.position;
            float scale=model.lossyScale.x,step=.046f*scale;
            if(!spineReady || Vector3.Distance(tip,lastHead)>scale*6)
            {
                spineReady=true;newest=0;distanceSinceSample=0;lastHead=tip;headRotation=transform.rotation;
                for(int i=0;i<spine.Length;i++) spine[i]=tip-transform.forward*(step*i);
            }
            Vector3 delta=tip-lastHead;
            lastHead=tip;
            distanceSinceSample+=delta.magnitude;
            Vector3 tangent=delta.normalized;
            while(distanceSinceSample>=step)
            {
                distanceSinceSample-=step;
                newest=(newest+spine.Length-1)%spine.Length;
                spine[newest]=tip-tangent*distanceSinceSample;
            }
            // Carry the last local frame through vertical dives, where a world-up look rotation flips.
            if(delta.sqrMagnitude>.000001f)
            {
                Vector3 tangentAtHead=(tip-spine[(newest+2)%spine.Length]).normalized;
                if(tangentAtHead.sqrMagnitude>.5f)
                {
                    var aimed=SpineRotation(tangentAtHead,headRotation);
                    headRotation=Quaternion.RotateTowards(headRotation,aimed,(metal ? 490 : 320)*dt);
                }
            }
            head.rotation=headRotation;
            Vector3 previous=tip;
            Quaternion frame=headRotation;
            float arc=0;
            for(int i=0;i<segments.Length;i++)
            {
                float u=(i+1f)/segments.Length;
                float lengthScale=Mathf.Lerp(1,.72f,u);
                arc+=(metal ? .205f : .30f)*lengthScale*scale;
                float sample=(arc-distanceSinceSample)/step;
                int index=Mathf.FloorToInt(sample);
                Vector3 at=Vector3.Lerp(spine[(newest+index)%spine.Length],spine[(newest+index+1)%spine.Length],sample-index);
                Vector3 forward=previous-at;
                if(forward.sqrMagnitude>.000001f)
                    frame=SpineRotation(forward.normalized,frame);
                segments[i].rotation=frame;
                segments[i].position=at;
                float taper=Mathf.Lerp(1,.26f,u*u);
                segments[i].localScale=new Vector3(taper,taper,lengthScale);
                previous=at;
            }
        }
        static Quaternion SpineRotation(Vector3 forward,Quaternion previous)
        {
            Quaternion carried=Quaternion.FromToRotation(previous*Vector3.forward,forward)*previous;
            Vector3 upright=Vector3.ProjectOnPlane(Vector3.up,forward);
            if(upright.sqrMagnitude<.01f) return carried;
            return Quaternion.Slerp(carried,Quaternion.LookRotation(forward,upright),upright.sqrMagnitude);
        }
    }
}

using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Печатник: the press hangs from the right hand and stamps toward the aim; the replicated
    // markers of the owner (seals, Threshold lines, Passage gates, decoys) are drawn for the whole squad.
    public sealed partial class NebulaHeroVisual
    {
        Transform imprintRig;
        readonly Transform[] imprintStages=new Transform[5];
        int imprintShown=-1;
        readonly Dictionary<int,MarkView> markViews=new Dictionary<int,MarkView>();
        readonly List<int> staleMarks=new List<int>();
        static readonly Color SealTint=new Color(.74f,.5f,1),LineTint=new Color(.42f,.7f,1),GateTint=new Color(.3f,.88f,.95f),
            DecoyTint=new Color(1,.62f,.36f),BackupTint=new Color(.95f,.6f,.86f);

        sealed class MarkView
        {
            public GameObject Root;
            public LineRenderer Ring,Detail;
            public Transform Model,Mist;
            public Renderer[] MistRenderers;
            public byte State=255;
        }

        static int ImprintStage(int tier,ImprintBranch branch) =>
            tier<=1 || branch==ImprintBranch.None ? 0 : branch==ImprintBranch.Threshold ? (tier>=3 ? 2 : 1) : (tier>=3 ? 4 : 3);

        void TickImprintPresentation(float time)
        {
            if(!Owner || Preview || !Owner.IsSpawned) return;
            TickImprintMarks(time);
            var spec=Owner.ImprintSpec;
            bool held=Owner.HasImprint && Owner.Health.Value>0 && spec && spec.ImprintModel;
            if(!held)
            {
                if(imprintRig && imprintRig.gameObject.activeSelf) imprintRig.gameObject.SetActive(false);
                return;
            }
            if(!imprintRig)
            {
                imprintRig=new GameObject("Equipped imprint press").transform;
                imprintRig.SetParent(bodyRoot,false);
                var models=new[]{spec.ImprintModel,spec.ThresholdModel,spec.PassageModel,spec.DecoyModel,spec.MasqueradeModel};
                for(int i=0;i<models.Length;i++) imprintStages[i]=models[i] ? ImprintModel(models[i],spec.Finish,imprintRig,1) : null;
            }
            if(!imprintRig.gameObject.activeSelf) imprintRig.gameObject.SetActive(true);
            int stage=ImprintStage(Owner.Evolution.Value,Owner.ImprintPath.Value);
            if(!imprintStages[stage]) stage=0;
            if(imprintShown!=stage)
            {
                for(int i=0;i<imprintStages.Length;i++) if(imprintStages[i]) imprintStages[i].gameObject.SetActive(i==stage);
                imprintShown=stage;
            }
            var press=imprintStages[stage];
            Quaternion facing=Owner.transform.rotation;
            // The stamp: a quick press forward and down after each action, then back to the hang.
            float since=Time.time-Owner.LastActionTime;
            float stamp=since<.42f ? Mathf.Sin(Mathf.Clamp01(since/.42f)*Mathf.PI) : 0;
            if(AstralSession.Instance && AstralSession.Instance.ReducedEffects) stamp*=.5f;
            Vector3 grip=hands[1].position+facing*new Vector3(-.04f,.06f-.32f*stamp,.42f*stamp);
            Quaternion sway=Quaternion.Euler(Mathf.Sin(time*1.9f)*3+78*stamp,90,Mathf.Sin(time*1.3f)*4);
            press.SetPositionAndRotation(grip,facing*sway);
            GripHand(1,grip,press.right,press.up,Grip.Handle);
        }

        static Transform ImprintModel(GameObject prefab,Material finish,Transform parent,float scale)
        {
            var model=Instantiate(prefab,parent).transform;
            model.name=prefab.name;model.localScale=Vector3.one*scale;
            foreach(var part in model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=2;
            foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                if(finish) renderer.sharedMaterial=finish;
                renderer.shadowCastingMode=ShadowCastingMode.Off;
            }
            return model;
        }

        // ---------------------------------------------------------------- markers
        void TickImprintMarks(float time)
        {
            var marks=Owner.ImprintMarks;
            var spec=Owner.ImprintSpec;
            staleMarks.Clear();staleMarks.AddRange(markViews.Keys);
            if(marks!=null && spec)
            {
                double now=Owner.CombatTime;
                foreach(var mark in marks)
                {
                    if(now>=mark.Ends) continue;
                    staleMarks.Remove(mark.Id);
                    if(!markViews.TryGetValue(mark.Id,out var view)) markViews[mark.Id]=view=CreateMarkView(mark,spec);
                    PresentMark(view,mark,spec,now,time);
                }
            }
            foreach(int id in staleMarks)
            {
                if(markViews.TryGetValue(id,out var view)) DestroyView(view);
                markViews.Remove(id);
            }
        }

        MarkView CreateMarkView(ImprintMark mark,ImprintAsset spec)
        {
            var view=new MarkView{Root=new GameObject("Imprint "+mark.Kind){layer=2}};
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) view.Root.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            view.Root.transform.position=mark.Position;
            switch(mark.Kind)
            {
                case ImprintMarkKind.Seal:
                    view.Ring=MarkLine("Seal ring",view.Root.transform,SealTint,.05f);
                    view.Detail=MarkLine("Seal spiral",view.Root.transform,Color.Lerp(SealTint,Color.white,.25f),.07f);
                    Spiral(view.Detail,mark.Position+Vector3.up*.05f,spec.SealRadius*.8f,mark.Id);
                    break;
                case ImprintMarkKind.Line:
                    view.Ring=MarkLine("Threshold line",view.Root.transform,LineTint,.2f);
                    view.Detail=MarkLine("Threshold edge",view.Root.transform,Color.Lerp(LineTint,Color.white,.5f),.05f);
                    if(spec.ThresholdModel) view.Model=ImprintModel(spec.ThresholdModel,spec.Finish,view.Root.transform,1.6f);
                    break;
                case ImprintMarkKind.Gate:
                    view.Ring=MarkLine("Gate ring",view.Root.transform,GateTint,.07f);
                    if(spec.PassageModel) view.Model=ImprintModel(spec.PassageModel,spec.Finish,view.Root.transform,3.2f);
                    break;
                case ImprintMarkKind.Decoy:
                    view.Ring=MarkLine("Decoy lure",view.Root.transform,DecoyTint,.04f);
                    view.Mist=DecoyMist(view);
                    if(spec.DecoyModel) view.Model=ImprintModel(Owner.ImprintMasquerade && spec.MasqueradeModel ? spec.MasqueradeModel : spec.DecoyModel,spec.Finish,view.Root.transform,1.1f);
                    break;
                case ImprintMarkKind.Backup:
                    view.Ring=MarkLine("Backup mark",view.Root.transform,BackupTint,.05f);
                    if(spec.MasqueradeModel) view.Model=ImprintModel(spec.MasqueradeModel,spec.Finish,view.Root.transform,1.5f);
                    break;
            }
            return view;
        }

        void PresentMark(MarkView view,ImprintMark mark,ImprintAsset spec,double now,float time)
        {
            float age=(float)(now-mark.Began),left=(float)(mark.Ends-now);
            float fade=Mathf.Clamp01(left/.35f)*Mathf.Clamp01(age/.15f);
            float friendly=Owner.IsOwner ? 1 : .75f;
            Vector3 p=mark.Position;
            switch(mark.Kind)
            {
                case ImprintMarkKind.Seal:
                {
                    bool armed=age>=spec.SealArming;
                    float pulse=armed ? 1+.06f*Mathf.Sin(time*7) : Mathf.Lerp(.35f,1,age/spec.SealArming);
                    CosmicVisuals.Ring(view.Ring,p+Vector3.up*.06f,spec.SealRadius*pulse);
                    Width(view.Ring,(armed ? .07f : .035f)*fade*friendly);
                    Width(view.Detail,(armed ? .08f : .04f)*fade*friendly);
                    view.Detail.transform.rotation=Quaternion.identity;
                    if(mark.State==1 && view.State!=1) { Width(view.Detail,0); }
                    break;
                }
                case ImprintMarkKind.Line:
                {
                    Vector3 across=Vector3.Cross(Vector3.up,mark.Direction)*spec.LineLength*.5f;
                    float wave=.02f*Mathf.Sin(time*5);
                    SetSegment(view.Ring,GroundAt(p-across),GroundAt(p+across),.06f+wave);
                    SetSegment(view.Detail,GroundAt(p-across)+mark.Direction*.16f,GroundAt(p+across)+mark.Direction*.16f,.08f);
                    Width(view.Ring,.24f*fade*friendly);Width(view.Detail,.05f*fade*friendly);
                    if(view.Model)
                    {
                        view.Model.position=p+Vector3.up*(1.35f+.08f*Mathf.Sin(time*2.2f));
                        view.Model.rotation=Quaternion.LookRotation(mark.Direction)*Quaternion.Euler(0,90,0);
                        view.Model.localScale=Vector3.one*1.6f*fade;
                    }
                    break;
                }
                case ImprintMarkKind.Gate:
                {
                    bool paired=mark.State==1;
                    CosmicVisuals.Ring(view.Ring,p+Vector3.up*.06f,paired ? .95f+.05f*Mathf.Sin(time*4) : .7f);
                    Width(view.Ring,(paired ? .09f : .04f)*fade*friendly);
                    if(view.Model)
                    {
                        Vector3 look=Camera.main ? Camera.main.transform.position-p : Vector3.forward;look.y=0;
                        if(paired) foreach(var other in Owner.ImprintMarks) if(other.Id==mark.Partner) { look=other.Position-p;look.y=0; }
                        if(look.sqrMagnitude<.01f) look=Vector3.forward;
                        view.Model.position=p+Vector3.up*(.98f+.04f*Mathf.Sin(time*1.7f));
                        view.Model.rotation=Quaternion.LookRotation(look.normalized)*Quaternion.Euler(0,90,0);
                        view.Model.localScale=Vector3.one*3.2f*(paired ? 1 : .7f)*fade;
                    }
                    break;
                }
                case ImprintMarkKind.Decoy:
                {
                    CosmicVisuals.Ring(view.Ring,p+Vector3.up*.05f,spec.DecoyLure);
                    Width(view.Ring,.035f*fade*friendly);
                    float bob=Mathf.Sin(time*2.4f)*.05f;
                    if(view.Mist)
                    {
                        view.Mist.position=p+Vector3.up*(.92f+bob);
                        view.Mist.rotation=Quaternion.Euler(0,mark.Direction.sqrMagnitude>.01f ? Quaternion.LookRotation(mark.Direction).eulerAngles.y : 0,0);
                        view.Mist.localScale=Vector3.one*(Appearance ? Appearance.Scale : 1)*Mathf.Lerp(.6f,1,fade);
                        properties.Clear();properties.SetColor(RimId,DecoyTint);properties.SetFloat(PhaseId,time*.4f);properties.SetFloat(OpacityId,.62f*fade);
                        foreach(var r in view.MistRenderers) if(r && r.sharedMaterial==Appearance.CloudMaterial) r.SetPropertyBlock(properties);
                    }
                    if(view.Model)
                    {
                        view.Model.position=p+Vector3.up*(1.95f+bob);
                        view.Model.rotation=Quaternion.Euler(0,time*60,0);
                        view.Model.localScale=Vector3.one*1.1f*fade;
                    }
                    break;
                }
                case ImprintMarkKind.Backup:
                {
                    CosmicVisuals.Ring(view.Ring,p+Vector3.up*.05f,.6f+.05f*Mathf.Sin(time*5));
                    Width(view.Ring,.05f*fade*friendly);
                    if(view.Model)
                    {
                        view.Model.position=p+Vector3.up*(1.1f+.06f*Mathf.Sin(time*2));
                        view.Model.rotation=Quaternion.Euler(0,time*45,0);
                        view.Model.localScale=Vector3.one*1.5f*fade;
                    }
                    break;
                }
            }
            view.State=mark.State;
        }

        Transform DecoyMist(MarkView view)
        {
            var root=new GameObject("False hero"){layer=2}.transform;root.SetParent(view.Root.transform,false);
            var parts=new List<Renderer>();
            Transform Part(string label,Vector3 position,Vector3 scale,Material material,Mesh mesh)
            {
                var go=new GameObject(label){layer=2};var part=go.transform;part.SetParent(root,false);
                part.localPosition=position;part.localScale=scale;go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
                parts.Add(r);return part;
            }
            Part("Mist mantle",new Vector3(0,.03f,0),new Vector3(1.36f,1.17f,1.2f),Appearance.CloudMaterial,bodyMesh);
            for(int i=-1;i<=1;i+=2)
            {
                Part("Eye",new Vector3(i*.19f,.12f,.6f),new Vector3(.145f,.32f,.068f),Appearance.EyeMaterial,bodyMesh);
                Part("Hand",new Vector3(i*.82f,-.15f,0),Vector3.one*.27f,Appearance.CloudMaterial,bodyMesh);
                Part("Foot",new Vector3(i*.26f,-.72f,.1f),new Vector3(.3f,.19f,.37f),Appearance.CloudMaterial,footMesh);
            }
            view.MistRenderers=parts.ToArray();
            return root;
        }

        static LineRenderer MarkLine(string name,Transform parent,Color color,float width)
        {
            var line=CosmicVisuals.Line(name,parent,color,width);
            line.gameObject.layer=2;line.shadowCastingMode=ShadowCastingMode.Off;line.receiveShadows=false;
            line.numCapVertices=4;
            return line;
        }
        static void Width(LineRenderer line,float width) { if(line) line.startWidth=line.endWidth=Mathf.Max(0,width); }
        static void SetSegment(LineRenderer line,Vector3 a,Vector3 b,float lift)
        {
            line.positionCount=2;line.SetPosition(0,a+Vector3.up*lift);line.SetPosition(1,b+Vector3.up*lift);
        }
        static Vector3 GroundAt(Vector3 point)
        {
            if(Physics.Raycast(point+Vector3.up*1.5f,Vector3.down,out var hit,4,~(1<<2),QueryTriggerInteraction.Ignore)) return hit.point;
            return point;
        }
        static void Spiral(LineRenderer line,Vector3 center,float radius,int seed)
        {
            const int count=56;
            line.positionCount=count;
            float start=seed%7*.9f;
            for(int i=0;i<count;i++)
            {
                float t=i/(float)(count-1),a=start+t*Mathf.PI*4.2f,r=radius*(.1f+.9f*t);
                line.SetPosition(i,center+new Vector3(Mathf.Cos(a)*r,0,Mathf.Sin(a)*r));
            }
        }

        static void DestroyView(MarkView view)
        {
            if(view.Ring) Destroy(view.Ring.sharedMaterial);
            if(view.Detail) Destroy(view.Detail.sharedMaterial);
            if(view.Root) Destroy(view.Root);
        }
        void DisposeImprint()
        {
            foreach(var view in markViews.Values) DestroyView(view);
            markViews.Clear();
            if(imprintRig) Destroy(imprintRig.gameObject);
        }
    }
}

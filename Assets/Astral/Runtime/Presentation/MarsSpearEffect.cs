using UnityEngine;

namespace Astral
{
    public sealed class MarsSpearEffect : MonoBehaviour
    {
        VfxMatter.VfxStrip boundary,boundaryShadow;
        VfxMatter.VfxStrip[] fissures,seams;
        VfxMatter.VfxPart[][] lances,debris;
        VfxMatter.VfxPart[] plumes;
        Transform[] sockets;
        Vector3[] roots;
        Color tint;
        float radius,delay,born,resolved=-1,opacity;
        bool erupt;
        AstralPlayer owner;
        bool boundOwner;
        int sourceItem,floorRevision;
        public static MarsSpearEffect Create(Vector3 point,float radius,float delay,int count,float opacity,AstralPlayer owner=null,int sourceItem=-1)
        {
            var go=new GameObject("Mars v2 / mineral eruption"){layer=2};go.transform.position=point;
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            var e=go.AddComponent<MarsSpearEffect>();e.radius=radius;e.delay=delay;e.opacity=Mathf.Clamp01(opacity);e.born=Time.time;
            e.owner=owner;e.boundOwner=owner;e.sourceItem=sourceItem;e.floorRevision=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            e.tint=PlanetVfxStyle.Color(PlanetVfxIdentity.Mars);e.tint.a=e.opacity;
            e.boundaryShadow=VfxMatter.Strip(go.transform,"Mars / recessed area edge",65,0);
            e.boundary=VfxMatter.Strip(go.transform,"Mars / exact boundary",65,2);
            count=Mathf.Clamp(count,1,64);e.roots=new Vector3[count];e.lances=new VfxMatter.VfxPart[count][];e.debris=new VfxMatter.VfxPart[count][];e.sockets=new Transform[count];
            e.fissures=new VfxMatter.VfxStrip[count*2];e.seams=new VfxMatter.VfxStrip[count*2];e.plumes=new VfxMatter.VfxPart[Mathf.Min(count,5)];
            for(int i=0;i<count;i++)
            {
                float a=i*2.399963f,r=i==0 ? 0 : radius*.74f*Mathf.Sqrt(i/(float)Mathf.Max(1,count-1));
                e.roots[i]=PlanetVfxStyle.Surface(point+VfxMotion.Radial(a)*r,.035f);
                var socket=new GameObject("Mars / lance assembly "+i){layer=2};socket.transform.SetParent(go.transform,false);e.sockets[i]=socket.transform;
                e.lances[i]=VfxMatter.ShapeParts("mars-lance",socket.transform,"Forged Mars lance");
                e.debris[i]=VfxMatter.ShapeParts("mineral-chip",go.transform,"Mars / lifted stone "+i);
                for(int k=0;k<2;k++)
                {
                    int j=i*2+k;e.fissures[j]=VfxMatter.Strip(go.transform,"Mars / ground split "+j,17,0);e.seams[j]=VfxMatter.Strip(go.transform,"Mars / molten seam "+j,17,1);
                }
                if(i<e.plumes.Length) e.plumes[i]=VfxMatter.Sheet(go.transform,"Mars / ash plume "+i,true);
            }
            e.Draw();return e;
        }
        public void Resolve(bool value)
        {
            if(resolved>=0) return;erupt=value;resolved=Time.time;
            if(!value) { Destroy(gameObject);return; }
            // The visible contact starts on the same authoritative event as damage.
            PlanetContactVfx.Play(transform.position+Vector3.up*.12f,Vector3.up,tint,radius*.47f,false,transform);
        }
        void Update()
        {
            float age=Time.time-born;
            if((boundOwner && (!owner || !owner.IsSpawned || owner.Health.Value<=0 || (age>.3f && !owner.HasPlanetVisualSource(sourceItem)))) ||
                (RunDirector.Instance && floorRevision!=RunDirector.Instance.Floor.Value.Revision)) { Destroy(gameObject);return; }
            if((resolved<0 && age>delay+5) || (resolved>=0 && Time.time-resolved>1.2f)) { Destroy(gameObject);return; }
            Draw();
        }
        void Draw()
        {
            bool reduced=PlanetVfxStyle.Reduced;float warning=Mathf.Clamp01((Time.time-born)/Mathf.Max(.01f,delay));
            float t=resolved<0 ? -1 : Time.time-resolved;
            float fade=t<0 ? 1 : Mathf.Clamp01((1.2f-t)/.32f);
            float edge=t<0 ? .6f : Mathf.Clamp01(1-t/.4f)*.65f;
            VfxMotion.Area(boundaryShadow,transform.position,radius,.18f,new Color(.035f,.019f,.027f,opacity),edge,.027f);
            VfxMotion.Area(boundary,transform.position,radius,.075f,tint,edge,.05f);
            for(int i=0;i<fissures.Length;i++)
            {
                int root=i/2;float a=i*2.399963f+.4f;
                float growth=t>=0 || reduced ? 1 : .35f+.65f*warning;
                Vector3 axis=VfxMotion.Radial(a),side=Vector3.Cross(Vector3.up,axis);
                for(int j=0;j<fissures[i].Count;j++)
                {
                    float s=j/(float)(fissures[i].Count-1),width=Mathf.Sin(s*Mathf.PI);
                    Vector3 p=roots[root]+axis*(s-.4f)*radius*.55f*growth+side*Mathf.Sin(s*19+i*7)*.045f;
                    Vector3 delta=p-transform.position;delta.y=0;if(delta.magnitude>radius*.96f) p=transform.position+delta.normalized*radius*.96f;
                    p=PlanetVfxStyle.Surface(p,.03f);
                    fissures[i].Point(j,p,side*(.10f*width),width);
                    seams[i].Point(j,p+Vector3.up*.012f,side*(.025f*width),width);
                }
                fissures[i].Upload(new Color(.045f,.018f,.025f,opacity),fade*.9f,i);
                float heat=t<0 ? .2f+.72f*warning : .85f*Mathf.Exp(-t*3);
                seams[i].Upload(tint,heat,i);
            }
            for(int i=0;i<lances.Length;i++)
            {
                float scale=.91f+.19f*Mathf.Abs(Mathf.Sin(i*4.7f));
                if(t<0) { foreach(var p in lances[i]) p.Visible(false);foreach(var p in debris[i]) p.Visible(false);continue; }
                float rise=reduced ? 1 : t<.74f ? VfxMotion.EaseOut(t/.095f) : 1-VfxMotion.EaseOut((t-.74f)/.40f);
                sockets[i].SetPositionAndRotation(roots[i]-Vector3.up*(2.35f*scale*(1-rise)),Quaternion.Euler(Mathf.Sin(i*4)*6,i*137.5f,Mathf.Cos(i*3)*5));
                sockets[i].localScale=Vector3.one*scale;VfxMatter.SetMineral(lances[i],tint,fade);
                Vector3 radial=VfxMotion.Radial(i*2.399963f);
                Vector3 p0=roots[i]+radial*(reduced ? .12f : .6f*VfxMotion.EaseOut(t/.65f))+Vector3.up*(reduced ? .05f : Mathf.Max(0,.8f*t-1.3f*t*t));
                foreach(var p in debris[i])
                {
                    p.Pose(p0,Quaternion.Euler(i*31+(reduced ? 0 : t*150),i*57,t*40),Vector3.one*.45f);
                    p.Set(new Color(.16f,.10f,.13f,opacity),Mathf.Clamp01(1-t/ .85f));if(reduced) p.Visible(false);
                }
            }
            for(int i=0;i<plumes.Length;i++)
            {
                if(t<0 || reduced) { plumes[i].Visible(false);continue; }
                float lift=Mathf.Clamp01(t/.45f)*.6f;
                Vector3 p=roots[i]+Vector3.up*(.16f+lift*.5f);
                plumes[i].Pose(p,VfxMotion.FaceCamera(p),new Vector3(.75f,.5f+lift,1));
                plumes[i].Set(new Color(.24f,.12f,.15f,opacity),Mathf.Sin(Mathf.Clamp01(t/.9f)*Mathf.PI)*.7f,0,t,i*2.4f);
            }
        }
    }
}

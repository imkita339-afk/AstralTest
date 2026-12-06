using UnityEngine;

namespace Astral
{
    public static class AstralWeaponVfx
    {
        public static WeaponVfxBinding Bind(Transform anchor,AstralPlayer owner)
        {
            if(!anchor) return null;
            var go=new GameObject("Weapon v2 / bound matter"){layer=2};go.transform.SetParent(anchor,false);
            var binding=go.AddComponent<WeaponVfxBinding>();binding.Initialize(anchor,owner);return binding;
        }
        internal static void Impact(Vector3 point,Vector3 direction,Vector3 areaCenter,float radius,HammerContact kind,float opacity,AstralPlayer owner=null)
        {
            if(opacity<=.001f) return;
            bool amber=kind==HammerContact.Face || kind==HammerContact.Blade || kind==HammerContact.Return || kind==HammerContact.Ground;
            Color tint=owner && owner.HasVibrationHammer ? WeaponSwingVfx.ResonanceTint(owner.HammerTechnique.Value) :
                amber ? new Color(1,.63f,.27f) : new Color(.69f,.43f,1);
            if(kind==HammerContact.Recall)
            {
                tint.a=opacity;PlanetContactVfx.Play(point,direction,tint,.42f,true);return;
            }
            WeaponSwingVfx.HammerStrike(point,direction,radius,kind,tint,opacity);
            if(kind==HammerContact.Ground || kind==HammerContact.Plunge || kind==HammerContact.Airburst)
            {
                var go=new GameObject("Hammer impulse / "+kind){layer=2};go.transform.position=point;
                if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
                tint.a=opacity;go.AddComponent<WeaponImpactMatter>().Initialize(point,direction,areaCenter,radius,kind,tint);
            }
        }
        // The accepted sector extends past the solid face. Show pressure crossing that
        // gap only on a confirmed contact, from the recorded face position at HitAt.
        internal static void ReachImpulse(Vector3 face,Vector3 target,Vector3 tangent,float opacity)
        {
            if(opacity<=.001f || (target-face).sqrMagnitude<.35f*.35f ||
                Physics.Linecast(face,target,~(1<<2),QueryTriggerInteraction.Ignore)) return;
            var go=new GameObject("Hammer / reach impulse"){layer=2};go.transform.position=face;
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            go.AddComponent<HammerReachImpulse>().Initialize(face,target,tangent,opacity);
        }
    }

    sealed class HammerReachImpulse : MonoBehaviour
    {
        VfxMatter.VfxStrip front;
        Color tint;
        float born;
        public void Initialize(Vector3 face,Vector3 target,Vector3 tangent,float opacity)
        {
            born=Time.time;tint=new Color(.88f,.67f,1,opacity);
            front=VfxMatter.Strip(transform,"Hammer / transmitted pressure",13,1);
            Vector3 along=(target-face).normalized;
            Vector3 width=Vector3.ProjectOnPlane(Vector3.up,along).normalized;
            if(width.sqrMagnitude<.1f) width=Vector3.right;
            float size=PlanetVfxStyle.Reduced ? .07f : .14f;
            for(int i=0;i<front.Count;i++)
            {
                float t=i/(float)(front.Count-1),bend=Mathf.Sin(Mathf.PI*t);
                front.Point(i,Vector3.Lerp(face,target,t)+tangent*(bend*.10f),width*(size*bend),.5f+.5f*bend);
            }
            front.Upload(tint,.85f);
        }
        void Update()
        {
            float fade=1-(Time.time-born)/.14f;
            if(fade<=0) Destroy(gameObject);else front.Upload(tint,fade*.85f);
        }
    }

    sealed class WeaponImpactMatter : MonoBehaviour
    {
        const int Segments=40;
        const int SurfaceBands=4;
        VfxMatter.VfxPart flare;
        VfxMatter.VfxPart[][] chips;
        VfxMatter.VfxPart[] dust;
        VfxMatter.VfxStrip[] waves;
        Vector3[] perimeter;
        Vector3 point,normal;
        Color tint;
        float born,radius,life;
        bool air,plunge;
        int revision;

        public void Initialize(Vector3 contact,Vector3 direction,Vector3 areaCenter,float size,HammerContact kind,Color color)
        {
            point=contact;normal=direction.normalized;radius=size;born=Time.time;
            air=kind==HammerContact.Airburst;plunge=kind==HammerContact.Plunge;
            tint=color;
            life=air ? .40f : plunge ? .62f : .46f;
            revision=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            bool reduced=PlanetVfxStyle.Reduced;
            flare=VfxMatter.Sheet(transform,"Hammer / contact flash");
            waves=new VfxMatter.VfxStrip[reduced ? 1 : air ? 3 : plunge ? 2 : 1];
            for(int i=0;i<waves.Length;i++) waves[i]=VfxMatter.Strip(transform,"Hammer / impulse "+i,Segments+1,i==0 ? 2 : 0);
            if(!air)
            {
                // Resolve the support once. Raised walkways and props can sit above the biome height field.
                perimeter=new Vector3[(SurfaceBands+1)*Segments];
                for(int j=0;j<Segments;j++)
                {
                    Vector3 outer=areaCenter+VfxMotion.Radial(j*Mathf.PI*2/Segments)*radius;
                    perimeter[j]=point;
                    for(int band=1;band<=SurfaceBands;band++)
                    {
                        Vector3 probe=Vector3.Lerp(point,outer,band/(float)SurfaceBands);
                        bool hit=Physics.Raycast(probe+Vector3.up*1.25f,Vector3.down,out var surface,2.6f,~(1<<2),QueryTriggerInteraction.Ignore);
                        perimeter[band*Segments+j]=hit && surface.normal.y>.4f ? surface.point : probe;
                    }
                }
            }
            chips=new VfxMatter.VfxPart[reduced ? 3 : plunge ? 10 : 7][];
            for(int i=0;i<chips.Length;i++) chips[i]=VfxMatter.ShapeParts("mineral-chip",transform,"Hammer / ejecta "+i);
            dust=new VfxMatter.VfxPart[air || reduced ? 0 : plunge ? 6 : 4];
            for(int i=0;i<dust.Length;i++) dust[i]=VfxMatter.Sheet(transform,"Hammer / contact dust "+i,true);
            Draw();
        }
        void Update()
        {
            if(Time.time-born>life || (RunDirector.Instance && revision!=RunDirector.Instance.Floor.Value.Revision)) { Destroy(gameObject);return; }
            Draw();
        }
        Vector3 Surface(int ray,float progress)
        {
            float band=Mathf.Clamp01(progress)*SurfaceBands;
            int lower=Mathf.Min(Mathf.FloorToInt(band),SurfaceBands-1);
            return Vector3.Lerp(perimeter[lower*Segments+ray],perimeter[(lower+1)*Segments+ray],band-lower);
        }
        void Draw()
        {
            float t=Mathf.Clamp01((Time.time-born)/life),outward=VfxMotion.EaseOut(t),fade=(1-t)*(1-t);
            bool reduced=PlanetVfxStyle.Reduced;
            flare.Pose(point+normal*.035f,VfxMotion.FaceCamera(point),Vector3.one*(reduced ? .62f : air ? 1.7f : 1.05f));
            flare.Set(tint,Mathf.Clamp01(1-t*4),1);
            for(int i=0;i<waves.Length;i++)
            {
                var wave=waves[i];
                float travel=outward*(1-i*.14f);
                for(int j=0;j<=Segments;j++)
                {
                    Vector3 radial=VfxMotion.Radial(j*Mathf.PI*2/Segments);
                    Vector3 axis=air ? Quaternion.Euler(i*59,0,i*43)*radial : radial;
                    Vector3 p=air ? point+axis*(radius*travel) : Surface(j%Segments,travel)+Vector3.up*.055f;
                    wave.Point(j,p,(axis+normal*(air ? 0 : .35f))*Mathf.Min(travel*radius,.09f+fade*.07f));
                }
                wave.Upload(i==0 ? tint : new Color(1,.74f,.41f,tint.a),fade*(reduced ? .55f : .88f),i*4);
            }
            for(int i=0;i<chips.Length;i++)
            {
                Vector3 radial=VfxMotion.Radial(i*2.399963f);
                float height=air ? Mathf.Sin(i*3.5f)*outward : Mathf.Sin(t*Mathf.PI)*(plunge ? 1.2f : .55f);
                Vector3 p=point+Vector3.ProjectOnPlane(radial,normal)*radius*outward*(reduced ? .19f : .38f)+normal*height*(reduced ? .25f : 1);
                foreach(var chip in chips[i])
                {
                    chip.Pose(p,Quaternion.Euler(i*31+(reduced ? 0 : t*140),i*73,i*47),new Vector3(.13f,air ? .34f : .23f,.13f));
                    chip.Set(air ? tint : new Color(.28f,.18f,.22f,tint.a),fade,air ? .7f : .07f);
                }
            }
            for(int i=0;i<dust.Length;i++)
            {
                Vector3 p=Surface(i*Segments/dust.Length,outward*(plunge ? .54f : .36f))+normal*(.10f+t*(plunge ? .56f : .23f));
                float spread=.18f+outward*.85f;
                dust[i].Pose(p,VfxMotion.FaceCamera(p),new Vector3(spread,spread*(plunge ? .72f : .40f),1));
                dust[i].Set(new Color(.44f,.34f,.38f,tint.a),fade*.65f,0,t,i*2.7f);
            }
        }
    }
}

using UnityEngine;

namespace Astral
{
    // Dimensional contact: hot center, mineral fragments and sheared vapor. No gameplay state.
    public sealed class PlanetContactVfx : MonoBehaviour
    {
        VfxMatter.VfxPart glare;
        VfxMatter.VfxPart[][] chips;
        VfxMatter.VfxStrip[] streamers;
        VfxMatter.VfxPart vapor;
        bool splash,departure;
        Color tint;
        Vector3 center,normal,u,v;
        float born,size,life;
        int floor;
        bool gathering;
        static int live;
        static PlanetContactVfx Begin(string label,Transform parent,Vector3 point,Vector3 normal,Color tint,float life)
        {
            if(tint.a<=.001f || live>=64) return null;
            var go=new GameObject(label){layer=2};
            if(parent) go.transform.SetParent(parent,false);
            else if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) go.transform.SetParent(SectorWorld.Instance.EffectsRoot,false);
            var e=go.AddComponent<PlanetContactVfx>();e.center=point;e.normal=normal.sqrMagnitude>.01f ? normal.normalized : Vector3.up;
            e.u=Vector3.Cross(e.normal,Mathf.Abs(e.normal.y)>.9f ? Vector3.forward : Vector3.up).normalized;e.v=Vector3.Cross(e.normal,e.u);
            e.tint=tint;e.born=Time.time;e.life=life;
            e.floor=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            return e;
        }
        public static void Play(Vector3 point,Vector3 normal,Color tint,float size=.45f,bool gathering=false,Transform parent=null)
        {
            var e=Begin(gathering ? "VFX v2 / convergence" : "VFX v2 / mineral contact",parent,point,normal,tint,gathering ? .3f : .43f);
            if(!e) return;
            e.size=Mathf.Max(.08f,size);e.gathering=gathering;
            e.glare=VfxMatter.Sheet(e.transform,"Contact / compressed light");
            e.chips=new VfxMatter.VfxPart[PlanetVfxStyle.Reduced ? 3 : 7][];
            for(int i=0;i<e.chips.Length;i++) e.chips[i]=VfxMatter.ShapeParts("mineral-chip",e.transform,"Contact / splinter "+i);
            e.streamers=new VfxMatter.VfxStrip[3];
            for(int i=0;i<3;i++) e.streamers[i]=VfxMatter.Strip(e.transform,"Contact / torn vapor "+i,17,1);
            e.Draw();
        }
        internal static void PlayDeparture(AstralPlayer owner,Vector3 point)
        {
            var tint=PlanetVfxStyle.Color(PlanetVfxIdentity.Phobos);tint.a=PlanetVfxStyle.Opacity(owner);
            var e=Begin("Phobos / parting talons",owner.transform,point,Vector3.up,tint,.34f);
            if(!e) return;
            e.departure=true;
            e.chips=new[] { VfxMatter.ShapeParts("fear-talon",e.transform,"Phobos / left talon"),
                VfxMatter.ShapeParts("fear-talon",e.transform,"Phobos / right talon") };
            e.Draw();
        }
        internal static void PlayFieldHit(AstralPlayer owner,PlanetVfxIdentity id,Vector3 point,Vector3 normal)
        {
            bool water=id==PlanetVfxIdentity.Neptune;
            Color tint=PlanetVfxStyle.Color(id);tint.a=PlanetVfxStyle.Opacity(owner);
            var e=Begin(water ? "Neptune / contact spray" : "Pluto / contact exhalation",owner.transform,point,normal,tint,water ? .36f : .48f);
            if(!e) return;
            e.splash=water;
            if(water)
            {
                e.streamers=new VfxMatter.VfxStrip[3];
                for(int i=0;i<3;i++) e.streamers[i]=VfxMatter.Water(e.transform,"Neptune / splash "+i,11);
            }
            else e.vapor=VfxMatter.Vapor(e.transform,"Pluto / lifted vapor");
            e.Draw();
        }
        void Awake() { live++; }
        void OnDestroy() { live=Mathf.Max(0,live-1); }
        void Update()
        {
            if(Time.time-born>life || (RunDirector.Instance && floor!=RunDirector.Instance.Floor.Value.Revision)) { Destroy(gameObject);return; }
            if(!splash && !departure && vapor==null) Draw();
        }
        void LateUpdate() { if(splash || departure || vapor!=null) Draw(); }
        void Draw()
        {
            transform.SetPositionAndRotation(center,Quaternion.identity);
            float t=Mathf.Clamp01((Time.time-born)/life),ease=VfxMotion.EaseOut(t),fade=Mathf.Pow(1-t,1.4f);
            bool reduced=PlanetVfxStyle.Reduced;
            if(departure)
            {
                float spread=reduced ? .64f : ease;var face=VfxMotion.FaceCamera(center);
                for(int i=0;i<2;i++)
                {
                    float sign=i==0 ? -1 : 1;
                    Vector3 p=center+face*new Vector3(sign*(.28f+.46f*spread),.10f+.16f*spread,0);
                    foreach(var talon in chips[i])
                    {
                        talon.Pose(p,face*Quaternion.Euler(0,0,sign*(48-34*spread)),new Vector3(1.06f,1.35f,1));
                        talon.Set(tint,1-t*t,.17f);
                    }
                }
                return;
            }
            if(splash) { DrawSpray(t,reduced);return; }
            if(vapor!=null)
            {
                float rise=reduced ? .28f : ease;
                Vector3 p=center+normal*(.09f+.24f*rise)+Vector3.up*(.12f+.51f*rise);
                vapor.Pose(p,VfxMotion.FaceCamera(p),new Vector3(.82f+.36f*rise,.70f+.48f*rise,1));
                vapor.Set(tint,1-t*t,0,reduced ? 0 : t,.34f);return;
            }
            float flash=gathering ? Mathf.Sin(t*Mathf.PI)*.6f : Mathf.Clamp01(1-t*3.5f);
            glare.Pose(center,VfxMotion.FaceCamera(center),Vector3.one*size*(gathering ? 1.3f : 2.1f));glare.Set(tint,flash,1,t);
            for(int i=0;i<chips.Length;i++)
            {
                float a=i*2.399963f;Vector3 radial=u*Mathf.Cos(a)+v*Mathf.Sin(a);
                float travel=reduced ? .3f : gathering ? 1-ease : ease;
                Vector3 p=center+radial*size*travel+normal*(reduced ? .06f : Mathf.Sin(t*Mathf.PI)*size*.4f);
                Quaternion rotation=Quaternion.Euler(i*48+(reduced ? 0 : t*170),i*71,t*90);
                foreach(var chip in chips[i])
                {
                    chip.Pose(p,rotation,new Vector3(.23f,.55f,.22f)*size);
                    Color mineral=Color.Lerp(new Color(.20f,.16f,.22f,tint.a),tint,.5f);mineral.a=tint.a;
                    chip.Set(mineral,fade,.16f);if(reduced && i>=3) chip.Visible(false);
                }
            }
            for(int i=0;i<streamers.Length;i++)
            {
                var strip=streamers[i];float phase=i*Mathf.PI*2/3;
                if(reduced) { strip.Visible(false);continue; }
                for(int j=0;j<strip.Count;j++)
                {
                    float s=j/(float)(strip.Count-1),a=phase+s*1.4f;
                    Vector3 radial=u*Mathf.Cos(a)+v*Mathf.Sin(a);
                    float reach=gathering ? (1-ease)*.7f+s*.45f : ease*(.2f+s*.9f);
                    Vector3 p=center+radial*size*reach+normal*Mathf.Sin(s*Mathf.PI)*size*.15f;
                    strip.Point(j,p,normal*size*.15f*Mathf.Sin(s*Mathf.PI),Mathf.Sin(s*Mathf.PI));
                }
                strip.Upload(tint,fade*.7f,i*3);
            }
        }
        void DrawSpray(float t,bool reduced)
        {
            Vector3 side=Vector3.Cross(Vector3.up,normal).normalized;
            if(side.sqrMagnitude<.01f) side=Vector3.right;
            float spread=reduced ? .48f : VfxMotion.EaseOut(t);
            for(int i=0;i<3;i++)
            {
                var stroke=streamers[i];float wing=i-1;
                if(reduced && i==1) { stroke.Visible(false);continue; }
                for(int j=0;j<stroke.Count;j++)
                {
                    float s=j/(float)(stroke.Count-1),belly=Mathf.Sin(Mathf.PI*s);
                    Vector3 p=center+normal*(.04f+s*(.18f+.40f*spread))
                        +side*wing*s*(.24f+.37f*spread)+Vector3.up*(s*(.53f+.38f*spread)-s*s*.24f);
                    stroke.Point(j,p,side*((.055f+.07f*spread)*belly),belly);
                }
                stroke.Upload(tint,1-t*t,i);
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Live pictures of the real weapon models for the development panel. Each weapon stage gets its own
    // isolated slot in a hidden studio (layer 31, far below the map), its own small render texture and a
    // slow showcase sway. A portrait renders at most once per frame and only while the HUD asks for it.
    internal static class WeaponPortraits
    {
        const int Layer=31;
        const int Width=384,Height=240;
        const float Tilt=20;
        sealed class Entry
        {
            public RenderTexture Texture;
            public Transform Pivot,Model;
            public Quaternion Frame;
            public float Size;
            public int Frame0=-1,Slot,Wanted=-10;
        }
        static readonly Dictionary<string,Entry> entries=new Dictionary<string,Entry>();
        static GameObject studio;
        static Camera camera;
        static Light key,rim,fill;
        static Material firearmMaterial;
        static GameObject firearmPackage;
        static bool firearmLoaded;

        static readonly Vector3 Origin=new Vector3(2400,-900,0);

        // ------------------------------------------------------------------ catalogue of weapon stages
        internal static Texture Firearm(FirearmModel model)
        {
            string name=model switch { FirearmModel.Singularity => "Singularity", FirearmModel.Squall => "Squall", FirearmModel.Buckshot => "Buckshot", _ => "Carbine" };
            if(!firearmLoaded)
            {
                firearmLoaded=true;
                firearmPackage=Resources.Load<GameObject>("Firearms/Firearms");
                firearmMaterial=Resources.Load<Material>("Firearms/Firearms");
            }
            if(!firearmPackage) return null;
            var part=firearmPackage.transform.Find(name);
            return part ? Get("firearm-"+name,part.gameObject,firearmMaterial) : null;
        }
        internal static Texture Bow(BowStage stage)
        {
            var model=NebulaHeroVisual.BowModelFor(stage,out var material);
            return model ? Get("bow-"+stage,model,material) : null;
        }
        internal static Texture Hammer(GravihammerAsset spec,HammerBranch branch,HammerMastery mastery)
        {
            if(!spec) return null;
            var prefab=spec.ModelFor(branch,mastery);
            return prefab ? Get("hammer-"+prefab.name,prefab,null) : null;
        }
        internal static Texture Sword(SwordAsset spec,int tier)
        {
            if(!spec) return null;
            var prefab=tier>=3 ? spec.ShadowKatanaModel ? spec.ShadowKatanaModel : spec.KatanaModel : tier==2 ? spec.KatanaModel : spec.SwordModel;
            return prefab ? Get("sword-"+tier+"-"+prefab.name,prefab,null,tier>=3 && !spec.ShadowKatanaModel) : null;
        }
        internal static Texture Imprint(ImprintAsset spec,int tier,ImprintBranch branch)
        {
            if(!spec) return null;
            var prefab=tier<=1 || branch==ImprintBranch.None ? spec.ImprintModel :
                branch==ImprintBranch.Threshold ? (tier>=3 ? spec.PassageModel : spec.ThresholdModel) : (tier>=3 ? spec.MasqueradeModel : spec.DecoyModel);
            return prefab ? Get("imprint-"+prefab.name,prefab,spec.Finish) : null;
        }

        // ------------------------------------------------------------------ studio
        static Texture Get(string id,GameObject source,Material finish,bool shadow=false)
        {
            if(!source) return null;
            if(!entries.TryGetValue(id,out var entry) || !entry.Texture || !entry.Pivot)
            {
                entry=Create(id,source,finish,shadow);
                if(entry==null) return null;
                entries[id]=entry;
            }
            // Rendered in LateUpdate, never inside OnGUI; until its first render a portrait shows nothing.
            entry.Wanted=Time.frameCount;
            Driver.Ensure();
            return entry.Frame0>=0 ? entry.Texture : null;
        }

        static void EnsureStudio()
        {
            if(studio) return;
            studio=new GameObject("Weapon portrait studio"){hideFlags=HideFlags.HideAndDontSave};
            studio.transform.position=Origin;
            var cameraObject=new GameObject("Weapon portrait camera"){hideFlags=HideFlags.HideAndDontSave};
            cameraObject.transform.SetParent(studio.transform,false);
            camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
            camera.cullingMask=1<<Layer;camera.orthographic=true;camera.nearClipPlane=.05f;camera.farClipPlane=40;
            camera.allowHDR=false;camera.allowMSAA=true;camera.useOcclusionCulling=false;
            key=StudioLight("Key",new Color(1,.93f,.86f),1.35f,Quaternion.Euler(28,-38,0));
            rim=StudioLight("Rim",new Color(.62f,.48f,1),1.6f,Quaternion.Euler(-12,160,0));
            fill=StudioLight("Fill",new Color(.45f,.85f,.95f),.45f,Quaternion.Euler(60,60,0));
        }
        static Light StudioLight(string name,Color color,float intensity,Quaternion rotation)
        {
            var go=new GameObject("Weapon portrait "+name){hideFlags=HideFlags.HideAndDontSave};
            go.transform.SetParent(studio.transform,false);go.transform.rotation=rotation;
            var light=go.AddComponent<Light>();light.type=LightType.Directional;light.color=color;light.intensity=intensity;
            light.cullingMask=1<<Layer;light.shadows=LightShadows.None;light.enabled=false;
            return light;
        }

        static Entry Create(string id,GameObject source,Material finish,bool shadow)
        {
            EnsureStudio();
            var entry=new Entry{Slot=entries.Count};
            var pivot=new GameObject("Portrait "+id){hideFlags=HideFlags.HideAndDontSave}.transform;
            pivot.SetParent(studio.transform,false);
            pivot.localPosition=new Vector3(entry.Slot*30+30,0,0);
            var model=Object.Instantiate(source,pivot,false).transform;
            model.name=source.name;model.localPosition=Vector3.zero;model.localRotation=Quaternion.identity;model.localScale=Vector3.one;
            // A portrait is a picture: no behaviour, no physics, no shadows.
            foreach(var behaviour in model.GetComponentsInChildren<MonoBehaviour>(true)) Object.Destroy(behaviour);
            foreach(var collider in model.GetComponentsInChildren<Collider>(true)) Object.Destroy(collider);
            foreach(var part in model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=Layer;
            var renderers=model.GetComponentsInChildren<Renderer>(true);
            if(renderers.Length==0) { Object.Destroy(pivot.gameObject);return null; }
            var tintBlock=shadow ? new MaterialPropertyBlock() : null;
            if(shadow) tintBlock.SetColor("_Color",new Color(.16f,.09f,.26f));
            foreach(var renderer in renderers)
            {
                if(renderer is ParticleSystemRenderer) { renderer.enabled=false;continue; }
                if(finish)
                {
                    var materials=renderer.sharedMaterials;
                    for(int m=0;m<materials.Length;m++) materials[m]=finish;
                    renderer.sharedMaterials=materials;
                }
                renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
                renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                if(shadow) renderer.SetPropertyBlock(tintBlock);
            }

            // Bounds in the model's own frame (it sits at identity under the pivot right now).
            Bounds local=default;bool any=false;
            foreach(var renderer in renderers)
            {
                if(!renderer.enabled || renderer is ParticleSystemRenderer) continue;
                var b=renderer.bounds;b.center-=pivot.position;
                if(!any) { local=b;any=true; } else local.Encapsulate(b);
            }
            if(!any) { Object.Destroy(pivot.gameObject);return null; }
            // Longest side runs along the picture, rising slightly to the right; the next longest stands up.
            Vector3 size=local.size;
            Vector3[] axes={Vector3.right,Vector3.up,Vector3.forward};
            float[] lengths={size.x,size.y,size.z};
            int longest=0;for(int i=1;i<3;i++) if(lengths[i]>lengths[longest]) longest=i;
            int second=longest==0 ? 1 : 0;for(int i=0;i<3;i++) if(i!=longest && lengths[i]>lengths[second]) second=i;
            Vector3 a=axes[longest],b2=axes[second];
            var toFrame=Quaternion.Inverse(Quaternion.LookRotation(Vector3.Cross(a,b2),b2));
            entry.Frame=Quaternion.AngleAxis(Tilt,Vector3.forward)*toFrame;
            // The pivot rotates around the model's centre.
            model.localPosition=-local.center;
            var holder=new GameObject("Centre"){hideFlags=HideFlags.HideAndDontSave}.transform;
            holder.SetParent(pivot,false);model.SetParent(holder,false);
            entry.Pivot=pivot;entry.Model=holder;

            // Fit the framed silhouette into the picture.
            float halfW=0,halfH=0;
            for(int i=0;i<8;i++)
            {
                Vector3 corner=new Vector3((i&1)==0 ? local.min.x : local.max.x,(i&2)==0 ? local.min.y : local.max.y,(i&4)==0 ? local.min.z : local.max.z)-local.center;
                Vector3 p=entry.Frame*corner;
                halfW=Mathf.Max(halfW,Mathf.Abs(p.x));halfH=Mathf.Max(halfH,Mathf.Abs(p.y));
            }
            entry.Size=Mathf.Max(halfH,halfW*Height/(float)Width)*1.12f;
            entry.Texture=new RenderTexture(Width,Height,24,RenderTextureFormat.ARGB32){name="Weapon portrait "+id,antiAliasing=4,hideFlags=HideFlags.HideAndDontSave};
            entry.Texture.Create();
            return entry;
        }

        static void Render(Entry entry)
        {
            float time=Time.unscaledTime+entry.Slot*1.7f;
            bool calm=PlanetVfxStyle.Reduced;
            // Showcase sway: a slow roll around the weapon's own length and a gentle turn.
            Quaternion sway=calm ? Quaternion.identity :
                Quaternion.AngleAxis(Mathf.Sin(time*.7f)*26,Quaternion.AngleAxis(Tilt,Vector3.forward)*Vector3.right)*Quaternion.AngleAxis(Mathf.Sin(time*.45f)*16,Vector3.up);
            entry.Model.localRotation=sway*entry.Frame;
            entry.Model.localPosition=calm ? Vector3.zero : Vector3.up*Mathf.Sin(time*1.1f)*entry.Size*.03f;
            camera.transform.position=entry.Pivot.position+new Vector3(0,0,-12);
            camera.transform.rotation=Quaternion.identity;
            camera.orthographicSize=entry.Size;
            camera.aspect=Width/(float)Height;
            camera.targetTexture=entry.Texture;
            // Studio lights exist only for this render so they never touch the world or the hero portrait.
            key.enabled=rim.enabled=fill.enabled=true;
            var fog=RenderSettings.fog;RenderSettings.fog=false;
            camera.Render();
            RenderSettings.fog=fog;
            key.enabled=rim.enabled=fill.enabled=false;
            camera.targetTexture=null;
        }

        sealed class Driver : MonoBehaviour
        {
            static Driver instance;
            internal static void Ensure()
            {
                if(instance) return;
                var go=new GameObject("Weapon portrait driver"){hideFlags=HideFlags.HideAndDontSave};
                Object.DontDestroyOnLoad(go);instance=go.AddComponent<Driver>();
            }
            void LateUpdate()
            {
                foreach(var entry in entries.Values)
                    if(entry.Texture && entry.Pivot && Time.frameCount-entry.Wanted<=2 && entry.Frame0!=Time.frameCount)
                    { entry.Frame0=Time.frameCount;Render(entry); }
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            foreach(var entry in entries.Values) if(entry.Texture) { entry.Texture.Release();Object.Destroy(entry.Texture); }
            entries.Clear();
            if(studio) Object.Destroy(studio);
            studio=null;camera=null;key=rim=fill=null;firearmLoaded=false;firearmPackage=null;firearmMaterial=null;
        }
    }
}

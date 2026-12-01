using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // The follow camera no longer collides with props and walls (being pushed in front of them made it jitter).
    // Instead a soft see-through window opens around the hero and the reticle: whatever stands in front of them
    // (a prop, a wall, a whole batched room of rocks, mushrooms and roots) dissolves there in a screen-door
    // dither, and only there. An occluding renderer temporarily wears a copy of its own Standard material on a
    // shader that cuts that window (same textures, maps and tint); it gets its originals back once the view is
    // clear. Presentation only: colliders and gameplay are untouched.
    internal sealed class CameraOcclusion
    {
        const float FadeInSpeed=5f,FadeOutSpeed=2.8f,WindowRadius=1.7f,Range=45;
        static Shader windowShader;
        static readonly Dictionary<Material,Material> copies=new Dictionary<Material,Material>();
        static readonly int FadeId=Shader.PropertyToID("_Fade"),HoleId=Shader.PropertyToID("_AstralHole"),ReticleId=Shader.PropertyToID("_AstralHoleReticle");

        sealed class Faded
        {
            public Renderer Renderer;
            public Material[] Originals;
            public float Strength,Target;
        }
        readonly Dictionary<Renderer,Faded> faded=new Dictionary<Renderer,Faded>();
        readonly List<Renderer> candidates=new List<Renderer>();
        readonly HashSet<Renderer> occluding=new HashSet<Renderer>();
        readonly List<Renderer> finished=new List<Renderer>();
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        SectorWorld world;
        Transform worldRoot;
        int scannedChildren=-1;
        float nextScan;

        public void Update(Camera camera,Vector3 eye,Vector3 pivot,Transform hero,float dt)
        {
            if(!windowShader) windowShader=Resources.Load<Shader>("OcclusionDither");
            if(!windowShader || !windowShader.isSupported || !camera) return;
            var current=SectorWorld.Instance;
            if(current!=world || !worldRoot) { Clear();world=current;worldRoot=world ? world.transform : null;scannedChildren=-1; }
            if(!worldRoot) return;
            if(Time.unscaledTime>=nextScan) { nextScan=Time.unscaledTime+1.5f;Scan(); }

            // The window: centred on the hero's chest and on the reticle, cut only in front of the hero.
            Vector3 chest=hero ? hero.position+Vector3.up*1.05f : pivot;
            Vector3 view=camera.WorldToViewportPoint(chest);
            float depth=Mathf.Max(.5f,view.z);
            float radius=WindowRadius/(2*depth*Mathf.Tan(camera.fieldOfView*.5f*Mathf.Deg2Rad));
            Shader.SetGlobalVector(HoleId,new Vector4(view.x,view.y,radius,depth-.45f));
            Shader.SetGlobalVector(ReticleId,new Vector4(.5f,.5f,radius*.75f,camera.aspect));

            occluding.Clear();
            Vector3 feet=hero ? hero.position+Vector3.up*.3f : pivot;
            Vector3 reticle=eye+camera.transform.forward*(depth+1.5f);
            foreach(var renderer in candidates)
            {
                if(!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;
                var bounds=renderer.bounds;
                if(bounds.SqrDistance(eye)>Range*Range) continue;
                bounds.Expand(.6f);
                if(Blocks(bounds,eye,chest) || Blocks(bounds,eye,feet) || Blocks(bounds,eye,reticle) || bounds.Contains(eye)) occluding.Add(renderer);
            }
            foreach(var renderer in occluding)
            {
                if(!faded.TryGetValue(renderer,out var state))
                {
                    if(!Begin(renderer,out state)) continue;
                    faded[renderer]=state;
                }
                state.Target=1;
            }
            finished.Clear();
            foreach(var pair in faded)
            {
                var state=pair.Value;
                if(!state.Renderer) { finished.Add(pair.Key);continue; }
                if(!occluding.Contains(pair.Key)) state.Target=0;
                state.Strength=Mathf.MoveTowards(state.Strength,state.Target,dt*(state.Target>state.Strength ? FadeInSpeed : FadeOutSpeed));
                if(state.Strength<=.001f && state.Target<=0) { Restore(state);finished.Add(pair.Key);continue; }
                state.Renderer.GetPropertyBlock(block);block.SetFloat(FadeId,state.Strength);state.Renderer.SetPropertyBlock(block);
            }
            foreach(var renderer in finished) faded.Remove(renderer);
        }

        static bool Blocks(Bounds bounds,Vector3 from,Vector3 to)
        {
            Vector3 d=to-from;float length=d.magnitude;
            if(length<.05f) return false;
            return bounds.IntersectRay(new Ray(from,d/length),out float hit) && hit<length-.35f;
        }

        // Every opaque Standard-shaded mesh of the floor can stand in the way: props, batched decoration, roots,
        // walls and blocks. The ground, actors, effects, liquids and custom-shaded surfaces are left alone.
        void Scan()
        {
            int count=worldRoot.childCount+CountGenerated();
            if(count==scannedChildren) return;
            scannedChildren=count;
            candidates.Clear();
            foreach(var renderer in worldRoot.GetComponentsInChildren<Renderer>(true))
            {
                if(!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || renderer.gameObject.layer==2) continue;
                if(renderer.name.StartsWith("Open biome terrain") || renderer.GetComponentInParent<AstralEnemy>() || renderer.GetComponentInParent<AstralPlayer>()) continue;
                if(!Eligible(renderer.sharedMaterials)) continue;
                candidates.Add(renderer);
            }
        }
        int CountGenerated()
        {
            int total=0;
            foreach(Transform child in worldRoot) total+=child.childCount;
            return total;
        }
        static bool Eligible(Material[] materials)
        {
            if(materials==null || materials.Length==0) return false;
            foreach(var m in materials)
            {
                if(!m || !m.shader || m.renderQueue>=2500) return false;
                string name=m.shader.name;
                if(name!="Standard" && name!="Standard (Specular setup)" && name!="Astral/World/OcclusionDither") return false;
            }
            return true;
        }

        bool Begin(Renderer renderer,out Faded state)
        {
            state=null;
            var originals=renderer.sharedMaterials;
            if(!Eligible(originals)) return false;
            var swapped=new Material[originals.Length];
            for(int i=0;i<originals.Length;i++) swapped[i]=WindowCopy(originals[i]);
            renderer.sharedMaterials=swapped;
            state=new Faded{Renderer=renderer,Originals=originals};
            return true;
        }

        static Material WindowCopy(Material source)
        {
            if(source.shader==windowShader) return source;
            if(copies.TryGetValue(source,out var copy) && copy) return copy;
            copy=new Material(windowShader){name=source.name+" (see-through)",hideFlags=HideFlags.DontSave};
            void Texture(string name)
            {
                if(!source.HasProperty(name) || !source.GetTexture(name)) return;
                copy.SetTexture(name,source.GetTexture(name));
                copy.SetTextureScale(name,source.GetTextureScale(name));copy.SetTextureOffset(name,source.GetTextureOffset(name));
            }
            void Number(string name) { if(source.HasProperty(name)) copy.SetFloat(name,source.GetFloat(name)); }
            Texture("_MainTex");Texture("_BumpMap");Texture("_MetallicGlossMap");Texture("_OcclusionMap");
            copy.SetColor("_Color",source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white);
            Number("_BumpScale");Number("_Metallic");Number("_Glossiness");Number("_GlossMapScale");Number("_OcclusionStrength");Number("_Cutoff");
            if(source.IsKeywordEnabled("_EMISSION") && source.HasProperty("_EmissionColor"))
            {
                copy.SetColor("_EmissionColor",source.GetColor("_EmissionColor"));
                Texture("_EmissionMap");
            }
            else copy.SetColor("_EmissionColor",Color.black);
            copy.SetFloat("_MetallicMap",source.HasProperty("_MetallicGlossMap") && source.GetTexture("_MetallicGlossMap") ? 1 : 0);
            copy.SetFloat("_AlphaClip",source.IsKeywordEnabled("_ALPHATEST_ON") ? 1 : 0);
            copy.SetFloat("_HasEmissionMap",source.HasProperty("_EmissionMap") && source.GetTexture("_EmissionMap") ? 1 : 0);
            copies[source]=copy;
            return copy;
        }

        static void Restore(Faded state)
        {
            if(!state.Renderer) return;
            state.Renderer.sharedMaterials=state.Originals;
            var block=new MaterialPropertyBlock();
            state.Renderer.GetPropertyBlock(block);
            if(!block.isEmpty) { block.SetFloat(FadeId,0);state.Renderer.SetPropertyBlock(block); }
        }

        public void Clear()
        {
            foreach(var state in faded.Values) Restore(state);
            faded.Clear();candidates.Clear();occluding.Clear();scannedChildren=-1;
        }
    }
}

using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // The follow camera no longer collides with props and walls (being pushed in front of them made it jitter).
    // Whatever stands between the lens and the hero, or right in front of the lens, dissolves into a screen-door
    // dither instead, so the hero and the spot under the reticle stay visible. Faded renderers temporarily wear a
    // dithered copy of their own material (same texture, tint and normal map) and get their originals back once
    // the view is clear again. Presentation only: colliders and gameplay are untouched.
    internal sealed class CameraOcclusion
    {
        const int WorldMask=~(1<<2);
        const float SeeThrough=.22f,FadeOutSpeed=5.5f,FadeInSpeed=3.2f,MaxObjectSize=48;
        static Shader ditherShader;
        static readonly Dictionary<Material,Material> ditherCopies=new Dictionary<Material,Material>();
        static readonly int FadeId=Shader.PropertyToID("_Fade");

        sealed class Faded
        {
            public Renderer Renderer;
            public Material[] Originals;
            public float Alpha=1,Target=1;
        }
        readonly Dictionary<Renderer,Faded> faded=new Dictionary<Renderer,Faded>();
        readonly Dictionary<int,Renderer[]> colliderRenderers=new Dictionary<int,Renderer[]>();
        readonly HashSet<Renderer> occluding=new HashSet<Renderer>();
        readonly List<Renderer> finished=new List<Renderer>();
        readonly RaycastHit[] hits=new RaycastHit[48];
        readonly Collider[] inside=new Collider[24];
        readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        SectorWorld world;

        public void Update(Vector3 eye,Vector3 pivot,Transform hero,float dt)
        {
            if(!ditherShader) ditherShader=Resources.Load<Shader>("OcclusionDither");
            if(!ditherShader || !ditherShader.isSupported) return;
            if(world!=SectorWorld.Instance) { Clear();world=SectorWorld.Instance; }
            occluding.Clear();
            Vector3 toEye=eye-pivot;float span=toEye.magnitude;
            if(span>.05f)
            {
                // The sightline to the hero's chest, wide enough to keep the hero and the swing around it clear.
                Collect(Physics.SphereCastNonAlloc(pivot,.55f,toEye/span,hits,span+.25f,WorldMask,QueryTriggerInteraction.Ignore),hero);
                // The sightline to the hero's feet: low cover in front of the lens.
                Vector3 feet=hero ? hero.position+Vector3.up*.65f : pivot;
                Vector3 low=eye-feet;float lowSpan=low.magnitude;
                if(lowSpan>.05f) Collect(Physics.SphereCastNonAlloc(feet,.3f,low/lowSpan,hits,lowSpan,WorldMask,QueryTriggerInteraction.Ignore),hero);
            }
            int count=Physics.OverlapSphereNonAlloc(eye,.45f,inside,WorldMask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<count;i++) Mark(inside[i],hero);

            foreach(var renderer in occluding)
            {
                if(!faded.TryGetValue(renderer,out var state))
                {
                    if(!Begin(renderer,out state)) continue;
                    faded[renderer]=state;
                }
                state.Target=SeeThrough;
            }
            finished.Clear();
            foreach(var pair in faded)
            {
                var state=pair.Value;
                if(!state.Renderer) { finished.Add(pair.Key);continue; }
                if(!occluding.Contains(pair.Key)) state.Target=1;
                state.Alpha=Mathf.MoveTowards(state.Alpha,state.Target,dt*(state.Target<state.Alpha ? FadeOutSpeed : FadeInSpeed));
                if(state.Alpha>=.999f && state.Target>=1) { Restore(state);finished.Add(pair.Key);continue; }
                state.Renderer.GetPropertyBlock(block);block.SetFloat(FadeId,state.Alpha);state.Renderer.SetPropertyBlock(block);
            }
            foreach(var renderer in finished) faded.Remove(renderer);
        }

        void Collect(int count,Transform hero)
        {
            for(int i=0;i<count;i++) Mark(hits[i].collider,hero);
        }

        void Mark(Collider collider,Transform hero)
        {
            if(!collider || hero && collider.transform.IsChildOf(hero)) return;
            if(collider.bounds.size.x>MaxObjectSize || collider.bounds.size.z>MaxObjectSize) return;   // the ground itself
            if(collider.GetComponentInParent<AstralPlayer>() || collider.GetComponentInParent<AstralEnemy>()) return;
            foreach(var renderer in RenderersOf(collider)) if(renderer) occluding.Add(renderer);
        }

        // A prop's fitted collision lives beside its model: climb to the nearest ancestor that owns renderers.
        Renderer[] RenderersOf(Collider collider)
        {
            int id=collider.GetInstanceID();
            if(colliderRenderers.TryGetValue(id,out var found)) return found;
            var list=new List<Renderer>();
            Transform node=collider.transform;
            for(int depth=0;depth<3 && node && list.Count==0;depth++,node=node.parent)
            {
                if(world && node==world.EffectsRoot) break;
                foreach(var r in node.GetComponentsInChildren<Renderer>())
                {
                    if(!(r is MeshRenderer || r is SkinnedMeshRenderer) || !r.enabled) continue;
                    var size=r.bounds.size;
                    if(size.x>MaxObjectSize || size.z>MaxObjectSize) continue;
                    if(r.gameObject.layer==2) continue;
                    list.Add(r);
                }
                if(list.Count>24) { list.Clear();break; }   // a whole room module, not one object
            }
            found=list.ToArray();colliderRenderers[id]=found;
            return found;
        }

        bool Begin(Renderer renderer,out Faded state)
        {
            state=null;
            var originals=renderer.sharedMaterials;
            if(originals==null || originals.Length==0) return false;
            var copies=new Material[originals.Length];
            for(int i=0;i<originals.Length;i++)
            {
                var source=originals[i];
                if(!source) return false;
                if(source.renderQueue>=3000) return false;   // already see-through (glass, liquids, glows)
                copies[i]=DitherCopy(source);
            }
            renderer.sharedMaterials=copies;
            state=new Faded{Renderer=renderer,Originals=originals};
            return true;
        }

        static Material DitherCopy(Material source)
        {
            if(ditherCopies.TryGetValue(source,out var copy) && copy) return copy;
            copy=new Material(ditherShader){name=source.name+" (see-through)",hideFlags=HideFlags.DontSave};
            Texture main=source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null;
            if(main) { copy.SetTexture("_MainTex",main);copy.SetTextureScale("_MainTex",source.HasProperty("_MainTex") ? source.GetTextureScale("_MainTex") : Vector2.one); }
            Color tint=source.HasProperty("_Color") ? source.GetColor("_Color") : source.HasProperty("_BaseColor") ? source.GetColor("_BaseColor") : Color.white;
            copy.SetColor("_Color",tint);
            if(source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap")) copy.SetTexture("_BumpMap",source.GetTexture("_BumpMap"));
            if(source.HasProperty("_EmissionColor") && source.IsKeywordEnabled("_EMISSION")) copy.SetColor("_EmissionColor",source.GetColor("_EmissionColor"));
            if(source.HasProperty("_Glossiness")) copy.SetFloat("_Glossiness",source.GetFloat("_Glossiness"));
            ditherCopies[source]=copy;
            return copy;
        }

        static void Restore(Faded state)
        {
            if(!state.Renderer) return;
            state.Renderer.sharedMaterials=state.Originals;
            var block=new MaterialPropertyBlock();
            state.Renderer.GetPropertyBlock(block);
            if(!block.isEmpty) { block.SetFloat(FadeId,1);state.Renderer.SetPropertyBlock(block); }
        }

        public void Clear()
        {
            foreach(var state in faded.Values) Restore(state);
            faded.Clear();colliderRenderers.Clear();occluding.Clear();
        }
    }
}

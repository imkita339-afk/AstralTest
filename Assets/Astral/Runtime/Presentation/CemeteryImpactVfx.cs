using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // A bounded pool, no rigidbodies, point lights, or independent gameplay damage.
    public sealed class CemeteryImpactVfx : MonoBehaviour
    {
        const int Capacity=12,Count=8;
        static readonly List<CemeteryImpactVfx> Pool=new List<CemeteryImpactVfx>();
        readonly Transform[] pieces=new Transform[Count];
        readonly Renderer[] renderers=new Renderer[Count];
        MaterialPropertyBlock block;
        Material ownedMaterial;
        float age,radius;int style;bool reduced;
        static readonly int ColorId=Shader.PropertyToID("_Color");
        public static void Emit(Vector3 point,Vector3 normal,int style,float radius)
        {
            CemeteryImpactVfx effect=null;
            for(int i=Pool.Count-1;i>=0;i--)
            {
                if(!Pool[i]) { Pool.RemoveAt(i);continue; }
                if(!Pool[i].gameObject.activeSelf) effect=Pool[i];
            }
            if(!effect && Pool.Count<Capacity)
            { effect=new GameObject("Pooled cemetery contact"){layer=2}.AddComponent<CemeteryImpactVfx>();effect.Initialize();Pool.Add(effect); }
            if(!effect) return;
            effect.style=style;effect.radius=Mathf.Clamp(radius,.4f,4);effect.age=0;
            effect.reduced=AstralSession.Instance && AstralSession.Instance.ReducedEffects;
            effect.transform.SetPositionAndRotation(point+normal*.04f,Quaternion.FromToRotation(Vector3.up,normal.sqrMagnitude>.01f ? normal : Vector3.up));
            if(SectorWorld.Instance && SectorWorld.Instance.EffectsRoot) effect.transform.SetParent(SectorWorld.Instance.EffectsRoot,true);
            effect.gameObject.SetActive(true);effect.Draw();
        }
        void Initialize()
        {
            block=new MaterialPropertyBlock();
            // EffectsRoot belongs to the generated floor. Its legacy teardown destroys every
            // material below that root. Never lend it the Resources asset: destroying that asset
            // also invalidates all future Resources.Load calls in this player session.
            ownedMaterial=new Material(CemeteryPolishGeometry.Material("LaserEnergy")){name="LaserEnergy (owned cemetery contact instance)"};
            for(int i=0;i<Count;i++) renderers[i]=CemeteryPolishGeometry.Renderer("Contact filament "+i,transform,CemeteryPolishGeometry.Sphere,ownedMaterial,out pieces[i]);
        }
        void Update() { age+=Time.deltaTime;if(age>.5f) { gameObject.SetActive(false);return; }Draw(); }
        void Draw()
        {
            float t=age/.5f,fade=(1-t)*(1-t);int count=reduced ? 4 : Count;
            for(int i=0;i<Count;i++)
            {
                renderers[i].enabled=i<count;if(i>=count) continue;
                float a=i*Mathf.PI*2/count;Vector3 radial=new Vector3(Mathf.Cos(a),0,Mathf.Sin(a));
                float spread=style==0 ? radius*.18f : radius*(.12f+.65f*t);
                pieces[i].localPosition=radial*spread+Vector3.up*(style==1 ? Mathf.Sin(t*Mathf.PI)*.13f : .03f+t*.12f);
                Vector3 along=style==0 ? radial+Vector3.up*.6f : radial;
                pieces[i].localRotation=Quaternion.LookRotation(along);
                float width=(style==1 ? .10f : .045f)*fade;
                pieces[i].localScale=new Vector3(width,width,(style==0 ? .45f : radius*.12f)*fade);
                Color color=style==2 ? new Color(.28f,.5f,1,.6f*fade) : style==1 ? new Color(.42f,.14f,.75f,.55f*fade) : new Color(.85f,.55f,1,.8f*fade);
                if(style==3)
                {
                    float loft=Mathf.Sin(Mathf.PI*t)*(.26f+.10f*(i%3))*radius;
                    pieces[i].localPosition+=Vector3.up*loft;
                    pieces[i].localScale=new Vector3(.07f,.11f,.17f)*radius*fade;
                    pieces[i].Rotate(i*31+t*180,i*43,t*75);
                    color=Color.Lerp(new Color(.96f,.67f,.32f,fade),new Color(.38f,.26f,.20f,fade),t);
                }
                block.SetColor(ColorId,color);renderers[i].SetPropertyBlock(block);
            }
        }
        void OnDestroy() {if(ownedMaterial) Destroy(ownedMaterial);}
    }
}

using System.Collections.Generic;
using Astral.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    public sealed class WorldVegetationPatch : MonoBehaviour
    {
        Mesh nearMesh,farMesh;
        Renderer nearRenderer,farRenderer;
        Material material;
        MaterialPropertyBlock properties;
        Transform view;
        Vector3 center;
        float nextCheck;
        Vector3[] anchors;
        public BiomeId Biome { get; private set; }
        public int CurrentLod { get; private set; }
        public int TuftCount => anchors == null ? 0 : anchors.Length;
        public IReadOnlyList<Vector3> Anchors => anchors;
        public const float NearDistance=28, FarDistance=68;
        public static WorldVegetationPatch Create(Transform parent, Vector3 center, Vector3[] points, Vector3[] normals, BiomeId biome, int seed)
        {
            var go=new GameObject("Biome foliage / "+biome){layer=2};go.transform.SetParent(parent,false);
            var patch=go.AddComponent<WorldVegetationPatch>();patch.center=center;patch.anchors=points;patch.Biome=biome;patch.Build(points,normals,seed);return patch;
        }
        void Build(Vector3[] points,Vector3[] ups,int seed)
        {
            var near=new WorldMeshDraft();var far=new WorldMeshDraft();var rng=new System.Random(seed);
            Color root=Biome==BiomeId.StarCemetery ? new Color(.36f,.31f,.43f,0) : Biome==BiomeId.Mycelium ? new Color(.30f,.36f,.22f,0) : new Color(.26f,.29f,.16f,0);
            Color tip=Biome==BiomeId.StarCemetery ? new Color(.79f,.72f,.88f,1) : Biome==BiomeId.Mycelium ? new Color(.67f,.50f,.72f,1) : new Color(.47f,.49f,.28f,1);
            for(int i=0;i<points.Length;i++)
            {
                int blades=Biome==BiomeId.Mycelium ? 5 : Biome==BiomeId.StarCemetery ? 4 : 3;
                for(int j=0;j<blades;j++)
                {
                    float yaw=(float)rng.NextDouble()*360;
                    Vector3 side=Quaternion.AngleAxis(yaw,ups[i])*Vector3.Cross(ups[i],Vector3.forward).normalized;
                    if(side.sqrMagnitude<.1f)side=Vector3.right;
                    float h=(.16f+(float)rng.NextDouble()*.24f)*(Biome==BiomeId.WasteChute ? .46f : 1);
                    float w=Biome==BiomeId.Mycelium ? .014f : .019f;
                    Vector3 p=points[i]+side*((float)rng.NextDouble()-.5f)*.15f;
                    Vector3 bend=Vector3.Cross(ups[i],side)*h*(.15f+(float)rng.NextDouble()*.2f);
                    AddBlade(near,p,ups[i],side,bend,h,w,root,tip,Biome==BiomeId.Mycelium);
                    if(i%3==0 && j==0)AddBlade(far,p,ups[i],side,bend,h,w,root,tip,Biome==BiomeId.Mycelium);
                }
            }
            nearMesh=near.Build("Biome foliage near / "+Biome);farMesh=far.Build("Biome foliage far / "+Biome);
            material=new Material(Resources.Load<Shader>("WorldPolish/Foliage")){name="env_polish_Foliage_"+Biome};
            material.SetFloat("_Wind",Biome==BiomeId.WasteChute ? .022f : .055f);
            material.SetFloat("_Glow",Biome==BiomeId.Mycelium ? .045f : .015f);
            properties=new MaterialPropertyBlock();nearRenderer=Render("Foliage near",nearMesh);farRenderer=Render("Foliage far",farMesh);
            nearRenderer.enabled=farRenderer.enabled=false;
        }
        Renderer Render(string name,Mesh mesh)
        {
            var go=new GameObject(name){layer=2};go.transform.SetParent(transform,false);go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=true;return r;
        }
        static void AddBlade(WorldMeshDraft d,Vector3 p,Vector3 up,Vector3 side,Vector3 bend,float h,float w,Color root,Color tip,bool shoot)
        {
            Vector3 a=p-side*w,b=p+side*w,c=p+up*h*.58f+side*w*.55f+bend*.4f,e=p+up*h*.58f-side*w*.55f+bend*.4f,t=p+up*h+bend;
            Vector3 n=Vector3.Cross(side,up).normalized;var middle=Color.Lerp(root,tip,.58f);
            d.Leaf(a,b,c,n,root,root,middle);d.Leaf(a,c,e,n,root,middle,middle);d.Leaf(e,c,t,n,middle,middle,tip);
            if(shoot)
            {
                Vector3 leaf=p+up*h*.68f+bend*.55f;Vector3 across=side*h*.22f;
                d.Leaf(leaf,leaf+across+up*.025f,leaf+up*.06f,n,middle,tip,tip);
                d.Leaf(leaf,leaf+up*.06f,leaf-across+up*.025f,n,middle,tip,tip);
            }
        }
        void LateUpdate()
        {
            if(Time.unscaledTime<nextCheck)return;nextCheck=Time.unscaledTime+.15f;
            if(!view && Camera.main)view=Camera.main.transform;
            float distance=view ? Vector3.Distance(view.position,transform.TransformPoint(center)) : float.MaxValue;
            CurrentLod=distance<NearDistance ? 0 : distance<FarDistance ? 1 : 2;
            nearRenderer.enabled=CurrentLod==0;farRenderer.enabled=CurrentLod==1;
            properties.SetFloat("_DetailFade",1-Mathf.InverseLerp(54,FarDistance,distance));
            properties.SetFloat("_Reduced",AstralSession.Instance && AstralSession.Instance.ReducedEffects ? 1 : 0);
            nearRenderer.SetPropertyBlock(properties);farRenderer.SetPropertyBlock(properties);
        }
        void OnDestroy() { WorldPolishLifetime.Release(nearMesh);WorldPolishLifetime.Release(farMesh);WorldPolishLifetime.Release(material); }
    }
}

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Render-only building blocks. Shared authored meshes; dynamic ribbons have explicit ownership.
    internal static class VfxMatter
    {
        [Serializable] sealed class Library { public Shape[] shapes; }
        [Serializable] sealed class Shape { public string id;public PartData[] parts; }
        [Serializable] sealed class PartData { public string name;public Vector3[] vertices;public Vector2[] uv;public int[] triangles; }
        internal struct PartMesh { public string Name;public Mesh Mesh; }
        static readonly Dictionary<string,PartMesh[]> shapes=new Dictionary<string,PartMesh[]>();
        static Material solid,marsSolid,veil,energy,front,glare,smoke,water,vapor;
        static Mesh quad;
        static bool initialized;
        static readonly int TintId=Shader.PropertyToID("_Tint"),EmissionId=Shader.PropertyToID("_Emission"),MotionId=Shader.PropertyToID("_Motion"),SeedId=Shader.PropertyToID("_Seed"),ProgressId=Shader.PropertyToID("_Progress");
        static void Initialize()
        {
            if(initialized) return;initialized=true;Application.quitting+=Release;
            var source=Resources.Load<TextAsset>("PlanetVfxV2/Shapes");
            if(source)
            {
                foreach(var shape in JsonUtility.FromJson<Library>(source.text).shapes)
                {
                    var parts=new PartMesh[shape.parts.Length];
                    for(int i=0;i<parts.Length;i++)
                    {
                        var p=shape.parts[i];var mesh=new Mesh{name="VFX v2 / "+shape.id+" / "+p.name,hideFlags=HideFlags.HideAndDontSave};
                        mesh.vertices=p.vertices;mesh.triangles=p.triangles;mesh.uv=p.uv;mesh.RecalculateNormals();mesh.RecalculateBounds();
                        parts[i]=new PartMesh{Name=p.name,Mesh=mesh};
                    }
                    shapes.Add(shape.id,parts);
                }
            }
            solid=Material("PlanetVfxV2/FacetedMatter",0);marsSolid=Material("PlanetVfxV2/FacetedMatterDepth",0);veil=Material("PlanetVfxV2/FlowMatter",0);
            energy=Material("PlanetVfxV2/FlowMatter",1);front=Material("PlanetVfxV2/FlowMatter",2);
            glare=Material("PlanetVfxV2/ImpactMatter",0);smoke=Material("PlanetVfxV2/ImpactMatter",1);
            quad=new Mesh{name="VFX v2 / soft sheet",hideFlags=HideFlags.HideAndDontSave};
            quad.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
            quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};quad.triangles=new[]{0,2,1,0,3,2};quad.RecalculateNormals();
        }
        static Material Material(string path,float mode)
        {
            var shader=Resources.Load<Shader>(path);
            if(!shader || !shader.isSupported) { Debug.LogWarning("VFX v2 shader unavailable: "+path);shader=Shader.Find("Sprites/Default"); }
            var material=new Material(shader){name=path+" / "+mode,hideFlags=HideFlags.HideAndDontSave};
            material.SetFloat("_Mode",mode);return material;
        }
        internal static VfxPart[] ShapeParts(string shape,Transform parent,string label)
        {
            Initialize();if(!shapes.TryGetValue(shape,out var parts)) return Array.Empty<VfxPart>();
            var result=new VfxPart[parts.Length];
            bool layeredMineral=shape=="mars-lance";
            for(int i=0;i<parts.Length;i++) result[i]=new VfxPart(label+" / "+parts[i].Name,parent,parts[i].Mesh,layeredMineral ? marsSolid : solid,parts[i].Name,layeredMineral);
            return result;
        }
        internal static VfxPart Sheet(Transform parent,string label,bool mist=false)
        { Initialize();return new VfxPart(label,parent,quad,mist ? smoke : glare,"sheet"); }
        internal static VfxStrip Water(Transform parent,string label,int samples)
        {
            Initialize();
            if(!water) water=Material("PlanetVfxV2/BreakingWater",0);
            return new VfxStrip(label,parent,samples,water);
        }
        internal static VfxPart Vapor(Transform parent,string label)
        {
            Initialize();
            if(!vapor) vapor=Material("PlanetVfxV2/PlutoVapor",0);
            return new VfxPart(label,parent,quad,vapor,"vapor");
        }
        internal static VfxStrip Strip(Transform parent,string label,int samples=33,int mode=0)
        {
            Initialize();return new VfxStrip(label,parent,samples,mode==2 ? front : mode==1 ? energy : veil);
        }
        internal sealed class VfxPart
        {
            public readonly Transform Transform;
            public readonly MeshRenderer Renderer;
            public readonly string Name;
            readonly bool linearAlbedo;
            readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
            internal VfxPart(string name,Transform parent,Mesh mesh,Material material,string part,bool linearAlbedo=false)
            {
                var go=new GameObject(name){layer=2};Transform=go.transform;Transform.SetParent(parent,false);Name=part;this.linearAlbedo=linearAlbedo;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;Renderer=go.AddComponent<MeshRenderer>();Renderer.sharedMaterial=material;
                Renderer.shadowCastingMode=ShadowCastingMode.Off;Renderer.receiveShadows=false;Renderer.lightProbeUsage=LightProbeUsage.Off;Renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            }
            public void Set(Color tint,float opacity=1,float emission=0,float phase=0,float seed=0)
            {
                tint.a*=Mathf.Clamp01(opacity);
                // Mars' authored albedo is linear, like its native mesh review. Do not apply
                // MPB.SetColor's project-dependent sRGB conversion to this explicit data.
                if(linearAlbedo) properties.SetVector(TintId,new Vector4(tint.r,tint.g,tint.b,tint.a));
                else properties.SetColor(TintId,tint);
                properties.SetFloat(EmissionId,emission);
                properties.SetFloat(MotionId,PlanetVfxStyle.Reduced ? 0 : 1);properties.SetFloat(ProgressId,phase);properties.SetFloat(SeedId,seed);Renderer.SetPropertyBlock(properties);
                Renderer.enabled=tint.a>.002f;
            }
            public void Pose(Vector3 position,Quaternion rotation,Vector3 scale)
            { Transform.SetPositionAndRotation(position,rotation);Transform.localScale=scale; }
            public void Visible(bool value) { Renderer.enabled=value; }
        }
        internal sealed class VfxStrip
        {
            public readonly Transform Transform;
            public readonly MeshRenderer Renderer;
            readonly Mesh mesh;
            readonly Vector3[] vertices;
            readonly Color[] colors;
            readonly MaterialPropertyBlock properties=new MaterialPropertyBlock();
            public readonly int Count;
            internal VfxStrip(string name,Transform parent,int samples,Material material)
            {
                var go=new GameObject(name){layer=2};Transform=go.transform;Transform.SetParent(parent,false);Count=samples;
                mesh=new Mesh{name=name,hideFlags=HideFlags.HideAndDontSave};mesh.MarkDynamic();
                vertices=new Vector3[samples*2];colors=new Color[samples*2];var uv=new Vector2[samples*2];var triangles=new int[(samples-1)*6];
                for(int i=0;i<samples;i++)
                {
                    uv[i*2]=new Vector2(i/(float)(samples-1),0);uv[i*2+1]=new Vector2(i/(float)(samples-1),1);
                    if(i>=samples-1) continue;int j=i*6,k=i*2;
                    triangles[j]=k;triangles[j+1]=k+1;triangles[j+2]=k+3;triangles[j+3]=k;triangles[j+4]=k+3;triangles[j+5]=k+2;
                }
                mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=triangles;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;Renderer=go.AddComponent<MeshRenderer>();Renderer.sharedMaterial=material;
                Renderer.shadowCastingMode=ShadowCastingMode.Off;Renderer.receiveShadows=false;Renderer.lightProbeUsage=LightProbeUsage.Off;Renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                go.AddComponent<VfxDynamicMeshOwner>().Owned=mesh;
            }
            public void Point(int i,Vector3 center,Vector3 halfWidth,float alpha=1)
            {
                vertices[i*2]=Transform.InverseTransformPoint(center-halfWidth);vertices[i*2+1]=Transform.InverseTransformPoint(center+halfWidth);
                colors[i*2]=colors[i*2+1]=new Color(1,1,1,alpha);
            }
            public void Upload(Color tint,float alpha=1,float seed=0)
            {
                mesh.vertices=vertices;mesh.colors=colors;mesh.RecalculateBounds();
                SetTint(tint,alpha,seed);
            }
            public void SetTint(Color tint,float alpha=1,float seed=0)
            {
                tint.a*=Mathf.Clamp01(alpha);properties.SetColor(TintId,tint);properties.SetFloat(MotionId,PlanetVfxStyle.Reduced ? 0 : 1);properties.SetFloat(SeedId,seed);
                Renderer.SetPropertyBlock(properties);Renderer.enabled=tint.a>.002f;
            }
            public void Visible(bool value) { Renderer.enabled=value; }
        }
        internal static void SetMineral(VfxPart[] parts,Color glow,float alpha=1)
        {
            foreach(var p in parts)
            {
                Color c=p.Name=="ember" ? glow : p.Name=="bevel" ? new Color(.47f,.51f,.57f,glow.a) : p.Name=="bronze" ? new Color(.30f,.18f,.105f,glow.a) : new Color(.105f,.065f,.09f,glow.a);
                p.Set(c,alpha,p.Name=="ember" ? 1.8f : 0);
            }
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Release()
        {
            Application.quitting-=Release;
            foreach(var parts in shapes.Values) foreach(var p in parts) if(p.Mesh) UnityEngine.Object.Destroy(p.Mesh);
            shapes.Clear();foreach(var m in new[]{solid,marsSolid,veil,energy,front,glare,smoke,water,vapor}) if(m) UnityEngine.Object.Destroy(m);
            if(quad) UnityEngine.Object.Destroy(quad);initialized=false;
        }
    }
    internal sealed class VfxDynamicMeshOwner : MonoBehaviour
    {
        public Mesh Owned;
        void OnDestroy() { if(Owned) Destroy(Owned); }
    }
}

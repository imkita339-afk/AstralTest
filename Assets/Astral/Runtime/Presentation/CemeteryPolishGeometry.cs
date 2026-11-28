using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Shared immutable primitives/material assets; no native Unity objects in MonoBehaviour initializers.
    public static class CemeteryPolishGeometry
    {
        static Mesh sphere,cube;
        static readonly Dictionary<string,Material> Materials=new Dictionary<string,Material>();
        public static Material Material(string name)
        {
            if(Materials.TryGetValue(name,out var material) && material) return material;
            material=Resources.Load<Material>("CemeteryPolish/"+name);
            if(!material) { Debug.LogError("Missing authored cemetery polish material: "+name);return null; }
            Materials[name]=material;return material;
        }
        public static Mesh Sphere => sphere ? sphere : sphere=MakeSphere();
        public static Mesh Cube => cube ? cube : cube=MakeCube();
        public static MeshRenderer Renderer(string name,Transform parent,Mesh mesh,Material material,out Transform node)
        {
            var go=new GameObject(name){layer=2};node=go.transform;node.SetParent(parent,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            return renderer;
        }
        static void Tri(List<int> indices,List<Vector3> vertices,int a,int b,int c,Vector3 normal)
        {
            if(Vector3.Dot(Vector3.Cross(vertices[b]-vertices[a],vertices[c]-vertices[a]),normal)<0) { int temp=b;b=c;c=temp; }
            indices.Add(a);indices.Add(b);indices.Add(c);
        }
        static Mesh MakeSphere()
        {
            const int rings=12,sides=20;var v=new List<Vector3>();var n=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
            for(int y=0;y<=rings;y++) for(int x=0;x<=sides;x++)
            {
                float phi=y*Mathf.PI/rings,a=x*Mathf.PI*2/sides;
                Vector3 p=new Vector3(Mathf.Sin(phi)*Mathf.Cos(a),Mathf.Cos(phi),Mathf.Sin(phi)*Mathf.Sin(a));
                v.Add(p);n.Add(p);uv.Add(new Vector2(x/(float)sides,y/(float)rings));
            }
            for(int y=0;y<rings;y++) for(int x=0;x<sides;x++)
            {
                int a=y*(sides+1)+x,b=a+sides+1;
                if(y>0) Tri(t,v,a,b,a+1,v[a]+v[b]+v[a+1]);
                if(y<rings-1) Tri(t,v,a+1,b,b+1,v[a+1]+v[b]+v[b+1]);
            }
            var colors=new Color[v.Count];for(int i=0;i<colors.Length;i++) colors[i]=Color.white;
            var mesh=new Mesh{name="Cemetery shared outward sphere"};mesh.SetVertices(v);mesh.SetNormals(n);mesh.SetUVs(0,uv);mesh.colors=colors;mesh.SetTriangles(t,0);return mesh;
        }
        static Mesh MakeCube()
        {
            // Real bevel strips and rounded corners, still rigid cubic segments.
            var v=new List<Vector3>();var n=new List<Vector3>();var uv=new List<Vector2>();var t=new List<int>();
            float[] grid={-.5f,-.425f,.425f,.5f};
            for(int face=0;face<6;face++)
            {
                int offset=v.Count,axis=face/2;float sign=face%2==0 ? -1 : 1;
                for(int y=0;y<4;y++) for(int x=0;x<4;x++)
                {
                    Vector3 p=axis==0 ? new Vector3(sign*.5f,grid[x],grid[y]) : axis==1 ? new Vector3(grid[x],sign*.5f,grid[y]) : new Vector3(grid[x],grid[y],sign*.5f);
                    Vector3 inner=new Vector3(Mathf.Clamp(p.x,-.425f,.425f),Mathf.Clamp(p.y,-.425f,.425f),Mathf.Clamp(p.z,-.425f,.425f));
                    Vector3 normal=(p-inner).normalized;v.Add(inner+normal*.075f);n.Add(normal);uv.Add(new Vector2(x/3f,y/3f));
                }
                Vector3 outward=axis==0 ? Vector3.right*sign : axis==1 ? Vector3.up*sign : Vector3.forward*sign;
                for(int y=0;y<3;y++) for(int x=0;x<3;x++)
                { int a=offset+y*4+x;Tri(t,v,a,a+1,a+4,outward);Tri(t,v,a+1,a+5,a+4,outward); }
            }
            var colors=new Color[v.Count];for(int i=0;i<colors.Length;i++) colors[i]=Color.white;
            var mesh=new Mesh{name="Cemetery shared bevelled cubic cell"};mesh.SetVertices(v);mesh.SetNormals(n);mesh.SetUVs(0,uv);mesh.colors=colors;mesh.SetTriangles(t,0);mesh.RecalculateTangents();return mesh;
        }
    }
}

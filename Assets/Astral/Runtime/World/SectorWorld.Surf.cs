using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    // Cosmic surf: where the ground meets the wall, the nebula rolls onto the floor in waves (CosmicSurf.shader).
    // A visual strip over the outer metres of the terrain, with no collision.
    public sealed partial class SectorWorld
    {
        const float SurfWidth=4.5f;
        Material surfLive;
        readonly List<Vector3> surfVertices=new List<Vector3>();
        readonly List<Vector2> surfDistance=new List<Vector2>();
        readonly List<Color> surfLight=new List<Color>();
        readonly List<int> surfTriangles=new List<int>();

        void AddSurf(List<Vector3> polygon,List<float> inland)
        {
            float nearest=float.MaxValue;foreach(float d in inland) nearest=Mathf.Min(nearest,d);
            if(nearest>SurfWidth) return;
            int start=surfVertices.Count;
            for(int i=0;i<polygon.Count;i++)
            {
                surfVertices.Add(SurfacePoint(polygon[i],.03f));surfDistance.Add(new Vector2(inland[i],0));
                BoundaryShade(polygon[i],out var light,out _);surfLight.Add(light);
            }
            for(int i=1;i<polygon.Count-1;i++) { surfTriangles.Add(start);surfTriangles.Add(start+i);surfTriangles.Add(start+i+1); }
        }
        void BuildSurf()
        {
            var shader=Resources.Load<Shader>("WorldPolish/CosmicSurf");
            if(!shader || surfTriangles.Count==0 || !biome.BoundaryMaterial) return;
            var mesh=new Mesh{name="Cosmic surf",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};combinedMeshes.Add(mesh);
            mesh.SetVertices(surfVertices);mesh.SetUVs(0,surfDistance);mesh.SetColors(surfLight);mesh.SetTriangles(surfTriangles,0);mesh.RecalculateBounds();
            surfLive=new Material(shader);surfLive.SetFloat("_Width",SurfWidth);TrackWorldMaterial(surfLive);
            var go=new GameObject("Cosmic surf"){layer=2};go.transform.SetParent(generated,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=surfLive;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        }
    }
}

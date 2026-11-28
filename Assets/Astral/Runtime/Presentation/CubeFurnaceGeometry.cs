using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    internal static class CubeFurnaceGeometry
    {
        static Mesh chamber;
        static readonly int SeatId=Shader.PropertyToID("_PlateSeat");
        static readonly int ChamberId=Shader.PropertyToID("_Chamber");

        public static void DressPlate(Transform plate,Vector3 seat,Material stone,MaterialPropertyBlock properties)
        {
            var renderer=plate.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=stone;
            properties.SetVector(SeatId,seat);renderer.SetPropertyBlock(properties);
        }
        public static Transform Create(Transform shell,Transform source)
        {
            if(!chamber) chamber=BuildChamber();
            var furnace=CemeteryPolishGeometry.Material("StellarFurnace");
            var lining=CemeteryPolishGeometry.Renderer("Recessed hot chamber",shell,chamber,furnace,out _);
            var properties=new MaterialPropertyBlock();properties.SetFloat(ChamberId,1);lining.SetPropertyBlock(properties);
            CemeteryPolishGeometry.Renderer("Convecting stellar core",shell,CemeteryPolishGeometry.Sphere,furnace,out var core);
            core.localPosition=source.localPosition-Vector3.up*.5f;
            core.localScale=new Vector3(.218f,.179f,.194f);
            return core;
        }
        static Mesh BuildChamber()
        {
            var points=new List<Vector3>();
            var indices=new List<int>();
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                int start=points.Count;points.Add(a);points.Add(b);points.Add(c);points.Add(d);
                indices.Add(start);indices.Add(start+1);indices.Add(start+2);indices.Add(start);indices.Add(start+2);indices.Add(start+3);
            }
            Vector3[] Ring(float x,float y,float z,float bevel)
            {
                return new[]{new Vector3(-x+bevel,-y,z),new Vector3(x-bevel,-y,z),new Vector3(x,-y+bevel,z),new Vector3(x,y-bevel,z),
                    new Vector3(x-bevel,y,z),new Vector3(-x+bevel,y,z),new Vector3(-x,y-bevel,z),new Vector3(-x,-y+bevel,z)};
            }
            var back=Ring(.409f,.409f,-.410f,.026f);
            var front=Ring(.409f,.409f,.399f,.026f);
            var lip=Ring(.243f,.151f,.399f,.039f);
            var throat=Ring(.227f,.143f,.365f,.053f);
            var cavity=Ring(.293f,.224f,.246f,.06f);
            for(int i=0;i<8;i++)
            {
                int j=(i+1)%8;
                Quad(back[i],back[j],front[j],front[i]);
                Quad(front[i],front[j],lip[j],lip[i]);
                Quad(lip[i],lip[j],throat[j],throat[i]);
                Quad(throat[i],throat[j],cavity[j],cavity[i]);
                int cap=points.Count;points.Add(back[j]);points.Add(back[i]);points.Add(new Vector3(0,0,-.410f));
                indices.Add(cap);indices.Add(cap+1);indices.Add(cap+2);
            }
            var mesh=new Mesh{name="Chamfered basalt furnace lining"};mesh.SetVertices(points);mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.UploadMeshData(true);return mesh;
        }
    }
}

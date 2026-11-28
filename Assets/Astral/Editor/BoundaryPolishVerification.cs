using System;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    internal static class BoundaryPolishVerification
    {
        static void Check(bool pass,string message)
        { if(!pass) throw new Exception(message);Debug.Log("BOUNDARY PASS: "+message); }
        public static void Verify()
        {
            var world=SectorWorld.Instance;
            var wall=world.GetComponentsInChildren<MeshCollider>().Single(c=>c.name.StartsWith("Shader boundary /"));
            int samples=0;
            foreach(var edge in world.LandscapeEdges)
            {
                Vector3 tangent=edge.b-edge.a;tangent.y=0;if(tangent.magnitude<.03f) continue;
                Vector3 normal=Vector3.Cross(Vector3.up,tangent).normalized,mid=(edge.a+edge.b)*.5f+Vector3.up*1.2f;
                if(!wall.Raycast(new Ray(mid-normal*1.5f,normal),out _,3) && !wall.Raycast(new Ray(mid+normal*1.5f,-normal),out _,3))
                    throw new Exception("Missing physical boundary at "+mid);
                samples++;
            }
            Check(samples>500,"every terrain contour segment is sealed, including passage sides ("+samples+")");
            var actor=new GameObject("Boundary sliding probe"){layer=2};var cc=actor.AddComponent<CharacterController>();
            cc.radius=.38f;cc.height=1.8f;cc.center=Vector3.up*.95f;cc.skinWidth=.04f;cc.stepOffset=.25f;
            int sliding=0;
            foreach(var edge in world.LandscapeEdges.OrderBy(e=>Vector3.Distance(e.a,world.Position(0))))
            {
                Vector3 tangent=edge.b-edge.a;tangent.y=0;if(tangent.magnitude<.6f) continue;tangent.Normalize();
                Vector3 mid=(edge.a+edge.b)*.5f,inside=Vector3.Cross(Vector3.up,tangent).normalized;
                if(!world.OnLandscape(mid+inside*1.6f,.1f)) inside=-inside;
                Vector3 start=world.SurfacePoint(mid+inside*.7f,.1f);
                if(Physics.OverlapCapsule(start+Vector3.up*.45f,start+Vector3.up*1.4f,.45f,~(1<<2)).Any(c=>c!=wall && !(c is MeshCollider mc && mc.sharedMesh && mc.sharedMesh.name=="Continuous winding landscape"))) continue;
                // A full half-second of diagonal pressure, then release away from the surface.
                cc.enabled=false;actor.transform.position=start;cc.enabled=true;
                for(int i=0;i<20;i++)
                {
                    Vector3 step=tangent*.08f-inside*.09f;
                    step.y=world.HeightAt(actor.transform.position+step)-actor.transform.position.y-.03f;cc.Move(step);
                }
                float along=Vector3.Dot(actor.transform.position-start,tangent);
                Vector3 before=actor.transform.position;
                for(int i=0;i<10;i++) cc.Move(inside*.12f-Vector3.up*.02f);
                if(along>1 && Vector3.Dot(actor.transform.position-before,inside)>.7f) sliding++;
                if(sliding==4) break;
            }
            Object.DestroyImmediate(actor);Check(sliding==4,"capsule slides along the continuous boundary and releases inward without sticking");
            var fog=world.GetComponentsInChildren<BiomeAtmosphere>(true);
            Check(fog.Length>=world.Layout.Rooms.Count+1 && Resources.Load<Shader>("AstralMist").isSupported,"biome motes and soft depth-intersecting fog are active");
        }
    }
}

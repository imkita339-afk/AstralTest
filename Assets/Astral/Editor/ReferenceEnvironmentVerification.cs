using System;
using System.IO;
using System.Linq;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral.Editor
{
    internal static class ReferenceEnvironmentVerification
    {
        static void Check(bool value,string message)
        { if(!value) throw new Exception(message);Debug.Log("REFERENCE PASS: "+message); }
        public static void Verify(int biome,int local)
        {
            var catalog=AstralSession.Instance.Catalog;var library=catalog.Environment;
            Check(library && library.Props.Length>=13 && library.Props.All(p=>p.Model),"all thirteen Blender models are bound to the catalog");
            Check(SectorWorld.Instance.GetComponentsInChildren<Renderer>().Any(r=>r.name=="Batched decorations" && r.sharedMaterial.name.StartsWith("env_")),"Blender scenery is actually present in the generated world");
            if(local!=1) return;
            var probe=Object.Instantiate(library.Find("GiantMushroom").Model);var bounds=probe.GetComponentsInChildren<Renderer>().First().bounds;
            Check(bounds.size.y>5 && bounds.size.y<12,"Blender FBX axis and meter scale are correct");Object.DestroyImmediate(probe);
            var spec=catalog.Biome((Core.BiomeId)biome);
            var material=new Material(spec.BoundaryMaterial);material.SetFloat("_Motion",0);
            Check(material.GetTag("RenderType",false)=="Opaque" && material.renderQueue<=2500,"cosmic shader uses the opaque depth-writing render path");
            var root=new GameObject("Cosmic shader occlusion verification");
            var wall=GameObject.CreatePrimitive(PrimitiveType.Quad);wall.transform.SetParent(root.transform);wall.layer=31;
            wall.transform.position=new Vector3(0,3,0);wall.transform.localScale=new Vector3(8,8,1);wall.GetComponent<Renderer>().sharedMaterial=material;Object.DestroyImmediate(wall.GetComponent<Collider>());
            var marker=GameObject.CreatePrimitive(PrimitiveType.Cube);marker.transform.SetParent(root.transform);marker.layer=31;
            marker.transform.position=new Vector3(0,3,2);marker.transform.localScale=Vector3.one*3;Object.DestroyImmediate(marker.GetComponent<Collider>());
            var markerMaterial=CosmicVisuals.Material(Color.magenta,true);marker.GetComponent<Renderer>().sharedMaterial=markerMaterial;
            var cameraObject=new GameObject("Occlusion camera");cameraObject.transform.SetParent(root.transform);var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;
            camera.cullingMask=1<<31;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;camera.fieldOfView=55;camera.aspect=1;
            camera.transform.position=new Vector3(0,3,-6);camera.transform.LookAt(new Vector3(0,3,0));
            var target=new RenderTexture(256,256,24);camera.targetTexture=target;var image=new Texture2D(256,256,TextureFormat.RGBA32,false);
            var previous=RenderTexture.active;bool fog=RenderSettings.fog;RenderSettings.fog=false;
            Color32[] Capture()
            { camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,256,256),0,0);image.Apply();return image.GetPixels32(); }
            try
            {
                marker.SetActive(false);var empty=Capture();marker.SetActive(true);var hidden=Capture();
                int Changed(Color32[] a,Color32[] b) => a.Zip(b,(x,y)=>Mathf.Abs(x.r-y.r)+Mathf.Abs(x.g-y.g)+Mathf.Abs(x.b-y.b)>3 ? 1 : 0).Sum();
                Check(Changed(empty,hidden)==0,"a bright object behind the cosmic wall changes zero pixels");
                string folder="Docs/Previews/ReferenceEnvironment";Directory.CreateDirectory(folder);
                File.WriteAllBytes(folder+"/Cosmic-wall-"+biome+".png",image.EncodeToPNG());
                wall.SetActive(false);var visible=Capture();Check(Changed(hidden,visible)>2000,"occlusion test marker is visible when the wall is removed");wall.SetActive(true);
                material.SetFloat("_Depth",2);var shallow=Capture();material.SetFloat("_Depth",18);var deep=Capture();
                Check(Changed(shallow,deep)>1000,"cosmic image changes with actual simulated volume depth");
                camera.transform.position+=Vector3.right;camera.transform.LookAt(new Vector3(0,3,0));var shifted=Capture();
                Check(Changed(deep,shifted)>1000,"cosmic volume responds to camera translation with parallax");
            }
            finally
            {
                RenderSettings.fog=fog;RenderTexture.active=previous;camera.targetTexture=null;target.Release();
                Object.DestroyImmediate(image);Object.DestroyImmediate(target);Object.DestroyImmediate(material);Object.DestroyImmediate(markerMaterial);Object.DestroyImmediate(root);
            }
        }
    }
}

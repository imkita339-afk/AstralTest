#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.IO;
using UnityEngine;

namespace Astral
{
    sealed partial class VisualReworkCapture
    {
        // Explicit offscreen shader fixture, labelled separately from actual gameplay footage.
        IEnumerator MarsOpacityChecks()
        {
            var shader=Resources.Load<Shader>("PlanetVfxV2/FacetedMatterDepth");
            Check(shader && shader.isSupported,"new layered Mars depth shader is supported on the actual GPU");
            var fixture=new GameObject("Review-only Mars GPU opacity/depth fixture");fixture.transform.position=StudioPoint+Vector3.right*1000;
            var frontMaterial=new Material(shader);var backMaterial=new Material(shader);
            var target=new RenderTexture(256,256,24,RenderTextureFormat.ARGB32);target.Create();
            var pixels=new Texture2D(256,256,TextureFormat.RGBA32,false);var previous=RenderTexture.active;
            try
            {
                var cameraObject=new GameObject("Offscreen shader fixture camera");cameraObject.transform.SetParent(fixture.transform,false);
                cameraObject.transform.localPosition=Vector3.back*3;
                var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=.8f;
                camera.nearClipPlane=.1f;camera.farClipPlane=10;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.black;
                camera.cullingMask=1<<31;camera.targetTexture=target;
                var front=GameObject.CreatePrimitive(PrimitiveType.Cube);front.name="Actual Mars shader / magenta coverage";front.layer=31;
                front.transform.SetParent(fixture.transform,false);front.transform.localScale=new Vector3(1,1,.1f);Destroy(front.GetComponent<Collider>());
                front.GetComponent<Renderer>().sharedMaterial=frontMaterial;
                var back=GameObject.CreatePrimitive(PrimitiveType.Cube);back.name="Depth witness / green rear surface";back.layer=31;
                back.transform.SetParent(fixture.transform,false);back.transform.localPosition=Vector3.forward*.5f;back.transform.localScale=new Vector3(1,1,.1f);Destroy(back.GetComponent<Collider>());
                back.GetComponent<Renderer>().sharedMaterial=backMaterial;
                frontMaterial.SetFloat("_Emission",.2f);backMaterial.SetFloat("_Emission",.2f);backMaterial.SetVector("_Tint",new Vector4(0,.7f,0,1));
                yield return null;
                foreach(float opacity in new[]{0f,.3f,1f})
                {
                    frontMaterial.SetVector("_Tint",new Vector4(.7f,0,.7f,opacity));
                    int covered=ReadMarsFixture(camera,target,pixels,"GPU-Mars-material-opacity-"+opacity.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture));
                    float expected=opacity==.3f ? 5f/16 : opacity;
                    Check(Mathf.Abs(covered/4096f-expected)<.02f,"actual GPU Mars coverage opacity "+opacity+" = "+covered+" /4096; zero opacity writes no hidden depth");
                    yield return null;
                }
                back.transform.localPosition=Vector3.back*.5f;
                Check(ReadMarsFixture(camera,target,pixels,"GPU-Mars-material-foreground-occlusion")==0,"layered Mars material does not shine through a nearer opaque surface");
            }
            finally
            {
                RenderTexture.active=previous;target.Release();Destroy(target);Destroy(pixels);Destroy(frontMaterial);Destroy(backMaterial);Destroy(fixture);
            }
        }
        int ReadMarsFixture(Camera camera,RenderTexture target,Texture2D image,string name)
        {
            camera.Render();RenderTexture.active=target;image.ReadPixels(new Rect(0,0,256,256),0,0);image.Apply();
            File.WriteAllBytes(FileAt(name+".png"),image.EncodeToPNG());var colors=image.GetPixels32();int covered=0;
            for(int y=96;y<160;y++) for(int x=96;x<160;x++)
            { var color=colors[y*256+x];if(color.r>color.g+35 && color.b>color.g+35) covered++; }
            return covered;
        }
    }
}
#endif

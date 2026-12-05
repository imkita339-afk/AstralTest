using System;
using UnityEngine;

namespace Astral
{
    // Isolated render layer for the menu and the editor's appearance workbench.
    public sealed class HeroPortraitRig : IDisposable
    {
        public RenderTexture Texture { get; private set; }
        public NebulaHeroVisual Visual { get; private set; }
        GameObject root;
        Camera camera;
        float previousTime=-1;
        public HeroPortraitRig(HeroAppearanceAsset appearance,int size=768)
        {
            root=new GameObject("Hero portrait studio"){hideFlags=HideFlags.HideAndDontSave};
            root.transform.position=new Vector3(0,-800,0);
            var hero=new GameObject("Hero"){layer=31};hero.transform.SetParent(root.transform,false);hero.transform.localPosition=Vector3.up*.85f;
            Visual=hero.AddComponent<NebulaHeroVisual>();Visual.Preview=true;Visual.Initialize(appearance);
            Visual.enabled=false;
            // The nebula head glows on its own; the robe, gloves and boots need a key light on the portrait layer.
            var key=new GameObject("Portrait key light"){hideFlags=HideFlags.HideAndDontSave}.AddComponent<Light>();key.transform.SetParent(root.transform,false);
            key.type=LightType.Directional;key.intensity=1.15f;key.cullingMask=1<<31;key.shadows=LightShadows.None;key.transform.localRotation=Quaternion.Euler(40,-30,0);
            var cameraObject=new GameObject("Portrait camera"){hideFlags=HideFlags.HideAndDontSave};cameraObject.transform.SetParent(root.transform,false);
            camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
            camera.cullingMask=1<<31;camera.orthographic=true;camera.orthographicSize=1.35f;camera.nearClipPlane=.05f;camera.farClipPlane=15;
            camera.transform.localPosition=new Vector3(.2f,1.3f,4);camera.transform.LookAt(root.transform.position+Vector3.up*.84f);
            Texture=new RenderTexture(size,size,24,RenderTextureFormat.ARGB32){name="Nebula hero portrait",antiAliasing=4};Texture.Create();camera.targetTexture=Texture;
        }
        public void Render(float time,float yaw=0)
        {
            float dt=previousTime>=0 && time>previousTime ? Mathf.Min(.05f,time-previousTime) : 0;previousTime=time;
            Visual.transform.localRotation=Quaternion.Euler(0,yaw,0);Visual.Tick(time,dt);camera.Render();
        }
        public void Dispose()
        {
            if(camera) camera.targetTexture=null;
            if(Texture) { Texture.Release();Destroy(Texture); }
            if(root) Destroy(root);
            Texture=null;root=null;Visual=null;camera=null;
        }
        static void Destroy(UnityEngine.Object value) { if(Application.isPlaying) UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value); }
    }
}

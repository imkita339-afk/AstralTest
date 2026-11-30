using UnityEngine;

namespace Astral
{
    // The slow cosmic whirlpool behind the inventory. One shared render texture, refreshed at
    // most 30 times a second; reduced effects freeze it on a single still frame.
    static class InventoryVortexVfx
    {
        static Material material;
        static RenderTexture surface;
        static Texture2D blank;
        static int clock=int.MinValue;
        static bool initialized;

        public static Texture Get(bool reduced)
        {
            if(!initialized)
            {
                initialized=true;
                var shader=Resources.Load<Shader>("InventoryVortex");
                if(shader && shader.isSupported) material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                blank=new Texture2D(2,2,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
                Application.quitting+=Release;
            }
            if(!material) return null;
            if(!surface)
            {
                surface=new RenderTexture(640,640,0,RenderTextureFormat.ARGB32){name="Inventory vortex",hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
                surface.Create();clock=int.MinValue;
            }
            int tick=reduced ? -1 : Mathf.FloorToInt(Time.unscaledTime*30);
            if(clock!=tick)
            {
                material.SetFloat("_Clock",reduced ? 37 : Time.unscaledTime+37);material.SetFloat("_Motion",1);
                var previous=RenderTexture.active;Graphics.Blit(blank,surface,material);RenderTexture.active=previous;
                clock=tick;
            }
            return surface;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Release()
        {
            Application.quitting-=Release;
            if(surface) { surface.Release();Object.Destroy(surface); }
            if(material) Object.Destroy(material);
            if(blank) Object.Destroy(blank);
            surface=null;material=null;blank=null;initialized=false;clock=int.MinValue;
        }
    }
}

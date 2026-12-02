using System.Collections.Generic;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Fixed-size shared cache, independent of node count, drag, projection and inventory size.
    static class PlanetSurfaceVfx
    {
        static Material material;
        static Texture2D atlas,spatium;
        static readonly RenderTexture[] surfaces=new RenderTexture[9];
        static readonly int[] clocks=new int[9];
        static readonly Dictionary<string,Texture2D> itemArt=new Dictionary<string,Texture2D>();
        static bool initialized;
        public static Texture Get(string id,bool reduced)
        {
            // New item art uses the same slot and draw calls as the installed inventory.
            if(!string.IsNullOrEmpty(id) && PlanetRules.Kind(id)>=PlanetKind.Ferrum)
            {
                if(!itemArt.TryGetValue(id,out var art)) itemArt[id]=art=Resources.Load<Texture2D>("Progression/Planets/"+id);
                return art;
            }
            var identity=PlanetVfxStyle.Identity(id);int index=(int)identity;
            if(!initialized)
            {
                initialized=true;
                var shader=Resources.Load<Shader>("PlanetSurfaceVfx");
                if(shader && shader.isSupported) material=new Material(shader){hideFlags=HideFlags.HideAndDontSave};
                atlas=Resources.Load<Texture2D>("Progression/PlanetAtlas");spatium=Resources.Load<Texture2D>("Progression/Spatium");
                for(int i=0;i<clocks.Length;i++) clocks[i]=int.MinValue;
                Application.quitting+=Release;
            }
            Texture source=index==8 ? spatium : atlas;if(!source || !material) return null;
            if(!surfaces[index])
            {
                surfaces[index]=new RenderTexture(384,384,0,RenderTextureFormat.ARGB32){name="Planet surface / "+id,hideFlags=HideFlags.HideAndDontSave,wrapMode=TextureWrapMode.Clamp};
                surfaces[index].Create();
            }
            int tick=reduced ? -1 : Mathf.FloorToInt(Time.unscaledTime*30);
            if(clocks[index]!=tick)
            {
                // Atlas order matches the presentation enum: Mercury, Venus, Earth, Moon, Mars...
                int tile=index;
                material.SetVector("_Tile",index==8 ? new Vector4(0,0,1,1) : new Vector4(tile%4*.25f,tile<4 ? .5f : 0,.25f,.5f));
                material.SetFloat("_Clock",reduced ? 0 : Time.unscaledTime);material.SetFloat("_Motion",reduced ? 0 : 1);material.SetFloat("_Seed",index*1.73f);material.SetFloat("_Identity",index);
                var previous=RenderTexture.active;Graphics.Blit(source,surfaces[index],material);RenderTexture.active=previous;
                clocks[index]=tick;
            }
            return surfaces[index];
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Release()
        {
            Application.quitting-=Release;
            foreach(var texture in surfaces) if(texture) { texture.Release();Object.Destroy(texture); }
            if(material) Object.Destroy(material);
            initialized=false;material=null;atlas=null;spatium=null;
            itemArt.Clear();
            for(int i=0;i<surfaces.Length;i++) surfaces[i]=null;
        }
    }
}

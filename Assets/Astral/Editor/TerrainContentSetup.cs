using System.IO;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        static void EnsureTerrainContent(GameCatalog catalog)
        {
            EnsureFolder(Root+"/Textures");EnsureFolder(Root+"/Textures/Terrain");EnsureFolder(Root+"/Materials");
            foreach(var biome in catalog.Biomes)
            {
                if(!biome) continue;bool changed=false;
                if(!biome.TerrainMaterial)
                {
                    string path=Root+"/Materials/"+biome.Id+" Terrain.mat";
                    var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                    if(!material)
                    {
                        material=new Material(Shader.Find("Astral/Layered Biome Terrain"));
                        string[] slots={"Base","Rock","Patch"};
                        for(int layer=0;layer<3;layer++)
                        {
                            var textures=TerrainTextures((int)biome.Id,layer);
                            material.SetTexture("_"+slots[layer]+"Tex",textures.albedo);
                            material.SetTexture("_"+slots[layer]+"Normal",textures.normal);
                        }
                        material.SetFloat("_Scale",.22f);material.SetFloat("_BumpStrength",.55f);
                        material.SetFloat("_Metallic",(int)biome.Id==2 ? .45f : 0);
                        AssetDatabase.CreateAsset(material,path);
                    }
                    biome.TerrainMaterial=material;changed=true;
                }
                if(!biome.BoundaryMaterial)
                {
                    string path=Root+"/Materials/"+biome.Id+" Boundary.mat";
                    var material=AssetDatabase.LoadAssetAtPath<Material>(path);
                    if(!material)
                    {
                        material=new Material(Shader.Find("Astral/Biome Veil Wall"));
                        material.SetColor("_Color",Color.Lerp(biome.Structure,Color.black,.45f));
                        material.SetColor("_Rim",Color.Lerp(biome.Accent,biome.Structure,.4f));
                        material.SetFloat("_Density",.88f);material.SetFloat("_Style",(int)biome.Id);
                        AssetDatabase.CreateAsset(material,path);
                    }
                    biome.BoundaryMaterial=material;changed=true;
                }
                if(changed) EditorUtility.SetDirty(biome);
            }
        }
        static float Noise(float u,float v,float frequency,float seed)
        {
            float a=u*Mathf.PI*2,b=v*Mathf.PI*2;
            return Mathf.PerlinNoise(seed+Mathf.Cos(a)*frequency+Mathf.Sin(b)*frequency*.7f,seed*.37f+Mathf.Sin(a)*frequency+Mathf.Cos(b)*frequency*.7f);
        }
        static (Texture2D albedo,Texture2D normal) TerrainTextures(int biome,int layer)
        {
            string[] names={"Star sand","Cemetery bedrock","Violet ash","Cosmic moss","Fungal stone","Mycelium dust","Scrap grit","Worn concrete","Corroded alloy"};
            int kind=biome*3+layer;string prefix=Root+"/Textures/Terrain/"+names[kind];
            string albedoPath=prefix+".png",normalPath=prefix+" normal.png";
            if(!File.Exists(albedoPath) || !File.Exists(normalPath))
            {
                const int size=512;var colors=new Color[size*size];var heights=new float[colors.Length];
                Color[] dark={new Color(.24f,.21f,.29f),new Color(.15f,.14f,.2f),new Color(.2f,.17f,.25f),new Color(.11f,.19f,.14f),new Color(.16f,.2f,.19f),new Color(.2f,.22f,.18f),new Color(.23f,.19f,.15f),new Color(.23f,.23f,.21f),new Color(.24f,.23f,.21f)};
                Color[] light={new Color(.57f,.52f,.57f),new Color(.38f,.35f,.4f),new Color(.46f,.37f,.49f),new Color(.37f,.46f,.27f),new Color(.39f,.43f,.39f),new Color(.44f,.43f,.34f),new Color(.5f,.42f,.29f),new Color(.49f,.48f,.43f),new Color(.49f,.48f,.42f)};
                for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                {
                    float u=x/(float)size,v=y/(float)size,seed=19+kind*7;
                    float large=Noise(u,v,2,seed),medium=Noise(u,v,9,seed+4),grain=Noise(u,v,70,seed+11);
                    float h=.48f*large+.32f*medium+.2f*grain;
                    float shade=Mathf.Clamp01(.15f+h*.95f+(grain-.5f)*.35f);
                    if(kind==0) { float ripple=Mathf.Sin(u*Mathf.PI*12+large*3)*.5f+.5f;shade=shade*.8f+ripple*.2f;h+=ripple*.08f; }
                    if(kind==1 || kind==4 || kind==7)
                    { float crack=Mathf.SmoothStep(0,1,Mathf.Clamp01((Mathf.Abs(medium-.5f)-.025f)*12));shade*=.5f+.5f*crack;h*=crack*.4f+.6f; }
                    if(kind==3) { shade=Mathf.Clamp01(shade+(medium>.55f ? .13f : -.07f));h+=grain*.12f; }
                    if(kind==5) { float threads=Mathf.Pow(Mathf.Clamp01(1-Mathf.Abs(medium-.5f)*13),5);shade+=threads*.18f;h+=threads*.05f; }
                    if(kind==8)
                    {
                        float a=Mathf.Min(Mathf.Repeat(u*2,1),1-Mathf.Repeat(u*2,1));
                        float b=Mathf.Min(Mathf.Repeat(v*2,1),1-Mathf.Repeat(v*2,1));
                        float seam=Mathf.SmoothStep(0,.025f,Mathf.Min(a,b));shade=(.35f+medium*.35f+grain*.08f)*seam;h=h*.15f+seam*.3f;
                    }
                    Color color=Color.Lerp(dark[kind],light[kind],Mathf.Clamp01(shade));
                    if(kind==6 || kind==8) color=Color.Lerp(color,new Color(.39f,.22f,.12f),Mathf.SmoothStep(.53f,.72f,large)*.55f);
                    color.a=kind==8 ? .65f : .25f;colors[y*size+x]=color;heights[y*size+x]=h;
                }
                var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);texture.SetPixels(colors);texture.Apply();File.WriteAllBytes(albedoPath,texture.EncodeToPNG());Object.DestroyImmediate(texture);
                var normals=new Color[colors.Length];
                for(int y=0;y<size;y++) for(int x=0;x<size;x++)
                {
                    float dx=(heights[y*size+(x+1)%size]-heights[y*size+(x+size-1)%size])*3;
                    float dy=(heights[((y+1)%size)*size+x]-heights[((y+size-1)%size)*size+x])*3;
                    Vector3 n=new Vector3(-dx,-dy,1).normalized;normals[y*size+x]=new Color(n.x*.5f+.5f,n.y*.5f+.5f,n.z*.5f+.5f,1);
                }
                texture=new Texture2D(size,size,TextureFormat.RGBA32,false);texture.SetPixels(normals);texture.Apply();File.WriteAllBytes(normalPath,texture.EncodeToPNG());Object.DestroyImmediate(texture);
                AssetDatabase.ImportAsset(albedoPath);AssetDatabase.ImportAsset(normalPath);
            }
            foreach(string path in new[]{albedoPath,normalPath})
            {
                var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                bool normal=path==normalPath;
                if(importer.wrapMode!=TextureWrapMode.Repeat || importer.textureType!=(normal ? TextureImporterType.NormalMap : TextureImporterType.Default) || importer.anisoLevel!=8)
                {
                    importer.wrapMode=TextureWrapMode.Repeat;importer.anisoLevel=8;importer.mipmapEnabled=true;
                    importer.textureType=normal ? TextureImporterType.NormalMap : TextureImporterType.Default;importer.sRGBTexture=!normal;importer.SaveAndReimport();
                }
            }
            return (AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath),AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
        }
    }
}

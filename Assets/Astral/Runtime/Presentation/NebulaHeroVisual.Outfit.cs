using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // The hero's clothes: a robe with a cape, two gloves and two boots under the nebula head.
    // Package: Resources/HeroOutfit (Tools/Blender/package_hero_outfit.py). The gloves and boots float apart
    // from the robe and ride the old floating hands and feet, so every weapon pose and the Foot IK keep working.
    public sealed partial class NebulaHeroVisual
    {
        [Serializable] sealed class OutfitPart { public string name; public float[] pivot,min,max; }
        [Serializable] sealed class OutfitPackage { public int version; public OutfitPart[] parts; }

        // Source units to world. The head top stays near the old silhouette's 1.5 m.
        const float OutfitScale=1.6f;
        // The silhouette root floats this high above the soles (see AstralPlayer: the hero object sits at .92).
        const float RootHeight=.92f;
        // Nebula head: its width in world units and how far its lower edge sinks into the collar.
        const float HeadWidth=.74f,HeadSink=.035f;
        // Resting gloves hang just outside the robe at waist height (relative to the silhouette root).
        const float HandSpread=.56f,HandHeight=-.27f;
        // Boots: distance from the axis; the sole floats a little under the Foot IK point.
        public const float FootSpread=.2f;
        const float SoleBelowFoot=.09f;

        static readonly string[] OutfitNames={"Robe","Hand0","Hand1","Foot0","Foot1"};
        static GameObject outfitPrefab;static Material outfitMaterial;static OutfitPackage outfitData;static bool outfitLoaded;
        Transform head,robe;
        float headScale=1;
        Vector3 robeHome;

        static bool LoadOutfit()
        {
            if(outfitLoaded) return outfitPrefab;
            outfitLoaded=true;
            var prefab=Resources.Load<GameObject>("HeroOutfit/HeroOutfit");
            outfitMaterial=Resources.Load<Material>("HeroOutfit/HeroOutfit");
            var json=Resources.Load<TextAsset>("HeroOutfit/HeroOutfit.rig");
            outfitData=json ? JsonUtility.FromJson<OutfitPackage>(json.text) : null;
            if(!prefab || !outfitMaterial || outfitData?.parts==null) { Debug.LogError("Astral: missing hero outfit package Resources/HeroOutfit.");return false; }
            foreach(var name in OutfitNames)
                if(!prefab.transform.Find(name) || Array.Find(outfitData.parts,p=>p.name==name)==null) { Debug.LogError("Astral: hero outfit lacks "+name);return false; }
            outfitPrefab=prefab;return true;
        }

        static OutfitPart Part(string name) => Array.Find(outfitData.parts,p=>p.name==name);
        static Vector3 V(float[] value) => value!=null && value.Length==3 ? new Vector3(value[0],value[1],value[2]) : Vector3.zero;

        // The empty head root: the old body ellipsoid, its eyes and its dust live inside it unchanged, only smaller.
        Transform BuildHead()
        {
            var root=new GameObject("Nebula head"){layer=previewLayer}.transform;root.SetParent(bodyRoot,false);
            // The old body is 1.36 wide at rest; scale it to the head width.
            headScale=HeadWidth/1.36f;
            float collar=LoadOutfit() ? (V(Part("Robe").pivot).y*OutfitScale-RootHeight) : -.02f;
            // Rest height of the body ellipsoid is 1.17 (see Tick); its centre is .03 above the head root.
            float centre=collar-HeadSink+1.17f*headScale*.5f;
            root.localPosition=headHome=new Vector3(0,centre-.03f*headScale,0);root.localScale=Vector3.one*headScale;
            return root;
        }

        Transform OutfitPiece(string name,Transform parent,Vector3 position)
        {
            var piece=Instantiate(outfitPrefab.transform.Find(name).gameObject,parent).transform;
            piece.name=name;piece.localPosition=position;piece.localRotation=Quaternion.identity;piece.localScale=Vector3.one*OutfitScale;
            foreach(var part in piece.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=previewLayer;
            foreach(var renderer in piece.GetComponentsInChildren<Renderer>(true))
            {
                var materials=renderer.sharedMaterials;
                for(int m=0;m<materials.Length;m++) materials[m]=outfitMaterial;
                renderer.sharedMaterials=materials;renderer.shadowCastingMode=ShadowCastingMode.On;renderer.receiveShadows=true;
            }
            return piece;
        }

        void BuildOutfit()
        {
            if(!LoadOutfit()) return;
            var robePivot=V(Part("Robe").pivot);
            robeHome=new Vector3(0,robePivot.y*OutfitScale-RootHeight,robePivot.z*OutfitScale);
            robe=OutfitPiece("Robe",bodyRoot,robeHome);
            for(int i=0;i<2;i++)
            {
                BindGlove(i,OutfitPiece("Hand"+i,hands[i],Vector3.zero));
                OutfitPiece("Foot"+i,feet[i],Vector3.down*SoleBelowFoot);
            }
        }
    }
}

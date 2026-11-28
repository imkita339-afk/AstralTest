using System;
using System.IO;
using Astral.Core;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral.Editor
{
    // Own package only. Common setup hooks belong to integration; legacy v2 native models
    // remain the source of the rotating star remnant / cube core, and are never regenerated here.
    public static class CemeteryEnemyPolishImporter
    {
        const string Root="Assets/Astral/Resources/CemeteryPolish/";
        static readonly string[] Names={"SlimeLiquid","SlimeCore","StarPlasma","StarParticles","LaserEnergy","CubeSegment","StellarRay","FracturedBasalt","StellarFurnace"};
        [MenuItem("Astral/Art/Import Cemetery Polish")]
        public static void ImportAll()
        {
            AssetDatabase.ImportAsset(Root.TrimEnd('/'),ImportAssetOptions.ImportRecursive|ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"CubeSegment.mat");
            Require(material,"CubeSegment material exists");
            material.EnableKeyword("_NORMALMAP");material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags&=~MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(material);
            var star=AssetDatabase.LoadAssetAtPath<EnemyAsset>("Assets/Astral/Content/Enemies/flying-star.asset");
            Require(star,"star content asset");star.DisplayName="Угасающая звезда";EditorUtility.SetDirty(star);AssetDatabase.SaveAssets();
            // Validation is AFTER persistence; do not repair state during Validate.
            foreach(string name in Names) AssetDatabase.ImportAsset(Root+name+".mat",ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            Validate();
        }
        static void Require(bool value,string message) {if(!value) throw new InvalidDataException("Cemetery polish: "+message);}
        [MenuItem("Astral/Art/Validate Cemetery Polish")]
        public static void Validate()
        {
            foreach(string name in Names)
            {
                var material=Resources.Load<Material>("CemeteryPolish/"+name);
                Require(material && material.shader,"authored material/shader "+name);
                Require(!ShaderUtil.ShaderHasError(material.shader),"shader compile errors: "+name);
                Require((material.globalIlluminationFlags&MaterialGlobalIlluminationFlags.EmissiveIsBlack)==0,"persisted non-black GI flag "+name);
            }
            var cube=Resources.Load<Material>("CemeteryPolish/CubeSegment");
            Require(cube.IsKeywordEnabled("_EMISSION") && cube.GetTexture("_EmissionMap"),"CubeSegment persisted authored emission");
            Require(cube.IsKeywordEnabled("_NORMALMAP") && cube.GetTexture("_BumpMap"),"CubeSegment normal map");
            Color emission=cube.GetColor("_EmissionColor");
            Require(Mathf.Abs(emission.r-1.35f)<.0001f && Mathf.Abs(emission.g-1.35f)<.0001f && Mathf.Abs(emission.b-1.35f)<.0001f,"CubeSegment authored coefficient unchanged");
            foreach(string id in new[]{"energy-cube","star-slime"})
                Require(Resources.Load<GameObject>("CemeteryEnemies/"+id),"compatible native v2 resource "+id);
            Require(!Resources.Load<GameObject>("CemeteryEnemies/flying-star"),"legacy star prefab must be archived outside runtime Resources");
            Require(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Astral/Art/Enemies/Cemetery/v2/Archive/flying-star.prefab"),"star reference prefab retained in archive");
            var star=AssetDatabase.LoadAssetAtPath<EnemyAsset>("Assets/Astral/Content/Enemies/flying-star.asset");
            Require(star && star.DisplayName=="Угасающая звезда" && star.Id=="flying-star","display name, stable ID");
            Require(star.Damage==21 && star.BodySize==2.4f && star.HoverHeight==.25f && star.Windup==1.2f && star.TravelTime==.65f,"star existing damage/collider/telegraph data");
            var cubeSpec=AssetDatabase.LoadAssetAtPath<EnemyAsset>("Assets/Astral/Content/Enemies/energy-cube.asset");
            var slimeSpec=AssetDatabase.LoadAssetAtPath<EnemyAsset>("Assets/Astral/Content/Enemies/star-slime.asset");
            Require(cubeSpec.Damage==23 && cubeSpec.TravelTime==.65f && cubeSpec.JumpHeight==3 && cubeSpec.BodySize==1.5f,"cube damage/jump/collider unchanged");
            Require(slimeSpec.Damage==22 && slimeSpec.AreaRadius==3.8f && slimeSpec.BodySize==1.8f,"slime damage/radius/collider unchanged");
            ValidateGeometry(CemeteryPolishGeometry.Cube,"cubic cell");ValidateGeometry(CemeteryPolishGeometry.Sphere,"energy sphere");
            Require(CemeteryPolishGeometry.Cube.tangents.Length==CemeteryPolishGeometry.Cube.vertexCount,"cubic cell baked normal tangent basis");
            var field=new CohesiveSlimeField(0);var surface=new CohesiveSlimeSurface();
            for(int quality=0;quality<3;quality++)
            {
                field.Step(.08f,new Vector3(5,0,-3),.8f,.5f);surface.Build(field,quality);
                Require(surface.VertexCount>100 && surface.IndexCount>300,"runtime isosurface LOD "+quality);
                ValidateTriangles(surface.Vertices,surface.Normals,surface.Indices,surface.IndexCount,"runtime liquid LOD "+quality);
            }
            Debug.Log("CEMETERY POLISH READY: authored Resources/shaders, emission persistence, positive outward winding, live field 3 LODs; actual GPU/flight/network review remains a player test. ColorSpace="+PlayerSettings.colorSpace);
        }
        static void ValidateGeometry(Mesh mesh,string label) => ValidateTriangles(mesh.vertices,mesh.normals,mesh.triangles,mesh.triangles.Length,label);
        static void ValidateTriangles(Vector3[] v,Vector3[] n,int[] triangles,int count,string label)
        {
            for(int i=0;i<count;i+=3)
            {
                int a=triangles[i],b=triangles[i+1],c=triangles[i+2];
                Vector3 cross=Vector3.Cross(v[b]-v[a],v[c]-v[a]);
                Require(Vector3.Dot(cross,n[a]+n[b]+n[c])>0,"outward normal/cross at "+label+" / triangle "+i/3);
            }
        }
    }
}

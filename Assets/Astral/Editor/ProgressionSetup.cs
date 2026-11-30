using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        static void EnsureProgressionContent(GameCatalog catalog)
        {
            if(catalog.ProgressionVersion>=1) { ConfigureProgressionIcons();return; }
            EnsureFolder(Root+"/Stars");
            var definitions=new System.Collections.Generic.List<StarAsset>();
            string[] ids={"anchor","lumen","pulse","shell"};
            Color[] tints={new Color(.96f,.64f,.3f),new Color(.69f,.5f,1),new Color(.3f,.9f,.91f),new Color(.97f,.56f,.73f)};
            for(int a=0;a<4;a++) for(int tier=1;tier<=3;tier++)
            {
                string id=ids[a]+(tier==1 ? "" : "_"+(tier-1));
                var asset=Asset<StarAsset>(Root+"/Stars/"+id+".asset");
                asset.Spec=new ItemSpec{Id=id,Name=StarProgression.Name((AttributeKind)a,tier),Kind=ItemKind.Star,Attribute=(AttributeKind)a,
                    Rarity=tier,Power=tier,Radius=tier==1 ? .12f : tier==2 ? .16f : .21f,Ports=4,Affinities=(Affinity)31};
                asset.Tint=tints[a];asset.Description="Даёт "+tier+" "+(AttributeKind)a+". "+
                    (tier<3 ? "Две соседние звезды одинакового атрибута и качества сольются на следующем этаже." : "Высшая ступень звезды.");
                EditorUtility.SetDirty(asset);definitions.Add(asset);
            }
            void Planet(string id,string name,int rarity,Color tint,int gravis,int lux,int reson,int totum,int total,string description,float expansion=0)
            {
                var asset=Asset<StarAsset>(Root+"/Stars/"+id+".asset");
                asset.Spec=new ItemSpec{Id=id,Name=name,Kind=ItemKind.Planet,Rarity=rarity,Radius=expansion>0 ? .3f : .28f,Power=0,Ports=0,FieldExpansion=expansion,
                    Planet=new PlanetSpec{GravisRequired=gravis,LuxRequired=lux,ResonRequired=reson,TotumRequired=totum,TotalRequired=total}};
                asset.Tint=tint;asset.Description=description;EditorUtility.SetDirty(asset);definitions.Add(asset);
            }
            Planet("mercury","Mercury",1,new Color(.64f,.61f,.57f),0,0,1,0,2,"1 Reson + 1 любая звезда. После 15 с без полученного урона: +10% скорости движения и +1% за каждый Reson. Полученный урон снимает ускорение.");
            Planet("venus","Venus",2,new Color(.97f,.72f,.36f),0,2,0,0,3,"2 Lux + 1 любая звезда. Гравитационная аура 2,5 м наносит Lux × 1,5 урона каждую секунду.");
            Planet("earth","Earth",4,new Color(.3f,.65f,.88f),1,1,1,1,4,"По 1 звезде каждого атрибута. Каждые 2,5 с ракеты летят к ближайшим врагам. Урон: (Gravis + Lux + Reson + Totum) / 2,3.");
            Planet("moon","Moon",1,new Color(.74f,.79f,.86f),0,1,0,0,2,"1 Lux + 1 любая звезда. Каждые 12 с освещает область 4 м у ближайшего врага и замедляет врагов на 15% на 2 с.");
            Planet("mars","Mars",2,new Color(1,.38f,.18f),2,0,0,0,3,"2 Gravis + 1 любая звезда. Через 1 с после рывка копья бьют у точки старта и замедляют врагов. Gravis усиливает удар.");
            Planet("phobos","Phobos",3,new Color(.58f,.4f,.37f),1,0,0,0,2,"1 Gravis + 1 любая звезда. После рывка ближайший обычный враг пугается и убегает от игрока 2 с. Боссы невосприимчивы.");
            Planet("neptune","Neptune",1,new Color(.24f,.43f,.96f),0,1,0,0,1,"1 Lux. Каждые 15 успешных попаданий оружием: от героя в сторону прицела по земле катится волна (до 9 м, ширина 2,4 м), урон Lux × 1,5 и отталкивание вдоль волны. Стены и обрывы останавливают волну. Способности планет не накапливают попадания.");
            Planet("pluto","Pluto",2,new Color(.64f,.51f,.68f),1,1,0,0,2,"1 Gravis + 1 Lux. Смерть врага в пределах 6 м оставляет облако на 4 с: радиус 3,5 м, урон (Gravis + Lux) / 2 каждую секунду. Перекрытия не умножают урон.");
            Planet("spatium","Spatium",5,new Color(.32f,.7f,.72f),0,0,0,0,0,"Планета-изгой. +25% базовой площади поля, пока находится на нём. Подключения звёзд не требует. В Хранилище не действует.",.25f);
            catalog.Stars=definitions.ToArray();catalog.ProgressionVersion=1;EditorUtility.SetDirty(catalog);
            ConfigureProgressionIcons();
        }
        static void ConfigureProgressionIcons()
        {
            foreach(string path in new[]{"Assets/Astral/Resources/Progression/AttributeAtlas.png","Assets/Astral/Resources/Progression/Spatium.png","Assets/Astral/Resources/Progression/PlanetAtlas.png"})
            {
                var importer=AssetImporter.GetAtPath(path) as TextureImporter;if(!importer) continue;
                if(importer.textureCompression!=TextureImporterCompression.Uncompressed || importer.mipmapEnabled || !importer.alphaIsTransparency)
                { importer.textureCompression=TextureImporterCompression.Uncompressed;importer.alphaIsTransparency=true;importer.mipmapEnabled=false;importer.wrapMode=TextureWrapMode.Clamp;importer.SaveAndReimport(); }
            }
        }
    }
}

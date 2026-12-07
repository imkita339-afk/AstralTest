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
                asset.Spec=new ItemSpec{Id=id,Name=name,Kind=ItemKind.Planet,Rarity=rarity,Radius=expansion>0 ? .27f : .252f,Power=0,Ports=0,FieldExpansion=expansion,
                    Planet=new PlanetSpec{GravisRequired=gravis,LuxRequired=lux,ResonRequired=reson,TotumRequired=totum,TotalRequired=total}};
                asset.Tint=tint;asset.Description=description;EditorUtility.SetDirty(asset);definitions.Add(asset);
            }
            Planet("mercury","Mercury",1,new Color(.64f,.61f,.57f),0,0,1,0,2,"Не получаешь урон 15 с — ускоряешься.\n· Скорость: +10% и +1% за каждый {Reson}\n· Любой полученный урон снимает ускорение");
            Planet("venus","Venus",2,new Color(.97f,.72f,.36f),0,2,0,0,3,"Вокруг героя гравитационная аура.\n· Радиус: 3,6 м\n· Урон каждую секунду: {Lux} × 1,5");
            Planet("earth","Earth",4,new Color(.3f,.65f,.88f),1,1,1,1,4,"Каждые 2,5 с ракеты летят в ближайших врагов.\n· Урон: ({Gravis} + {Lux} + {Reson} + {Totum}) / 2,3");
            Planet("moon","Moon",1,new Color(.74f,.79f,.86f),0,1,0,0,2,"Каждые 12 с освещает область вокруг ближайшего врага.\n· Радиус: 4 м\n· Замедляет врагов на 15% на 2 с");
            Planet("mars","Mars",2,new Color(1,.38f,.18f),2,0,0,0,3,"Рывок призывает копья: там, откуда ты рванул, и там, где рывок закончился.\n· Удар через 1 с, радиус 3 м\n· Замедляет врагов\n· Урон растёт от {Gravis}");
            Planet("phobos","Phobos",3,new Color(.58f,.4f,.37f),1,0,0,0,2,"После рывка ближайший обычный враг пугается и 2 с убегает от тебя.\n· Боссы невосприимчивы");
            Planet("neptune","Neptune",1,new Color(.24f,.43f,.96f),0,1,0,0,1,"Каждые 15 попаданий оружием по земле катится волна — туда, куда ты целишься.\n· Длина 9 м, ширина 2,4 м\n· Урон: {Lux} × 1,5 и отталкивание\n· Стены и обрывы останавливают волну\n· Попадания способностей планет не считаются");
            Planet("pluto","Pluto",2,new Color(.64f,.51f,.68f),1,1,0,0,2,"Враг погибает в пределах 6 м от тебя — на его месте остаётся ядовитое облако.\n· Облако: радиус 3,5 м, держится 4 с\n· Урон каждую секунду: ({Gravis} + {Lux}) / 2\n· Облака не складывают урон");
            Planet("spatium","Spatium",5,new Color(.32f,.7f,.72f),0,0,0,0,0,"Планета-изгой: пока лежит на поле, поле больше на 25%.\n· Подключать звёзды не нужно\n· В Хранилище не действует",.25f);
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

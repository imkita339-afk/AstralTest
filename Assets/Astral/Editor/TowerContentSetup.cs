using System;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        static void EnsureTowerContent(GameCatalog c)
        {
            EnsureFolder(Root+"/Biomes");EnsureFolder(Root+"/Enemies");
            var cemetery=new[]{
                TowerEnemy("flying-star","Угасающая звезда",EnemyArchetype.FlyingStar,50,15,2.8f,14,1.2f,1.8f,2.4f,.25f,new Color(.8f,.65f,1)),
                TowerEnemy("energy-cube","Куб энергии",EnemyArchetype.EnergyCube,65,18,2.4f,9,1.25f,1.8f,1.5f,0,new Color(.5f,.85f,1)),
                TowerEnemy("star-slime","Звёздная слизь",EnemyArchetype.StarSlime,75,16,1.8f,3.8f,1.15f,1.6f,1.8f,0,new Color(.67f,.4f,.8f))};
            var fungi=new[]{
                TowerEnemy("infected-wyrm","Заражённый Wyrm",EnemyArchetype.InfectedWyrm,70,17,3,11,1.1f,1.7f,1.7f,0,new Color(.7f,.7f,.3f)),
                TowerEnemy("infected-beetle","Заражённый жук",EnemyArchetype.InfectedBeetle,50,15,2.8f,12,1.15f,2,1.3f,.4f,new Color(.5f,.86f,.4f)),
                TowerEnemy("mushroom-eye","Гриб-глаз",EnemyArchetype.MushroomEye,55,16,1.7f,12,1.3f,2.2f,1.4f,0,new Color(.72f,.52f,.9f))};
            var waste=new[]{
                TowerEnemy("drill-worm","Механический червь",EnemyArchetype.DrillWorm,90,22,2.1f,13,1.65f,2.2f,1.9f,0,new Color(.76f,.5f,.25f)),
                TowerEnemy("cleaner-crab","Краб-уборщик",EnemyArchetype.CleanerCrab,80,19,2.7f,4,1,1.6f,1.6f,0,new Color(.4f,.72f,.78f)),
                TowerEnemy("coil-robot","Робот-катушка",EnemyArchetype.CoilRobot,85,20,2.3f,3.2f,1.3f,1.8f,1.5f,0,new Color(1,.62f,.3f))};
            // Append only: old serialized enemy indices and existing balance assets retain their meaning.
            var all=cemetery.Concat(fungi).Concat(waste).ToArray();
            c.Enemies=(c.Enemies ?? Array.Empty<EnemyAsset>()).Concat(all.Where(e=>c.Enemies==null || !c.Enemies.Contains(e))).ToArray();
            var biomes=new[]{
                TowerBiome("star-cemetery","Кладбище звёзд",BiomeId.StarCemetery,new Color(.29f,.25f,.34f),new Color(.15f,.14f,.21f),new Color(.74f,.64f,.9f),cemetery,"Звёздный песок, погребённые тела и шлейфы угасающих звёзд. Совет запрещал кладбища рядом с городами."),
                TowerBiome("mycelium","Грибница",BiomeId.Mycelium,new Color(.15f,.23f,.21f),new Color(.12f,.16f,.19f),new Color(.57f,.82f,.48f),fungi,"Космический мох и грибы питаются угасающими звёздами. Споры покрывают живое и мёртвое."),
                TowerBiome("waste-chute","Мусоропровод",BiomeId.WasteChute,new Color(.23f,.22f,.2f),new Color(.16f,.19f,.21f),new Color(.85f,.6f,.28f),waste,"Технические шахты и отходы классов Б, В, Г, Д. Поведение механических врагов временное, для плейтеста.")};
            c.Biomes=(c.Biomes ?? Array.Empty<BiomeAsset>()).Concat(biomes.Where(b=>c.Biomes==null || !c.Biomes.Contains(b))).ToArray();
            // Biomes made before an enemy existed gain it at the end of their roster.
            foreach(var (biome,roster) in new[]{(biomes[0],cemetery),(biomes[1],fungi),(biomes[2],waste)})
            {
                var missing=roster.Where(e=>biome.Enemies==null || !biome.Enemies.Contains(e)).ToArray();
                if(missing.Length==0) continue;
                biome.Enemies=(biome.Enemies ?? Array.Empty<EnemyAsset>()).Concat(missing).ToArray();EditorUtility.SetDirty(biome);
            }
            if(!c.Run)
            {
                c.Run=Asset<RunDefinition>(Root+"/LowerTowerRun.asset");c.Run.StartingBiomes=biomes;EditorUtility.SetDirty(c.Run);
            }
            EnsureTerrainContent(c);
            EditorUtility.SetDirty(c);
        }
        static EnemyAsset TowerEnemy(string id,string label,EnemyArchetype type,float hp,float damage,float speed,float reach,float windup,float recovery,float size,float hover,Color color)
        {
            string path=Root+"/Enemies/"+id+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<EnemyAsset>(path);if(existing) return existing;
            var e=Asset<EnemyAsset>(path);e.Id=id;e.DisplayName=label;e.Archetype=type;e.Health=hp;e.Damage=damage;e.Speed=speed;e.Reach=reach;e.Windup=windup;e.Recovery=recovery;e.BodySize=size;e.HoverHeight=hover;e.Tint=color;
            e.Role=(type==EnemyArchetype.FlyingStar || type==EnemyArchetype.InfectedBeetle || type==EnemyArchetype.MushroomEye) ? EnemyRole.Artillery : type==EnemyArchetype.CleanerCrab ? EnemyRole.Warden : EnemyRole.Pursuer;
            e.AreaRadius=type==EnemyArchetype.StarSlime ? 3.8f : type==EnemyArchetype.EnergyCube ? 2.8f : type==EnemyArchetype.CoilRobot ? 3.2f : type==EnemyArchetype.MushroomEye ? 2.4f : 2.2f;
            e.AttackLength=reach;e.ChargeSpeed=type==EnemyArchetype.DrillWorm ? 11 : 15;e.TravelTime=type==EnemyArchetype.InfectedBeetle ? .9f : type==EnemyArchetype.MushroomEye ? 1.05f : .65f;
            e.Description=type==EnemyArchetype.DrillWorm || type==EnemyArchetype.CleanerCrab ? "Временная атака для первого плейтеста; не окончательный дизайн." :
                type==EnemyArchetype.MushroomEye ? "Прячется под землю, когда перемещается, и бросает споровую бомбу. Числа для плейтеста." :
                type==EnemyArchetype.CoilRobot ? "Подходит вплотную и бьёт электрическим кольцом по земле вокруг себя. Числа для плейтеста." :
                "Кубический прототип. Числа предназначены для плейтеста.";
            EditorUtility.SetDirty(e);return e;
        }
        static BiomeAsset TowerBiome(string id,string label,BiomeId type,Color ground,Color structure,Color accent,EnemyAsset[] enemies,string lore)
        {
            string path=Root+"/Biomes/"+id+".asset";
            var existing=AssetDatabase.LoadAssetAtPath<BiomeAsset>(path);if(existing) return existing;
            var b=Asset<BiomeAsset>(path);b.Id=type;b.DisplayName=label;b.Ground=ground;b.Structure=structure;b.Accent=accent;b.Fog=Color.Lerp(structure,Color.black,.75f);b.Enemies=enemies;b.Description=lore;EditorUtility.SetDirty(b);return b;
        }
    }
}

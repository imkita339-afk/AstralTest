using System;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public static class CombatReworkVerification
    {
        static int checks;
        static void Check(bool result,string label)
        {
            if(!result) throw new Exception("Combat rework: "+label);
            checks++;Debug.Log("Combat rework PASS: "+label);
        }
        static void Same(float actual,float expected,string label) => Check(Math.Abs(actual-expected)<.0001f,label);
        public static void Verify()
        {
            checks=0;
            var graph=FreeField.Evaluate(Array.Empty<InventoryItem>());var stats=new CombatStats(graph);
            foreach(AttributeKind kind in Enum.GetValues(typeof(AttributeKind))) { Same(stats[kind],5,"own "+kind);Same(graph[kind],0,"empty graph "+kind); }
            Check(graph.ActivePlanets.Count==0 && graph.Fill==0 && graph.Links.Count==0,"own stats do not occupy field or power planets");
            graph.Attributes[(int)AttributeKind.Lux]=1.2f;Same(new CombatStats(graph)[AttributeKind.Lux],6.2f,"discounted field contribution adds once");
            Same(CombatDamage.HammerOrdinary(false).Evaluate(stats),25,"ordinary base");Same(CombatDamage.HammerOrdinary(false).Evaluate(new CombatStats(55,5,5,5)),50,"ordinary Gravis scaling");
            Same(CombatDamage.HammerSpecial(false).Evaluate(stats),36.666666f,"ground special");Same(CombatDamage.FallingHammer.Evaluate(stats),40,"fall special");
            Same(CombatDamage.Boomerang.Evaluate(stats),41.666666f,"boomerang formula");Same(CombatDamage.Airburst.Evaluate(stats),20,"airburst formula");
            Same(CombatDamage.HammerOrdinary(true).Evaluate(stats),30,"axe ordinary");Same(CombatDamage.HammerSpecial(true).Evaluate(stats),46.666666f,"axe special");
            Same(GravihammerRules.AttacksPerSecond(5),.525f,"hammer rate");Same(GravihammerRules.AttacksPerSecond(100),1,"rate has no old multiplier or cap");
            Same(GravihammerRules.Cost(false),30,"base mana cost");Same(GravihammerRules.Cost(true),35,"upgraded mana cost");
            Same(GravihammerRules.SpinCostPerSecond,15,"spin cost");Same(GravihammerRules.SpinMoveFactor,.65f,"spin slow");Same(GravihammerRules.SpinHitInterval,.5f,"bounded spin hit cadence");
            var catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            Same(catalog.BaseHealth+5*StarProgression.HealthPerPoint,120,"catalog max HP");Same(catalog.BaseFlow+5*StarProgression.FlowPerPoint,60,"catalog max mana");Same(catalog.FlowRegen,3,"catalog mana regen");
            var hammer=catalog.Gravihammer;
            Check(hammer.Model && hammer.AxeModel && hammer.Model!=hammer.AxeModel,"independent axe prefab");
            foreach(var model in new[]{hammer.Model,hammer.AxeModel})
            {
                Check(new[]{"Grip_Main","Grip_Offhand","Core_Origin"}.All(n=>model.transform.Find(n)),"anchors "+model.name);
                Check(model.GetComponentsInChildren<MeshFilter>().All(f=>f.sharedMesh && f.sharedMesh.vertexCount>0),"valid geometry "+model.name);
            }
            Check(hammer.AxeReach>hammer.Reach && hammer.RicochetCount==4,"larger axe reach and four additional bounces");
            Directory.CreateDirectory("Logs/CombatReworkReview");File.WriteAllText("Logs/CombatReworkReview/EditorVerification.txt","PASS "+checks+" checks\n");
        }
        public static void Build()
        {
            PrototypeSetup.Setup();
            CemeteryEnemyArtImporter.ImportAll();
            CemeteryEnemyArtImporter.Validate();
            Verify();
            PrototypeSetup.BuildWindows();
        }
    }
}

#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    // Explicit player assertions for the integrator. Checking AI phase or the global mesh
    // budget is insufficient: an absent liquid component also has a zero rebuild count.
    public static class CemeteryPolishPresence
    {
        internal static readonly string[] Names={"SlimeLiquid","SlimeCore","StarPlasma","StarParticles","LaserEnergy","CubeSegment","StellarRay","FracturedBasalt","StellarFurnace"};
        static void Require(bool value,string stage,string detail)
        {if(!value) throw new InvalidOperationException("CEMETERY PRESENTATION FAIL ["+stage+"]: "+detail);}
        public static void RequireResources(string stage)
        {
            foreach(string name in Names)
            {
                var material=Resources.Load<Material>("CemeteryPolish/"+name);
                Require(material,stage,"Resources material missing/destroyed: CemeteryPolish/"+name);
                Require(material.shader && material.shader.isSupported && material.shader.name!="Hidden/InternalErrorShader",stage,"shader unavailable: "+name);
                Require((material.hideFlags&HideFlags.DontSave)==0,stage,"authored material has DontSave flags: "+name);
            }
            Require(!Resources.Load<GameObject>("CemeteryEnemies/flying-star"),stage,"legacy star prefab still included in runtime Resources");
            Debug.Log("CEMETERY PRESENTATION PASS ["+stage+"]: "+Names.Length+" authored Resources materials and shaders alive/supported");
        }
        public static void RequireEnemy(AstralEnemy enemy,string stage)
        {
            Require(enemy && enemy.IsSpawned,stage,"enemy not spawned");
            var visual=enemy.GetComponent<CemeteryEnemyVisual>();
            Require(visual,stage,"living presentation component missing: "+enemy.Spec.Id);
            var placeholder=enemy.transform.Find("Visual");
            Require(!placeholder || !placeholder.GetComponent<Renderer>() || !placeholder.GetComponent<Renderer>().enabled,stage,"fallback placeholder enabled: "+enemy.Spec.Id);
            Transform root=null;
            if(enemy.Spec.Archetype==EnemyArchetype.StarSlime)
            {
                Require(visual.Slime,stage,"live liquid component missing");root=visual.Slime.transform;
                if(!enemy.HasDistributedBody) Require(visual.Slime.SurfaceVertices>100 && visual.Slime.SurfaceTriangles>200 && visual.Slime.MeshBuilds>0,stage,"liquid has not built a runtime surface");
                else
                {
                    Require(!enemy.GetComponent<CharacterController>().enabled && enemy.GetComponentsInChildren<CapsuleCollider>().Length==3,stage,"distributed slime retains a central controller or lacks its 3 real hit regions");
                    var liquids=root.GetComponentsInChildren<CohesiveSlimeVisual>().Where(v=>v.enabled).ToArray();
                    int expected=enemy.SlimeSwarm.Value.Phase==SlimeBodyPhase.Fusing ? 1 : 3;
                    Require(liquids.Length==expected && liquids.All(v=>v.MeshBuilds>0 && v.SurfaceVertices>100),stage,"distributed/fusing state lacks its actual live surfaces");
                }
            }
            else if(enemy.Spec.Archetype==EnemyArchetype.EnergyCube)
            {Require(visual.Cube && visual.Cube.SegmentCount==8,stage,"eight articulated corner plates missing");root=visual.Cube.transform;}
            else if(enemy.Spec.Archetype==EnemyArchetype.FlyingStar)
            {Require(visual.Star && visual.Star.ParticleCount>=100,stage,"particle-only dying star missing");root=visual.Star.transform;Require(root.GetComponentsInChildren<MeshFilter>(true).Length==0,stage,"legacy/mesh body in particle-only star");}
            else throw new InvalidOperationException("Presence probe only accepts cemetery archetypes");
            var renderers=root.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled && r.gameObject.activeInHierarchy).ToArray();
            Require(renderers.Length>=(enemy.IsCemeteryStar ? 1 : 2),stage,"living model has no active renderers: "+enemy.Spec.Id);
            foreach(var renderer in renderers)
            {
                Require(renderer.sharedMaterials.Length>0 && renderer.sharedMaterials.All(m=>m && m.shader && m.shader.isSupported && m.shader.name!="Hidden/InternalErrorShader"),stage,"null/error material on "+enemy.Spec.Id+"/"+renderer.name);
                var filter=renderer.GetComponent<MeshFilter>();
                if(filter) Require(filter.sharedMesh && filter.sharedMesh.vertexCount>0 && filter.sharedMesh.bounds.size.sqrMagnitude>.0001f,stage,"empty visible mesh: "+renderer.name);
            }
            Debug.Log("CEMETERY PRESENTATION PASS ["+stage+"]: "+enemy.Spec.Id+" activeRenderers="+renderers.Length+"; fallback disabled");
        }
        public static void RequirePopulation(int expectedSlimes,string stage)
        {
            RequireResources(stage);
            var slimes=UnityEngine.Object.FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None).Where(e=>e.IsSpawned && e.Spec.Archetype==EnemyArchetype.StarSlime).ToArray();
            Require(slimes.Length==expectedSlimes,stage,"spawned liquid count expected="+expectedSlimes+" actual="+slimes.Length);
            foreach(var enemy in slimes) RequireEnemy(enemy,stage);
            Require(CohesiveSlimeVisual.ActiveCount>=expectedSlimes,stage,"live liquid components fewer than spawned enemies");
        }
        // Call immediately after a contact, then after the real BeginRun/Generate and at least
        // one yielded frame. The authored asset must survive while its floor-owned clone dies.
        public static void RequireContactOwnership(string stage)
        {
            var authored=Resources.Load<Material>("CemeteryPolish/LaserEnergy");
            Require(authored,stage,"authored LaserEnergy missing before ownership check");
            foreach(var impact in UnityEngine.Object.FindObjectsByType<CemeteryImpactVfx>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                foreach(var renderer in impact.GetComponentsInChildren<Renderer>(true))
                    Require(renderer.sharedMaterial && renderer.sharedMaterial!=authored,stage,"floor contact borrows the authored LaserEnergy asset");
            Debug.Log("CEMETERY PRESENTATION PASS ["+stage+"]: floor contacts own material instances");
        }
    }
}
#endif

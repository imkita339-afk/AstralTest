#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    sealed partial class VisualReworkCapture
    {
        void AuditPolishedWorld(int seed,int biome)
        {
            var world=SectorWorld.Instance;
            var root=world.WorldGenerationRoot;
            Check(root && root.gameObject.activeInHierarchy && world.GetComponentsInChildren<WorldBiomePropStamp>().All(p=>p.transform.IsChildOf(root)),"only current generated world remains active seed "+seed+" biome "+biome);
            var props=root.GetComponentsInChildren<WorldBiomePropStamp>(true);
            var patches=root.GetComponentsInChildren<WorldVegetationPatch>(true);
            var habitats=root.GetComponentsInChildren<WorldCrystalHabitat>(true);
            Check(props.Length>0 && props.All(p=>p.Biome==(BiomeId)biome && p.GenerationToken==world.WorldGenerationToken && WorldDecorationPolicy.IsAllowed((BiomeId)biome,p.Family)),
                "actual placed families and generation allowlist seed "+seed+" biome "+biome);
            Check(patches.Length>0 && patches.All(p=>p.Biome==(BiomeId)biome && p.TuftCount<=WorldDecorationPolicy.TuftBudget((BiomeId)biome) && p.GetComponentsInChildren<Collider>(true).Length==0),
                "actual bounded noncolliding biome foliage seed "+seed+" biome "+biome);
            var terrain=root.GetComponentsInChildren<MeshRenderer>(true).First(r=>r.name=="Open biome terrain");
            var surface=terrain.GetComponent<Collider>();
            Check(surface && terrain.sharedMaterial.shader.name=="Astral/Layered Biome Terrain" && Mathf.Abs(terrain.sharedMaterial.GetFloat("_BiomeStyle")-biome)<.1f,"actual terrain style and receiver seed "+seed+" biome "+biome);
            Check(patches.All(p=>p.Anchors.All(a=>{var point=p.transform.TransformPoint(a);return surface.Raycast(new Ray(point+Vector3.up*2,Vector3.down),out var hit,4) && Mathf.Abs(point.y-hit.point.y)<.06f;})),
                "actual foliage roots follow physical terrain mesh seed "+seed+" biome "+biome);
            Check(habitats.All(h=>biome==0 && h.AnchorCount<=64 && h.ActiveMoths<=32),"crystal habitats obey biome and budgets seed "+seed+" biome "+biome);
            Check(props.All(p=>{var box=p.GetComponent<BoxCollider>();return !box || (box.size-session.Catalog.Environment.Find(p.Family).ColliderSize).sqrMagnitude<.000001f;}),"actual prop collider sizes preserved seed "+seed+" biome "+biome);
            var crystals=root.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).Where(m=>m && (m.name.StartsWith("env_v2_Crystal_Polished") || m.name.StartsWith("env_v2_CrystalLight_Polished"))).ToArray();
            Check(biome!=0 || (habitats.Sum(h=>h.AnchorCount)>0 && crystals.Length>0 && crystals.All(m=>m.IsKeywordEnabled("_EMISSION") && m.GetTexture("_EmissionMap") && (m.globalIlluminationFlags&MaterialGlobalIlluminationFlags.EmissiveIsBlack)==0)),"actual cemetery crystal clones retain authored emission seed "+seed+" biome "+biome);
            Check(world.SealAnimations.All(s=>s.CollisionEnabled==s.LogicallyClosed),"actual seals retain logical collision truth seed "+seed+" biome "+biome);
            foreach(var prop in props)
                File.AppendAllText(FileAt("placed-world.csv"),seed+","+biome+","+world.WorldGenerationToken+","+prop.RequestedFamily+","+prop.Family+"\n");
        }
        IEnumerator PolishedSealEncounter()
        {
            var world=SectorWorld.Instance;
            int site=Enumerable.Range(1,world.Layout.Rooms.Count-1).First(i=>i!=world.Layout.End && world.Layout.Rooms[i].Kind!=RoomKind.Treasure);
            int neighbor=world.Layout.Rooms[site].Neighbors.First();
            Vector3 gate=world.ExitSealPosition(site,neighbor),outward=(world.Position(neighbor)-world.Position(site)).normalized;
            view.orthographic=false;view.fieldOfView=55;
            view.transform.position=gate-outward*10+Vector3.up*4.2f;view.transform.LookAt(gate+Vector3.up*2.3f);
            run.AdminTraining.Value=false;run.Phase.Value=RunPhase.Sanctuary;
            var trace=new GameObject("Explicit actual encounter seal trace").AddComponent<WorldPolishReviewRecorder>();
            trace.BeginForReview(world,FileAt("Polish-seal-real-encounter-state.csv"));
            bool closingIntermediate=false;
            var recorder=VisualFrameRecorder.Begin(FileAt("Polish-seal-real-encounter"),20,()=>{
                closingIntermediate|=world.SealAnimations.Any(s=>s.LogicallyClosed && s.Visibility>0 && s.Visibility<1);
                return "encounters-"+run.ActiveEncounters.Value+"-cleared-"+run.IsCleared(site);
            });
            yield return Wait(.3f);
            Position(player.gameObject,world.FindOpenPoint(site,world.Position(site),.55f)+Vector3.up*.05f);run.enabled=true;
            yield return Until(()=>run.ActiveEncounters.Value==(1<<site),10);run.enabled=false;
            Check(world.Layout.Rooms[site].Neighbors.All(n=>world.IsExitSealed(site,n)),"real room entry immediately seals every encounter exit");
            Check(world.SealAnimations.Where(s=>s.LogicallyClosed).All(s=>s.CollisionEnabled),"real closing animation never delays its collision");
            yield return Wait(.12f);
            Check(closingIntermediate || world.SealAnimations.Any(s=>s.LogicallyClosed && s.Visibility>0 && s.Visibility<1),"real encounter closing has a visible intermediate phase");
            yield return Wait(.85f);
            Check(world.SealAnimations.Where(s=>s.LogicallyClosed).All(s=>s.Visibility>.99f),"real encounter seal finishes closing");
            ClearEnemies();run.enabled=true;
            yield return Until(()=>run.IsCleared(site) && run.ActiveEncounters.Value==0,10);run.enabled=false;yield return null;
            Check(world.Layout.Rooms[site].Neighbors.All(n=>!world.IsExitSealed(site,n)) && world.SealAnimations.All(s=>!s.CollisionEnabled),"actual cleared encounter immediately releases logical exits and collision");
            yield return Wait(.9f);
            Check(world.SealAnimations.All(s=>s.Visibility==0 && s.gameObject.activeSelf),"actual opened seal finishes fading while retaining its logical root");
            yield return EndRecord(recorder);trace.EndForReview();Destroy(trace.gameObject);
        }
        IEnumerator WorldPolish()
        {
            RestoreWorldLighting();player.enabled=false;player.AdminInvulnerable.Value=true;run.enabled=false;
            Screen.SetResolution(960,600,FullScreenMode.Windowed);yield return Wait(.35f);
            File.WriteAllText(FileAt("placed-world.csv"),"seed,biome,generation,requested,family\n");
            Transform previous=null;
            var captured=new HashSet<int>();
            foreach(int seed in new[]{71334,19382,-1})
            foreach(int biome in new[]{0,0,1,1,2,2,0,2,1,0})
            {
                session.SetReducedEffects(false);run.BeginRun(seed,biome);run.enabled=false;
                yield return Wait(.3f);ClearEnemies();
                var world=SectorWorld.Instance;
                Check(!previous || !previous.gameObject.activeInHierarchy,"previous generation is inactive after biome transition "+seed+" / "+biome);
                previous=world.WorldGenerationRoot;
                Position(player.gameObject,world.SurfacePoint(world.Position(0),.05f));player.Motor.ResetMotion();
                AuditPolishedWorld(seed,biome);
                if(seed!=71334 || !captured.Add(biome)) continue;
                view.orthographic=false;view.fieldOfView=55;
                view.transform.position=player.transform.position+new Vector3(0,3.5f,-8);
                view.transform.LookAt(player.transform.position+Vector3.forward*6+Vector3.up*.6f);
                title="Polish-biome-"+biome+"-actual-foliage";
                var recorder=VisualFrameRecorder.Begin(FileAt(title),15,()=>"actual-generated-world-biome-"+biome);
                yield return Wait(2.4f);yield return EndRecord(recorder);
                session.SetReducedEffects(true);yield return Still("Polish-biome-"+biome+"-reduced");session.SetReducedEffects(false);
                if(biome!=0) continue;
                var crystal=world.GetComponentsInChildren<WorldBiomePropStamp>().First(p=>p.Family=="CrystalCluster");
                view.transform.position=crystal.transform.position+new Vector3(0,2.3f,-4.7f);
                view.transform.LookAt(crystal.transform.position+Vector3.up*1.3f);
                title="Polish-crystal-moths-actual-world";
                recorder=VisualFrameRecorder.Begin(FileAt(title),24,()=>"actual-crystal-habitat-moths-"+world.GetComponentsInChildren<WorldCrystalHabitat>().Sum(h=>h.ActiveMoths));
                yield return Wait(2.8f);
                Check(world.GetComponentsInChildren<WorldCrystalHabitat>().Sum(h=>h.ActiveMoths)>0,"actual crystal habitat renders nearby winged moths");
                yield return EndRecord(recorder);
                yield return PolishedSealEncounter();
            }
            session.SetReducedEffects(oldReduced);
        }
    }
}
#endif

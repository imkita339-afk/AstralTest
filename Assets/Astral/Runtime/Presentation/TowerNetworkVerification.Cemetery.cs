#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    internal sealed partial class TowerNetworkVerification
    {
        string ProjectileSignal(string name)
        {
            try {return File.Exists(FileAt(name)) ? File.ReadAllText(FileAt(name)) : null;}
            catch(IOException) {return null;} // Another peer may still be publishing this tiny review marker.
        }
        static void ProjectilePose(AstralEnemy enemy)
        {
            enemy.SendMessage("DrawAttack");enemy.GetComponent<CemeteryEnemyVisual>().Present(enemy.Attack.Value,enemy.NetworkManager.ServerTime.Time,enemy.EffectiveWindup,enemy.Spec.TravelTime,enemy.CemeteryLaser.Value);
        }
        static void ProjectileRow(StreamWriter writer,AstralEnemy enemy,AstralPlayer target)
        {
            var shot=enemy.CemeteryLaser.Value;var visual=enemy.GetComponentInChildren<CemeteryLaserVisual>();Vector3 head=visual ? visual.HeadPosition : Vector3.zero;
            writer.WriteLine(FormattableString.Invariant($"{Time.frameCount},{enemy.NetworkManager.ServerTime.Time:R},{shot.Sequence},{shot.Active},{shot.FiredAt:R},{shot.SampleAt:R},{shot.Position.x:R},{shot.Position.y:R},{shot.Position.z:R},{head.x:R},{head.y:R},{head.z:R},{target.Health.Value:R}"));
        }
        IEnumerator CemeteryProjectileRoundtrip(AstralPlayer player,RunDirector run)
        {
            if(client)
            {
                ulong id=0;
                yield return Until(()=>ulong.TryParse(ProjectileSignal("NetworkStar.ready"),out id),"network projectile source spawn");
                yield return Until(()=>player.NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id),"client receives projectile source");
                var enemy=player.NetworkManager.SpawnManager.SpawnedObjects[id].GetComponent<AstralEnemy>();
                var recorder=VisualFrameRecorder.Begin(FileAt("Remote-star-and-slime"),10,()=>"actual-remote-enemy-reduced-"+AstralSession.Instance.ReducedEffects);
                using(var csv=new StreamWriter(FileAt("Projectile-client.csv")))
                {
                    csv.WriteLine("frame,serverTime,sequence,active,firedAt,sampledAt,serverX,serverY,serverZ,visualX,visualY,visualZ,health");
                    for(int index=0;index<2;index++)
                    {
                        AstralSession.Instance.SetReducedEffects(index==1);
                        yield return Until(()=>File.Exists(FileAt("ProjectileBegin-"+index+".ready")) && player.Health.Value==player.MaxHealth,"remote projectile target reset");
                        int hits=0,samples=0;double damagedAt=0;float damage=0,maxPrediction=0;
                        NetworkVariable<float>.OnValueChangedDelegate onHealth=(a,b)=>{if(b<a) {hits++;damage+=a-b;damagedAt=player.NetworkManager.ServerTime.Time;}};
                        player.Health.OnValueChanged+=onHealth;
                        try
                        {
                            File.WriteAllText(FileAt("ProjectilePeerReady-"+index+".ready"),"ready");
                            uint sequence=0;
                            yield return Until(()=>uint.TryParse(ProjectileSignal("ProjectileFired-"+index+".ready"),out sequence),"remote real fire");
                            yield return Until(()=>enemy.CemeteryLaser.Value.Sequence==sequence,"same shot sequence arrives over NGO");
                            while(!File.Exists(FileAt("ProjectileResolved-"+index+".ready")) || enemy.CemeteryLaser.Value.Active)
                            {
                                var shot=enemy.CemeteryLaser.Value;var visible=enemy.GetComponentInChildren<CemeteryLaserVisual>();
                                if(shot.Active && visible && visible.Visible && visible.Sequence==sequence)
                                { samples++;maxPrediction=Mathf.Max(maxPrediction,Vector3.Distance(visible.HeadPosition,shot.Position)); }
                                ProjectileRow(csv,enemy,player);yield return null;
                            }
                            yield return new WaitForSeconds(.25f);
                            var end=enemy.CemeteryLaser.Value;
                            Check(samples>0 && maxPrediction<=.85f,"client renders received flying head with bounded prediction, same sequence "+index);
                            Check(index==0 ? hits==1 && Mathf.Abs(damage-enemy.Spec.Damage)<.01f && damagedAt-end.FiredAt>.2 && end.HitPlayer && end.Victim==player.NetworkObjectId : hits==0 && !end.HitPlayer,
                                "client observes delayed single arrival / real remote dodge "+index);
                        }
                        finally { player.Health.OnValueChanged-=onHealth; }
                        File.WriteAllText(FileAt("ProjectilePeerAck-"+index+".ready"),"PASS");
                    }
                }
                yield return Until(()=>ulong.TryParse(ProjectileSignal("NetworkSlime.ready"),out id) && player.NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id),"remote receives the one slime parent");
                enemy=player.NetworkManager.SpawnManager.SpawnedObjects[id].GetComponent<AstralEnemy>();
                File.WriteAllText(FileAt("SlimePeerReady.ready"),"ready");
                yield return Until(()=>enemy.HasDistributedBody,"remote receives actual nonlethal split");
                uint bodySequence=enemy.SlimeSwarm.Value.Sequence,attacks=0;
                yield return new WaitForSeconds(.35f);CemeteryPolishPresence.RequireEnemy(enemy,"remote split");
                while(enemy.HasDistributedBody)
                {
                    for(int i=0;i<3;i++) if(enemy.SlimeSwarm.Value.Clot(i).Phase==SlimeClotPhase.Attacking) attacks|=1u<<i;
                    yield return null;
                }
                Check(attacks==7 && enemy.NetworkObjectId==id && enemy.SlimeSwarm.Value.Sequence==bodySequence,"remote sees all three attacks and one-parent fusion for the same sequence");
                recorder.Stop();Destroy(recorder.gameObject);AstralSession.Instance.SetReducedEffects(false);
                File.WriteAllText(FileAt("SlimePeerAck.ready"),"PASS");
                yield break;
            }
            var arguments=new object[]{Vector3.zero,Vector3.zero};
            Check((bool)typeof(CemeteryPolishExercise).GetMethod("Lane",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,arguments),"actual clear projectile lane for host/client");
            Vector3 origin=(Vector3)arguments[0],target=(Vector3)arguments[1];
            var remote=Array.Find(RunDirector.Players,p=>p!=player);RunPhase oldPhase=run.Phase.Value;
            bool invulnerable=remote.AdminInvulnerable.Value;AstralEnemy star=null;
            try
            {
                run.Phase.Value=RunPhase.Combat;remote.AdminInvulnerable.Value=false;
                player.TeleportOwnerClientRpc(SectorWorld.Instance.Position(SectorWorld.Instance.Layout.End)+Vector3.up*.1f);
                int role=Array.FindIndex(AstralSession.Instance.Catalog.Enemies,e=>e.Archetype==EnemyArchetype.FlyingStar);
                star=Instantiate(AstralSession.Instance.EnemyPrefab,origin,Quaternion.identity).GetComponent<AstralEnemy>();star.enabled=false;star.RoleIndex=role;star.HomeZoneIndex=0;star.NetworkObject.Spawn();star.Health.Value=1000;
                File.WriteAllText(FileAt("NetworkStar.ready"),star.NetworkObjectId.ToString());
                using(var csv=new StreamWriter(FileAt("Projectile-host.csv")))
                {
                    csv.WriteLine("frame,serverTime,sequence,active,firedAt,sampledAt,serverX,serverY,serverZ,visualX,visualY,visualZ,health");
                    for(int index=0;index<2;index++)
                    {
                        AstralSession.Instance.SetReducedEffects(index==1);
                        remote.Health.Value=remote.MaxHealth;remote.TeleportOwnerClientRpc(target);
                        yield return Until(()=>Vector3.Distance(remote.transform.position,target)<.3f,"server sees remote target at locked endpoint");
                        File.WriteAllText(FileAt("ProjectileBegin-"+index+".ready"),"ready");
                        yield return Until(()=>File.Exists(FileAt("ProjectilePeerReady-"+index+".ready")),"remote health listener ready");
                        star.CancelAttack();star.SendMessage("ObserveTarget",remote);star.SendMessage("Prepare",remote);
                        while(player.NetworkManager.ServerTime.Time<star.Attack.Value.At) {ProjectilePose(star);ProjectileRow(csv,star,remote);yield return null;}
                        star.SendMessage("Execute");ProjectilePose(star);
                        Check(star.CemeteryLaser.Value.Active && remote.Health.Value==remote.MaxHealth,"server fire causes no instant remote damage "+index);
                        File.WriteAllText(FileAt("ProjectileFired-"+index+".ready"),star.CemeteryLaser.Value.Sequence.ToString());
                        if(index==1) remote.TeleportOwnerClientRpc(target+Vector3.Cross(Vector3.up,star.Attack.Value.Direction).normalized*4);
                        double deadline=player.NetworkManager.ServerTime.Time+2;
                        while(star.CemeteryLaser.Value.Active)
                        {
                            Check(player.NetworkManager.ServerTime.Time<deadline,"network projectile finite flight");
                            star.SendMessage("TickCemeteryLaser");ProjectilePose(star);ProjectileRow(csv,star,remote);yield return null;
                        }
                        var end=star.CemeteryLaser.Value;float lost=remote.MaxHealth-remote.Health.Value;
                        Check(index==0 ? end.HitPlayer && end.Victim==remote.NetworkObjectId && Mathf.Abs(lost-star.Spec.Damage)<.01f : !end.HitPlayer && lost==0,"server authoritative remote arrival / dodge "+index);
                        File.WriteAllText(FileAt("ProjectileResolved-"+index+".ready"),"resolved");
                        yield return Until(()=>File.Exists(FileAt("ProjectilePeerAck-"+index+".ready")),"client projectile result acknowledgement");
                    }
                }
                star.NetworkObject.Despawn();remote.AdminInvulnerable.Value=true;remote.TeleportOwnerClientRpc(target);
                int slimeRole=Array.FindIndex(AstralSession.Instance.Catalog.Enemies,e=>e.Archetype==EnemyArchetype.StarSlime);
                Vector3 slimeAt=SectorWorld.Instance.FindOpenPoint(0,target-(target-origin).normalized*2.5f,1.1f);
                star=Instantiate(AstralSession.Instance.EnemyPrefab,slimeAt,Quaternion.identity).GetComponent<AstralEnemy>();star.RoleIndex=slimeRole;star.HomeZoneIndex=0;star.NetworkObject.Spawn();star.Health.Value=1000;
                File.WriteAllText(FileAt("NetworkSlime.ready"),star.NetworkObjectId.ToString());
                yield return Until(()=>File.Exists(FileAt("SlimePeerReady.ready")),"remote is ready for real damage");
                star.TakeDamage(5);
                Check(star.HasDistributedBody,"authoritative nonlethal damage activates remote slime split");
                yield return Until(()=>!star.HasDistributedBody,"server observes natural fusion");
                Check(star.Health.Value==995,"network fusion preserves remaining shared health");
                yield return Until(()=>File.Exists(FileAt("SlimePeerAck.ready")),"remote acknowledges three attacks and fusion");
            }
            finally { if(star && star.IsSpawned) star.NetworkObject.Despawn();remote.AdminInvulnerable.Value=invulnerable;remote.Recover(1);run.Phase.Value=oldPhase;AstralSession.Instance.SetReducedEffects(false); }
        }
    }
}
#endif

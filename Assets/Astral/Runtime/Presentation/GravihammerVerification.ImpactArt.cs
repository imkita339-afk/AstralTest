#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class GravihammerVerification
    {
        AstralEnemy ArtTarget(EnemyArchetype kind,bool boss)
        {
            int role=Array.FindIndex(session.Catalog.Enemies,e=>e.Archetype==kind);
            Check(role>=0,"live enemy for impact review: "+kind);
            var go=Instantiate(session.EnemyPrefab,Ground(origin+Vector3.forward*3.1f),Quaternion.Euler(0,200,0));
            var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=role;enemy.IsBoss=boss;enemy.HomeZoneIndex=0;
            enemy.NetworkObject.Spawn();enemy.BornAt.Value=player.CombatTime-10;
            enemy.HealthCap.Value=enemy.Health.Value=2400;enemy.enabled=boss;return enemy;
        }

        void ImpactStill(string name)
        {
            HammerMotionWitness.CaptureFrame(Path.Combine(output,name+"-world.png"),false);
            ScreenCapture.CaptureScreenshot(Path.Combine(output,name+"-hud.png"));
        }

        IEnumerator ImpactFilm(string name,float seconds)
        {
            string dir=Path.Combine(output,name);Directory.CreateDirectory(dir);
            float start=Time.time,next=0;
            while(Time.time-start<seconds)
            {
                float age=Time.time-start;
                if(age>=next)
                {
                    HammerMotionWitness.CaptureFrame(Path.Combine(dir,Mathf.RoundToInt(age*1000).ToString("D4")+".jpg"),true);
                    next=age+1f/24;
                }
                yield return null;
            }
        }

        IEnumerator ImpactArt()
        {
            Check(player.TryAdminHammerTargets(false,out _),"impact review training room");
            player.AdminInvulnerable.Value=true;
            yield return Wait(.28f);origin=player.transform.position;
            foreach(var dummy in Targets) dummy.NetworkObject.Despawn();
            var camera=Camera.main;var orbit=camera.GetComponent<OrbitCamera>();orbit.enabled=false;
            var focus=origin+new Vector3(0,1.05f,1.55f);
            camera.transform.position=focus+new Vector3(5.2f,3.0f,-5.7f);
            camera.transform.LookAt(focus);camera.orthographic=false;camera.fieldOfView=43;
            bool originalReduced=session.ReducedEffects;
            try
            {
                var art=WeaponSwingVfx.IrritationIcon;
                Check(art && art.width<=128 && art.height<=128 && art.mipmapCount>1,"generated crystal loaded with HUD mipmaps");
                var material=WeaponSwingVfx.HammerMaterial(WeaponSwingVfx.HammerLayer.Fracture);
                Check(material.shader.isSupported && material.GetTexture("_Emblem")==art,"the shattering crystal uses the HUD art");
                session.SetReducedEffects(false);
                var target=ArtTarget(EnemyArchetype.InfectedBeetle,false);
                player.TryAdminEquipHammer(HammerBranch.Vibration,out _);yield return Wait(.45f);
                float hp=target.Health.Value;Check(player.TryBeginHammer(false,Vector3.forward),"normal swing");
                yield return Until(()=>target.Health.Value<hp);yield return Wait(.084f);ImpactStill("01-vibration");
                var pressure=GameObject.Find("Hammer / Pressure").GetComponent<ParticleSystem>();
                Check(pressure.particleCount>0,"confirmed direct hit emits a pressure wave");yield return Idle();
                player.TryAdminEquipHammerMastery(HammerMastery.Irritation,out _);
                for(int n=1;n<=5;n++)
                {
                    Check(player.TryBeginHammer(false,Vector3.forward),"charge "+n);
                    yield return Until(()=>player.IrritationStacks(target.NetworkObjectId)==n);
                    if(n==1 || n==5) { yield return Wait(.18f);ImpactStill("02-mob-"+n); }
                    yield return Idle();
                }
                player.TryAdminHammerResources(out _);
                Check(player.TryBeginHammer(true,Vector3.forward),"charge detonation");yield return Until(()=>player.HammerReady);
                Check(player.TryReleaseHammer(true,Vector3.forward),"release detonation");
                yield return ImpactFilm("detonation",1.24f);yield return Idle();
                Check(player.IrritationStacks(target.NetworkObjectId)==0,"detonation removes the indicator");
                player.TryAdminEquipHammerMastery(HammerMastery.Carapace,out _);
                Check(player.TryBeginHammer(false,Vector3.forward),"hit with Carapace");yield return Until(()=>player.CarapaceActive);
                yield return Wait(.11f);ImpactStill("03-carapace");
                var plates=player.GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Carapace shield");
                Check(plates.enabled && plates.sharedMaterial.shader==material.shader,"folded shield renders in one mesh");
                yield return Idle();session.SetReducedEffects(true);
                Check(player.TryBeginHammer(false,Vector3.forward),"reduced-effects swing");
                hp=target.Health.Value;yield return Until(()=>target.Health.Value<hp);yield return Wait(.12f);ImpactStill("04-reduced");
                var shards=GameObject.Find("Hammer / Shard").GetComponent<ParticleSystem>();
                Check(pressure.particleCount>0 && shards.particleCount==0,"reduced mode keeps the wave and omits flying fragments");
                yield return Idle();target.NetworkObject.Despawn();
                session.SetReducedEffects(false);player.TryAdminEquipHammerMastery(HammerMastery.Irritation,out _);
                var boss=ArtTarget(EnemyArchetype.Cibarius,true);
                yield return Until(()=>boss.Cibarius.Value.Mode==CibariusMode.Roam);
                boss.enabled=false;Position(boss.gameObject,Ground(origin+Vector3.forward*3.1f));yield return Wait(5.4f);
                for(int n=1;n<=5;n++)
                {
                    yield return Until(()=>player.TryBeginHammer(false,Vector3.forward),6);
                    yield return Until(()=>player.IrritationStacks(boss.NetworkObjectId)==n);
                    Check(player.IrritationStacks(boss.NetworkObjectId)==n,"boss charge "+n);
                    if(n==1 || n==5) { yield return Wait(.16f);ImpactStill("05-boss-"+n); }
                    yield return Idle();
                }
                boss.NetworkObject.Despawn();
            }
            finally { session.SetReducedEffects(originalReduced);orbit.enabled=true; }
        }
    }
}
#endif

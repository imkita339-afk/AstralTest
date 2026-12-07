#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    internal sealed partial class ProgressionVerification
    {
        IEnumerator WalkNear(Vector3 destination,float stopDistance)
        {
            var world=SectorWorld.Instance;
            var controller=player.GetComponent<CharacterController>();
            double end=Time.realtimeSinceStartupAsDouble+18;
            while(Vector3.ProjectOnPlane(destination-player.transform.position,Vector3.up).magnitude>stopDistance)
            {
                if(Time.realtimeSinceStartupAsDouble>end) throw new Exception("Could not walk from "+player.transform.position+" to "+destination);
                Vector3 step=world.Route(player.transform.position,destination,.55f)-player.transform.position;step.y=0;
                controller.Move(Vector3.ClampMagnitude(step,7*Mathf.Min(Time.deltaTime,.12f)));
                yield return null;
            }
            yield return Wait(.35f);
        }

        IEnumerator EnterTreasure()
        {
            var world=SectorWorld.Instance;int room=world.Layout.Treasure;
            Vector3 center=world.Position(room);
            var path=world.LandscapePaths.First(p=>p[0]==center || p[p.Length-1]==center);
            if(path[0]==center) path=path.Reverse().ToArray();
            Vector3 outside=path.Last(p=>world.RoomAt(p,3)!=room);
            Vector3 entry=outside-center;entry.y=0;entry.Normalize();
            Vector3 offset=Vector3.Cross(entry,Vector3.up)*(mode=="client" ? 1.2f : -1.2f);
            Position(player.gameObject,world.SurfacePoint(outside+offset,.12f));
            yield return Wait(.4f);
            Check(world.RoomAt(player.transform.position,3)!=room,"started in the generated entrance corridor");
            yield return WalkNear(world.FindOpenPoint(room,center+entry*10+offset,.55f),.55f);
            var orbit=Camera.main.GetComponent<OrbitCamera>();
            Set(orbit,"yaw",Quaternion.LookRotation(-entry).eulerAngles.y);Set(orbit,"pitch",13f);
        }

        TreasureStarState[] TreasureSnapshot() =>
            Enumerable.Range(0,player.TreasureStars.Count).Select(i=>player.TreasureStars[i]).ToArray();
        int VisibleTreasureStars => FindObjectsByType<TreasureStarVisual>(FindObjectsSortMode.None).Length;
        void CaptureRoomCamera()
        {
            // An occluded standalone window can return a black swap-chain image.
            var camera=Camera.main;
            var target=RenderTexture.GetTemporary(Screen.width,Screen.height,24);
            var previousTarget=camera.targetTexture;
            var previousActive=RenderTexture.active;
            var frame=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            try
            {
                camera.targetTexture=target;camera.Render();
                RenderTexture.active=target;
                frame.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
                frame.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,mode+"-treasure-room.png"),frame.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=previousTarget;RenderTexture.active=previousActive;
                RenderTexture.ReleaseTemporary(target);Destroy(frame);
            }
        }

        IEnumerator CollectSlot(int slot)
        {
            var star=player.TreasureStars[slot];int before=player.Inventory.Count;
            yield return WalkNear(star.Position,1.6f);
            Check(player.NearbyTreasureSlot()==slot,"interaction targets the approached slot "+slot);
            player.Interact();
            yield return Until(()=>player.TreasureStars[slot].Collected && player.Inventory.Count==before+1);
            player.CollectTreasureStarServerRpc(star.FloorRevision,slot);yield return Wait(.3f);
            Check(player.Inventory.Count==before+1 && !player.Inventory.Last().OnField &&
                player.Inventory.Last().Spec.Id==session.Catalog.Stars[star.Definition].Spec.Id,"pickup and replay give exactly the displayed star to storage");
        }

        IEnumerator TreasureRoom(bool solo)
        {
            if(mode=="client") yield return Until(()=>Signaled("hostRolled"),90);
            Check(player.TreasureStars.Count==0 && player.PendingReward.Value==0,"treasure is awarded on personal entry");
            yield return EnterTreasure();
            yield return Until(()=>player.TreasureStars.Count>=1 && VisibleTreasureStars==player.TreasureStars.Count);
            var rolled=TreasureSnapshot();
            Check(rolled.Length<=StarProgression.MaxTreasureStars && rolled.All(s=>!s.Collected && session.Catalog.Stars[s.Definition].Spec.Kind==ItemKind.Star &&
                session.Catalog.Stars[s.Definition].Spec.Rarity>=1 && session.Catalog.Stars[s.Definition].Spec.Rarity<=3) &&
                player.PendingReward.Value==0 && !AstralHUD.CapturesInput && run.IsCleared(SectorWorld.Instance.Layout.Treasure),
                "entered treasure with free movement and personal world stars: "+
                string.Join(", ",rolled.Select(s=>session.Catalog.Stars[s.Definition].Spec.Name)));
            if(solo) yield return Capture(mode+"-treasure-room");
            else
            {
                Signal(mode+"Rolled");
                var world=SectorWorld.Instance;
                yield return Until(()=>Signaled((mode=="host" ? "client" : "host")+"Rolled") &&
                    RunDirector.Players.All(p=>world.RoomAt(p.transform.position,3)==world.Layout.Treasure),90);
                CaptureRoomCamera();Signal(mode+"SawRoom");
                yield return Until(()=>Signaled(mode=="host" ? "clientSawRoom" : "hostFirst"),90);
            }
            Check(player.Inventory.Count==0 && TreasureSnapshot().SequenceEqual(rolled) && VisibleTreasureStars==rolled.Length,
                "each owner retains every initial find until personally collected");
            Check(player.NearbyTreasureSlot()<0,"the entrance is outside pickup range");
            int first=solo ? rolled.Length-1 : 0;
            player.CollectTreasureStarServerRpc(rolled[first].FloorRevision,first);yield return Wait(.3f);
            Check(!player.TreasureStars[first].Collected && player.Inventory.Count==0,"server rejects a distant pickup");
            yield return CollectSlot(first);
            if(!solo)
            {
                Signal(mode+"First");
                yield return Until(()=>Signaled((mode=="host" ? "client" : "host")+"First"),90);
            }
            Check(!run.RewardsPending,"uncollected stars leave the run free to progress");
            yield return EnterTreasure();
            rolled[first].Collected=true;
            Check(TreasureSnapshot().SequenceEqual(rolled) && VisibleTreasureStars==rolled.Length-1,"re-entry preserves each definition, position and pickup flag");
            for(int slot=0;slot<rolled.Length;slot++) if(slot!=first) yield return CollectSlot(slot);
            yield return EnterTreasure();
            Check(VisibleTreasureStars==0 && TreasureSnapshot().All(s=>s.Collected) && player.Inventory.Count==rolled.Length &&
                player.Inventory.Select(i=>i.InstanceId).Distinct().Count()==rolled.Length,"all personal finds remain stored after another visit");
        }

        IEnumerator PlanetariumReward(bool solo)
        {
            var world=SectorWorld.Instance;int revision=run.Floor.Value.Revision;
            int planetarium=world.RoomOfKind(RoomKind.Planetarium);
            string StationState() => $"{mode} at {player.transform.position}, orrery {world.PlanetariumPosition}, " +
                $"phase {run.Phase.Value}, room {world.RoomAt(player.transform.position,3)} of {planetarium}, " +
                $"cleared {run.IsCleared(planetarium)}, pending {player.PendingReward.Value}, claimed {player.PlanetariumClaimed.Value}";
            Call(player,"OpenPlanetariumServerRpc",revision);
            Check(!player.PlanetariumClaimed.Value,"The planetarium cannot be opened from the treasure room");
            if(!solo)
            {
                Signal(mode+"TreasureDone");yield return Until(()=>Signaled((mode=="host" ? "client" : "host")+"TreasureDone"),60);
            }
            if(player.IsServer)
                foreach(var explorer in RunDirector.Players)
                    explorer.TeleportOwnerClientRpc(world.SurfacePoint(world.PlanetariumPosition+Vector3.right*(explorer.IsOwner ? 2.9f : -2.9f),.12f));
            yield return Until(()=>run.IsCleared(planetarium) && run.Phase.Value==RunPhase.Sanctuary &&
                world.NearStation(ActivityStation.Planetarium,player.transform.position,AstralPlayer.StationReach),detail:StationState);
            Check(true,"The planetarium is accessible without a fight");
            yield return Wait(.4f);
            if(solo) yield return Capture("Planetarium-room");
            player.Interact();yield return Until(()=>player.PendingReward.Value==1 && player.RewardIndices.Length==5,detail:StationState);
            var planets=player.RewardIndices;
            Check(player.RewardSource.Value==RoomKind.Planetarium && !player.BossRewardClaimed.Value &&
                planets.Distinct().Count()==5 && planets.All(i=>session.Catalog.Stars[i].Spec.Kind==ItemKind.Planet),"A personal planetarium offers five distinct planets independently of the boss");
            hud.SetBoardOpen(false);player.Interact();
            Check(player.PendingReward.Value==1 && player.RewardIndices.SequenceEqual(planets),"Returning to the orrery keeps the same five planets");
            if(solo)
            {
                yield return Capture("Planetarium-choice-1440");
                Screen.SetResolution(1280,720,FullScreenMode.Windowed);yield return Capture("Planetarium-choice-1280");
                // Exercise full text wrapping using real catalog entries with the longest descriptions.
                var offers=player.Offers.Value;
                var longest=Enumerable.Range(0,session.Catalog.Stars.Length).Where(i=>session.Catalog.Stars[i].Spec.Kind==ItemKind.Planet)
                    .OrderByDescending(i=>session.Catalog.Stars[i].Description.Length).Take(5);
                player.Offers.Value=new Unity.Collections.FixedString128Bytes(string.Join(",",longest));
                yield return Capture("Planetarium-long-descriptions-1280");
                player.Offers.Value=offers;
            }
            else
            {
                Signal(mode+"PlanetDraft");yield return Until(()=>Signaled((mode=="host" ? "client" : "host")+"PlanetDraft"),60);
                if(mode=="client")
                {
                    yield return Until(()=>Signaled("hostPlanetTaken"),60);
                    Check(player.PendingReward.Value==1 && !player.PlanetariumClaimed.Value && player.RewardIndices.SequenceEqual(planets),"Host selection preserves the client's open draft");
                }
            }
            int prior=player.Inventory.Count;
            player.TakeReward(planets[2]);player.TakeReward(planets[2]);
            yield return Until(()=>player.PendingReward.Value==0 && player.Inventory.Count==prior+1);
            Call(player,"OpenPlanetariumServerRpc",revision);
            Check(player.PlanetariumClaimed.Value && player.PendingReward.Value==0 && !player.Inventory.Last().OnField &&
                player.Inventory.Last().Spec.Id==session.Catalog.Stars[planets[2]].Spec.Id,"The chosen planet reaches storage once and the room cannot reroll");
            if(!solo) Signal(mode+"PlanetTaken");
            hud.SetBoardOpen(false);Screen.SetResolution(1440,900,FullScreenMode.Windowed);
        }
        IEnumerator LootRules()
        {
            var world=SectorWorld.Instance;
            player.ChooseStartingWeapon(WeaponForm.Twin);
            yield return Until(()=>player.Evolution.Value==1);
            player.ChooseTechnique(WeaponTechnique.Focus);
            Check(!player.EvolutionPending && player.Evolution.Value==1,"the first upgrade waits for the floor boss");

            var peer=RunDirector.Players.FirstOrDefault(p=>p!=player);
            Position(player.gameObject,world.PlanetariumPosition+Vector3.right*2);
            yield return Until(()=>run.IsCleared(world.RoomOfKind(RoomKind.Planetarium)));
            player.Interact();yield return Until(()=>player.PendingReward.Value==1);
            int first=player.RewardIndices[0];player.TakeReward(first);player.TakeReward(first);
            Check(player.Inventory.Count==1 && player.PlanetariumClaimed.Value,"the orrery grants one planet for a double click");
            hud.SetBoardOpen(false);

            int end=world.Layout.End;
            Position(player.gameObject,world.FindOpenPoint(end,world.Position(end),.55f));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat && run.ActiveRoom.Value==end);
            var pack=AstralEnemy.Snapshot.Where(e=>e.IsSpawned && e.HomeZone.Value==end).ToArray();
            Check(pack.Count(e=>e.Boss.Value)==1,"the final room of floor one spawns a real boss");
            if(peer) peer.Health.Value=0;
            foreach(var enemy in pack) enemy.TakeDamage(100000,player);
            yield return Until(()=>run.BossDropReady.Value && run.FloorCleared && run.Phase.Value==RunPhase.Sanctuary);
            Check(player.EvolutionPending && run.Sector.Value==1,"defeating the first boss opens evolution on floor one");
            player.ChooseTechnique(WeaponTechnique.Focus);player.MasterWeapon();
            Check(player.Evolution.Value==2 && !player.EvolutionPending,"the first choice advances exactly one tier");
            void CheckBranch(WeaponForm form,Action advance)
            {
                player.Evolution.Value=0;player.ChooseStartingWeapon(form);advance();
                Check(player.Evolution.Value==2 && !player.EvolutionPending,form+" can take its first branch after the floor-one boss");
            }
            CheckBranch(WeaponForm.Heavy,()=>player.ChooseHammerBranch(HammerBranch.Axe));
            CheckBranch(WeaponForm.Imprint,()=>player.ChooseImprint(ImprintKind.Guardian));
            CheckBranch(WeaponForm.Sword,player.AdvanceSword);
            CheckBranch(WeaponForm.Bow,()=>player.ChooseBowStage(BowStage.Volley));
            CheckBranch(WeaponForm.Bow,player.ChooseCarbine);
            if(peer) Check(!peer.EvolutionPending && peer.Health.Value==0 && peer.Inventory.Count==0,
                "a downed ally keeps a separate weapon choice and planet collection");

            Position(player.gameObject,run.BossDropPosition.Value);yield return Until(()=>player.PendingReward.Value==1);
            Check(player.RewardIndices.Length==5 && !player.RewardIndices.Contains(first),"the boss draft excludes the stored orrery planet");
            var planets=Enumerable.Range(0,session.Catalog.Stars.Length).Where(i=>session.Catalog.Stars[i].Spec.Kind==ItemKind.Planet).ToArray();
            var last=planets.Where(i=>i!=first).Take(2).ToArray();
            foreach(int index in planets.Except(last).Where(i=>i!=first)) player.TryAdminGiveStar(index,1,-1,out _);
            Check(player.RewardIndices.OrderBy(i=>i).SequenceEqual(last.OrderBy(i=>i)),"a changing collection leaves only two fresh offers in the open draft");
            player.TakeReward(last[0]);player.TakeReward(last[0]);
            int count=player.Inventory.Count;
            player.ResetFloorEconomy();
            Position(player.gameObject,world.PlanetariumPosition+Vector3.right*2);
            player.Interact();yield return Until(()=>player.PendingReward.Value==1);
            Check(player.RewardIndices.SequenceEqual(new[]{last[1]}),"the final missing planet is a one-card draft");
            player.TakeReward(last[1]);player.TakeReward(last[1]);
            Check(player.Inventory.Count==count+1 && player.PendingReward.Value==0 && player.BossRewardClaimed.Value && player.PlanetariumClaimed.Value,
                "collecting the final planet retires both reward sources and releases their exit gate");

            run.enabled=false;
            foreach(var kind in new[]{RoomKind.Elite,RoomKind.Traps,RoomKind.Trial})
            {
                int room=-1;
                int seed=Enumerable.Range(1,2000).First(candidate=>
                {
                    int floorSeed=TowerRoute.Seed(candidate,0,1,0);
                    room=FloorLayout.GenerateOpen(floorSeed,session.Catalog.RoomCount).FirstOfKind(kind);
                    return room>0 && StarProgression.ActivityStarCount(floorSeed,room)==1;
                });
                run.BeginRun(seed,0);run.Phase.Value=RunPhase.Sanctuary;
                var party=RunDirector.Players;var before=party.Select(p=>p.Inventory.Count).ToArray();
                if(kind==RoomKind.Traps)
                {
                    Position(player.gameObject,world.Traps.Chest);
                    Check(run.OpenTrapChest(player) && !run.OpenTrapChest(player),"the trap chest can pay out once");
                }
                else if(kind==RoomKind.Elite)
                {
                    Position(player.gameObject,world.Position(room));
                    Call(run,"StartElite",room,player,party);
                    var elite=AstralEnemy.Snapshot.First(e=>e.NetworkObjectId==run.EliteEnemy.Value);
                    elite.TakeDamage(100000,player);
                    Call(run,"TrackKills",(object)party);Call(run,"TrackKills",(object)party);
                }
                else
                {
                    Position(player.gameObject,world.TrialPosition+Vector3.right*2);
                    Check(run.BeginTrial(player),"the trial opens through the room station");
                    Call(run,"OnRoomCleared",room,party);Call(run,"OnRoomCleared",room,party);
                    var expired=run.Trial.Value;expired.Active=true;expired.Deadline=0;run.Trial.Value=expired;
                    Call(run,"OnRoomCleared",room,party);
                }
                Check(party.Select((p,i)=>p.Inventory.Count==before[i]+1 && !p.Inventory.Last().IsPlanet).All(x=>x),
                    kind+" on a seed without a bonus grants one personal star, including to a downed ally, without repeat payout");
                yield return null;
            }
            var survivor=peer ? peer : player;
            if(!peer) { survivor.Evolution.Value=1;survivor.Health.Value=0; }
            run.Sector.Value=2;run.ClearedRooms.Value=1;run.Phase.Value=RunPhase.Sanctuary;survivor.Recover(.5f);
            Check(survivor.EvolutionPending,"a revived ally can take the missed first upgrade before the next floor boss");
        }

        IEnumerator TreasureNextFloor()
        {
            var world=SectorWorld.Instance;int revision=run.Floor.Value.Revision;
            Position(player.gameObject,world.FindOpenPoint(world.Layout.End,world.Position(world.Layout.End),.55f));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat);
            foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None))
                if(enemy.IsSpawned) enemy.TakeDamage(100000,player);
            yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary && run.BossDropReady.Value);
            int stars=player.Inventory.Count;
            Check(player.EvolutionPending && run.Sector.Value==1,"the first boss opens the first weapon evolution");
            Position(player.gameObject,run.BossDropPosition.Value);
            yield return Until(()=>player.PendingReward.Value==1);
            var offers=player.RewardIndices;
            Check(offers.Length==5 && offers.Distinct().Count()==5 && offers.All(i=>session.Catalog.Stars[i].Spec.Kind==ItemKind.Planet &&
                player.Inventory.All(item=>item.Spec.Id!=session.Catalog.Stars[i].Spec.Id)),"boss cube offers five planets the player has not collected");
            player.TakeReward(offers[0]);player.TakeReward(offers[0]);
            yield return Until(()=>player.Inventory.Count==stars+1 && player.PendingReward.Value==0);
            hud.SetBoardOpen(false);
            player.ChooseTechnique(WeaponTechnique.Focus);
            yield return Until(()=>player.Evolution.Value==2 && !player.EvolutionPending);
            Position(player.gameObject,world.PortalPosition);player.Interact();
            yield return Until(()=>run.Floor.Value.Revision!=revision && run.Phase.Value==RunPhase.Sanctuary);
            Check(player.TreasureStars.Count==0 && !player.PlanetariumClaimed.Value && world.RoomOfKind(RoomKind.Planetarium)>=0,"the lift resets personal rewards and supplies a new planetarium");
            yield return EnterTreasure();yield return Until(()=>player.TreasureStars.Count>=1);
            yield return WalkNear(player.TreasureStars[0].Position,1.6f);
            player.CollectTreasureStarServerRpc(revision,0);yield return Wait(.3f);
            Check(!player.TreasureStars[0].Collected && player.Inventory.Count==stars+1,"replayed request from the first floor cannot consume a new floor's star");
        }
    }
}
#endif

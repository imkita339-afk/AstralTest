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
            yield return Until(()=>player.TreasureStars.Count>=2 && VisibleTreasureStars==player.TreasureStars.Count);
            var rolled=TreasureSnapshot();
            Check(rolled.Length<=3 && rolled.All(s=>!s.Collected && session.Catalog.Stars[s.Definition].Spec.Kind==ItemKind.Star &&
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

        IEnumerator TreasureNextFloor()
        {
            var world=SectorWorld.Instance;int revision=run.Floor.Value.Revision;
            Position(player.gameObject,world.FindOpenPoint(world.Layout.End,world.Position(world.Layout.End),.55f));
            yield return Until(()=>run.Phase.Value==RunPhase.Combat);
            foreach(var enemy in FindObjectsByType<AstralEnemy>(FindObjectsSortMode.None))
                if(enemy.IsSpawned) enemy.TakeDamage(100000,player);
            yield return Until(()=>run.Phase.Value==RunPhase.Sanctuary && run.BossDropReady.Value);
            int stars=player.Inventory.Count;
            Position(player.gameObject,run.BossDropPosition.Value);
            yield return Until(()=>player.PendingReward.Value==1);
            var offers=player.RewardIndices;
            Check(offers.Length==5 && offers.Distinct().Count()==5 && offers.All(i=>session.Catalog.Stars[i].Spec.Kind==ItemKind.Planet),"boss cube opens its five-planet draft");
            player.TakeReward(offers[0]);player.TakeReward(offers[0]);
            yield return Until(()=>player.Inventory.Count==stars+1 && player.PendingReward.Value==0);
            hud.SetBoardOpen(false);
            Position(player.gameObject,world.PortalPosition);player.Interact();
            yield return Until(()=>run.Floor.Value.Revision!=revision && run.Phase.Value==RunPhase.Sanctuary);
            Check(player.TreasureStars.Count==0,"the lift clears the previous floor's personal slots");
            yield return EnterTreasure();yield return Until(()=>player.TreasureStars.Count>=2);
            yield return WalkNear(player.TreasureStars[0].Position,1.6f);
            player.CollectTreasureStarServerRpc(revision,0);yield return Wait(.3f);
            Check(!player.TreasureStars[0].Collected && player.Inventory.Count==stars+1,"replayed request from the first floor cannot consume a new floor's star");
        }
    }
}
#endif

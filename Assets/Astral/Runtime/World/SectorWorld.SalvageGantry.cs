using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        void BuildSalvageGantry(int site, SceneryTubes steel, SceneryTubes bands, List<Vector3> occupied)
        {
            foreach (int neighbor in Layout.Rooms[site].Neighbors)
            {
                var path = paths[site < neighbor ? (site,neighbor) : (neighbor,site)];
                int k = site < neighbor ? 5 : path.Length-6;
                Vector3 along = path[k+1]-path[k-1];
                along.y = 0; along.Normalize();
                if (site > neighbor) along = -along;
                Vector3 span = Vector3.Cross(Vector3.up,along);
                Vector3 a = SurfacePoint(path[k]-span*9.2f);
                Vector3 b = SurfacePoint(path[k]+span*9.2f);
                if (!GantryFootFits(a,occupied) || !GantryFootFits(b,occupied)) continue;
                float deckHeight = Mathf.Max(a.y,b.y);
                for (int j=1; j<8; j++) deckHeight=Mathf.Max(deckHeight,HeightAt(Vector3.Lerp(a,b,j/8f)));
                deckHeight += 6.0f;
                var frames = new SceneryTubes();
                var lamps = new SceneryTubes();
                Riser(steel,bands,a,deckHeight+.92f,.53f);
                Riser(steel,bands,b,deckHeight+3.55f,.69f);
                Vector3 left = new Vector3(a.x,deckHeight,a.z);
                Vector3 right = new Vector3(b.x,deckHeight,b.z);
                ServiceBridge(frames,lamps,left,right,1.55f);
                // The offset upper service deck ends on a steam riser behind the main machine.
                Vector3 third = SurfacePoint(b-along*6.2f+span*.9f);
                if (GantryFootFits(third,occupied))
                {
                    Vector3 upper = right+Vector3.up*3.25f;
                    Vector3 end = new Vector3(third.x,upper.y,third.z);
                    Riser(steel,bands,third,upper.y+1.35f,.91f);
                    ServiceBridge(frames,lamps,upper,end,1.07f);
                    occupied.Add(third);
                }
                AddSceneryMesh(frames,"Rusted service decks","BrokenDuct","env_v2_Rust");
                AddSceneryMesh(lamps,"Gantry service lamps","Beacon","env_v2_Amber");
                occupied.Add(a); occupied.Add(b);
                break;
            }
        }

        // The heaps and machines on the banks are solid: a riser may not come up through them.
        bool GantryFootFits(Vector3 foot,List<Vector3> occupied) => OnLandscape(foot,1.05f) && !NearRoute(foot,4.4f) &&
            occupied.TrueForAll(p => new Vector2(p.x-foot.x,p.z-foot.z).sqrMagnitude > 25);

        void Riser(SceneryTubes steel, SceneryTubes bands, Vector3 foot, float top, float radius)
        {
            Vector3 end=new Vector3(foot.x,top,foot.z);
            steel.Add(new[]{foot-Vector3.up*.45f,foot+Vector3.up*.24f,foot+Vector3.up*.72f,end-Vector3.up*.45f,end},
                new[]{radius*1.5f,radius*1.5f,radius,radius,radius*1.16f},18);
            foreach (float t in new[]{.12f,.44f,.78f,.96f})
                bands.Collar(Vector3.Lerp(foot,end,t),Vector3.up,radius*1.05f,.23f);
            PipeCollider(foot,end,radius);
        }

        void ServiceBridge(SceneryTubes frame, SceneryTubes lamps, Vector3 a, Vector3 b, float width)
        {
            Vector3 direction=(b-a).normalized;
            Vector3 across=Vector3.Cross(Vector3.up,direction);
            float distance=Vector3.Distance(a,b);
            int bays=Mathf.CeilToInt(distance/2.6f);
            frame.Beam(a,b,width,.16f);
            for (int sign=-1;sign<=1;sign+=2)
            {
                Vector3 left=a+across*sign*width*.47f, right=b+across*sign*width*.47f;
                frame.Beam(left-Vector3.up*.71f,right-Vector3.up*.71f,.13f,.16f);
                frame.Beam(left+Vector3.up*.64f,right+Vector3.up*.64f,.07f,.065f);
                for (int i=0;i<bays;i++)
                {
                    Vector3 p=Vector3.Lerp(left,right,i/(float)bays), q=Vector3.Lerp(left,right,(i+1)/(float)bays);
                    frame.Beam(p-Vector3.up*.64f,q,.10f,.12f);
                    frame.Beam(p-Vector3.up*.71f,p+Vector3.up*.64f,.085f,.09f);
                    if (i%3==1) lamps.Beam(p+direction*.3f-Vector3.up*.23f,p+direction*.89f-Vector3.up*.23f,.16f,.14f);
                }
            }
            var deck=new GameObject("Service bridge deck");
            deck.transform.SetParent(generated,false);
            deck.transform.SetPositionAndRotation((a+b)*.5f,Quaternion.LookRotation(direction));
            deck.AddComponent<BoxCollider>().size=new Vector3(width,.18f,distance);
            deck.AddComponent<FootstepSurface>().Finish = GameSound.StepMetal;
        }
    }
}

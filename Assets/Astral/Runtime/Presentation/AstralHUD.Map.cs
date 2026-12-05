using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        const float MapStrokeWidth = 1.4f;
        const float MapFitPadding = 6f;
        readonly Dictionary<int,float> roomRevealedAt=new Dictionary<int,float>();
        readonly List<(int room,Vector3 a,Vector3 b)> mapEdges=new List<(int,Vector3,Vector3)>();
        FloorLayout mappedLayout;
        Vector2 mapPan;
        float mapStep=1;
        int mapFrame=-1;
        Vector2 MapPoint(Vector3 p,Vector2 center) => center+new Vector2(p.x-mapPan.x,mapPan.y-p.z)*mapStep;

        void CacheMapGeometry(SectorWorld world)
        {
            mappedLayout=world.Layout;mapEdges.Clear();roomRevealedAt.Clear();mapFrame=-1;
            // Use the very same cliff edges as the terrain, including winding passages.
            // Ownership is cached once per generated floor, never searched during drawing.
            foreach(var edge in world.LandscapeEdges)
                mapEdges.Add((world.NearestRoom((edge.a+edge.b)*.5f),edge.a,edge.b));
        }

        void DrawLivingFloorMap()
        {
            var world=SectorWorld.Instance;var run=RunDirector.Instance;float x=width-314,time=Time.unscaledTime;
            var frame = new Rect(x, 6, 308, 308);
            GUI.DrawTexture(frame,art.LivingMap);
            // The atlas cell includes transparent margins and a rounded, animated rim.
            var viewport = new Rect(frame.x + 44, frame.y + 56, 196, 136);
            var floor=run.Floor.Value;
            string floorNumber=floor.Mode==RunMode.Endless ? "этаж "+floor.GlobalFloor : floor.LocalFloor+"/"+TowerRoute.FloorsPerStage;
            Text(x+13,208,285,45,run.BiomeName+" · "+floorNumber,body);
            string objective=run.Phase.Value==RunPhase.Combat ? "Врагов поблизости: "+run.Remaining.Value : run.Phase.Value==RunPhase.Arrival ? "Прибытие" : run.RewardsPending ? "Tab · выбери награду" : run.FloorCleared ? "E · "+run.ExitName : "Ищи путь наверх · Астра";
            Text(x+33,255,247,27,objective,small);
            if(!world || world.Layout==null) return;
            bool fresh=mappedLayout!=world.Layout;
            if(fresh) CacheMapGeometry(world);
            var rooms=world.Layout.Rooms;
            bool Known(int i) => run.IsVisited(i) || rooms[i].Neighbors.Any(run.IsVisited);
            var indices=Enumerable.Range(0,rooms.Count).Where(Known).ToArray();if(indices.Length==0) return;
            foreach(int i in indices) if(!roomRevealedAt.ContainsKey(i)) roomRevealedAt[i]=time;
            float Reveal(int i) => Gentle ? 1 : Mathf.SmoothStep(0,1,Mathf.Clamp01((time-roomRevealedAt[i])/.35f));
            var edges=mapEdges.Where(e=>Known(e.room)).ToArray();
            float minX=edges.Length>0 ? edges.Min(e=>Mathf.Min(e.a.x,e.b.x))-2 : indices.Min(i=>world.Position(i).x)-30;
            float maxX=edges.Length>0 ? edges.Max(e=>Mathf.Max(e.a.x,e.b.x))+2 : indices.Max(i=>world.Position(i).x)+30;
            float minZ=edges.Length>0 ? edges.Min(e=>Mathf.Min(e.a.z,e.b.z))-2 : indices.Min(i=>world.Position(i).z)-30;
            float maxZ=edges.Length>0 ? edges.Max(e=>Mathf.Max(e.a.z,e.b.z))+2 : indices.Max(i=>world.Position(i).z)+30;
            var targetPan=new Vector2((minX+maxX)*.5f,(minZ+maxZ)*.5f);
            float targetStep = Mathf.Min((viewport.width - 2 * MapFitPadding) / (maxX - minX),
                (viewport.height - 2 * MapFitPadding) / (maxZ - minZ));
            if(fresh) { mapPan=targetPan;mapStep=targetStep; }
            if(mapFrame!=Time.frameCount)
            {
                mapFrame=Time.frameCount;float blend=Gentle ? 1 : 1-Mathf.Exp(-8*Time.unscaledDeltaTime);
                mapPan=Vector2.Lerp(mapPan,targetPan,blend);mapStep=Mathf.Lerp(mapStep,targetStep,blend);
            }
            // Fixed north keeps terrain and replicated character headings in one coordinate system.
            Text(x+268,18,24,22,"С",centered);
            Segment(new Vector2(x+280,52),new Vector2(x+280,42),muted,1);
            Segment(new Vector2(x+280,42),new Vector2(x+277,46),muted,1);
            Segment(new Vector2(x+280,42),new Vector2(x+283,46),muted,1);
            // Segment rotates GUI.matrix, which must remain in root HUD coordinates:
            // an IMGUI group would clip those rotated lines in the wrong coordinate space.
            var center=viewport.center;
            int current=world.NearestRoom(Player.transform.position);
            foreach(int i in indices)
            {
                Vector2 p=MapPoint(world.Position(i),center);
                Color tint=rooms[i].Kind==RoomKind.Boss ? CosmicVisuals.Danger : rooms[i].Kind==RoomKind.Treasure || rooms[i].Kind==RoomKind.Merchant ? new Color(1,.74f,.35f) : new Color(.65f,.5f,.85f);
                // Mixed endless floors: ordinary sites glow in their own zone's accent.
                if(rooms[i].Kind==RoomKind.Planetarium) tint=new Color(.45f,.85f,.88f);
                else if(world.MixedBiomes && rooms[i].Kind!=RoomKind.Boss && rooms[i].Kind!=RoomKind.Treasure && rooms[i].Kind!=RoomKind.Merchant)
                    tint=Color.Lerp(Session.Catalog.Biome(world.RoomBiome(i)).Accent,Color.white,.25f);
                tint.a=(run.IsVisited(i) ? .25f : .08f)*Reveal(i);
                Glow(p,Mathf.Min(38,26*mapStep),tint);
                string mark=rooms[i].Kind==RoomKind.Boss ? "Б" : rooms[i].Kind==RoomKind.Exit ? (run.Floor.Value.LocalFloor==1 ? "↑" : "П") : rooms[i].Kind==RoomKind.Treasure ? "+" : ActivityMark(rooms[i].Kind);
                var before=GUI.color;GUI.color*=new Color(1,1,1,Reveal(i));
                GUI.Label(new Rect(p.x-16,p.y-10,32,20),mark,centered);GUI.color=before;
            }
            if(Event.current.type==EventType.Repaint)
            {
                float halfStroke = MapStrokeWidth * .5f;
                var strokeClip = new Rect(viewport.x + halfStroke, viewport.y + halfStroke,
                    viewport.width - MapStrokeWidth, viewport.height - MapStrokeWidth);
                foreach(var edge in edges)
                {
                    bool visited=run.IsVisited(edge.room);
                    Color tint=edge.room==current ? new Color(.7f,.91f,.86f) : visited ? new Color(.66f,.58f,.81f) : new Color(.42f,.39f,.54f);
                    tint.a=Reveal(edge.room)*(visited ? .95f : .65f);
                    MapSegment(MapPoint(edge.a,center),MapPoint(edge.b,center),strokeClip,tint);
                }
                // Local player is drawn last so an overlapping ally cannot hide your direction.
                foreach(var player in RunDirector.Players.OrderBy(p=>p==Player ? 1 : 0))
                {
                    int room=world.NearestRoom(player.transform.position);if(!Known(room)) continue;
                    DrawMapPlayer(player,MapPoint(player.transform.position,center));
                }
            }
        }

        static void MapSegment(Vector2 a,Vector2 b,Rect clip,Color tint)
        {
            // Overlap subpixel segments to keep the contour continuous after raster rounding.
            Vector2 overlap = (b - a).normalized * .75f;
            a -= overlap;
            b += overlap;
            // Clip in HUD space while the reveal animation pans and rescales the floor.
            Vector2 d=b-a;float lo=0,hi=1;
            bool Bound(float p,float q)
            {
                if(Mathf.Abs(p)<.00001f) return q>=0;
                float t=q/p;
                if(p<0) lo=Mathf.Max(lo,t);else hi=Mathf.Min(hi,t);
                return lo<=hi;
            }
            if(Bound(-d.x,a.x-clip.xMin) && Bound(d.x,clip.xMax-a.x) &&
                Bound(-d.y,a.y-clip.yMin) && Bound(d.y,clip.yMax-a.y))
                Segment(a + d * lo, a + d * hi, tint, MapStrokeWidth);
        }

        void DrawMapPlayer(AstralPlayer player,Vector2 point)
        {
            bool local=player==Player,down=player.Health.Value<=0;
            Color tint=local ? new Color(.72f,1,.9f) : new Color(1,.77f,.42f);
            if(down)
            {
                CircleLine(point,4,tint,1);
                Segment(point+new Vector2(-3,0),point+new Vector2(3,0),tint,1.5f);
                Segment(point+new Vector2(0,-3),point+new Vector2(0,3),tint,1.5f);
            }
            else
            {
                Vector3 forward=player.transform.forward;
                Vector2 direction=new Vector2(forward.x,-forward.z).normalized;
                Vector2 side=new Vector2(-direction.y,direction.x);
                Vector2 tip=point+direction*8,left=point-direction*5+side*4,right=point-direction*5-side*4,tail=point-direction*2;
                var shadow=new Color(.015f,.012f,.035f,1);
                Segment(tip,left,shadow,5);Segment(left,tail,shadow,5);Segment(tail,right,shadow,5);Segment(right,tip,shadow,5);
                Segment(tip,left,tint,2);Segment(left,tail,tint,2);Segment(tail,right,tint,2);Segment(right,tip,tint,2);
            }
            var before=GUI.color;GUI.color*=tint;
            GUI.Label(new Rect(point.x-12,point.y+(local ? 6 : -26),26,22),local ? "Вы" : (player.OwnerClientId+1).ToString(),centered);GUI.color=before;
        }
    }
}

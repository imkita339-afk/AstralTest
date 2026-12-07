using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralHUD
    {
        const float MapStrokeWidth = 1.4f, MapFitPadding = 7f;
        readonly List<(int room, Vector3 a, Vector3 b)> mapEdges = new List<(int, Vector3, Vector3)>();
        readonly List<int> knownMapRooms = new List<int>();
        float[] roomRevealedAt;
        FloorLayout mappedLayout;
        Bounds mapBounds;
        Vector2 mapPan, mapSpan, keyboardMapPointer;
        int previousVisits = -1, knownMapMask, mapFrame = -1, mapRevision = -1;
        int focusedMapRoom = -1, pressedMapRoom = -1, pendingMapRoom = -1;
        float mapStep = 1, mapProgress, mapRefusedUntil;
        bool mapOpen, keyboardMapFocus;
        GUIStyle mapHeading;
        bool FloorMapLayerVisible => mapOpen || mapProgress > 0;
        bool CanShowFloorMap => Player && Session && Session.Connected && RunDirector.Instance && RunDirector.Instance.IsSpawned &&
            !RunDirector.Ended(RunDirector.Instance.Phase.Value) && !boardOpen && InventoryDepth <= 0 && !adminOpen &&
            !pauseOpen && (!menu || !menu.IsOpen) && !WeaponChoiceOpen && !EvolutionModalVisible && !EconomyOpen &&
            requestedStation == ActivityStation.None;

        internal void SetFloorMapOpen(bool open)
        {
            if (open && !CanShowFloorMap) return;
            mapOpen = open;
            if (Gentle) mapProgress = open ? 1 : 0;
            focusedMapRoom = pressedMapRoom = pendingMapRoom = -1;
            keyboardMapFocus = false;
            mapRefusedUntil = 0;
            RefreshInput();
        }

        void TickFloorMap()
        {
            var run = RunDirector.Instance;
            bool available = CanShowFloorMap;
            if (!available || mapRevision != run.Floor.Value.Revision)
            {
                mapOpen = false;
                mapProgress = 0;
                pendingMapRoom = -1;
                mapRevision = run && run.IsSpawned ? run.Floor.Value.Revision : -1;
                if (!available) return;
            }
            if (Input.GetKeyDown(KeyCode.M)) SetFloorMapOpen(!mapOpen);
            float target = mapOpen ? 1 : 0;
            mapProgress = Gentle ? target : Mathf.MoveTowards(mapProgress, target, Time.unscaledDeltaTime / .3f);
        }

        internal void FinishMapTravel(int room, int revision, bool accepted)
        {
            if (!mapOpen || pendingMapRoom != room || mapRevision != revision) return;
            pendingMapRoom = -1;
            if (accepted) SetFloorMapOpen(false);
            else mapRefusedUntil = Time.unscaledTime + 1.5f;
        }

        Vector2 MapPoint(Vector3 p, Vector2 center) => center + new Vector2(p.x - mapPan.x, mapPan.y - p.z) * mapStep;

        void CacheMapGeometry(SectorWorld world)
        {
            mappedLayout = world.Layout;
            roomRevealedAt = new float[mappedLayout.Rooms.Count];
            previousVisits = -1;
            knownMapMask = 0;
            mapEdges.Clear();
            foreach (var edge in world.LandscapeEdges)
                mapEdges.Add((world.NearestRoom((edge.a + edge.b) * .5f), edge.a, edge.b));
        }

        void UpdateMapBounds(SectorWorld world, RunDirector run)
        {
            int visits = run.VisitedRooms.Value;
            if (visits == previousVisits) return;
            previousVisits = visits;
            var rooms = world.Layout.Rooms;
            knownMapRooms.Clear();
            int mask = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (!run.IsVisited(i) && !rooms[i].Neighbors.Any(run.IsVisited)) continue;
                if ((knownMapMask & (1 << i)) == 0) roomRevealedAt[i] = Time.unscaledTime;
                if (knownMapRooms.Count == 0) mapBounds = new Bounds(world.Position(i), Vector3.zero);
                else mapBounds.Encapsulate(world.Position(i));
                mask |= 1 << i;
                knownMapRooms.Add(i);
            }
            knownMapMask = mask;
            foreach (var edge in mapEdges)
            {
                if ((mask & (1 << edge.room)) == 0) continue;
                mapBounds.Encapsulate(edge.a);
                mapBounds.Encapsulate(edge.b);
            }
        }

        float MapReveal(int room) => Gentle ? 1 : Mathf.SmoothStep(0, 1, (Time.unscaledTime - roomRevealedAt[room]) / .35f);

        void DrawLivingFloorMap()
        {
            var evt = InventoryEventInGuiScope();
            if (evt.type == EventType.Layout || evt.type == EventType.Used) return;
            var run = RunDirector.Instance;
            var world = SectorWorld.Instance;
            if (!world || world.Layout == null) return;
            float t = Mathf.SmoothStep(0, 1, mapProgress);
            var compact = new Rect(width - 307, 14, 293, 251);
            float wide = Mathf.Min(width - 100, 1030), tall = Mathf.Min(height - 96, 720);
            var full = new Rect((width - wide) * .5f, (height - tall) * .5f, wide, tall);
            var frame = new Rect(Vector2.Lerp(compact.position, full.position, t), Vector2.Lerp(compact.size, full.size, t));
            float inset = Mathf.Lerp(18, 38, t);
            var viewport = Rect.MinMaxRect(frame.x + inset, frame.y + Mathf.Lerp(43, 76, t),
                frame.xMax - inset, frame.yMax - Mathf.Lerp(47, 74, t));
            var mapKey = new Rect(frame.xMax - inset - Mathf.Lerp(32, 99, t), frame.y + Mathf.Lerp(9, 17, t), Mathf.Lerp(32, 99, t), 28);
            bool fresh = mappedLayout != world.Layout;
            if (fresh) CacheMapGeometry(world);
            UpdateMapBounds(world, run);
            var boundsCenter = new Vector2(mapBounds.center.x, mapBounds.center.z);
            var span = new Vector2(Mathf.Max(40, mapBounds.size.x + 4), Mathf.Max(40, mapBounds.size.z + 4));
            if (fresh) { mapPan = boundsCenter; mapSpan = span; }
            if (mapFrame != Time.frameCount)
            {
                mapFrame = Time.frameCount;
                float blend = Gentle ? 1 : 1 - Mathf.Exp(-8 * Time.unscaledDeltaTime);
                mapPan = Vector2.Lerp(mapPan, boundsCenter, blend);
                mapSpan = Vector2.Lerp(mapSpan, span, blend);
            }
            mapStep = Mathf.Min((viewport.width - 2 * MapFitPadding) / mapSpan.x, (viewport.height - 2 * MapFitPadding) / mapSpan.y);
            int current = world.EncounterRoomAt(Player.transform.position);
            bool canLeave = Player.CanLeaveForMapTravel(run, current);
            float glyphSize = Mathf.Clamp(mapStep * 31, 8, Mathf.Lerp(21, 37, t));
            Vector2 pointer = PointerInGuiScope;
            int hover = mapOpen && viewport.Contains(pointer) ? MapRoomAt(world, viewport, glyphSize, pointer) : -1;
            HandleFloorMapInput(evt, world, run, current, canLeave, mapKey, hover);
            if (Event.current.type != EventType.Repaint) return;

            if (t > 0) Fill(new Rect(0, 0, width, height), new Color(.015f, .013f, .043f, .66f * t));
            art.DrawPanel(frame, Color.white);
            var clip = Rect.MinMaxRect(viewport.x + 1, viewport.y + 1, viewport.xMax - 1, viewport.yMax - 1);
            foreach (var edge in mapEdges)
            {
                if ((knownMapMask & (1 << edge.room)) == 0) continue;
                bool visited = run.IsVisited(edge.room);
                Color tint = edge.room == current ? new Color(.65f, .85f, .82f) : visited ? new Color(.63f, .55f, .77f) : new Color(.46f, .43f, .59f);
                tint.a = MapReveal(edge.room) * (visited ? .84f : .52f);
                MapSegment(MapPoint(edge.a, viewport.center), MapPoint(edge.b, viewport.center), clip, tint);
            }
            int focus = keyboardMapFocus ? focusedMapRoom : hover;
            foreach (int i in knownMapRooms)
            {
                var point = MapPoint(world.Position(i), viewport.center);
                if (!viewport.Contains(point)) continue;
                DrawRoomMarker(world, run, i, point, glyphSize, Player.HasTravelDestination(run, i),
                    canLeave && i != current && pendingMapRoom < 0, mapOpen && focus == i);
            }
            // Paint the local arrow last so it remains visible when allies overlap it.
            foreach (var player in RunDirector.Players)
                if (player != Player) DrawKnownMapPlayer(world, viewport, player);
            DrawKnownMapPlayer(world, viewport, Player);
            DrawMapLabels(run, world, viewport, mapKey, focus, current, canLeave, t);
        }

        void DrawKnownMapPlayer(SectorWorld world, Rect viewport, AstralPlayer player)
        {
            int room = world.NearestRoom(player.transform.position);
            var point = MapPoint(player.transform.position, viewport.center);
            if ((knownMapMask & (1 << room)) != 0 && viewport.Contains(point)) DrawMapPlayer(player, point);
        }

        static RoomKind MapKind(SectorWorld world, RunDirector run, int room) => room == world.Layout.End
            ? (run.IsCleared(room) ? RoomKind.Exit : RoomKind.Boss) : world.Layout.Rooms[room].Kind;

        static string MapRoomName(RoomKind kind, RunDirector run) => kind switch
        {
            RoomKind.Start => "Место прибытия",
            RoomKind.Combat => "Боевая комната",
            RoomKind.Treasure => "Звёздная комната",
            RoomKind.Boss => "Страж этажа",
            RoomKind.Exit => run.ExitName,
            RoomKind.Merchant => "Торговец звёзд",
            RoomKind.Trial => "Испытание",
            RoomKind.Altar => "Алтарь",
            RoomKind.Elite => "Элитный противник",
            RoomKind.Traps => "Комната ловушек",
            RoomKind.Planetarium => "Планетарий",
            _ => ""
        };

        void DrawRoomMarker(SectorWorld world, RunDirector run, int room, Vector2 p, float size, bool earned, bool canTravel, bool focus)
        {
            var kind = MapKind(world, run, room);
            Color tint = kind switch
            {
                RoomKind.Boss or RoomKind.Elite => new Color(1, .66f, .62f),
                RoomKind.Merchant or RoomKind.Treasure => new Color(1, .86f, .61f),
                RoomKind.Planetarium or RoomKind.Exit or RoomKind.Start => new Color(.69f, .96f, .90f),
                _ => world.MixedBiomes ? Color.Lerp(Session.Catalog.Biome(world.RoomBiome(room)).Accent, ink, .72f) : new Color(.86f, .83f, .96f)
            };
            float radius = size * .61f;
            float reveal = MapReveal(room);
            var before = GUI.color;
            GUI.color *= new Color(1, 1, 1, reveal);
            var disc = new Rect(p.x - radius, p.y - radius, 2 * radius, 2 * radius);
            GUI.color *= new Color(.055f, .041f, .097f, .98f);
            GUI.DrawTexture(disc, art.Disc);
            GUI.color = before * new Color(1, 1, 1, reveal);
            var rim = earned && canTravel ? new Color(.54f, .92f, .81f, .88f) : new Color(.69f, .65f, .79f, .73f);
            if (earned && canTravel) CircleLine(p, radius, rim, 1); else DashedCircle(p, radius, rim);
            if (focus)
            {
                CircleLine(p, radius + 3, earned && canTravel ? CosmicVisuals.Mint : muted, 1);
                Segment(p + Vector2.left * (radius + 7), p + Vector2.left * (radius + 3), ink, 2);
                Segment(p + Vector2.right * (radius + 3), p + Vector2.right * (radius + 7), ink, 2);
            }
            if (!earned) tint = Color.Lerp(tint, new Color(.60f, .57f, .68f), .55f);
            GUI.color *= tint;
            if (art.RoomGlyphs)
            {
                int index = (int)kind;
                var cell = new Rect((index % 4) * .25f, (2 - index / 4) / 3f, .25f, 1f / 3f);
                GUI.DrawTextureWithTexCoords(new Rect(p.x - size / 2, p.y - size / 2, size, size), art.RoomGlyphs, cell);
            }
            GUI.color = before;
        }

        int MapRoomAt(SectorWorld world, Rect viewport, float size, Vector2 pointer)
        {
            float radius = Mathf.Max(13, size * .7f + 3);
            float best = radius * radius;
            int hit = -1;
            foreach (int room in knownMapRooms)
            {
                Vector2 point = MapPoint(world.Position(room), viewport.center);
                float distance = (point - pointer).sqrMagnitude;
                if (viewport.Contains(point) && distance < best) { best = distance; hit = room; }
            }
            return hit;
        }

        void HandleFloorMapInput(Event evt, SectorWorld world, RunDirector run, int current, bool canLeave, Rect key, int hover)
        {
            if (key.Contains(evt.mousePosition) && CanShowFloorMap && (mapOpen || worldPointer))
            {
                if (evt.type == EventType.MouseDown && evt.button == 0) { pressedMapRoom = -2; evt.Use(); return; }
                if (evt.type == EventType.MouseUp && evt.button == 0 && pressedMapRoom == -2)
                { SetFloorMapOpen(!mapOpen); evt.Use(); return; }
            }
            if (!mapOpen) return;
            if ((evt.mousePosition - keyboardMapPointer).sqrMagnitude > 4) keyboardMapFocus = false;
            if (evt.type == EventType.MouseDown && evt.button == 0) { pressedMapRoom = hover; evt.Use(); return; }
            int selected = -1;
            if (evt.type == EventType.MouseUp && evt.button == 0)
            {
                if (pressedMapRoom == hover) selected = hover;
                pressedMapRoom = -1;
                evt.Use();
            }
            if (evt.type == EventType.KeyDown)
            {
                var direction = evt.keyCode switch
                {
                    KeyCode.LeftArrow => Vector2.left, KeyCode.RightArrow => Vector2.right,
                    KeyCode.UpArrow => Vector2.up, KeyCode.DownArrow => Vector2.down, _ => Vector2.zero
                };
                if (direction != Vector2.zero)
                {
                    int start = keyboardMapFocus ? focusedMapRoom : hover >= 0 ? hover : world.NearestRoom(Player.transform.position);
                    focusedMapRoom = NextMapRoom(world, start, direction);
                    keyboardMapFocus = true;
                    keyboardMapPointer = evt.mousePosition;
                    evt.Use();
                }
                else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
                { selected = keyboardMapFocus ? focusedMapRoom : hover; evt.Use(); }
            }
            if (selected < 0 || selected == current || !canLeave || pendingMapRoom >= 0 || !Player.HasTravelDestination(run, selected)) return;
            pendingMapRoom = selected;
            Player.FastTravelServerRpc(selected, mapRevision);
        }

        int NextMapRoom(SectorWorld world, int start, Vector2 direction)
        {
            Vector3 from = world.Position(start);
            float best = float.MaxValue;
            int next = start;
            foreach (int room in knownMapRooms)
            {
                Vector3 delta = world.Position(room) - from;
                var offset = new Vector2(delta.x, delta.z);
                float forward = Vector2.Dot(offset, direction);
                if (forward < 1) continue;
                float cost = offset.sqrMagnitude / forward;
                if (cost < best) { best = cost; next = room; }
            }
            return next;
        }

        void DrawMapLabels(RunDirector run, SectorWorld world, Rect viewport, Rect key, int focus, int current, bool canLeave, float t)
        {
            var floor = run.Floor.Value;
            string floorNumber = floor.Mode == RunMode.Endless ? "этаж " + floor.GlobalFloor : floor.LocalFloor + "/" + TowerRoute.FloorsPerStage;
            mapHeading ??= new GUIStyle(heading) { wordWrap = false, clipping = TextClipping.Clip, alignment = TextAnchor.MiddleLeft };
            mapHeading.fontSize = Mathf.RoundToInt(Mathf.Lerp(17, 29, t));
            LabelShadow(new Rect(viewport.x, key.y - 3, key.x - viewport.x - 6, key.height + 5), run.BiomeName + " · " + floorNumber, mapHeading);
            CircleLine(new Vector2(key.xMax - 14, key.center.y), 12, muted, 1);
            LabelShadow(new Rect(key.xMax - 28, key.y, 28, key.height), "M", centered);
            if (t > .6f) LabelShadow(new Rect(key.x - 8, key.y, key.width - 23, key.height), "Свернуть", centered);
            var north = new Vector2(viewport.xMax - 7, viewport.y + 10);
            var northTip = north + new Vector2(0, -5);
            Segment(north + new Vector2(0, 4), northTip, muted, 1);
            Segment(northTip, north + new Vector2(-3, -1), muted, 1);
            Segment(northTip, north + new Vector2(3, -1), muted, 1);
            LabelShadow(new Rect(north.x - 9, north.y + 4, 18, 20), "С", centered);

            float footerY = viewport.yMax + Mathf.Lerp(6, 14, t);
            Fill(new Rect(viewport.x, footerY - 5, viewport.width, 1), new Color(.54f, .48f, .66f, .34f));
            var footer = new Rect(viewport.x, footerY, viewport.width, Mathf.Lerp(26, 34, t));
            if (t < .5f)
            {
                string objective = run.Phase.Value == RunPhase.Combat ? "Врагов поблизости: " + run.Remaining.Value :
                    run.Phase.Value == RunPhase.Arrival ? "Прибытие" : run.RewardsPending ? "Tab · выбери награду" :
                    run.FloorCleared ? "E · " + run.ExitName : "Ищи путь наверх";
                LabelShadow(footer, objective, small);
                return;
            }
            string hint = TravelHint(run, focus, current, canLeave);
            if (focus < 0) LabelShadow(footer, hint, small);
            else
            {
                LabelShadow(footer, MapRoomName(MapKind(world, run, focus), run), body);
                LabelShadow(footer, hint, numeric);
            }
        }

        string TravelHint(RunDirector run, int focus, int current, bool canLeave)
        {
            if (Player.Health.Value <= 0) return "Перемещение доступно живому игроку";
            if (!canLeave) return "Переходы откроются в передышке";
            if (pendingMapRoom >= 0) return "Переход…";
            if (Time.unscaledTime < mapRefusedUntil) return "Переход сейчас недоступен";
            if (focus < 0) return "Выбери пройденную комнату";
            if (focus == current) return "Вы здесь";
            if (Player.HasTravelDestination(run, focus)) return keyboardMapFocus ? "Enter · перейти" : "ЛКМ · перейти";
            return (Player.PersonalRoomVisits.Value & (1 << focus)) == 0 ? "Ещё не посещена" : "Комната не зачищена";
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
            if(mapProgress<.55f) return;
            var before=GUI.color;GUI.color*=tint;
            LabelShadow(new Rect(point.x-16,point.y+(local ? 8 : -28),32,22),local ? "Вы" : (player.OwnerClientId+1).ToString(),centered);GUI.color=before;
        }
    }
}

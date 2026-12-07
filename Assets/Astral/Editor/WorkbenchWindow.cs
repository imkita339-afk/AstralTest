using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEditor;
using UnityEngine;

namespace Astral.Editor
{
    public sealed class WorkbenchWindow : EditorWindow
    {
        GameCatalog catalog;
        int tab, seed=71334, selectedStar, selectedSlot=-1, forcedBiome=-1, localFloor=1;
        Vector2 scroll;
        readonly List<InventoryItem> board=new List<InventoryItem>();
        string[] tabs={"Каталог и баланс","Лаборатория поля","Seed и генерация"};
        [MenuItem("Astral/3. Workbench — content and balance")]
        static void Open() { GetWindow<WorkbenchWindow>("Astral Workbench").minSize=new Vector2(760,620); }
        void OnEnable() { catalog=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath); }
        void OnGUI()
        {
            EditorGUILayout.Space(12);EditorGUILayout.LabelField("Astral · мастерская",EditorStyles.boldLabel);
            catalog=(GameCatalog)EditorGUILayout.ObjectField("Каталог игры",catalog,typeof(GameCatalog),false);
            if(!catalog) { if(GUILayout.Button("Создать стартовый контент")) { PrototypeSetup.Setup();OnEnable(); } return; }
            tab=GUILayout.Toolbar(tab,tabs);EditorGUILayout.Space(12);
            scroll=EditorGUILayout.BeginScrollView(scroll);
            if(tab==0) DrawCatalog();else if(tab==1) DrawLab();else DrawGenerator();
            EditorGUILayout.EndScrollView();
        }
        void DrawCatalog()
        {
            EditorGUILayout.HelpBox("Выберите ассет и правьте параметры в Inspector. Сначала остановите Play: изменения ассетов в Play могут сохраняться. Для новой звезды: Create > Astral > Star, затем добавьте её в каталог.",MessageType.Info);
            if(GUILayout.Button("Открыть общие настройки движения и забега")) Selection.activeObject=catalog;
            EditorGUILayout.LabelField("Звёзды",EditorStyles.boldLabel);
            foreach(var star in catalog.Stars.Where(s=>s))
            {
                EditorGUILayout.BeginHorizontal();EditorGUILayout.ObjectField(star,typeof(StarAsset),false);
                GUILayout.Label(star.Spec.Kind==ItemKind.Planet ? "Планета · "+star.Spec.Rarity+"/5" : star.Spec.FieldExpansion>0 ? "+"+(star.Spec.FieldExpansion*100)+"% площади" : star.Spec.Attribute+" +"+star.Spec.Power,GUILayout.Width(130));
                GUILayout.Label(star.Spec.Ports+" связей",GUILayout.Width(110));
                if(GUILayout.Button("Править",GUILayout.Width(65))) Selection.activeObject=star;
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.Space();EditorGUILayout.LabelField("Оружие",EditorStyles.boldLabel);
            foreach(var weapon in catalog.Weapons.Where(w=>w))
            {
                EditorGUILayout.BeginHorizontal();EditorGUILayout.ObjectField(weapon,typeof(WeaponAsset),false);
                GUILayout.Label("DPS "+(weapon.Damage/weapon.Interval).ToString("0.0")+" · Поток/с "+(weapon.FlowCost/weapon.Interval).ToString("0.0"),GUILayout.Width(210));
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.Space();EditorGUILayout.LabelField("Противники",EditorStyles.boldLabel);
            foreach(var e in catalog.Enemies) EditorGUILayout.ObjectField(e,typeof(EnemyAsset),false);
            if(GUILayout.Button("Проверить контент")) ValidateCatalog();
        }
        void DrawLab()
        {
            EditorGUILayout.HelpBox("Свободное поле использует ту же физику и связи, что и сервер. Добавляй предметы, перетаскивай круги, убирай их в Хранилище.",MessageType.Info);
            selectedStar=EditorGUILayout.Popup("Предмет",Mathf.Clamp(selectedStar,0,catalog.Stars.Length-1),catalog.Stars.Select(s=>s ? s.Spec.Name : "Missing").ToArray());
            if(GUILayout.Button("Добавить на поле"))
            {
                var item=new InventoryItem(board.Count==0 ? 0 : board.Max(i=>i.InstanceId)+1,catalog.Stars[selectedStar].Spec,new Cell(-1,-1));board.Add(item);selectedSlot=item.InstanceId;
                FreeField.Move(board,item.InstanceId,0,0,true);
            }
            var graph=FreeField.Evaluate(board);Rect area=GUILayoutUtility.GetRect(430,430,GUILayout.ExpandWidth(false));Vector2 center=area.center;float radius=210/graph.FieldHalfSize;
            EditorGUI.DrawRect(area,new Color(.025f,.018f,.06f));Handles.BeginGUI();Handles.color=new Color(.65f,.45f,1);Handles.DrawAAPolyLine(2,new Vector3(area.x+5,area.y+5),new Vector3(area.xMax-5,area.y+5),new Vector3(area.xMax-5,area.yMax-5),new Vector3(area.x+5,area.yMax-5),new Vector3(area.x+5,area.y+5));
            Vector2 Point(InventoryItem item) => center+new Vector2(item.X,item.Y)*radius;
            foreach(var link in graph.Links) { Handles.color=Color.cyan;Handles.DrawAAPolyLine(2,Point(board.First(i=>i.InstanceId==link.A)),Point(board.First(i=>i.InstanceId==link.B))); }
            Handles.EndGUI();
            foreach(var item in board.Where(i=>i.OnField))
            {
                var point=Point(item);float r=item.Radius*radius;Color before=GUI.color;GUI.color=catalog.Star(item.Spec.Id).Tint;
                string state=!item.IsPlanet ? "" : graph.ActivePlanets.Contains(item.InstanceId) ? "\nАктивна" :
                    graph.PlanetRecipes.ContainsKey(item.InstanceId) ? "\nНужна связка" : "\nНужно питание";
                GUI.Box(new Rect(point.x-r,point.y-r,r*2,r*2),item.Spec.Name+state);GUI.color=before;
                if(Event.current.type==EventType.MouseDown && Vector2.Distance(Event.current.mousePosition,point)<r) { selectedSlot=item.InstanceId;Event.current.Use(); }
            }
            if(Event.current.type==EventType.MouseDrag && selectedSlot>=0 && area.Contains(Event.current.mousePosition))
            { var p=(Event.current.mousePosition-center)/radius;FreeField.Move(board,selectedSlot,p.x,p.y,true);Event.current.Use();Repaint(); }
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button("В Хранилище")) FreeField.Move(board,selectedSlot,0,0,false);
            if(GUILayout.Button("Вернуть в центр")) FreeField.Move(board,selectedSlot,0,0,true);
            if(GUILayout.Button("Очистить")) board.Clear();EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("Поле: "+(graph.Fill*100).ToString("0")+"% · Хранилище: "+board.Count(i=>!i.OnField)+" · активных планет: "+graph.ActivePlanets.Count);
            for(int i=0;i<4;i++) EditorGUILayout.LabelField(((AttributeKind)i).ToString(),graph.Attributes[i].ToString("0.00"));
        }
        void DrawGenerator()
        {
            seed=EditorGUILayout.IntField("Seed",seed);
            EditorGUILayout.HelpBox("Этаж — открытая местность с петлями и ответвлениями. С — безопасный старт; ↑/П — конечная встреча и лифт/портал; + — звезда. До конца минимум четыре перехода. Seed одинаков на всех клиентах. Стен и боевых дверей нет.",MessageType.Info);
            forcedBiome=EditorGUILayout.Popup("Стартовый биом",forcedBiome+1,new[]{"Случайный","Кладбище звёзд","Грибница","Мусоропровод"})-1;
            localFloor=EditorGUILayout.IntSlider("Этаж внутри биома",localFloor,1,2);
            var state=new RunFloorState{RunSeed=seed,LocalFloor=localFloor,Biome=TowerRoute.StartBiome(seed,forcedBiome),Revision=1};
            EditorGUILayout.LabelField(catalog.Biome(state.Biome).DisplayName+" · "+localFloor+"/2 · "+(localFloor==1 ? "лифт" : "портал"));
            var floor=FloorLayout.GenerateOpen(state.TopologySeed,catalog.RoomCount);
            var rooms=floor.Rooms;
            Rect rect=GUILayoutUtility.GetRect(540,400,GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(rect,new Color(.04f,.07f,.11f));
            Handles.BeginGUI();
            int minX=rooms.Min(r=>r.X),maxX=rooms.Max(r=>r.X),minZ=rooms.Min(r=>r.Z),maxZ=rooms.Max(r=>r.Z);
            float step=Mathf.Min(60,Mathf.Min(480f/(maxX-minX+1),340f/(maxZ-minZ+1)));
            Vector2 Point(int i) => rect.center+new Vector2(rooms[i].X-(minX+maxX)*.5f,-rooms[i].Z+(minZ+maxZ)*.5f)*step;
            for(int i=0;i<rooms.Count;i++)
            foreach(int n in rooms[i].Neighbors)
            {
                if(n>i) { Handles.color=new Color(.3f,.7f,.65f); Handles.DrawAAPolyLine(3,(Vector3)Point(i),(Vector3)Point(n)); }
            }
            Handles.EndGUI();
            for(int i=0;i<rooms.Count;i++)
            {
                Vector2 p=Point(i); float size=step*.7f;
                Color color=rooms[i].Kind==RoomKind.Boss ? new Color(.7f,.25f,.2f) : rooms[i].Kind==RoomKind.Treasure ? new Color(.65f,.46f,.18f) : new Color(.2f,.45f,.47f);
                var tile=new Rect(p.x-size*.5f,p.y-size*.5f,size,size); EditorGUI.DrawRect(tile,color);
                string name=rooms[i].Kind==RoomKind.Start ? "С" : rooms[i].Kind==RoomKind.Boss ? "Б" : rooms[i].Kind==RoomKind.Exit ? (localFloor==1 ? "↑" : "П") : rooms[i].Kind==RoomKind.Treasure ? "+" : i.ToString();
                GUI.Label(tile,name,new GUIStyle(EditorStyles.boldLabel){alignment=TextAnchor.MiddleCenter});
            }
            if(GUILayout.Button("Другой seed")) seed=UnityEngine.Random.Range(1,int.MaxValue);
            if(EditorApplication.isPlaying && SectorWorld.Instance && !AstralSession.Instance.Connected && GUILayout.Button("Показать seed в меню игры")) SectorWorld.Instance.Generate(state);
            if(EditorApplication.isPlaying && AstralSession.Instance && !AstralSession.Instance.Connected && GUILayout.Button("Использовать seed и биом в новой экспедиции"))
            { AstralSession.Instance.RequestedSeed=seed;AstralSession.Instance.ForcedBiome=forcedBiome; }
            EditorGUILayout.LabelField("Seed и биом выбирает сервер. В сборке: -astralSeed 71334 -astralBiome 0/1/2.",EditorStyles.wordWrappedLabel);
        }
        [MenuItem("Astral/Validate catalog")]
        public static void ValidateCatalog()
        {
            var c=AssetDatabase.LoadAssetAtPath<GameCatalog>(PrototypeSetup.CatalogPath);
            var errors=new List<string>();
            if(!c) { Debug.LogError("Astral: catalog is missing. Run Setup.");return; }
            if(c.Stars==null || c.Stars.Length<3 || c.Stars.Any(s=>!s)) errors.Add("Нужно не менее 3 звёзд без пустых ссылок.");
            else
            {
                if(c.Stars.GroupBy(s=>s.Spec.Id).Any(g=>g.Count()>1)) errors.Add("ID звёзд должны быть уникальными.");
                foreach(string id in new[]{"anchor","pulse","shell"}) if(!c.Star(id)) errors.Add("Нет стартовой звезды "+id);
                foreach(var s in c.Stars)
                {
                    if(string.IsNullOrWhiteSpace(s.Spec.Id)) errors.Add("Пустой ID: "+s.name);

                    if(s.Spec.Ports<0 || s.Spec.Ports>6 || s.Spec.Reach<1) errors.Add("Некорректные порты/дальность: "+s.name);
                }
            }
            if(c.Weapons==null || c.Weapons.Any(w=>!w) || !c.Weapons.Select(w=>w.Form).OrderBy(f=>f).SequenceEqual(System.Enum.GetValues(typeof(WeaponForm)).Cast<WeaponForm>())) errors.Add("Каждой форме оружия нужна одна запись в каталоге.");
            if(c.Enemies==null || c.Enemies.Length<1 || c.Enemies.Any(e=>!e)) errors.Add("Не заполнены враги.");
            if(!c.Run || c.Run.StartingBiomes==null || c.Run.StartingBiomes.Length!=3 || c.Run.StartingBiomes.Any(b=>!b || b.Enemies==null || b.Enemies.Length==0)) errors.Add("Нужны три стартовых биома и встречи.");
            if(c.Enemies!=null && c.Enemies.Where(e=>e && e.Archetype!=EnemyArchetype.Legacy).Select(e=>e.Id).Distinct().Count()!=7) errors.Add("Нужны семь стабильных ID кубических архетипов.");
            foreach(var error in errors) Debug.LogError("Astral: "+error,c);
            if(errors.Count==0) Debug.Log("Astral: catalog validation passed.",c);
        }
    }
}

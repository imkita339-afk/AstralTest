using System;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Astral.Editor
{
    public static partial class PrototypeSetup
    {
        public const string Root="Assets/Astral/Content";
        public const string ScenePath="Assets/Astral/Scenes/Expedition.unity";
        public const string CatalogPath=Root+"/GameCatalog.asset";

        [InitializeOnLoadMethod] static void OnLoad()
        {
            EditorApplication.delayCall+=()=>
            {
                if(EditorApplication.isPlayingOrWillChangePlaymode || AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) return;
                Setup();
                var active=EditorSceneManager.GetActiveScene();
                if(string.IsNullOrEmpty(active.path) && !active.isDirty && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath)) EditorSceneManager.OpenScene(ScenePath);
            };
        }
        [MenuItem("Astral/1. Create missing prototype assets")]
        public static void Setup()
        {
            EnsureFolder(Root); EnsureFolder("Assets/Astral/Scenes"); EnsureFolder("Assets/Astral/Prefabs");
            bool catalogExists=AssetDatabase.LoadAssetAtPath<GameCatalog>(CatalogPath);
            var catalog=Asset<GameCatalog>(CatalogPath);
            bool interruptedSetup=catalogExists && (catalog.Stars==null || catalog.Stars.Length==0) &&
                (catalog.Weapons==null || catalog.Weapons.Length==0) && (catalog.Enemies==null || catalog.Enemies.Length==0) &&
                (catalog.Constellations==null || catalog.Constellations.Length==0);
            if(!catalogExists || interruptedSetup)
            {
                catalog.Stars=MakeStars(); catalog.Constellations=MakePatterns(); catalog.Weapons=MakeWeapons(); catalog.Enemies=MakeEnemies();
                catalog.SectorCount=4; catalog.BaseEnemies=4; EditorUtility.SetDirty(catalog);
            }
            EnsureSword(catalog);
            EnsureImprint(catalog);
            EnsureFirearmContent(catalog);
            EnsureBowContent(catalog);
            EnsureHeroOutfit();
            if(!catalog.HeroAppearance)
            {
                catalog.HeroAppearance=MakeHeroAppearance();EditorUtility.SetDirty(catalog);
            }
            if(!catalog.Movement) { catalog.Movement=Asset<MovementProfile>(Root+"/Movement.asset");EditorUtility.SetDirty(catalog); }
            if(!catalog.FootIK) { catalog.FootIK=Asset<FootIKProfile>(Root+"/FootIK.asset");EditorUtility.SetDirty(catalog); }
            catalog.BaseHealth=60;catalog.BaseFlow=20;catalog.FlowRegen=3;EditorUtility.SetDirty(catalog);
            EnsureFreeFieldContent(catalog);
            EnsureTowerContent(catalog);
            EnsureReferenceEnvironment(catalog);
            EnsureGravihammerContent(catalog);
            EnsureProgressionContent(catalog);
            EnsureProgressionEnvironment(catalog);
            // Persist content before scene generation: a failed scene step must not leave empty definitions on disk.
            AssetDatabase.SaveAssets();
            var player=MakePlayer(); var enemy=MakeEnemy();
            PrepareEnemyIK(enemy,catalog.FootIK);
            if(!AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) && !MakeScene(catalog,player,enemy)) return;
            var scenes=EditorBuildSettings.scenes.ToList();
            if(!scenes.Any(s=>s.path==ScenePath)) { scenes.Insert(0,new EditorBuildSettingsScene(ScenePath,true)); EditorBuildSettings.scenes=scenes.ToArray(); }
            PlayerSettings.productName="Astral"; PlayerSettings.companyName="Astral Studio";
            PlayerSettings.defaultScreenWidth=1920; PlayerSettings.defaultScreenHeight=1080;
            PlayerSettings.runInBackground=true;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone,ScriptingImplementation.Mono2x);
            AssetDatabase.SaveAssets();
            Debug.Log("Astral: prototype assets ready. Open Astral > 2. Open Expedition, then Play.");
        }
        [MenuItem("Astral/2. Open Expedition")]
        static void Open()
        {
            if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Setup(); EditorSceneManager.OpenScene(ScenePath);
        }
        [MenuItem("Astral/Build Windows prototype")]
        public static void BuildWindows()
        {
            Setup();
            var c=AssetDatabase.LoadAssetAtPath<GameCatalog>(CatalogPath);
            if(!c || c.Stars==null || c.Stars.Length<3 || c.Weapons==null || c.Weapons.Length<Enum.GetValues(typeof(WeaponForm)).Length ||
                !(c.Weapon(WeaponForm.Sword) is SwordAsset) || c.Enemies==null || c.Enemies.Length==0 ||
                c.Stars.Any(s=>!s) || c.Weapons.Any(w=>!w) || c.Enemies.Any(e=>!e) ||
                new[]{"anchor","pulse","shell"}.Any(id=>!c.Star(id)))
                throw new Exception("Astral catalog is incomplete. Run Setup and Validate catalog before building.");
            string buildPath="Builds/Windows/Astral.exe";
            var arguments=Environment.GetCommandLineArgs();
            int pathOption=Array.IndexOf(arguments,"-astralBuildPath");
            if(pathOption>=0 && pathOption+1<arguments.Length) buildPath=arguments[pathOption+1];
            // Release by default: a Development player keeps the profiler hooks and runs slower.
            // Pass -astralDevelopment for a debuggable build.
            var options=Array.IndexOf(arguments,"-astralDevelopment")>=0 ? BuildOptions.Development : BuildOptions.None;
            PerformanceSettings.Apply();
            var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes=new[]{ScenePath}, locationPathName=buildPath,target=BuildTarget.StandaloneWindows64,options=options });
            if(result.summary.result!=UnityEditor.Build.Reporting.BuildResult.Succeeded) throw new Exception("Astral build failed: "+result.summary.result);
        }
        static void EnsureFreeFieldContent(GameCatalog catalog)
        {
            foreach(var item in catalog.Stars.Where(s=>s))
            {
                bool changed=false;
                if(item.Spec.IsSupport)
                {
                    item.Spec.IsSupport=false;item.Spec.Power=8;changed=true;
                    item.Description=$"{item.Spec.Attribute} +{item.Spec.Power}. Связей — {item.Spec.Ports}.";
                }
                if(item.Spec.Kind==ItemKind.Star && item.Spec.FieldExpansion<=0 && item.Description!=null &&
                    (item.Description.Contains("Связей с планетами") || item.Description.Contains("Связанная звезда даёт 60%") || item.Description.Contains("Связи со звёздами сохраняют 100%")))
                {
                    item.Description=$"{item.Spec.Attribute} +{item.Spec.Power}. Связей — {item.Spec.Ports}.";
                    changed=true;
                }
                if(item.Spec.Kind==ItemKind.Star && (!float.IsFinite(item.Spec.Radius) || item.Spec.Radius<=0)) { item.Spec.Radius=.18f;changed=true; }
                if(changed) EditorUtility.SetDirty(item);
            }
            if(!catalog.Star("mars"))
            {
                var mars=Asset<StarAsset>(Root+"/Stars/mars.asset");
                mars.Spec=new ItemSpec{Id="mars",Name="Марс",Kind=ItemKind.Planet,Rarity=2,Radius=.324f,Power=0,Ports=0,Planet=new PlanetSpec()};
                mars.Tint=new Color(1,.38f,.18f);mars.Description="2 Gravis + 1 любая звезда. Через 1 с после рывка копья бьют у точки старта и замедляют врагов. Gravis усиливает удар.";
                catalog.Stars=catalog.Stars.Concat(new[]{mars}).ToArray();EditorUtility.SetDirty(mars);EditorUtility.SetDirty(catalog);
            }
            if(!catalog.Star("spatium"))
            {
                var spatium=Asset<StarAsset>(Root+"/Stars/spatium.asset");
                spatium.Spec=new ItemSpec{Id="spatium",Name="Spatium",Rarity=2,Radius=.18f,Power=0,Ports=1,FieldExpansion=.25f};
                spatium.Tint=new Color(.46f,.74f,1);spatium.Description="Расширяет базовую площадь поля на 25%, пока находится на нём. В Хранилище не действует. Боевых статов не даёт.";
                catalog.Stars=catalog.Stars.Concat(new[]{spatium}).ToArray();EditorUtility.SetDirty(spatium);EditorUtility.SetDirty(catalog);
            }
        }
        static void EnsureFolder(string path)
        {
            if(AssetDatabase.IsValidFolder(path)) return;
            int slash=path.LastIndexOf('/'); EnsureFolder(path.Substring(0,slash)); AssetDatabase.CreateFolder(path.Substring(0,slash),path.Substring(slash+1));
        }
        static T Asset<T>(string path) where T:ScriptableObject
        {
            var found=AssetDatabase.LoadAssetAtPath<T>(path); if(found) return found;
            var asset=ScriptableObject.CreateInstance<T>(); AssetDatabase.CreateAsset(asset,path); return asset;
        }
        static HeroAppearanceAsset MakeHeroAppearance()
        {
            EnsureFolder(Root+"/Materials");
            var appearance=Asset<HeroAppearanceAsset>(Root+"/HeroAppearance.asset");
            appearance.BodyMaterial=HeroMaterial("Hero Body","Astral/Nebula Body");
            appearance.CloudMaterial=HeroMaterial("Hero Cloud","Astral/Nebula Cloud");
            appearance.OrbitMaterial=HeroMaterial("Hero Orbit","Astral/Nebula Orbit");
            appearance.EyeMaterial=HeroMaterial("Hero Eyes","Astral/Nebula Eyes");
            EditorUtility.SetDirty(appearance);return appearance;
        }
        static Material HeroMaterial(string name,string shaderName)
        {
            string path=Root+"/Materials/"+name+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material) return material;
            var shader=Shader.Find(shaderName);
            if(!shader) throw new Exception("Missing hero shader: "+shaderName);
            material=new Material(shader){name=name};AssetDatabase.CreateAsset(material,path);return material;
        }
        static StarAsset[] MakeStars()
        {
            EnsureFolder(Root+"/Stars");
            var all=Affinity.Melee|Affinity.Ranged|Affinity.Astral|Affinity.Summon|Affinity.Nebula;
            return new[] {
                Star("anchor","Якорь",AttributeKind.Gravis,Affinity.Melee|Affinity.Ranged,10,2,1.6f,new Color(.96f,.67f,.38f),"Плотное ядро. Усиливает физические атаки."),
                Star("pulse","Пульсар",AttributeKind.Reson,Affinity.Melee|Affinity.Astral,8,3,1.6f,new Color(.45f,.9f,.87f),"Ускоряет атаки и передвижение. Связывает ближний бой и техники."),
                Star("shell","Оболочка",AttributeKind.Totum,Affinity.Melee|Affinity.Summon,10,2,1.6f,new Color(.94f,.68f,.77f),"Увеличивает целостность. Может стать основой защитного или призывного билда."),
                Star("lumen","Светоч",AttributeKind.Lux,Affinity.Astral|Affinity.Summon,12,3,1.6f,new Color(.7f,.73f,1),"Усиливает техники и увеличивает запас Потока."),
                Star("spear","Копьё света",AttributeKind.Gravis,Affinity.Ranged,14,2,2.5f,new Color(.98f,.75f,.4f),"Длинные связи для дальнего боя. Несовместимо с чистым призывом."),
                Star("nebula","Спора туманности",AttributeKind.Lux,Affinity.Nebula|Affinity.Astral,11,2,1.6f,new Color(.75f,.86f,.4f),"Соединяет астральный стиль с распадом Nebula."),
                Star("seed","Зародыш",AttributeKind.Lux,Affinity.Summon|Affinity.Nebula,9,3,1.6f,new Color(.73f,.84f,.5f),"Звезда призыва. Помогает собрать Колыбель для спутника."),
                Star("flare","Вспышка",AttributeKind.Lux,Affinity.Astral|Affinity.Ranged,12,2,1.6f,new Color(.73f,.74f,1),"Для излучателя и астральных техник."),
                Star("wisp","Блуждающий огонь",AttributeKind.Reson,Affinity.Summon|Affinity.Astral,9,3,1.6f,new Color(.46f,.9f,.83f),"Подвижная связующая звезда призывателя."),
                Star("lens","Линза",AttributeKind.Lux,all,0,2,1.6f,new Color(.92f,.95f,1),"Помощник: не даёт атрибутов, усиливает связанных соседей на 22%.",true,.22f),
                Star("relay","Ретранслятор",AttributeKind.Reson,Affinity.Ranged|Affinity.Astral,0,3,2.5f,new Color(.8f,.88f,1),"Помощник с длинными связями. Бонус 16%, собственных атрибутов нет.",true,.16f),
                Star("heart","Сердце орбиты",AttributeKind.Totum,Affinity.Summon|Affinity.Astral,12,2,1.6f,new Color(.98f,.65f,.77f),"Укрепляет целостность астрального и призывного билда.")
            };
        }
        static StarAsset Star(string id,string name,AttributeKind attribute,Affinity affinities,float power,int ports,float reach,Color tint,string description,bool support=false,float supportPower=.18f)
        {
            var asset=Asset<StarAsset>(Root+"/Stars/"+id+".asset");
            asset.Spec=new ItemSpec{Id=id,Name=name,Attribute=attribute,Affinities=affinities,Power=power,Ports=ports,Reach=reach,IsSupport=support,SupportPower=supportPower};
            asset.Tint=tint; asset.Description=description; EditorUtility.SetDirty(asset); return asset;
        }
        static ConstellationAsset[] MakePatterns()
        {
            EnsureFolder(Root+"/Constellations");
            return new[] {
                Pattern("comet","Комета",Affinity.Melee,AttributeKind.Reson,12,new[]{new Cell(0,0),new Cell(1,0),new Cell(2,0)},"Три звезды ближнего боя в линию. +12 Reson; рывок дольше защищает от урона."),
                Pattern("prism","Призма",Affinity.Astral,AttributeKind.Lux,14,new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1)},"Три астральные звезды в углу квадрата. +14 Lux; Разлом +8 урона раз в 2 секунды."),
                Pattern("brood","Колыбель",Affinity.Summon,AttributeKind.Totum,10,new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1),new Cell(1,1)},"Четыре звезды призыва квадратом. +10 Totum; вызывает орбитального спутника.")
            };
        }
        static ConstellationAsset Pattern(string id,string name,Affinity affinity,AttributeKind attribute,float bonus,Cell[] shape,string description)
        {
            var asset=Asset<ConstellationAsset>(Root+"/Constellations/"+id+".asset");
            asset.Spec=new ConstellationSpec{Id=id,Name=name,RequiredAffinity=affinity,BonusAttribute=attribute,Bonus=bonus,Shape=shape};
            asset.Description=description; EditorUtility.SetDirty(asset); return asset;
        }
        static WeaponAsset[] MakeWeapons()
        {
            EnsureFolder(Root+"/Weapons");
            return new[]{
                Weapon("core","Осколок ядра",WeaponForm.Core,18,.55f,4.5f,100,0,.4f,.17f,0,"Базовый клинок для знакомства с боем."),
                Weapon("heavy","Гравимолот",WeaponForm.Heavy,38,1.05f,4.8f,125,0,.25f,.1f,0,"Большой замах и сильный удар. Требовательное парирование."),
                Weapon("twin","Парные кометы",WeaponForm.Twin,11,.23f,4,85,0,.3f,.13f,0,"Быстрые короткие атаки, хорошо накладывают распад."),
                Weapon("emitter","Лучевой веретенник",WeaponForm.Emitter,25,.5f,34,30,7,.2f,.1f,1,"Дальний луч расходует Поток. Открывается после первой победы."),
                Weapon("aegis","Орбитальный эгид",WeaponForm.Aegis,15,.6f,4.6f,115,0,.75f,.3f,2,"Широкое окно парирования, слабее атаки. После двух побед.")
            };
        }
        static void EnsureSword(GameCatalog catalog)
        {
            const string path=Root+"/Weapons/sword.asset";
            var sword=AssetDatabase.LoadAssetAtPath<SwordAsset>(path);
            if(!sword)
            {
                sword=Asset<SwordAsset>(path);
                sword.Form=WeaponForm.Sword;sword.DisplayName="Одноручный меч";
                sword.Description="Три взмаха при удержании ЛКМ. Удерживай и отпускай ПКМ для колющего выпада.";
                sword.Damage=18;sword.Interval=.65f;sword.Range=1.74f;sword.Arc=142;
                EditorUtility.SetDirty(sword);
            }
            const string art="Assets/Astral/Art/Weapons/OneHanded/";
            if(!sword.SwordModel || !sword.KatanaModel || !sword.ScabbardModel || !sword.ShadowKatanaModel)
            {
                if(!sword.SwordModel) sword.SwordModel=AssetDatabase.LoadAssetAtPath<GameObject>(art+"Sword.fbx");
                if(!sword.KatanaModel) sword.KatanaModel=AssetDatabase.LoadAssetAtPath<GameObject>(art+"Katana.fbx");
                if(!sword.ScabbardModel) sword.ScabbardModel=AssetDatabase.LoadAssetAtPath<GameObject>(art+"Scabbard.fbx");
                if(!sword.ShadowKatanaModel) sword.ShadowKatanaModel=AssetDatabase.LoadAssetAtPath<GameObject>(art+"ShadowKatana.fbx");
                if(!sword.SwordModel || !sword.KatanaModel || !sword.ScabbardModel || !sword.ShadowKatanaModel)
                    throw new InvalidOperationException("Missing one-handed blade model.");
                EditorUtility.SetDirty(sword);
            }
            if(catalog.Weapons.Any(w=>w && w.Form==WeaponForm.Sword)) return;
            catalog.Weapons=catalog.Weapons.Append(sword).ToArray();
            EditorUtility.SetDirty(catalog);
        }
        static WeaponAsset Weapon(string id,string name,WeaponForm form,float damage,float interval,float range,float arc,float cost,float block,float parry,int unlock,string description)
        {
            var a=Asset<WeaponAsset>(Root+"/Weapons/"+id+".asset"); a.DisplayName=name;a.Form=form;a.Damage=damage;a.Interval=interval;a.Range=range;a.Arc=arc;a.FlowCost=cost;a.BlockReduction=block;a.ParryWindow=parry;a.UnlockVictories=unlock;a.Description=description;EditorUtility.SetDirty(a);return a;
        }
        static EnemyAsset[] MakeEnemies()
        {
            EnsureFolder(Root+"/Enemies");
            return new[]{
                Enemy("pursuer","Сборщик",EnemyRole.Pursuer,60,14,4.1f,3,.8f,1.1f,new Color(.9f,.45f,.35f)),
                Enemy("artillery","Певец пустоты",EnemyRole.Artillery,50,20,3.1f,17,1.2f,1.9f,new Color(.77f,.43f,.8f)),
                Enemy("flanker","Косой след",EnemyRole.Flanker,45,12,5.2f,3,.65f,1,new Color(.93f,.64f,.37f)),
                Enemy("warden","Носитель панциря",EnemyRole.Warden,110,22,2.7f,3,1.1f,1.4f,new Color(.6f,.64f,.79f))
            };
        }
        static EnemyAsset Enemy(string id,string name,EnemyRole role,float health,float damage,float speed,float reach,float windup,float recovery,Color tint)
        {
            var a=Asset<EnemyAsset>(Root+"/Enemies/"+id+".asset");a.DisplayName=name;a.Role=role;a.Health=health;a.Damage=damage;a.Speed=speed;a.Reach=reach;a.Windup=windup;a.Recovery=recovery;a.Tint=tint;EditorUtility.SetDirty(a);return a;
        }
        static void PersistMaterials(GameObject root,string prefix)
        {
            EnsureFolder(Root+"/Materials");
            int i=0;
            foreach(var renderer in root.GetComponentsInChildren<Renderer>())
            {
                string path=Root+"/Materials/"+prefix+(i++)+".mat";
                var saved=AssetDatabase.LoadAssetAtPath<Material>(path);
                if(!saved) { saved=renderer.sharedMaterial; AssetDatabase.CreateAsset(saved,path); }
                renderer.sharedMaterial=saved;
            }
        }
        static GameObject MakePlayer()
        {
            const string path="Assets/Astral/Prefabs/Player.prefab";
            var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path); if(existing) return existing;
            var go=new GameObject("Astral Player"){layer=2};
            var cc=go.AddComponent<CharacterController>(); cc.height=1.8f;cc.radius=.38f;cc.center=Vector3.up*.9f;cc.stepOffset=.4f;
            go.AddComponent<NetworkObject>(); go.AddComponent<OwnerNetworkTransform>(); go.AddComponent<AstralPlayer>();
            var visual=CosmicVisuals.Primitive(PrimitiveType.Capsule,"Visual",go.transform,Vector3.up*.92f,new Vector3(.72f,.86f,.72f),new Color(.72f,.91f,.88f),false);
            CosmicVisuals.Primitive(PrimitiveType.Sphere,"Core light",visual.transform,new Vector3(0,.2f,-.47f),Vector3.one*.32f,CosmicVisuals.Mint,false,true);
            PersistMaterials(go,"player"); var prefab=PrefabUtility.SaveAsPrefabAsset(go,path);UnityEngine.Object.DestroyImmediate(go);return prefab;
        }
        static GameObject MakeEnemy()
        {
            const string path="Assets/Astral/Prefabs/Enemy.prefab";
            var existing=AssetDatabase.LoadAssetAtPath<GameObject>(path); if(existing) return existing;
            var go=new GameObject("Astral Enemy"){layer=2};
            var cc=go.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.55f;cc.center=Vector3.up*.9f;
            go.AddComponent<NetworkObject>(); go.AddComponent<NetworkTransform>();go.AddComponent<AstralEnemy>();
            var visual=CosmicVisuals.Primitive(PrimitiveType.Cube,"Visual",go.transform,Vector3.up*.9f,new Vector3(1.1f,1.4f,1.1f),CosmicVisuals.Danger,false);
            visual.transform.localRotation=Quaternion.Euler(0,45,0);
            PersistMaterials(go,"enemy"); var prefab=PrefabUtility.SaveAsPrefabAsset(go,path);UnityEngine.Object.DestroyImmediate(go);return prefab;
        }
        static void PrepareEnemyIK(GameObject enemy,FootIKProfile profile)
        {
            if(enemy.GetComponent<ProceduralFootIK>()) return;
            string path=AssetDatabase.GetAssetPath(enemy);var root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                var ik=root.AddComponent<ProceduralFootIK>();ik.Root=root.transform;ik.Profile=profile;
                // The temporary enemy mesh has no feet. Assign real foot/bone slots on the replacement model.
                ik.Feet=Array.Empty<FootRig>();PrefabUtility.SaveAsPrefabAsset(root,path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        static bool MakeScene(GameCatalog catalog,GameObject player,GameObject enemy)
        {
            var previous=EditorSceneManager.GetActiveScene();
            bool replaceEmpty=Application.isBatchMode || (string.IsNullOrEmpty(previous.path) && previous.rootCount==0);
            if(string.IsNullOrEmpty(previous.path) && !replaceEmpty)
            {
                Debug.LogWarning("Astral: save the current untitled scene, then run Astral > 1. Create missing prototype assets.");
                return false;
            }
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,replaceEmpty ? NewSceneMode.Single : NewSceneMode.Additive);
            UnityEngine.SceneManagement.SceneManager.SetActiveScene(scene);
            var root=new GameObject("Astral Session");
            var transport=root.AddComponent<UnityTransport>();var manager=root.AddComponent<NetworkManager>();
            manager.NetworkConfig.NetworkTransport=transport;manager.NetworkConfig.PlayerPrefab=player;
            var session=root.AddComponent<AstralSession>();session.Catalog=catalog;session.PlayerPrefab=player;session.EnemyPrefab=enemy;
            string particlePath=Root+"/Materials/Particles.mat";
            session.ParticleMaterial=AssetDatabase.LoadAssetAtPath<Material>(particlePath);
            if(!session.ParticleMaterial) { session.ParticleMaterial=new Material(Shader.Find("Sprites/Default")); AssetDatabase.CreateAsset(session.ParticleMaterial,particlePath); }
            var run=new GameObject("Run Director");run.AddComponent<NetworkObject>();run.AddComponent<RunDirector>();
            new GameObject("Sector World").AddComponent<SectorWorld>();
            var cameraObject=new GameObject("Main Camera"){tag="MainCamera"};var camera=cameraObject.AddComponent<Camera>();
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=CosmicVisuals.Background;camera.farClipPlane=500;camera.nearClipPlane=.1f;camera.fieldOfView=65;
            cameraObject.transform.position=new Vector3(22,20,-32);cameraObject.transform.LookAt(new Vector3(0,2,0));
            cameraObject.AddComponent<AudioListener>();cameraObject.AddComponent<OrbitCamera>();
            var sun=new GameObject("Starlight");var light=sun.AddComponent<Light>();light.type=LightType.Directional;light.color=new Color(.72f,.85f,1);light.intensity=1.25f;light.shadows=LightShadows.Soft;
            sun.transform.rotation=Quaternion.Euler(45,-25,0);
            EditorSceneManager.SaveScene(scene,ScenePath);
            if(!replaceEmpty) EditorSceneManager.CloseScene(scene,true);
            if(previous.IsValid()) UnityEngine.SceneManagement.SceneManager.SetActiveScene(previous);
            return true;
        }
    }
}

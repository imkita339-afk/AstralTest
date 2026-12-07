using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld : MonoBehaviour
    {
        public static SectorWorld Instance { get; private set; }
        public FloorLayout Layout { get; private set; }
        public Transform EffectsRoot => generated;
        public Vector3 PortalPosition { get; private set; }
        public bool IsBuilding { get; private set; }
        public int ReadyRevision { get; private set; }
        public float BuildProgress { get; private set; }
        public string BuildLabel { get; private set; }
        Coroutine construction;
        Transform generated;
        Transform portal, distantSky;
        readonly Dictionary<Color,Material> materials=new Dictionary<Color,Material>();
        BiomeAsset biome;
        RunFloorState floorState;
        Color Stone => biome.Ground;
        Color Wall => biome.Structure;
        void Awake() { Instance=this; }
        public void Generate(int seed) => Generate(new RunFloorState{RunSeed=seed,LocalFloor=1,Biome=TowerRoute.StartBiome(seed),Revision=1});
        public void Generate(RunFloorState state)
        {
            CancelBuild();
            PlanFloor(state);
            foreach(var progress in BuildFloor(state)) BuildProgress=progress;
            ReadyRevision=state.Revision;
        }

        internal void StreamFloor(RunFloorState state,Action<RunFloorState> ready)
        {
            CancelBuild();
            IsBuilding=true;
            BuildProgress=0;
            BuildLabel="Прокладываем маршрут";
            PlanFloor(state);
            var menu=AstralSession.Instance.GetComponent<AstralMenu>();
            if(menu && menu.enabled) menu.BeginTravel(state);
            construction=StartCoroutine(Stream(state,ready));
        }

        internal void CancelBuild()
        {
            if(construction!=null) StopCoroutine(construction);
            construction=null;
            IsBuilding=false;
            ReadyRevision=0;
        }

        IEnumerator Stream(RunFloorState state,Action<RunFloorState> ready)
        {
            var menu=AstralSession.Instance.GetComponent<AstralMenu>();
            while(menu && menu.enabled && menu.TravelVisible && !menu.TravelCovered) yield return null;
            using(var steps=BuildFloor(state).GetEnumerator())
            {
                // Yield between bounded batches so transport and the curtain keep advancing.
                double frameStart=Time.realtimeSinceStartupAsDouble;
                bool first=true;
                while(true)
                {
                    bool more;
                    try { more=steps.MoveNext(); }
                    catch(Exception error)
                    {
                        Debug.LogException(error);
                        construction=null; IsBuilding=false;
                        AstralSession.Instance.LeaveWithStatus("Не удалось загрузить локацию. Попробуйте начать экспедицию ещё раз.");
                        yield break;
                    }
                    if(!more) break;
                    BuildProgress=steps.Current;
                    if(first || Time.realtimeSinceStartupAsDouble-frameStart>=.008)
                    {
                        first=false;
                        yield return null;
                        frameStart=Time.realtimeSinceStartupAsDouble;
                    }
                }
            }
            ReadyRevision=state.Revision;
            IsBuilding=false;
            construction=null;
            ready(state);
        }

        // Replicated actors can arrive before the first rendered frame. Publish the
        // inexpensive height and route data now, and keep the old scenery until covered.
        void PlanFloor(RunFloorState state)
        {
            floorState=state;biome=AstralSession.Instance.Catalog.Biome(state.Biome);
            Layout=FloorLayout.GenerateOpen(state.TopologySeed,AstralSession.Instance.Catalog.RoomCount,state.EndBoss);
            AssignZones();fogInitialized=false;
            PrepareLandscape(state.TopologySeed);
        }

        IEnumerable<float> BuildFloor(RunFloorState state)
        {
            int seed=state.TopologySeed;
            modules.Clear();navigation.Clear();
            if(generated)
            {
                generated.gameObject.SetActive(false);
                // The generated root also hosts pooled combat effects using immutable
                // Resources assets. A renderer reference does not transfer material ownership.
                // WorldPolishResourceOwner releases registered floor clones; fog/foliage/
                // moth components release their own allocations in OnDestroy.
                Destroy(generated.gameObject);
            }
            foreach(var mesh in combinedMeshes) if(mesh) Destroy(mesh);combinedMeshes.Clear();
            shelfCap=null; shelfMaterials=null;
            modelMaterials.Clear();routePaint.Clear();
            generated=new GameObject("Generated floor / "+seed).transform; generated.SetParent(transform,false);
            BuildLabel="Формируем рельеф";
            yield return .03f;
            foreach(float terrain in BuildLandscape()) yield return .03f+.55f*terrain;
            BuildLabel="Наполняем локацию";
            BuildLiquids();
            yield return .6f;
            var rng=new System.Random(state.DressingSeed);
            for(int i=0;i<Layout.Rooms.Count;i++)
            {
                Transform root=generated;
                generated=new GameObject("Biome module "+i).transform;generated.SetParent(root,false);modules.Add((i,generated.gameObject));
                // Each site is dressed in its own zone's biome; the floor's primary returns after.
                biome=RoomBiomeAsset(i);
                BuildLandmark(i,rng);DressRoom(i,rng);CombineDecoration();generated=root;
                biome=primaryBiome;
                yield return .6f+.28f*(i+1)/Layout.Rooms.Count;
            }
            BuildLabel="Соединяем переходы";
            BuildZoneThresholds();
            BuildActivityRooms();
            yield return .9f;
            PortalPosition=Position(Layout.End)+Vector3.up*.2f;
            portal=new GameObject("Floor exit").transform; portal.SetParent(generated,false);
            biome=RoomBiomeAsset(Layout.End); // the exit belongs to its own site's zone
            BuildTransition();
            var ring=CosmicVisuals.Line("Exit ring",portal,biome.Accent,.15f);
            CosmicVisuals.Ring(ring,PortalPosition,2.4f);
            // The exit reads from across the floor as a soft light column, in the biome of its site.
            ExitPortalVfx.Create(portal,PortalPosition,Color.Lerp(RoomBiomeAsset(Layout.End).Accent,new Color(.48f,.85f,.9f),.45f),floorState.LocalFloor!=1);
            portal.gameObject.SetActive(false);
            biome=primaryBiome;
            BuildSky(rng);BuildTower(rng);
            yield return .94f;
            BuildBoundaryWalls();
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientLight=new Color(.43f,.4f,.48f);RenderSettings.reflectionIntensity=.15f;
            if(Camera.main) Camera.main.backgroundColor=biome.Fog*.65f;
            foreach(var light in FindObjectsByType<Light>(FindObjectsSortMode.None)) if(light.type==LightType.Directional)
            {
                light.color=new Color(.96f,.85f,.77f);light.intensity=1.15f;
                light.shadows=LightShadows.Soft;light.shadowStrength=.36f;
                light.shadowBias=.045f;light.shadowNormalBias=.3f;
                // Resolution, distance and cascades follow PerformanceDirector's current tier.
                light.shadowResolution=UnityEngine.Rendering.LightShadowResolution.FromQualitySettings;
            }
            PerformanceDirector.ApplyQuality();
            Physics.SyncTransforms();
            yield return 1f;
        }
        void BuildLandmark(int index,System.Random rng)
        {
            var site=Layout.Rooms[index];Vector3 p=Position(index);
            if(AstralSession.Instance.Catalog.Environment)
            {
                BuildPolishedLandmark(index);
                return;
            }
            if(index%3==1)
            {
                Vector3 offset=new Vector3(-11,0,5)*RoomWidthScale;
                Block("Broken tower support",SurfacePoint(p+offset,2),new Vector3(2.2f,4,2.6f),Wall,Quaternion.Euler(0,index*31,8));
            }
            if(site.Kind==RoomKind.Start || site.Kind==RoomKind.Treasure)
            {
                Color accent=site.Kind==RoomKind.Start ? CosmicVisuals.Mint : new Color(1,.77f,.35f);
                Block(site.Kind==RoomKind.Start ? "Arrival landmark" : "Stellar cache",SurfacePoint(p+(index==0 ? Vector3.left*6 : Vector3.zero),1.2f),new Vector3(.65f,1.3f,.65f),accent,Quaternion.Euler(0,45,25),false);
            }
        }
        GameObject Block(string name,Vector3 position,Vector3 scale,Color color,Quaternion rotation=default,bool solid=true)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube); go.name=name; go.transform.SetParent(generated,false);
            go.transform.localPosition=position; go.transform.localScale=scale; go.transform.localRotation=rotation==default ? Quaternion.identity : rotation;
            if(!materials.TryGetValue(color,out var material)) { material=CosmicVisuals.Material(color); materials.Add(color,material); }
            go.GetComponent<Renderer>().sharedMaterial=material;
            if(!solid) Destroy(go.GetComponent<Collider>());
            return go;
        }
        public Vector3 Position(int index) => sitePositions[index];
        public int RoomAt(Vector3 point,float inset=0)
        {
            if(Layout==null || Mathf.Abs(point.y-HeightAt(point))>12) return -1;
            for(int i=0;i<Layout.Rooms.Count;i++)
            {
                Vector3 delta=point-Position(i);
                if(new Vector2(delta.x,delta.z).magnitude<siteRadii[i]-inset-3*RoomWidthScale) return i;
            }
            return -1;
        }
        public int NearestRoom(Vector3 point)
        {
            int result=0; float best=float.MaxValue;
            for(int i=0;i<Layout.Rooms.Count;i++) { float d=new Vector2(Position(i).x-point.x,Position(i).z-point.z).sqrMagnitude; if(d<best) { best=d; result=i; } }
            return result;
        }
        Vector3 RoomRoute(Vector3 from,Vector3 target)
        {
            int a=NearestRoom(from),b=NearestRoom(target);
            if(a==b) return target;
            int next=Layout.NextOnPath(a,b);
            return next>=0 ? Position(next) : from;
        }
        void BuildSky(System.Random rng)
        {
            RenderSettings.ambientLight=new Color(.48f,.48f,.55f);
            RenderSettings.fog=true; RenderSettings.fogColor=biome.Fog; RenderSettings.fogMode=FogMode.ExponentialSquared; RenderSettings.fogDensity=.008f;
            // Single particle field: no hundreds of independently updating stars.
            var go=new GameObject("Distant star field"); go.transform.SetParent(generated,false);distantSky=go.transform;
            var ps=go.AddComponent<ParticleSystem>(); ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear); var main=ps.main; main.loop=false; main.startSpeed=0; main.startLifetime=100000; main.maxParticles=500; main.simulationSpace=ParticleSystemSimulationSpace.Local;
            var emission=ps.emission; emission.enabled=false; var shape=ps.shape; shape.enabled=false;
            var particles=new ParticleSystem.Particle[420];
            for(int i=0;i<particles.Length;i++)
            {
                float a=(float)rng.NextDouble()*Mathf.PI*2, y=.6f+(float)rng.NextDouble()*1.6f;
                Vector3 p=new Vector3(Mathf.Cos(a),y,Mathf.Sin(a)).normalized*(100+(float)rng.NextDouble()*45);
                particles[i].position=p; particles[i].startColor=i%5==0 ? new Color(.58f,.74f,1) : new Color(.8f,.95f,.89f);
                particles[i].startSize=.12f+(float)rng.NextDouble()*.65f; particles[i].remainingLifetime=100000; particles[i].startLifetime=100000;
            }
            ps.GetComponent<ParticleSystemRenderer>().sharedMaterial=CosmicVisuals.Particles; ps.SetParticles(particles,particles.Length); ps.Play();
            var cloudObject=new GameObject("Nebula ocean"); cloudObject.transform.SetParent(generated,false);
            var cloud=cloudObject.AddComponent<ParticleSystem>(); cloud.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear); var cloudMain=cloud.main;
            cloudMain.loop=false; cloudMain.startSpeed=0; cloudMain.startLifetime=100000; cloudMain.maxParticles=32; cloudMain.simulationSpace=ParticleSystemSimulationSpace.World;
            var cloudEmission=cloud.emission; cloudEmission.enabled=false;
            var cloudShape=cloud.shape; cloudShape.enabled=false;
            var clouds=new ParticleSystem.Particle[28];
            for(int i=0;i<clouds.Length;i++)
            {
                clouds[i].position=new Vector3(-160+i*13,70+Mathf.Sin(i*.45f)*35,180);
                clouds[i].startColor=i%2==0 ? new Color(.24f,.55f,.61f,.2f) : new Color(.47f,.34f,.66f,.18f);
                clouds[i].startSize=65+(float)rng.NextDouble()*45; clouds[i].remainingLifetime=clouds[i].startLifetime=100000;
            }
            cloud.GetComponent<ParticleSystemRenderer>().sharedMaterial=CosmicVisuals.Particles;cloud.SetParticles(clouds,clouds.Length);cloud.Play();
            CosmicVisuals.Primitive(PrimitiveType.Sphere,"Distant moon",generated,new Vector3(-125,90,180),Vector3.one*33,new Color(.22f,.35f,.4f),false);
        }
        void Update()
        {
            if(Layout==null || IsBuilding) return;
            var run=RunDirector.Instance;
            bool playing=run && run.IsSpawned;
            bool pending=playing && run.RewardsPending;
            if(portal) portal.gameObject.SetActive(playing && run.FloorCleared && !pending && !RunDirector.Ended(run.Phase.Value));
            CullModules();
            SyncCombatSeals();
            SyncTerrainEffects();
            TickLiquidProbe();
            BlendZoneAtmosphere();
            if(AstralSession.Instance)
            {
                float motion=AstralSession.Instance.ReducedEffects ? 0 : 1;
                if(boundaryLive) boundaryLive.SetFloat("_Motion",motion);
                if(sealLive) sealLive.SetFloat("_Motion",motion);
                if(surfLive) surfLive.SetFloat("_Motion",motion);
            }
            if(Camera.main)
            {
                Camera.main.farClipPlane=170;
                if(distantSky) distantSky.position=new Vector3(Camera.main.transform.position.x,0,Camera.main.transform.position.z);
            }
        }
        void OnDestroy() {
            // Child leases own generated clones; shared effect assets remain shared.
            if(Instance==this) Instance=null; foreach(var mesh in combinedMeshes) if(mesh) Destroy(mesh); foreach(var material in materials.Values) if(material) Destroy(material); }
    }
}

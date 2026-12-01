using System.Collections.Generic;
using System.Linq;
using Astral.Core;
using UnityEngine;

namespace Astral
{
    public sealed partial class SectorWorld
    {
        // Keyed by biome too: zones of one floor tint shared source materials differently.
        readonly Dictionary<(BiomeId,Material),Material> modelMaterials=new Dictionary<(BiomeId,Material),Material>();
        readonly Dictionary<Vector2,float> routePaint=new Dictionary<Vector2,float>();
        float RoutePaint(Vector3 point)
        {
            var key=new Vector2(point.x,point.z);if(routePaint.TryGetValue(key,out float cached)) return cached;
            float distance=float.MaxValue;
            foreach(var path in paths.Values) for(int i=1;i<path.Length;i++) distance=Mathf.Min(distance,DistanceXZ(point,path[i-1],path[i]));
            float width = RoomWidthScale * (3.15f + Mathf.PerlinNoise(point.x * .095f, point.z * .095f));
            float value = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.75f * RoomWidthScale, width, distance));
            routePaint[key] = value;
            return value;
        }
        Transform PlaceEnvironment(string id,Vector3 point,float scale=1,float yaw=0,bool solid=true)
        {
            string requested=id;id=ResolveWorldFamily(requested);if(id==null)return null;
            var entry=AstralSession.Instance.Catalog.Environment.Find(id);if(entry==null || !entry.Model) return null;
            var root=new GameObject("Environment / "+id).transform;root.SetParent(generated,false);root.localPosition=point;root.localRotation=Quaternion.Euler(0,yaw,0);root.localScale=Vector3.one*scale;
            var visual=Instantiate(entry.Model,root,false);visual.name="Decor "+id;
            foreach(var filter in visual.GetComponentsInChildren<MeshFilter>()) filter.gameObject.name="Decor "+id;
            foreach(var renderer in visual.GetComponentsInChildren<Renderer>())
            {
                renderer.sharedMaterials=renderer.sharedMaterials.Select(source=>
                {
                    if(!source) return source;
                    source=id=="CrystalCluster" ? CrystalSource(source) : source;
                    if(!modelMaterials.TryGetValue((biome.Id,source),out var material))
                    {
                        material=new Material(source);modelMaterials[(biome.Id,source)]=material;TrackWorldMaterial(material);
                        if (biome.Id == BiomeId.Mycelium) TintFungalMaterial(material, source.name);
                        if (biome.Id == BiomeId.StarCemetery && source.name == "env_v2_Basalt")
                            material.color = new Color(.79f, .71f, 1.02f);
                        if(id=="CrystalCluster" && material.GetTexture("_EmissionMap"))
                        { material.EnableKeyword("_EMISSION");material.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive; }
                    }
                    return material;
                }).ToArray();
            }
            // Lamp posts were walk-through; they now collide like every other standing prop.
            bool collides=solid && entry.ColliderSize.sqrMagnitude>0 || id=="Beacon";
            Vector3 footprint=entry.ColliderSize;
            if(collides && FitPropCollision(root,entry.Model,visual.transform,out var fitted,out var offset))
            {
                // Spacing uses a centred box, so widen it by the fitted outline's offset from the pivot.
                footprint=new Vector3(fitted.x+2*Mathf.Abs(offset.x),fitted.y,fitted.z+2*Mathf.Abs(offset.z));
                solid=true;
            }
            else if(solid && entry.ColliderSize.sqrMagnitude>0)
            { var collider=root.gameObject.AddComponent<BoxCollider>();collider.size=entry.ColliderSize;collider.center=Vector3.up*entry.ColliderSize.y*.5f; }
            StampWorldProp(root,requested,id,footprint,solid,scale,yaw);
            return root;
        }
        static void TintFungalMaterial(Material material, string sourceName)
        {
            if (sourceName == "env_v2_Cap") material.color = new Color(.88f, .83f, 1.08f);
            if (sourceName == "env_v2_CapEdge") material.color = new Color(1.06f, .94f, 1.08f);
            if (sourceName != "env_v2_Gills" && sourceName != "env_v2_Ivory") return;
            material.color = sourceName == "env_v2_Ivory" ? new Color(1.19f, 1.22f, 1.35f) : new Color(1.34f, 1.13f, .91f);
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", sourceName == "env_v2_Gills" ?
                new Color(.46f, .24f, .095f) : new Color(.075f, .048f, .038f));
        }
        void AccentLight(Vector3 point,Color tint,float range=8,float intensity=.8f)
        {
            var light=new GameObject("Warm environmental light").AddComponent<Light>();light.transform.SetParent(generated,false);light.transform.localPosition=point;
            light.type=LightType.Point;light.color=tint;light.intensity=intensity;light.range=range;light.shadows=LightShadows.None;
        }
        void DressReferenceSite(int site,System.Random rng)
        {
            Vector3 center=Position(site);float phase=(float)rng.NextDouble()*Mathf.PI*2;
            var occupied = new List<Vector3>();
            DressLocationShoulders(site, occupied);
            int placed=0;
            for(int i=0;i<60 && placed<8;i++)
            {
                float angle=phase+i*2.399963f,radius=(9+(float)rng.NextDouble()*4)*RoomWidthScale;
                Vector3 p=SurfacePoint(center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius);
                if(!OnLandscape(p,1.3f) || NearRoute(p,5.1f*RoomWidthScale) ||
                    occupied.Any(c => (new Vector2(p.x - c.x, p.z - c.z)).sqrMagnitude < 25)) continue;
                // A room may hold several biomes: each prop belongs to the zone it stands in.
                var roomBiome=biome;biome=ZoneAssetAt(p);
                string id=WorldDecorationPolicy.Decoration(biome.Id,placed);float scale=.7f+(float)rng.NextDouble()*.45f;
                if(id=="GiantMushroom") scale=.56f+(float)rng.NextDouble()*.38f;
                float yaw = (float)rng.NextDouble()*360;
                Transform prop;
                if (id == "Sarcophagus") prop=TiltedProp(id,p,scale*1.22f,yaw,16+placed*3,-6,.26f);
                else if (id == "StellarRemnant") prop=TiltedProp(id,p,scale*1.28f,yaw,-4,5,.45f);
                else prop=PlaceEnvironment(id,p,scale,yaw);
                occupied.Add(p);placed++;
                if(id=="Sarcophagus" && placed%2==0) EnvironmentFlux.FromProp(generated,prop,EnvironmentFlux.Source.Soul);
                if(id=="GiantMushroom") EnvironmentFlux.FromProp(generated,prop,EnvironmentFlux.Source.Spores);
                if(id=="WasteTank") EnvironmentFlux.FromProp(generated,prop,EnvironmentFlux.Source.Vent);
                biome=roomBiome;
            }
            // Deliberate cover inside the area, with broad routes around it.
            if(site>0 && site%2==0)
            {
                for(int i=0;i<8;i++)
                {
                    float a=phase+i*Mathf.PI/4;Vector3 p=SurfacePoint(center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*(6*RoomWidthScale));
                    if(NearRoute(p,3.8f*RoomWidthScale)) continue;
                    PlaceEnvironment(biome.Id==BiomeId.Mycelium ? "MyceliumRock" : biome.Id==BiomeId.WasteChute ? "ScrapHeap" : "RockCluster",p,.65f,site*29);break;
                }
            }
            // Small edge details make the landscape read as inhabited tower infrastructure.
            // Zone thresholds carry their own markers; keep the lane beside them clear.
            foreach(var path in paths.Where(p=>(p.Key.a==site || p.Key.b==site) && !IsZoneThreshold(p.Key.a,p.Key.b)).Take(2))
            {
                int midpoint=path.Value.Length/2;
                Vector3 p=path.Value[midpoint],forward=path.Value[midpoint+1]-path.Value[midpoint-1];forward.y=0;
                Vector3 side=Vector3.Cross(Vector3.up,forward.normalized);
                p=SurfacePoint(p+side*(3.5f*RoomWidthScale));
                PlaceEnvironment("Beacon",p,.7f,0,false);
            }
            Vector3 lamp=SurfacePoint(center+new Vector3(-6,0,-4)*RoomWidthScale);
            PlaceEnvironment("Beacon",lamp,.85f,0,false);AccentLight(lamp+Vector3.up*1.7f,new Color(1,.64f,.38f),14,.9f);
            AddAtmosphere(center,rng);
            DressRoomPatches(site);
            DressPolishSite(site);
        }
        void BuildReferenceTower()
        {
            Vector3 center=new Vector3(sitePositions.Average(p=>p.x),0,sitePositions.Average(p=>p.z));
            float radius=sitePositions.Max(p=>new Vector2(p.x-center.x,p.z-center.z).magnitude)+32*RoomWidthScale;
            const int count=10;
            for(int i=0;i<count;i++)
            {
                float a=i*Mathf.PI*2/count;Vector3 p=center+new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*radius;
                var pillar=PlaceEnvironment("TowerPillar",new Vector3(p.x,-5,p.z),1,i*36,false);
                if(pillar)
                {
                    pillar.localScale=new Vector3(3.3f,12,3.3f);
                    foreach (var r in pillar.GetComponentsInChildren<Renderer>()) r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                float b=(i+1)*Mathf.PI*2/count;Vector3 q=center+new Vector3(Mathf.Cos(b),0,Mathf.Sin(b))*radius;
                Vector3 tangent=q-p;float yaw=Mathf.Atan2(-tangent.z,tangent.x)*Mathf.Rad2Deg;
                for(int level=0;level<3;level++)
                {
                    Vector3 middle=(p+q)*.5f;middle.y=18+level*29;
                    var arcade=PlaceEnvironment("TowerArcade",middle,1,yaw,false);
                    if(arcade)
                    {
                        arcade.localScale=new Vector3(tangent.magnitude/12.5f,2,1.3f);
                        foreach (var r in arcade.GetComponentsInChildren<Renderer>()) r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
            }
        }
    }
}

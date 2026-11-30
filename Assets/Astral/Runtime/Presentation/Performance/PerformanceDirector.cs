using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // Frame-rate keeper for the running game.
    //  * Distance LOD for creatures: fewer skinning bones further away, no shadow casting past a tier
    //    distance and no rendering at all past the far range (forceRenderingOff, so gameplay code that
    //    toggles renderer.enabled keeps full control). Generated Mesh LODs on the models do the rest.
    //  * Adaptive quality: watches the real frame cost and steps shadows, LOD bias, Mesh LOD threshold,
    //    MSAA, bloom and texture resolution down when the frame budget is missed, and back up with headroom.
    //  * F3 shows the frame counter; F4 cycles Auto / fixed quality tiers (remembered between runs).
    [DefaultExecutionOrder(1000)]
    public sealed class PerformanceDirector : MonoBehaviour
    {
        struct Tier
        {
            public string Name;
            public float ShadowDistance,ShadowCasterRange,LodBias,MeshLodThreshold;
            public int Cascades,PixelLights,TextureLimit;
            public ShadowResolution ShadowResolution;
            public bool Msaa,Bloom,SoftShadows;
        }

        static readonly Tier[] Tiers=
        {
            new Tier{Name="Высокое",ShadowDistance=60,Cascades=4,ShadowResolution=ShadowResolution.High,ShadowCasterRange=34,LodBias=1.5f,MeshLodThreshold=1,PixelLights=4,TextureLimit=0,Msaa=true,Bloom=true,SoftShadows=true},
            new Tier{Name="Среднее",ShadowDistance=45,Cascades=2,ShadowResolution=ShadowResolution.Medium,ShadowCasterRange=26,LodBias=1,MeshLodThreshold=1.6f,PixelLights=2,TextureLimit=0,Msaa=true,Bloom=true,SoftShadows=true},
            new Tier{Name="Низкое",ShadowDistance=32,Cascades=2,ShadowResolution=ShadowResolution.Medium,ShadowCasterRange=18,LodBias=.7f,MeshLodThreshold=2.6f,PixelLights=1,TextureLimit=0,Msaa=false,Bloom=true,SoftShadows=false},
            new Tier{Name="Минимальное",ShadowDistance=22,Cascades=1,ShadowResolution=ShadowResolution.Low,ShadowCasterRange=12,LodBias=.45f,MeshLodThreshold=4,PixelLights=1,TextureLimit=1,Msaa=false,Bloom=false,SoftShadows=false},
        };

        const string ModeKey="Astral.QualityMode";
        const float TargetFps=60,FarCull=95,NearSkin=14,MidSkin=32;

        public static PerformanceDirector Instance { get; private set; }
        public static bool BloomAllowed => Tiers[tier].Bloom;
        static int tier;
        // -1 adapts automatically; 0..3 pins a tier.
        static int mode=-1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if(Instance) return;
            var go=new GameObject("Performance director");
            DontDestroyOnLoad(go);
            go.AddComponent<PerformanceDirector>();
        }

        // Called by the world after it (re)configures lights; also safe before the director exists.
        public static void ApplyQuality()
        {
            var t=Tiers[tier];
            QualitySettings.shadows=t.SoftShadows ? ShadowQuality.All : ShadowQuality.HardOnly;
            QualitySettings.shadowDistance=t.ShadowDistance;
            QualitySettings.shadowCascades=t.Cascades;
            QualitySettings.shadowResolution=t.ShadowResolution;
            QualitySettings.lodBias=t.LodBias;
            QualitySettings.meshLodThreshold=t.MeshLodThreshold;
            QualitySettings.pixelLightCount=t.PixelLights;
            if(QualitySettings.globalTextureMipmapLimit!=t.TextureLimit) QualitySettings.globalTextureMipmapLimit=t.TextureLimit;
            // Creature and world textures are imported with streaming mips: distant ones keep only small mips.
            QualitySettings.streamingMipmapsActive=true;
            QualitySettings.streamingMipmapsAddAllCameras=true;
            QualitySettings.streamingMipmapsMemoryBudget=1024;
            var camera=Camera.main;
            if(camera) camera.allowMSAA=t.Msaa;
        }

        sealed class Body
        {
            public SkinnedMeshRenderer[] Skins;
            public Renderer[] Renderers;
            public ShadowCastingMode[] Shadows;
            public float RefreshAt;
        }

        readonly Dictionary<AstralEnemy,Body> bodies=new Dictionary<AstralEnemy,Body>();
        readonly List<AstralEnemy> stale=new List<AstralEnemy>();
        int cursor;
        float frameAvg=1/60f,workAvg=1000/60f,nextDecision,headroomSince=-1;
        bool overlay;
        readonly FrameTiming[] timings=new FrameTiming[1];
        GUIStyle style;

        void Awake()
        {
            Instance=this;
            mode=Mathf.Clamp(PlayerPrefs.GetInt(ModeKey,-1),-1,Tiers.Length-1);
            tier=mode>=0 ? mode : 0;
            ApplyQuality();
        }
        void OnDestroy() { if(Instance==this) Instance=null; }

        void Update()
        {
            if(Input.GetKeyDown(KeyCode.F3)) overlay=!overlay;
            if(Input.GetKeyDown(KeyCode.F4)) CycleMode();
            MeasureFrame();
            if(mode<0) Adapt();
            UpdateCreatureLod();
        }

        void CycleMode()
        {
            mode=mode+1>=Tiers.Length ? -1 : mode+1;
            PlayerPrefs.SetInt(ModeKey,mode);PlayerPrefs.Save();
            SetTier(mode>=0 ? mode : 0);
            headroomSince=-1;nextDecision=Time.unscaledTime+3;
        }

        static void SetTier(int value)
        {
            value=Mathf.Clamp(value,0,Tiers.Length-1);
            if(value==tier) return;
            tier=value;
            ApplyQuality();
        }

        void MeasureFrame()
        {
            float dt=Time.unscaledDeltaTime;
            // Loading hitches and alt-tab pauses say nothing about steady-state cost.
            if(dt<=0 || dt>.25f) return;
            frameAvg=Mathf.Lerp(frameAvg,dt,.05f);
            float work=dt*1000;
            FrameTimingManager.CaptureFrameTimings();
            if(FrameTimingManager.GetLatestTimings(1,timings)>0)
            {
                // Without vsync waits: the busiest of main thread, render thread and GPU.
                double busy=System.Math.Max(timings[0].cpuMainThreadFrameTime,System.Math.Max(timings[0].cpuRenderThreadFrameTime,timings[0].gpuFrameTime));
                if(busy>0) work=(float)busy;
            }
            workAvg=Mathf.Lerp(workAvg,work,.05f);
        }

        void Adapt()
        {
            float now=Time.unscaledTime;
            // Only judge real gameplay frames.
            if(!SectorWorld.Instance || AstralSession.SimulationPaused || now<nextDecision) return;
            float budget=1000/TargetFps,fps=1/frameAvg;
            if(fps<TargetFps*.88f && workAvg>budget*.85f && tier<Tiers.Length-1)
            {
                SetTier(tier+1);
                headroomSince=-1;nextDecision=now+2.5f;
                return;
            }
            bool headroom=workAvg<budget*.6f && fps>TargetFps*.95f;
            if(!headroom) { headroomSince=-1;return; }
            if(headroomSince<0) headroomSince=now;
            if(tier>0 && now-headroomSince>6)
            {
                SetTier(tier-1);
                headroomSince=-1;nextDecision=now+8;
            }
        }

        void UpdateCreatureLod()
        {
            var camera=Camera.main;
            var enemies=AstralEnemy.Snapshot;
            if(!camera) return;
            Vector3 eye=camera.transform.position;
            float casterRange=Tiers[tier].ShadowCasterRange;
            // A slice per frame keeps the cost flat with many creatures; every body is revisited within a few frames.
            int count=enemies.Length,budget=Mathf.Min(count,12);
            for(int k=0;k<budget;k++)
            {
                cursor=(cursor+1)%count;
                var enemy=enemies[cursor];
                if(!enemy) continue;
                var body=BodyOf(enemy);
                float distance=Vector3.Distance(eye,enemy.transform.position);
                var quality=distance<NearSkin ? SkinQuality.Auto : distance<MidSkin ? SkinQuality.Bone2 : SkinQuality.Bone1;
                bool far=distance>FarCull;
                foreach(var skin in body.Skins) if(skin && skin.quality!=quality) skin.quality=quality;
                for(int i=0;i<body.Renderers.Length;i++)
                {
                    var r=body.Renderers[i];
                    if(!r) continue;
                    if(r.forceRenderingOff!=far) r.forceRenderingOff=far;
                    var shadow=distance>casterRange ? ShadowCastingMode.Off : body.Shadows[i];
                    if(r.shadowCastingMode!=shadow) r.shadowCastingMode=shadow;
                }
            }
            if(bodies.Count>count+8) ForgetDespawned();
        }

        Body BodyOf(AstralEnemy enemy)
        {
            float now=Time.unscaledTime;
            if(bodies.TryGetValue(enemy,out var body) && now<body.RefreshAt) return body;
            // Rigs, chunks and weapon bodies appear after spawn and on role changes: rescan now and then.
            var old=body;
            var renderers=new List<Renderer>();
            foreach(var r in enemy.GetComponentsInChildren<Renderer>(true))
                if(r is SkinnedMeshRenderer || r is MeshRenderer) renderers.Add(r);
            body=new Body{Renderers=renderers.ToArray(),RefreshAt=now+2.5f+Random.value};
            body.Shadows=new ShadowCastingMode[body.Renderers.Length];
            for(int i=0;i<body.Renderers.Length;i++)
            {
                var r=body.Renderers[i];
                int known=old==null ? -1 : System.Array.IndexOf(old.Renderers,r);
                // Remember the authored shadow mode, not the one we switched off for distance.
                body.Shadows[i]=known>=0 ? old.Shadows[known] : r.shadowCastingMode;
            }
            var skins=new List<SkinnedMeshRenderer>();
            foreach(var r in body.Renderers) if(r is SkinnedMeshRenderer s) skins.Add(s);
            body.Skins=skins.ToArray();
            bodies[enemy]=body;
            return body;
        }

        void ForgetDespawned()
        {
            stale.Clear();
            foreach(var pair in bodies) if(!pair.Key || !pair.Key.IsSpawned) stale.Add(pair.Key);
            foreach(var key in stale) bodies.Remove(key);
        }

        void OnGUI()
        {
            if(!overlay) return;
            style??=new GUIStyle(GUI.skin.label){fontSize=15,richText=true};
            float fps=1/Mathf.Max(1e-4f,frameAvg);
            string color=fps>=55 ? "#7CFFB2" : fps>=40 ? "#FFD27A" : "#FF7A7A";
            string text=$"<color={color}><b>{fps:0} FPS</b></color>  {frameAvg*1000:0.0} мс  (нагрузка {workAvg:0.0} мс)\n"+
                $"Качество: {Tiers[tier].Name} · {(mode<0 ? "авто" : "вручную")} — F4\n"+
                $"Мобы: {AstralEnemy.Snapshot.Length}";
            var rect=new Rect(12,12,460,70);
            GUI.color=new Color(0,0,0,.55f);GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=Color.white;
            GUI.Label(new Rect(rect.x+8,rect.y+4,rect.width-16,rect.height-8),text,style);
        }
    }
}

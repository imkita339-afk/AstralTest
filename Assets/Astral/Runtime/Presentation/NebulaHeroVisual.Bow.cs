using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Astral
{
    // The bows in the hero's floating hands. Package: Resources/Bows (Tools/Blender/package_bows.py):
    // one mesh per bow in metres, origin at the grip, the arrow leaves toward +Z. The string is drawn here.
    public sealed partial class NebulaHeroVisual
    {
        [Serializable] sealed class BowModel { public string name; public int sheet; public float[] top,bottom; public float front; }
        [Serializable] sealed class BowPackage { public int version; public BowModel[] bows; }

        const int BowCount=7;
        // How far behind the resting string a full draw reaches.
        const float BowPull=.42f,BowScale=1.2f;
        static GameObject bowPrefab;static readonly Material[] bowMaterials=new Material[2];static BowPackage bowData;static bool bowLoaded;
        Transform bowHolder,bowArrow;
        Renderer bowArrowRenderer;
        readonly Transform[] bowModels=new Transform[BowCount];
        readonly Renderer[] bowLimbs=new Renderer[BowCount];
        readonly Vector3[] bowTops=new Vector3[BowCount],bowBottoms=new Vector3[BowCount];
        readonly float[] bowFronts=new float[BowCount];
        LineRenderer bowString,bowStringGlow,bowPreview,bowPreviewInner;
        EnemyVfxKit.Halo bowTip;
        WeaponMarkVfx weaponMark;
        readonly WeaponMarkVfx[] chaseMarkViews=new WeaponMarkVfx[BowRules.ChaseArrows];
        int bowShown=-1;
        float bowRaise,bowPull,bowTwang,bowRemoteDraw;

        internal static bool LoadBows()
        {
            if(bowLoaded) return bowPrefab;
            bowLoaded=true;
            var prefab=Resources.Load<GameObject>("Bows/Bows");
            bowMaterials[0]=Resources.Load<Material>("Bows/BowsA");bowMaterials[1]=Resources.Load<Material>("Bows/BowsB");
            var json=Resources.Load<TextAsset>("Bows/Bows.rig");
            bowData=json ? JsonUtility.FromJson<BowPackage>(json.text) : null;
            if(!prefab || !bowMaterials[0] || !bowMaterials[1] || bowData?.bows==null || bowData.bows.Length<BowCount)
            { Debug.LogError("Astral: missing bow package Resources/Bows.");return false; }
            foreach(var name in Enum.GetNames(typeof(BowStage)))
                if(!prefab.transform.Find(name) || !Array.Exists(bowData.bows,b=>b.name==name)) { Debug.LogError("Astral: bow package lacks "+name);return false; }
            bowPrefab=prefab;return true;
        }
        internal static GameObject BowModelFor(BowStage stage,out Material material)
        {
            material=null;if(!LoadBows()) return null;
            material=bowMaterials[Mathf.Clamp(Array.Find(bowData.bows,b=>b.name==stage.ToString()).sheet,0,1)];
            return bowPrefab.transform.Find(stage.ToString()).gameObject;
        }

        void BuildBows()
        {
            bowHolder=new GameObject("Equipped bow"){layer=2}.transform;
            bowHolder.SetParent(bodyRoot,false);bowHolder.localScale=Vector3.one*BowScale;
            for(int i=0;i<BowCount;i++)
            {
                var source=BowModelFor((BowStage)i,out var material);
                var model=Instantiate(source,bowHolder).transform;
                model.name=source.name;model.localPosition=Vector3.zero;model.localRotation=Quaternion.identity;model.localScale=Vector3.one;
                foreach(var part in model.GetComponentsInChildren<Transform>(true)) part.gameObject.layer=2;
                foreach(var renderer in model.GetComponentsInChildren<Renderer>(true))
                {
                    var materials=renderer.sharedMaterials;
                    for(int m=0;m<materials.Length;m++) materials[m]=material;
                    renderer.sharedMaterials=materials;renderer.shadowCastingMode=ShadowCastingMode.On;
                }
                var data=Array.Find(bowData.bows,b=>b.name==source.name);
                bowTops[i]=new Vector3(data.top[0],data.top[1],data.top[2]);bowBottoms[i]=new Vector3(data.bottom[0],data.bottom[1],data.bottom[2]);
                bowFronts[i]=data.front;
                bowModels[i]=model;bowLimbs[i]=model.GetComponentInChildren<MeshRenderer>();model.gameObject.SetActive(false);
            }
            bowString=EnemyVfxKit.Ribbon("Bow string",bowHolder,9);bowString.widthMultiplier=.016f;
            bowStringGlow=EnemyVfxKit.Ribbon("Bow string light",bowHolder,9);bowStringGlow.widthMultiplier=.05f;
            bowArrow=StarArrow.Create(bowHolder,Color.white);bowArrowRenderer=bowArrow.GetComponent<Renderer>();
            bowTip=new EnemyVfxKit.Halo("Arrow light",bowHolder);
        }

        void TickBowPresentation()
        {
            if(!Owner || Preview || !Owner.IsSpawned) return;
            TickWeaponMark();TickBowPreview();
            bool show=Owner.HasBow && Owner.Health.Value>0 && LoadBows();
            if(!show) { if(bowHolder && bowHolder.gameObject.activeSelf) bowHolder.gameObject.SetActive(false);return; }
            if(!bowHolder) BuildBows();
            if(!bowHolder.gameObject.activeSelf) bowHolder.gameObject.SetActive(true);
            int index=Mathf.Clamp((int)Owner.BowNode.Value,0,BowCount-1);
            if(bowShown!=index) { for(int i=0;i<BowCount;i++) bowModels[i].gameObject.SetActive(i==index);bowShown=index; }
            float dt=Time.deltaTime;
            bowRemoteDraw=Owner.BowDrawn.Value ? Mathf.Min(1,bowRemoteDraw+dt/Mathf.Max(.1f,Owner.GunInterval)) : 0;
            float draw=Owner.BowDrawing ? Owner.BowDraw : bowRemoteDraw;
            if(Owner.WellActive) draw=1;
            bool empty=Owner.GunReloading || Owner.GunAmmo.Value<=0;
            if(empty) draw=0;
            // The string follows the draw closely and snaps forward when released.
            bowPull=Mathf.MoveTowards(bowPull,draw,dt*(draw>bowPull ? 9 : 26));
            bowTwang=Mathf.MoveTowards(bowTwang,0,dt*4.5f);
            bool ready=draw>.01f || Owner.BowPlacing || Time.time-Owner.LastActionTime<.8f || Owner.IsOwner && Owner.FirearmRecentShot<.8f;
            bowRaise=Mathf.MoveTowards(bowRaise,ready ? 1 : 0,dt*(ready ? 9 : 3));
            Vector3 aim=Owner.transform.forward;
            var camera=Camera.main;
            if(Owner.IsOwner && camera && ready) aim=Vector3.Slerp(aim,camera.transform.forward,bowRaise);
            aim.y=Mathf.Clamp(aim.y,-.6f,.75f);
            Vector3 flat=Vector3.ProjectOnPlane(aim,Vector3.up);
            Quaternion yaw=Quaternion.LookRotation(flat.sqrMagnitude>.001f ? flat : Vector3.forward),facing=Quaternion.LookRotation(aim.sqrMagnitude>.001f ? aim : Vector3.forward,Vector3.up);
            float scale=Appearance.Scale;
            // Carry the bow across the hip. At full draw cant the limbs around the shooting axis.
            Vector3 low=new Vector3(.53f,-.09f,.27f),high=new Vector3(.43f,.16f,.56f);
            Vector3 grip=Vector3.Lerp(bodyRoot.TransformPoint(low),bodyRoot.position+yaw*high*scale,bowRaise);
            Quaternion carry=Quaternion.Slerp(bodyRoot.rotation*Quaternion.Euler(8,62,-14),facing*Quaternion.Euler(0,0,-23),bowRaise);
            grip+=carry*Vector3.forward*(.1f*bowTwang*bowTwang);
            bowHolder.SetPositionAndRotation(grip,carry*Quaternion.Euler(6*bowTwang*Mathf.Sin(Time.time*46),0,0));
            float lift=Owner.transform.position.y+.04f-bowLimbs[index].bounds.min.y;
            if(lift>0) bowHolder.position+=Vector3.up*lift;
            GripHand(1,bowHolder.position,bowHolder.up,bowHolder.right,Grip.Handle);

            Vector3 top=bowTops[index],bottom=bowBottoms[index],rest=Vector3.Lerp(bottom,top,Mathf.InverseLerp(bottom.y,top.y,0));
            // The arrow flies along the axis through the grip.
            float travel=BowPull*(1-.12f*Mathf.Clamp01(-rest.z));
            Vector3 nock=rest-Vector3.forward*(travel*bowPull);
            float shiver=bowTwang*.06f*Mathf.Sin(Time.time*95);
            Color tint=BowRules.Tint(Owner.BowNode.Value);
            for(int i=0;i<9;i++)
            {
                float t=i/8f;
                Vector3 p=t<.5f ? Vector3.Lerp(top,nock,t*2) : Vector3.Lerp(nock,bottom,t*2-1);
                p.z+=shiver*Mathf.Sin(t*Mathf.PI);
                p=bowHolder.TransformPoint(p);bowString.SetPosition(i,p);bowStringGlow.SetPosition(i,p);
            }
            BowVfx.Paint(bowString,Color.Lerp(tint,Color.white,.4f),.6f,.8f);
            BowVfx.Paint(bowStringGlow,tint,.08f+.35f*Mathf.Max(bowPull,bowTwang),.7f);
            bool nocked=!empty && (bowPull>.02f && draw>.01f);
            bowArrowRenderer.enabled=nocked;
            if(nocked)
            {
                GripHand(0,bowHolder.TransformPoint(nock),bowHolder.up,-bowHolder.right,Grip.String);
                // Deep bows need a longer shaft so that its point still clears the riser at full draw.
                float length=Mathf.Max(StarArrow.Length,bowFronts[index]-rest.z+travel+.10f);
                Vector3 tip=nock+Vector3.forward*length;
                bowArrow.localScale=new Vector3(1,1,length/StarArrow.Length);
                bowArrow.localPosition=tip;bowArrow.localRotation=Quaternion.identity;
                bool full=draw>=BowRules.FullDraw;
                float beat=full ? .85f+.25f*Mathf.Sin(Time.time*18) : 1;
                StarArrow.Light(bowArrowRenderer,tint,Mathf.Lerp(.3f,.85f,bowPull)*beat);
                bowTip.Show(bowHolder.TransformPoint(tip),Mathf.Lerp(.15f,full ? .46f : .3f,bowPull)*beat,Color.Lerp(tint,Color.white,.15f),Mathf.Lerp(.3f,.8f,bowPull));
            }
            else bowTip.Hide();
        }
        internal void BowLoose(float draw)
        {
            bowTwang=Mathf.Max(bowTwang,Mathf.Lerp(.35f,1,draw));bowPull=0;
        }

        void TickWeaponMark()
        {
            for(int i=0;i<chaseMarkViews.Length;i++)
            {
                if(i<Owner.ChaseMarks.Count && Owner.TryResolveMark(Owner.ChaseMarks[i],out var prey))
                {
                    if(chaseMarkViews[i]==null || !chaseMarkViews[i].Alive) chaseMarkViews[i]=new WeaponMarkVfx();
                    chaseMarkViews[i].Tick(prey,WeaponMarkKind.Chase,(float)(Owner.ChaseMarks[i].Ends-Owner.CombatTime),Owner.RoundTint(FirearmRound.ChaseArrow));
                }
                else chaseMarkViews[i]?.Hide();
            }
            var mark=Owner.MarkedEnemy.Value;
            if(mark.Kind==WeaponMarkKind.None || !Owner.TryMarkedEnemy(mark.Kind,out var enemy)) { weaponMark?.Hide();return; }
            if(weaponMark==null || !weaponMark.Alive) weaponMark=new WeaponMarkVfx();
            weaponMark.Tick(enemy,mark.Kind,(float)(mark.Ends-Owner.CombatTime),Owner.RoundTint(mark.Kind==WeaponMarkKind.Comet ? FirearmRound.MarkComet : FirearmRound.Arrow));
        }
        // Where the hail will fall, for the player who is placing it.
        void TickBowPreview()
        {
            bool placing=Owner.IsOwner && Owner.BowPlacing;
            if(!placing) { if(bowPreview) bowPreview.enabled=bowPreviewInner.enabled=false;return; }
            if(!bowPreview)
            {
                bowPreview=EnemyVfxKit.Ribbon("Bow placing",BowVfx.Root,48);bowPreviewInner=EnemyVfxKit.Ribbon("Bow placing inner",BowVfx.Root,48);
                bowPreview.widthMultiplier=.12f;bowPreviewInner.widthMultiplier=.05f;
            }
            var kind=BowRules.Zone(Owner.BowNode.Value);Color tint=BowRules.Tint(Owner.BowNode.Value);
            BowVfx.Outline(bowPreview,kind,Owner.BowPlace,Owner.BowPlaceFacing,1,.12f);BowVfx.Paint(bowPreview,tint,.95f);
            BowVfx.Outline(bowPreviewInner,kind,Owner.BowPlace,Owner.BowPlaceFacing,.55f+.35f*Mathf.Repeat(Time.time*.9f,1),.1f);
            BowVfx.Paint(bowPreviewInner,Color.Lerp(tint,Color.white,.4f),.8f*(1-Mathf.Repeat(Time.time*.9f,1)));
        }
        void DisposeBow()
        {
            foreach(var view in chaseMarkViews) view?.Destroy();
            weaponMark?.Destroy();bowTip?.Destroy();
            if(bowPreview) { Destroy(bowPreview.gameObject);Destroy(bowPreviewInner.gameObject); }
        }
    }
}

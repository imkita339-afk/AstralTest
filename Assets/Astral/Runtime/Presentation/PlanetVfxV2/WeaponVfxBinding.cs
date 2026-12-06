using UnityEngine;

namespace Astral
{
    internal enum HammerTrail : byte { None,Face,Blade,Slam,Plunge,Spin,Outbound,Return,FastReturn }
    // The caller supplies the already replicated state. This component never queries or changes combat.
    [DefaultExecutionOrder(100)]
    public sealed class WeaponVfxBinding : MonoBehaviour
    {
        Transform anchor;
        AstralPlayer owner;
        VfxMatter.VfxStrip[] feeds,wakes;
        VfxMatter.VfxPart[][] grains;
        VfxMatter.VfxPart coreFlash;
        struct TrailPoint { public Vector3 Position,Across;public float Time;public double ServerTime; }
        readonly TrailPoint[] samples=new TrailPoint[80];
        int first,count,sequence=-1,leg;
        HammerTrail stroke,ink;
        float charge,readyAt;
        bool ready,charging;
        public void Initialize(Transform source,AstralPlayer player)
        {
            anchor=source;owner=player;
            feeds=new VfxMatter.VfxStrip[3];wakes=new VfxMatter.VfxStrip[2];grains=new VfxMatter.VfxPart[3][];
            for(int i=0;i<3;i++)
            {
                feeds[i]=VfxMatter.Strip(transform,"Charge / matter feed "+i,25,1);
                grains[i]=VfxMatter.ShapeParts("mineral-chip",transform,"Charge / suspended grain "+i);
            }
            for(int i=0;i<2;i++) wakes[i]=VfxMatter.Strip(transform,"Hammer / swept ribbon "+i,samples.Length,i==0 ? 1 : 0);
            coreFlash=VfxMatter.Sheet(transform,"Charge / ready core");
        }
        public void SetCharge(float progress,bool full,bool active)
        {
            charge=Mathf.Clamp01(progress);if(full && !ready) readyAt=Time.time;ready=full;charging=active;
        }
        internal void Stroke(HammerTrail style,Vector3 point,Vector3 across,int action,int ricochet)
        {
            if(style==HammerTrail.None) return;
            bool cut=sequence!=action || leg!=ricochet || stroke!=style;
            sequence=action;leg=ricochet;stroke=style;
            if(cut) count=0;
            ink=style;
            if(count>0)
            {
                float distance=(point-samples[first].Position).sqrMagnitude;
                if(distance<.00001f) return;
                if(distance>25) count=0;
            }
            float now=Time.time;
            // Keep the newest tip live while bounding sampling density on high-refresh displays.
            if(count==0 || Mathf.FloorToInt(now*96)!=Mathf.FloorToInt(samples[first].Time*96))
            {
                first=(first+samples.Length-1)%samples.Length;
                count=Mathf.Min(count+1,samples.Length);
            }
            samples[first]=new TrailPoint{Position=point,Across=across,Time=now,ServerTime=owner ? owner.CombatTime : Time.timeAsDouble};
        }
        internal bool TryCutAt(double at,int action,out Vector3 face,out Vector3 tangent)
        {
            face=tangent=Vector3.zero;
            if(sequence!=action || count<2 || at>samples[first].ServerTime+.045) return false;
            for(int i=1;i<count;i++)
            {
                var older=samples[(first+i)%samples.Length];if(at<older.ServerTime) continue;
                var newer=samples[(first+i-1)%samples.Length];if(newer.ServerTime<=older.ServerTime) continue;
                face=Vector3.Lerp(older.Position,newer.Position,(float)((at-older.ServerTime)/(newer.ServerTime-older.ServerTime)));
                tangent=(newer.Position-older.Position).normalized;return tangent.sqrMagnitude>.5f;
            }
            return false;
        }
        void LateUpdate()
        {
            if(!anchor) { Destroy(gameObject);return; }
            if(owner && (!owner.IsSpawned || owner.Health.Value<=0))
            {
                foreach(var f in feeds) f.Visible(false);foreach(var w in wakes) w.Visible(false);
                foreach(var group in grains) foreach(var grain in group) grain.Visible(false);coreFlash.Visible(false);count=0;return;
            }
            Vector3 p=anchor.position;transform.SetPositionAndRotation(p,Quaternion.identity);
            Vector3 scale=anchor.lossyScale;transform.localScale=new Vector3(1/Mathf.Max(.001f,Mathf.Abs(scale.x)),1/Mathf.Max(.001f,Mathf.Abs(scale.y)),1/Mathf.Max(.001f,Mathf.Abs(scale.z)));
            bool reduced=PlanetVfxStyle.Reduced;float opacity=PlanetVfxStyle.Opacity(owner),phase=reduced ? 0 : Time.time;
            Color color=ready ? new Color(1,.82f,.50f,opacity) : new Color(.61f,.42f,.83f,opacity);
            for(int i=0;i<feeds.Length;i++)
            {
                if(!charging) { feeds[i].Visible(false);foreach(var grain in grains[i]) grain.Visible(false);continue; }
                float angle=i*Mathf.PI*2/3+(reduced ? 0 : phase*.5f),r=Mathf.Lerp(.72f,.30f,charge);
                for(int j=0;j<feeds[i].Count;j++)
                {
                    float s=j/(float)(feeds[i].Count-1),a=angle+s*1.1f;
                    Vector3 radial=VfxMotion.Radial(a);Vector3 pos=p+radial*r*(1-s)+Vector3.up*Mathf.Sin(s*Mathf.PI)*.18f;
                    feeds[i].Point(j,pos,Vector3.up*.075f*Mathf.Sin(s*Mathf.PI),Mathf.Sin(s*Mathf.PI));
                }
                feeds[i].Upload(color,(.3f+charge*.6f)*(reduced ? .5f : 1),i*3.4f);
                foreach(var grain in grains[i])
                {
                    grain.Pose(p+VfxMotion.Radial(angle)*r,Quaternion.Euler(i*37,phase*20,i*21),Vector3.one*(ready ? .23f : .16f));
                    grain.Set(ready ? new Color(.67f,.57f,.37f,opacity) : new Color(.21f,.13f,.29f,opacity),.8f,ready ? .3f : .06f);
                }
            }
            float flash=ready ? .28f+(reduced ? 0 : Mathf.Clamp01(1-(Time.time-readyAt)/.16f)*.7f) : charge*.12f;
            coreFlash.Pose(p,VfxMotion.FaceCamera(p),Vector3.one*(ready ? .85f : .55f));coreFlash.Set(color,charging ? flash : 0,.4f);
            DrawStroke(reduced,opacity);
        }
        void DrawStroke(bool reduced,float opacity)
        {
            bool blade=ink==HammerTrail.Blade || ink==HammerTrail.Spin;
            bool amber=blade || ink==HammerTrail.Return || ink==HammerTrail.FastReturn;
            float life=reduced ? .095f : ink==HammerTrail.FastReturn ? .42f : .60f;
            while(count>0 && Time.time-samples[(first+count-1)%samples.Length].Time>=life) count--;
            float width=blade ? .52f : ink==HammerTrail.Plunge ? .46f : .38f;
            for(int i=0;i<wakes.Length;i++)
            {
                var ribbon=wakes[i];
                if(count<2 || reduced && i>0) { ribbon.Visible(false);continue; }
                for(int j=0;j<ribbon.Count;j++)
                {
                    // Use the full UV range even when a slow frame leaves only a few real samples.
                    float index=j*(count-1f)/(ribbon.Count-1);
                    int k=Mathf.FloorToInt(index);float f=index-k;
                    var a=samples[(first+k)%samples.Length];var b=samples[(first+Mathf.Min(k+1,count-1))%samples.Length];
                    float fade=Mathf.Clamp01(1-(Time.time-Mathf.Lerp(a.Time,b.Time,f))/life);
                    float w=width*(i==0 ? .42f : 1)*(.25f+.75f*fade)*(reduced ? .65f : 1);
                    ribbon.Point(j,Vector3.Lerp(a.Position,b.Position,f),Vector3.Lerp(a.Across,b.Across,f)*w,fade);
                }
                Color tint=i==0 ? (amber ? new Color(1,.78f,.40f) : new Color(.86f,.68f,1)) : new Color(.40f,.21f,.63f);
                if(owner && owner.HasVibrationHammer)
                {
                    var resonance=WeaponSwingVfx.ResonanceTint(owner.HammerTechnique.Value);
                    tint=i==0 ? Color.Lerp(resonance,new Color(1,.91f,.75f),.42f) : resonance*.64f;
                }
                tint.a=opacity;
                ribbon.Upload(tint,i==0 ? 1 : .78f,i);
            }
        }
        void OnEnable() { count=0;stroke=HammerTrail.None; }
    }
}

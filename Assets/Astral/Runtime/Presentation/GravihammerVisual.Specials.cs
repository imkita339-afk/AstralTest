using System;
using UnityEngine;

namespace Astral
{
    public sealed partial class GravihammerVisual
    {
        const float SpinSpeed=700;
        readonly LineRenderer[] sweepRibbons=new LineRenderer[3];
        static Mesh plateMesh;
        static readonly int GuardParams=Shader.PropertyToID("_Guard");
        MeshRenderer carapaceShell;
        MaterialPropertyBlock plateProperties;
        double lastGuardUntil;
        float lastGuardHealth,guardResponseAt;

        static Mesh CarapacePlates()
        {
            if(plateMesh) return plateMesh;
            var vertices=new Vector3[18];var uv=new Vector2[18];var triangles=new int[36];
            for(int i=0;i<3;i++)
            {
                for(int j=0;j<3;j++)
                {
                    float a=(i*120+(j-1)*53)*Mathf.Deg2Rad;
                    var radial=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a));
                    int v=i*6+j*2;
                    vertices[v]=radial*.71f+Vector3.up*.39f;
                    vertices[v+1]=radial*(j==1 ? .86f : .76f)+Vector3.up*1.83f;
                    uv[v]=new Vector2(j*.5f,0);uv[v+1]=new Vector2(j*.5f,1);
                    if(j==2) continue;
                    int n=i*12+j*6;
                    triangles[n]=v;triangles[n+1]=v+1;triangles[n+2]=v+2;
                    triangles[n+3]=v+2;triangles[n+4]=v+1;triangles[n+5]=v+3;
                }
            }
            plateMesh=new Mesh{name="Carapace / folded plates",hideFlags=HideFlags.HideAndDontSave};
            plateMesh.vertices=vertices;plateMesh.uv=uv;plateMesh.triangles=triangles;
            plateMesh.RecalculateBounds();plateMesh.UploadMeshData(true);return plateMesh;
        }

        void DrawCarapace(bool active)
        {
            if(!carapaceShell)
            {
                if(!active) return;
                var shell=new GameObject("Carapace shield"){layer=2};shell.transform.SetParent(owner.transform,false);
                shell.AddComponent<MeshFilter>().sharedMesh=CarapacePlates();
                carapaceShell=shell.AddComponent<MeshRenderer>();
                carapaceShell.sharedMaterial=WeaponSwingVfx.HammerMaterial(WeaponSwingVfx.HammerLayer.Shield);
                carapaceShell.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;carapaceShell.receiveShadows=false;
                plateProperties=new MaterialPropertyBlock();
            }
            carapaceShell.enabled=active;
            if(!active) { lastGuardHealth=0;lastGuardUntil=0;return; }
            var guard=owner.Carapace.Value;
            if(lastGuardUntil!=guard.Until || lastGuardHealth>guard.Health)
                guardResponseAt=Time.time;
            lastGuardUntil=guard.Until;lastGuardHealth=guard.Health;
            bool reduced=PlanetVfxStyle.Reduced;
            float response=Mathf.Clamp01(1-(Time.time-guardResponseAt)/.32f);
            float fade=Mathf.Clamp01((float)(guard.Until-owner.CombatTime)*5);
            float strength=Mathf.Clamp01(guard.Health/(owner.HammerSpec.CarapaceBase+owner.HammerSpec.CarapacePerEnemy*3));
            plateProperties.SetVector(GuardParams,new Vector4(reduced ? 0 : response,strength,reduced ? 0 : 1,PlanetVfxStyle.Opacity(owner)*fade));
            carapaceShell.SetPropertyBlock(plateProperties);
        }
        void OnDestroy() { if(carapaceShell) Destroy(carapaceShell.gameObject); }
        internal bool GroundPlanted { get; private set; }
        GravihammerWorldVisual contactEffects;
        int plantSequence=-1;
        double plantBegan;
        Quaternion wingSpinOffset,wingCatchOffset;
        bool catchingWings;
        static float Ease(float t) => Mathf.SmoothStep(0,1,t);
        static GripPose Raised => new GripPose(new Vector3(.60f,.67f,.17f),Quaternion.Euler(-42,12,-18),
            new Vector3(-13,-16,9),new Vector3(-.065f,-.065f,-.06f));
        static GripPose Raise(GripPose rest,float charge)
        {
            var lift=new GripPose(new Vector3(.71f,.19f,.42f),Quaternion.Euler(-47,-12,-37),
                new Vector3(8,-21,11),new Vector3(-.09f,-.12f,-.025f));
            return charge<.38f ? GripPose.Blend(rest,lift,Ease(charge/.38f)) : GripPose.Blend(lift,Raised,Ease((charge-.38f)/.62f));
        }

        GripPose Slam(HammerState state,double now,GripPose rest,ref HammerTrail trail)
        {
            bool plunge=state.Action==HammerAction.Falling;
            float age=(float)(now-state.Began);
            Vector3 point,normal;
            if(state.Resolved) { point=state.GroundContact;normal=state.GroundNormal; }
            else point=AstralPlayer.HammerStrikeSurface(owner.transform.position,state.Aim,out normal);
            // In mid-air the face leads the descending body. It plants at the server's
            // actual supported point only on the landing frame, even on a short drop.
            if(plunge && !state.Resolved) point.y=Mathf.Max(point.y,owner.transform.position.y);
            Vector3 down=Quaternion.Inverse(frame)*(normal.sqrMagnitude>.01f ? -normal : Vector3.down);
            Vector3 shaft=Vector3.ProjectOnPlane(new Vector3(.45f,0,.89f),down).normalized;
            var planted=new GripPose(Vector3.zero,Quaternion.LookRotation(Vector3.Cross(down,shaft),shaft),
                new Vector3(plunge ? 28 : 23,7,-6),new Vector3(.035f,plunge ? -.18f : -.13f,.12f));
            planted=WithAnchor(planted,Face(1),AimLocal(point));
            float drive=plunge ? Mathf.Clamp01(Mathf.Max(age/.20f,(state.Origin.y-owner.transform.position.y)/1.25f)) :
                Mathf.Clamp01(age/(float)Math.Max(.001,state.HitAt-state.Began));
            if((plunge && !state.Resolved) || (!plunge && now<state.HitAt))
            {
                var loaded=Raised;loaded.Weapon=Quaternion.Euler(-62,17,-18);loaded.Grip+=new Vector3(0,.035f,.055f);
                float brace=plunge ? .22f : .22f/(.22f+.78f*HammerLightMotion.StrikeDuration);
                if(drive<brace) return GripPose.Blend(Raised,loaded,Ease(drive/brace));
                float release=(drive-brace)/(1-brace);
                if(release>.26f) trail=plunge ? HammerTrail.Plunge : HammerTrail.Slam;
                return GripPose.Blend(loaded,planted,release*release);
            }
            if(!state.Resolved || now<state.HitAt) return planted;
            if(plantSequence!=state.Sequence)
            {
                // A long frame or a delayed network update can span the entire plant.
                // Give the face and the confirmed dust one rendered contact before lifting.
                if(!contactEffects) contactEffects=owner.GetComponent<GravihammerWorldVisual>();
                if(normal.sqrMagnitude>.01f && (!contactEffects || contactEffects.GroundSequence!=state.Sequence)
                    && now-state.HitAt<GravihammerWorldVisual.GroundConfirmationWindow) return planted;
                plantSequence=state.Sequence;plantBegan=now;
            }
            float after=(float)(now-plantBegan);
            const float plant=.075f;
            if(after<=plant) { GroundPlanted=true;return planted; }
            float recovery=(float)Math.Max(.01,state.Ends-plantBegan-plant);
            float t=Mathf.Clamp01((after-plant)/recovery);
            var lift=planted;lift.Grip+=new Vector3(.06f,.14f,-.12f);
            lift.Weapon=Quaternion.AngleAxis(-18,Vector3.right)*planted.Weapon;
            return t<.32f ? GripPose.Blend(planted,lift,Ease(t/.32f)) : GripPose.Blend(lift,rest,Ease((t-.32f)/.68f));
        }

        GripPose Sweep(HammerState state,double now,GripPose rest,ref HammerTrail trail)
        {
            float age=Mathf.Max(0,(float)(now-state.Began));
            bool spin=state.Action==HammerAction.Spin;
            float aimTurn,engage,recover=0;
            if(spin)
            {
                const float ramp=.22f;
                engage=Ease(age/ramp);
                aimTurn=-75+SpinSpeed*(age<ramp ? age*age/(2*ramp) : age-ramp*.5f);
            }
            else
            {
                float wind=(float)(state.HitAt-state.Began),drive=wind*.77f*HammerLightMotion.StrikeDuration/(.23f+.77f*HammerLightMotion.StrikeDuration),follow=drive*(200f/160f);
                engage=Ease(age/(wind*.28f));
                float toHit=Mathf.Clamp01((age-wind+drive)/drive);
                float after=Mathf.Clamp01((age-wind)/follow);
                aimTurn=-75+160*toHit*toHit+200*(2*after-after*after);
                recover=Ease((age-wind-follow)/(float)Math.Max(.01,state.Ends-state.HitAt-follow));
            }
            Quaternion turn=Quaternion.AngleAxis(aimTurn,Vector3.up);
            var sweep=new GripPose(turn*new Vector3(.10f,.12f,.76f),turn*Quaternion.Euler(78,0,-7),
                Vector3.zero,turn*new Vector3(0,-.105f,-.085f));
            sweep.Body=Quaternion.AngleAxis(aimTurn-17,Vector3.up)*Quaternion.Euler(11,0,-8);
            if(engage>.45f && recover<.08f) trail=spin ? HammerTrail.Spin : HammerTrail.Blade;
            if(trail!=HammerTrail.None) DrawSweepRibbons(aimTurn,engage*(1-recover));
            else HideSweepRibbons();
            return GripPose.Blend(GripPose.Blend(Raised,sweep,engage),rest,recover);
        }

        void HideSweepRibbons()
        {
            foreach(var ribbon in sweepRibbons) if(ribbon) ribbon.enabled=false;
        }

        void DrawSweepRibbons(float turn,float strength)
        {
            bool reduced=PlanetVfxStyle.Reduced;
            float opacity=PlanetVfxStyle.Opacity(owner)*strength;
            Vector3 center=owner.transform.position+Vector3.up*.92f;
            float radius=owner.AxeSweepRadius;
            for(int i=0;i<sweepRibbons.Length;i++)
            {
                var ribbon=sweepRibbons[i];
                if(reduced && i>0) { if(ribbon) ribbon.enabled=false;continue; }
                if(!ribbon)
                {
                    ribbon=sweepRibbons[i]=EnemyVfxKit.Ribbon("Axe sweep "+i,transform,36);
                    ribbon.widthCurve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.42f,.78f),new Keyframe(.72f,1),new Keyframe(1,0));
                }
                ribbon.enabled=true;
                ribbon.widthMultiplier=(i==0 ? 1.12f : i==1 ? .76f : .17f)*(reduced ? .55f : 1);
                ribbon.startColor=new Color(.85f,.045f,.025f,.28f*opacity);
                ribbon.endColor=new Color(1,i==2 ? .56f : .21f,.075f,(reduced ? .48f : .85f)*opacity);
                for(int k=0;k<ribbon.positionCount;k++)
                {
                    float t=k/(ribbon.positionCount-1f);
                    float angle=(turn+i*125-(1-t)*(i==0 ? 185 : 132))*Mathf.Deg2Rad;
                    float reach=radius*(i==0 ? Mathf.Lerp(.27f,1,t) : i==1 ? Mathf.Lerp(.20f,.83f,t) : Mathf.Lerp(.68f,.97f,t));
                    Vector3 offset=new Vector3(Mathf.Sin(angle)*reach,Mathf.Sin(t*Mathf.PI)*.34f+(i-1)*.14f,Mathf.Cos(angle)*reach);
                    ribbon.SetPosition(k,center+frame*offset);
                }
            }
        }

        GripPose Throw(HammerState state,double now,GripPose rest,ref HammerTrail trail)
        {
            double launch=state.Began+owner.HammerSpec.ChargeWindup; // Launched is reused for ricochet legs.
            float flightAge=(float)(now-launch);
            var release=new GripPose(Vector3.zero,Quaternion.Euler(83,0,62),
                new Vector3(15,25,-8),new Vector3(-.05f,-.07f,.10f));
            if(flightAge<0 && !state.Returning && state.Ricochets==0 && !state.Resolved)
            {
                float t=Mathf.Clamp01((float)((now-state.Began)/(launch-state.Began)));
                release=WithAnchor(release,flightCenter,AimLocal(state.Origin));
                if(t>.55f) trail=HammerTrail.Face;
                return GripPose.Blend(Raised,release,t*t);
            }
            var catchPose=rest;
            catchPose.Weapon=Quaternion.AngleAxis(-24,Vector3.forward)*rest.Weapon;
            catchPose.Body=Quaternion.Euler(-9,-14,8);
            Vector3 catchCenter=owner.HammerCatchPoint;
            if(state.Resolved)
            {
                float t=Mathf.Clamp01(1-(float)(state.Ends-now)/.18f);
                Vector3 caught=(state.Projectile-catchCenter).sqrMagnitude<1 ? state.Projectile : catchCenter;
                catchPose=WithAnchor(catchPose,flightCenter,AimLocal(caught));
                return GripPose.Blend(catchPose,rest,Ease(t));
            }
            Holding=false;
            trail=state.Returning ? (state.Exploded ? HammerTrail.FastReturn : HammerTrail.Return) : HammerTrail.Outbound;
            // Both hands finish the release, open, then reach for the incoming haft.
            var palms=WithAnchor(release,flightCenter,new Vector3(0,.28f,0));
            float open=Ease(flightAge/.23f);
            Vector3 lead=Vector3.Lerp(palms.Grip,new Vector3(.75f,.07f,.40f),open);
            Vector3 support=Vector3.Lerp(AimLocal(emptySupport),new Vector3(-.60f,-.12f,.32f),open);
            var airborne=GripPose.Blend(release,rest,open);
            Quaternion spinning=release.Weapon*Quaternion.AngleAxis(flightAge*740,Vector3.forward);
            airborne.Weapon=wingSpinOffset*spinning;
            if(state.Returning)
            {
                float reach=1-Ease((Vector3.Distance(state.Projectile,catchCenter)-.5f)/1.7f);
                if(reach>0)
                {
                    // A continually spinning start can change shortest arcs halfway through the catch.
                    // Capture the entry orientation relative to the hand so either can keep moving.
                    if(!catchingWings) wingCatchOffset=Quaternion.Inverse(catchPose.Weapon)*airborne.Weapon;
                    catchingWings=true;
                    airborne.Weapon=catchPose.Weapon*Quaternion.Slerp(wingCatchOffset,Quaternion.identity,reach);
                }
                else if(catchingWings)
                {
                    airborne.Weapon=catchPose.Weapon*wingCatchOffset;
                    wingSpinOffset=airborne.Weapon*Quaternion.Inverse(spinning);
                    catchingWings=false;
                }
                catchPose=WithAnchor(catchPose,flightCenter,AimLocal(Vector3.MoveTowards(catchCenter,state.Projectile,.48f)));
                lead=Vector3.Lerp(lead,catchPose.Grip,reach);
            }
            emptyLead=pivot+frame*(lead*carrierScale);emptySupport=pivot+frame*(support*carrierScale);
            // Projectile already includes swept collisions, ricochet corners and blocked returns.
            return WithAnchor(airborne,flightCenter,AimLocal(state.Projectile));
        }
    }
}

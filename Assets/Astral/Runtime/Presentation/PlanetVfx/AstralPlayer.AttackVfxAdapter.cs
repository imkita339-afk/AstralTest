using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        // Call only after the existing attack has been accepted by the server.
        // No input, damage, resource, cooldown or target-selection logic lives here.
        internal void PresentNonHammerAttack(Vector3 origin,Vector3 direction,float range,float arc,bool alternate,WeaponTechnique technique)
        {
            if(!IsServer || Form.Value==WeaponForm.Heavy) return;
            NonHammerAttackVfxClientRpc(origin,direction,range,arc,alternate,(byte)technique,(byte)Form.Value);
        }
        internal void PresentNonHammerContact(Vector3 origin,Vector3 point,WeaponTechnique technique,WeaponContact struck,bool first)
        {
            if(!IsServer || Form.Value==WeaponForm.Heavy) return;
            NonHammerContactVfxClientRpc(origin,point,(byte)technique,Form.Value==WeaponForm.Emitter,struck,first);
        }
        [ClientRpc] void NonHammerAttackVfxClientRpc(Vector3 origin,Vector3 direction,float range,float arc,bool alternate,byte technique,byte form)
        {
            GameplayAudio.Play((WeaponForm)form==WeaponForm.Emitter ? GameSound.Pulse : GameSound.Swing,NetworkObjectId,origin,IsOwner);
            if(heroVisual) heroVisual.WeaponGesture(direction,(WeaponForm)form==WeaponForm.Emitter ? -3.5f : 12,.22f);
            NonHammerAttackVfx.Play(this,origin,direction,range,arc,alternate,(WeaponTechnique)technique,(WeaponForm)form);
            var shape=(WeaponForm)form;
            if(shape!=WeaponForm.Emitter)
            {
                // Stardust and wind across the actual swing arc of the accepted attack.
                Color swing=Color.Lerp(AttackImpactVfx.WeaponTint(shape),NonHammerAttackVfx.Tint((WeaponTechnique)technique),.35f);
                float reach=Mathf.Min(range,2.4f),sweep=Mathf.Clamp(arc,15,180),opacity=PlanetVfxStyle.Opacity(this);
                WeaponSwingVfx.Arc(origin,direction,reach,sweep,false,swing,alternate ? 1.35f : 1,opacity);
                if(shape==WeaponForm.Twin || (alternate && shape!=WeaponForm.Aegis)) WeaponSwingVfx.Arc(origin,direction,reach*.9f,sweep,true,swing,.8f,opacity);
            }
        }
        [ClientRpc] void NonHammerContactVfxClientRpc(Vector3 origin,Vector3 point,byte technique,bool beam,WeaponContact struck,bool first)
        {
            if(first) GameplayAudio.Play(GameSound.Hit,NetworkObjectId,point,IsOwner);
            ShowWeaponContact(struck,origin,point-origin,first,false);
            Color color=NonHammerAttackVfx.Tint((WeaponTechnique)technique);color.a=PlanetVfxStyle.Opacity(this);
            PlanetContactVfx.Play(point,origin-point,color,.38f,false,transform);
            if(beam) NonHammerAttackVfx.Beam(this,origin,point,color);
        }
    }

    // The gameplay attack is already accepted when this starts. Contacts remain immediate.
    sealed class NonHammerAttackVfx : MonoBehaviour
    {
        AstralPlayer owner;
        VfxMatter.VfxStrip[] strokes;
        VfxMatter.VfxPart flare;
        VfxMatter.VfxPart[][] fragments;
        Vector3 origin,direction,beamEnd;
        Color tint;
        float born,life,range,arc;
        int floor;
        WeaponForm form;
        bool alternate,beam;
        public static Color Tint(WeaponTechnique technique)
            => technique==WeaponTechnique.Decay ? new Color(.78f,.84f,.39f) : technique==WeaponTechnique.Focus ? new Color(.79f,.72f,1) : new Color(.91f,.62f,.34f);
        static NonHammerAttackVfx Create(AstralPlayer owner,Vector3 point,Color tint)
        {
            var go=new GameObject("Attack v2 / material gesture"){layer=2};go.transform.SetParent(owner.transform,false);go.transform.SetPositionAndRotation(point,Quaternion.identity);
            var e=go.AddComponent<NonHammerAttackVfx>();e.owner=owner;e.origin=point;e.tint=tint;e.born=Time.time;
            e.floor=RunDirector.Instance ? RunDirector.Instance.Floor.Value.Revision : -1;
            e.strokes=new VfxMatter.VfxStrip[4];
            for(int i=0;i<4;i++) e.strokes[i]=VfxMatter.Strip(go.transform,"Weapon / torn comet ribbon "+i,33,i%2==0 ? 1 : 0);
            e.flare=VfxMatter.Sheet(go.transform,"Weapon / aperture flash");
            e.fragments=new VfxMatter.VfxPart[PlanetVfxStyle.Reduced ? 2 : 6][];
            for(int i=0;i<e.fragments.Length;i++) e.fragments[i]=VfxMatter.ShapeParts("mineral-chip",go.transform,"Weapon / mineral wake "+i);
            return e;
        }
        public static void Beam(AstralPlayer owner,Vector3 origin,Vector3 point,Color tint)
        {
            var e=Create(owner,origin,tint);e.beam=true;e.beamEnd=point;e.direction=(point-origin).normalized;e.life=.16f;e.Draw();
        }
        public static void Play(AstralPlayer owner,Vector3 origin,Vector3 direction,float range,float arc,bool alternate,WeaponTechnique technique,WeaponForm form)
        {
            Color tint=Tint(technique);tint.a=PlanetVfxStyle.Opacity(owner);
            var e=Create(owner,origin,tint);e.direction=direction.sqrMagnitude>.001f ? direction.normalized : Vector3.forward;
            e.range=Mathf.Min(range,form==WeaponForm.Emitter ? .85f : 2.4f);e.arc=Mathf.Clamp(arc,15,180);e.alternate=alternate;e.form=form;
            e.life=PlanetVfxStyle.Reduced ? .18f : form==WeaponForm.Emitter ? .26f : alternate ? .54f : .46f;
            if(form==WeaponForm.Emitter)
            {
                e.beam=true;e.beamEnd=origin+e.direction*e.range;
                if(Physics.Raycast(origin,e.direction,out var hit,e.range,~(1<<2),QueryTriggerInteraction.Ignore)) e.beamEnd=hit.point;
            }
            e.Draw();
        }
        void Update()
        {
            if(!owner || !owner.IsSpawned || owner.Health.Value<=0 || Time.time-born>life || (RunDirector.Instance && floor!=RunDirector.Instance.Floor.Value.Revision)) { Destroy(gameObject);return; }
            Draw();
        }
        void Draw()
        {
            transform.SetPositionAndRotation(origin,Quaternion.identity);
            float t=Mathf.Clamp01((Time.time-born)/Mathf.Max(.01f,life)),fade=Mathf.Pow(1-t,1.6f);
            bool reduced=PlanetVfxStyle.Reduced;
            Vector3 forward=direction;forward.y=beam ? direction.y : 0;if(forward.sqrMagnitude<.001f) forward=Vector3.forward;forward.Normalize();
            Vector3 side=Vector3.Cross(Vector3.up,forward).normalized;if(side.sqrMagnitude<.01f) side=Vector3.right;
            if(beam)
            {
                Vector3 cameraSide=Vector3.Cross(forward,Camera.main ? Camera.main.transform.position-origin : Vector3.up).normalized;
                if(cameraSide.sqrMagnitude<.01f) cameraSide=side;
                for(int i=0;i<strokes.Length;i++)
                {
                    for(int j=0;j<strokes[i].Count;j++)
                    {
                        float s=j/(float)(strokes[i].Count-1),edge=Mathf.Sin(s*Mathf.PI);
                        Vector3 p=Vector3.Lerp(origin,beamEnd,s)+cameraSide*(i>1 ? Mathf.Sin(s*14+i)*.045f*edge : 0);
                        float width=i==0 ? .065f : i==1 ? .15f : .025f;
                        strokes[i].Point(j,p,cameraSide*width*(.5f+edge*.5f),1-s*.25f);
                    }
                    Color c=i==0 ? Color.Lerp(tint,Color.white,.65f) : tint;c.a=tint.a;
                    strokes[i].Upload(c,fade*(i==1 ? .48f : .9f),i*3);
                    if(reduced && i>0) strokes[i].Visible(false);
                }
                Vector3 muzzle=origin+forward*.12f;flare.Pose(muzzle,VfxMotion.FaceCamera(muzzle),Vector3.one*.65f);flare.Set(tint,Mathf.Clamp01(1-t*3));
                foreach(var parts in fragments) foreach(var part in parts) part.Visible(false);
                return;
            }
            flare.Visible(false);
            for(int i=0;i<strokes.Length;i++)
            {
                bool second=i>=2;float sign=second ? -1 : 1;
                bool showSecond=form==WeaponForm.Twin || (alternate && form!=WeaponForm.Aegis);
                if(second && !showSecond || reduced && i%2==1) { strokes[i].Visible(false);continue; }
                for(int j=0;j<strokes[i].Count;j++)
                {
                    float s=j/(float)(strokes[i].Count-1);
                    float sweep=reduced ? s : Mathf.Lerp(.28f*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.50f,1,t)),Mathf.SmoothStep(.20f,1,Mathf.Clamp01(t/.28f)),s);
                    float angle=(-arc*.5f+sweep*arc)*Mathf.Deg2Rad*sign;
                    Vector3 radial=forward*Mathf.Cos(angle)+side*Mathf.Sin(angle);
                    float taper=Mathf.Pow(Mathf.Max(0,Mathf.Sin(s*Mathf.PI)),.7f),width=(i%2==0 ? .28f : .46f)*taper*(alternate ? 1.2f : 1);
                    float r=range*(i%2==0 ? .92f : .83f);
                    Vector3 p=origin+radial*r+Vector3.up*(form==WeaponForm.Aegis ? -.15f+taper*.16f : sign*(s-.5f)*.45f);
                    Vector3 spread=form==WeaponForm.Aegis ? Vector3.up*width*.8f : radial*width;
                    strokes[i].Point(j,p,spread,taper);
                }
                Color lip=i%2==0 ? Color.Lerp(tint,Color.white,.38f) : tint;lip.a=tint.a;
                strokes[i].Upload(lip,fade*(i%2==0 ? .98f : .58f),i*2.7f);
            }
            for(int i=0;i<fragments.Length;i++)
            {
                float s=(i+.5f)/fragments.Length,a=(-arc*.5f+s*arc)*Mathf.Deg2Rad;
                Vector3 radial=forward*Mathf.Cos(a)+side*Mathf.Sin(a);
                Vector3 p=origin+radial*range*(.87f+(reduced ? 0 : t*.1f))+Vector3.up*(reduced ? 0 : Mathf.Sin(t*Mathf.PI)*.25f);
                foreach(var part in fragments[i])
                {
                    part.Pose(p,Quaternion.Euler(i*33+(reduced ? 0 : t*200),i*87,i*27),new Vector3(.17f,.42f,.16f));
                    Color dust=Color.Lerp(new Color(.18f,.12f,.24f,tint.a),tint,.35f);dust.a=tint.a;part.Set(dust,fade,.08f);
                    if(reduced) part.Visible(false);
                }
            }
        }
    }
}

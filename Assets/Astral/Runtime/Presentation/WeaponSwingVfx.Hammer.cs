using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    internal static partial class WeaponSwingVfx
    {
        internal enum HammerLayer { Contact,Pressure,Fracture,GroundCracks,Shard,Shield }
        static readonly Material[] hammerMaterials=new Material[(int)HammerLayer.Shield+1];
        static readonly ParticleSystem[] hammerEmitters=new ParticleSystem[(int)HammerLayer.Shard+1];
        static readonly List<ParticleSystemVertexStream> impactStreams=new List<ParticleSystemVertexStream> {
            ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV,
            ParticleSystemVertexStream.AgePercent,ParticleSystemVertexStream.StableRandomX
        };
        static Texture2D irritationIcon;
        internal static Texture2D IrritationIcon => irritationIcon ? irritationIcon : irritationIcon=Resources.Load<Texture2D>("UI/IrritationCharge");

        internal static Color ResonanceTint(HammerMastery mastery) => mastery switch {
            HammerMastery.Irritation => new Color(1,.24f,.18f),
            HammerMastery.Carapace => new Color(.22f,.93f,.79f),
            _ => new Color(.69f,.42f,1)
        };

        internal static Material HammerMaterial(HammerLayer layer)
        {
            ref var material=ref hammerMaterials[(int)layer];
            if(material) return material;
            material=new Material(Resources.Load<Shader>("PlanetVfxV2/HammerImpact"))
                {name="Hammer / "+layer,hideFlags=HideFlags.HideAndDontSave};
            material.SetFloat("_Layer",(float)layer);
            if(layer==HammerLayer.Fracture) material.SetTexture("_Emblem",IrritationIcon);
            return material;
        }

        static ParticleSystem HammerEmitter(HammerLayer layer)
        {
            ref var field=ref hammerEmitters[(int)layer];
            if(field) return field;
            bool ground=layer==HammerLayer.Pressure || layer==HammerLayer.GroundCracks;
            bool shard=layer==HammerLayer.Shard;
            var ps=System(ref field,"Hammer / "+layer,ParticleSystemRenderMode.Billboard,HammerMaterial(layer),
                shard ? 144 : 28,shard ? .56f : 0,shard ? 1.5f : 0,null,ground);
            var lifetime=ps.colorOverLifetime;lifetime.enabled=false;
            var renderer=ps.GetComponent<ParticleSystemRenderer>();
            renderer.SetActiveVertexStreams(impactStreams);
            renderer.maxParticleSize=1;
            return ps;
        }

        static void ContactFlare(Vector3 point,Vector3 direction,Color color,float diameter)
        {
            var cam=Camera.main;
            float angle=cam ? -Mathf.Atan2(Vector3.Dot(direction,cam.transform.up),Vector3.Dot(direction,cam.transform.right))*Mathf.Rad2Deg : 0;
            HammerEmitter(HammerLayer.Contact).Emit(new ParticleSystem.EmitParams{position=point,rotation=angle,
                startSize=diameter,startLifetime=Reduced ? .15f : .22f,startColor=color},1);
        }

        static void SurfaceStamp(HammerLayer layer,Vector3 point,Vector3 normal,float diameter,float duration,Color tint)
        {
            Vector3 tangent=Vector3.ProjectOnPlane(Mathf.Abs(normal.z)<.9f ? Vector3.forward : Vector3.right,normal).normalized;
            var rotation=Quaternion.LookRotation(normal,tangent);
            HammerEmitter(layer).Emit(new ParticleSystem.EmitParams{position=point+normal*.065f,rotation3D=rotation.eulerAngles,
                startSize=diameter,startLifetime=duration,startColor=tint},1);
        }

        // A short spray follows the striking face. The slower, falling chips give the contact weight.
        static void Eject(Vector3 point,Vector3 direction,Color tint,int count,float force,bool radial)
        {
            var shards=HammerEmitter(HammerLayer.Shard);
            for(int i=0;i<count;i++)
            {
                var axis=radial ? Random.onUnitSphere : (direction*.8f+Random.insideUnitSphere*.95f).normalized;
                var velocity=(axis+Vector3.up*.27f)*Random.Range(.46f,1.08f)*force;
                var color=Bright(tint,Random.Range(.06f,.55f),tint.a*.92f);
                shards.Emit(new ParticleSystem.EmitParams{position=point+axis*.05f,velocity=velocity,rotation=Random.Range(0,360),
                    angularVelocity=Random.Range(-175f,175f),startSize=Random.Range(.075f,.18f)*Mathf.Sqrt(force*.28f),
                    startLifetime=Random.Range(.25f,.53f),startColor=color},1);
                if((i&1)!=0) continue;
                Streaks.Emit(new ParticleSystem.EmitParams{position=point,velocity=velocity*2.7f,
                    startSize=Random.Range(.035f,.055f),startLifetime=Random.Range(.09f,.18f),startColor=Bright(tint,.48f,tint.a*.8f)},1);
            }
        }

        internal static void HammerStrike(Vector3 point,Vector3 direction,float radius,HammerContact kind,Color color,float opacity)
        {
            bool ground=kind==HammerContact.Ground || kind==HammerContact.Plunge;
            bool heavy=ground || kind==HammerContact.Airburst;
            bool spin=kind==HammerContact.Spin;
            var axis=direction.sqrMagnitude>.001f ? direction.normalized : Vector3.up;
            color.a=opacity*(Reduced ? .68f : 1);
            ContactFlare(point+(ground ? axis*.11f : Vector3.zero),axis,color,heavy ? 2.45f : spin ? 1f : 1.65f);
            if(ground && !Reduced)
            {
                SurfaceStamp(HammerLayer.GroundCracks,point,axis,Mathf.Min(radius*1.25f,kind==HammerContact.Plunge ? 7.3f : 5.3f),
                    kind==HammerContact.Plunge ? .78f : .6f,color);
            }
            if(!Reduced) Eject(point,axis,color,heavy ? 12 : spin ? 3 : 7,heavy ? 4.7f : 3.2f,heavy);
        }

        struct WaveOrigin { public ulong OwnerId;public int Sequence;public Vector3 Position;public float At; }
        static readonly WaveOrigin[] waveOrigins=new WaveOrigin[24];
        static int nextOrigin;
        static bool NewWave(AstralPlayer owner,int sequence,Vector3 point)
        {
            foreach(var recent in waveOrigins)
                if(recent.OwnerId==owner.NetworkObjectId && recent.Sequence==sequence && Time.time-recent.At<.19f &&
                    (point-recent.Position).sqrMagnitude<1.15f*1.15f) return false;
            waveOrigins[nextOrigin]=new WaveOrigin{OwnerId=owner.NetworkObjectId,Sequence=sequence,Position=point,At=Time.time};
            nextOrigin=(nextOrigin+1)%waveOrigins.Length;return true;
        }

        internal static void Fracture(AstralPlayer owner,Vector3 point,float bodyRadius,int charges)
        {
            float opacity=PlanetVfxStyle.Opacity(owner);
            if(opacity<=.01f) return;
            var color=ResonanceTint(HammerMastery.Irritation);color.a=opacity*(Reduced ? .7f : 1);
            var cam=Camera.main;
            Vector3 face=cam ? (cam.transform.position-point).normalized : Vector3.up;
            // Both the HUD crystal and its fragments appear on the visible surface of the struck body part.
            Vector3 surface=point+face*(bodyRadius+.045f);
            HammerEmitter(HammerLayer.Fracture).Emit(new ParticleSystem.EmitParams{position=surface,
                startSize=(.8f+.17f*charges)*(Reduced ? 1.7f : 2.65f),startLifetime=.44f+.018f*charges,startColor=color},1);
            if(!Reduced) Eject(surface,face,color,4+charges*2,2.4f+charges*.55f,true);
        }

        internal static void Vibration(AstralPlayer owner,Vector3 point,float radius,HammerMastery mastery,int sequence)
        {
            float opacity=PlanetVfxStyle.Opacity(owner);
            if(opacity<=.01f || !NewWave(owner,sequence,point)) return;
            var color=ResonanceTint(mastery);color.a=opacity*(Reduced ? .65f : 1);
            Vector3 center=point,normal=Vector3.up;
            bool grounded=Physics.Raycast(point+Vector3.up*.12f,Vector3.down,out var hit,1.65f,~(1<<2),QueryTriggerInteraction.Ignore) && hit.normal.y>.45f;
            if(grounded) { center=hit.point;normal=hit.normal; }
            SurfaceStamp(HammerLayer.Pressure,center,normal,radius*2,.48f,color);
            if(Reduced) return;
            Vector3 tangent=Vector3.ProjectOnPlane(Vector3.right,normal).normalized;
            Vector3 bitangent=Vector3.Cross(normal,tangent);
            for(int i=0;i<8;i++)
            {
                float a=i*2.39996f+Random.Range(-.18f,.18f);
                Vector3 radial=tangent*Mathf.Cos(a)+bitangent*Mathf.Sin(a);
                Motes.Emit(new ParticleSystem.EmitParams{position=center+radial*Random.Range(.28f,.8f)+normal*.09f,
                    velocity=radial*Random.Range(3.2f,6.8f)+normal*Random.Range(.35f,.86f),
                    startSize=Random.Range(.045f,.095f),startLifetime=Random.Range(.22f,.40f),startColor=Bright(color,.32f,.78f*opacity)},1);
            }
            if(grounded) KickDust(center,Vector3.zero,4,color,opacity*.7f);
        }
    }
}

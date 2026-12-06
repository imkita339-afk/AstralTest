using System.Collections.Generic;
using UnityEngine;

namespace Astral
{
    internal enum HammerContact : byte { Face,Blade,Ground,Plunge,Outbound,Return,Ricochet,Airburst,Spin,Recall }

    // RPCs and NetworkVariables can arrive in different frames. Present the confirmed
    // impact against the same server clock as the pose, after the weapon has been placed.
    [DefaultExecutionOrder(200)]
    public sealed class GravihammerWorldVisual : MonoBehaviour
    {
        struct Cue
        {
            public Vector3 Point,Direction,Center;
            public float Radius;
            public HammerContact Kind;
            public double At;
            public int Sequence,Floor;
        }
        readonly List<Cue> pending=new List<Cue>(4);
        internal const double GroundConfirmationWindow=.2;
        internal int GroundSequence { get; private set; }=-1;
        AstralPlayer owner;
        WeaponVfxBinding weapon;
        internal static void Queue(AstralPlayer player,Vector3 point,Vector3 direction,Vector3 center,float radius,HammerContact kind,double at,int sequence=-1)
        {
            if(!player.IsSpawned || !RunDirector.Instance) return;
            if((kind==HammerContact.Ground || kind==HammerContact.Plunge) && direction.sqrMagnitude<.01f) return;
            var visual=player.GetComponent<GravihammerWorldVisual>();
            if(!visual) visual=player.gameObject.AddComponent<GravihammerWorldVisual>();
            visual.owner=player;visual.enabled=true;
            if(kind==HammerContact.Ground || kind==HammerContact.Plunge) visual.GroundSequence=sequence;
            visual.pending.Add(new Cue{Point=point,Direction=direction,Center=center,Radius=radius,Kind=kind,At=at,
                Sequence=sequence,Floor=RunDirector.Instance.Floor.Value.Revision});
        }
        void LateUpdate()
        {
            if(!owner || !owner.IsSpawned || !RunDirector.Instance) { pending.Clear();enabled=false;return; }
            double now=owner.CombatTime;
            for(int i=0;i<pending.Count;)
            {
                var cue=pending[i];
                var state=owner.Hammer.Value;
                bool ground=cue.Kind==HammerContact.Ground || cue.Kind==HammerContact.Plunge;
                if(cue.Floor==RunDirector.Instance.Floor.Value.Revision)
                {
                    if(now<cue.At || (ground && (state.Sequence<cue.Sequence || state.Sequence==cue.Sequence && !state.Resolved) && now-cue.At<GroundConfirmationWindow))
                    { i++;continue; }
                    float opacity=PlanetVfxStyle.Opacity(owner);
                    if(state.Action==HammerAction.Light && (cue.Kind==HammerContact.Face || cue.Kind==HammerContact.Blade))
                    {
                        if(!weapon || !weapon.isActiveAndEnabled) weapon=owner.GetComponentInChildren<WeaponVfxBinding>();
                        if(weapon && weapon.TryCutAt(cue.At,state.Sequence,out var face,out var tangent))
                        {
                            cue.Direction=tangent;
                            AstralWeaponVfx.ReachImpulse(face,cue.Point,tangent,opacity);
                        }
                    }
                    AstralWeaponVfx.Impact(cue.Point,cue.Direction,cue.Center,cue.Radius,cue.Kind,opacity,owner);
                }
                pending.RemoveAt(i);
            }
            enabled=pending.Count>0;
        }
    }
    public sealed class GravihammerImpact : MonoBehaviour
    {
        LineRenderer ring;
        LineRenderer crossRing,verticalRing;
        float born,radius,opacity;
        Color color;
        public static LineRenderer FadingLine(string name,Transform parent,Color color,float width)
        {
            var line=CosmicVisuals.Line(name,parent,color,width);Destroy(line.sharedMaterial);
            line.sharedMaterial=new Material(CosmicVisuals.Particles){color=Color.white};
            line.startColor=line.endColor=color;return line;
        }
        public static void Create(Vector3 point,float radius,int type,float opacity)
        {
            var effect=new GameObject(type==2 ? "Hammer airborne explosion" : "Hammer ground impact").AddComponent<GravihammerImpact>();
            effect.transform.position=point;effect.radius=radius;effect.opacity=opacity;effect.born=Time.time;
            effect.color=type==2 ? new Color(1,.73f,.38f) : new Color(1,.62f,.24f);
            effect.ring=FadingLine("Impact radius",effect.transform,effect.color,.09f);effect.ring.useWorldSpace=true;effect.ring.positionCount=65;
            if(type==2 && !AstralSession.Instance.ReducedEffects)
            {
                effect.crossRing=FadingLine("Airburst vertical shockwave",effect.transform,effect.color,.055f);effect.crossRing.useWorldSpace=true;effect.crossRing.positionCount=65;
                effect.verticalRing=FadingLine("Airburst cross shockwave",effect.transform,new Color(.72f,.32f,1),.055f);effect.verticalRing.useWorldSpace=true;effect.verticalRing.positionCount=65;
            }
            if(!AstralSession.Instance.ReducedEffects) CosmicVisuals.Burst(point+Vector3.up*.2f,effect.color,radius*.5f);
            Destroy(effect.gameObject,.48f);
        }
        void Update()
        {
            float t=Mathf.Clamp01((Time.time-born)/.48f),r=radius*Mathf.Lerp(.3f,1,t);
            for(int i=0;i<65;i++)
            {
                float a=i*Mathf.PI*2/64;ring.SetPosition(i,transform.position+new Vector3(Mathf.Cos(a)*r,.08f,Mathf.Sin(a)*r));
                if(crossRing) crossRing.SetPosition(i,transform.position+new Vector3(Mathf.Cos(a)*r,Mathf.Sin(a)*r,0));
                if(verticalRing) verticalRing.SetPosition(i,transform.position+new Vector3(0,Mathf.Cos(a)*r,Mathf.Sin(a)*r));
            }
            var tint=color;tint.a=(1-t)*opacity;ring.startColor=ring.endColor=tint;
            if(crossRing) crossRing.startColor=crossRing.endColor=tint;
            if(verticalRing) verticalRing.startColor=verticalRing.endColor=tint;
        }
        void OnDestroy()
        {
            if(ring && ring.sharedMaterial) Destroy(ring.sharedMaterial);
            if(crossRing && crossRing.sharedMaterial) Destroy(crossRing.sharedMaterial);
            if(verticalRing && verticalRing.sharedMaterial) Destroy(verticalRing.sharedMaterial);
        }
    }
}

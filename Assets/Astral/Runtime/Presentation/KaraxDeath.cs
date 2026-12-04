using UnityEngine;
using Object=UnityEngine.Object;

namespace Astral
{
    // The death of Karax on his remains: the devourer devours himself. The cracks blaze and he flails, a black hole
    // opens over his back, stones rise and wind into it, the planets fall in one by one with their notes, his body is
    // drawn out and swallowed, and the hole closes in a flash that leaves a constellation burnt into the floor.
    internal sealed class KaraxDeath
    {
        public const float Convulse=2.2f,Collapse=4.4f,Implode=5.8f,Length=8.6f;
        readonly Transform root,hole,sun;
        readonly KaraxRig rig;
        readonly Material holeMaterial,sunMaterial;
        readonly Vector3 start,holeAt;readonly Quaternion turned;
        readonly Vector3[] feet=new Vector3[10];
        readonly bool[] sang=new bool[8];
        bool imploded,noted,torn;

        public KaraxDeath(Transform root,KaraxRig rig,KaraxPose pose)
        {
            this.root=root;this.rig=rig;
            start=rig.Model.position;turned=rig.Model.rotation;holeAt=rig.Core+Vector3.up*4.2f;
            for(int i=0;i<10;i++) feet[i]=pose.Feet[i];
            hole=KaraxArenaVisual.Quad("Karax black hole",root,holeMaterial=KaraxArenaVisual.Star(6,KaraxArenaVisual.Gold)).transform;
            sun=KaraxArenaVisual.Quad("Karax core light",root,sunMaterial=KaraxArenaVisual.Star(9,KaraxArenaVisual.Gold)).transform;
            hole.localScale=sun.localScale=Vector3.zero;
        }

        public void Tick(float t,KaraxPose pose,KaraxArenaVisual arena,KaraxVisual owner)
        {
            float convulse=Mathf.Clamp01(t/Convulse),pull=Mathf.Clamp01((t-Convulse)/(Collapse-Convulse));
            if(t<Collapse)
            {
                // Spasms: each throws him another way, harder every time.
                float spasm=Mathf.Pow(Mathf.Max(0,Mathf.Sin(t*5.2f+t*t*.5f)),3);
                Vector3 way=Quaternion.AngleAxis(Mathf.Floor((t*5.2f+t*t*.5f)/6.283f)*137,Vector3.up)*owner.DeathBlow;
                pose.Lean=Vector3.Lerp(pose.Lean,way*(6+22*convulse)*spasm,.3f);pose.Twist=Mathf.Lerp(pose.Twist,30*spasm*Mathf.Sin(t*2),.25f);
                pose.Drop=Mathf.Lerp(.7f,-.5f,spasm*convulse)-1.1f*pull;pose.Rise=0;
                pose.ShellOpen=.25f+.8f*convulse*(.6f+.4f*spasm);pose.Tremble=1+4*convulse;
                pose.Glow=1.2f+3.6f*convulse*(.4f+.6f*spasm);pose.EyeDroop=30*convulse+20*spasm;pose.Look=holeAt;
                for(int i=0;i<2;i++)
                {
                    pose.ClawLift[i]=Mathf.Lerp(12,46,spasm)+10*Mathf.Sin(t*7+i*2);pose.ClawWrist[i]=32*Mathf.Sin(t*9+i*3);pose.ClawSpread[i]=18+26*spasm;
                    // At the end he claws at the hole.
                    pose.ClawAim[i]=holeAt;pose.ClawAimWeight[i]=pull;
                }
                for(int i=0;i<10;i++)
                {
                    // Legs buckle inward, then lose the floor.
                    Vector3 p=Vector3.Lerp(feet[i],root.position,.16f*convulse);
                    pose.Feet[i]=Vector3.Lerp(p+Vector3.up*Mathf.Max(0,Mathf.Sin(t*13+i*1.9f))*.4f*spasm,holeAt+(p-root.position)*.5f,pull*pull*.8f);
                }
                if(pull>0)
                {
                    // Drawn out toward the hole and wound into it.
                    float k=pull*pull*pull;
                    rig.Model.position=Vector3.Lerp(start,holeAt-Vector3.up*KaraxArena.BodyHeight*.2f,k);
                    float thin=Mathf.Lerp(1,.03f,k);rig.Model.localScale=new Vector3(thin,Mathf.Lerp(1,1.9f,Mathf.Sin(pull*Mathf.PI))*Mathf.Lerp(1,.1f,k),thin);
                    rig.Model.rotation=Quaternion.AngleAxis(k*620,Vector3.up)*turned;
                }
                rig.Apply(pose);
                if(arena!=null && Random.value<.35f+.4f*spasm) arena.Sparks(rig.Core+Random.insideUnitSphere*2.4f,KaraxArenaVisual.Gold,4);
                if(!torn && convulse>=1) { torn=true;arena?.Debris(rig.Core,new Color(.45f,.38f,.6f),40,10,.6f); }
            }
            else if(rig.Model.gameObject.activeSelf) rig.Model.gameObject.SetActive(false);

            var cam=Camera.main;
            float grow=Mathf.Clamp01((t-Convulse*.55f)/1.5f),shut=Mathf.Clamp01((t-Implode)/.22f);
            float size=(Mathf.SmoothStep(0,5.4f,grow)+(1+grow)*.12f*Mathf.Sin(t*11)*grow+1.6f*Mathf.Clamp01((t-Collapse)/(Implode-Collapse)))*(1-shut);
            Place(hole,holeAt,size,cam);Place(sun,t<Implode ? rig.Core : holeAt,t<Implode ? Mathf.Lerp(0,6,convulse)*(1-pull) : Mathf.Lerp(17,3,(t-Implode)/1.3f),cam);
            var light=KaraxArenaVisual.Gold;light.a=t<Implode ? .85f*convulse*(1-pull) : Mathf.Clamp01(1-(t-Implode)/1.3f);sunMaterial.SetColor("_Tint",light);
            sunMaterial.SetFloat("_Live",t<Implode ? 0 : light.a);
            if(arena!=null)
            {
                arena.Devoured(holeAt,t,Mathf.Clamp01((t-1)/1.5f)*(1-shut));
                for(int i=0;i<8;i++)
                {
                    float k=Mathf.Clamp01((t-Convulse-i*.3f)/1.5f);
                    arena.PlanetFalls(i,holeAt,k);
                    if(k>0 && !sang[i]) { sang[i]=true;owner.DeathMelody(KaraxAudio.Note(7-i),.6f); }
                }
                arena.Fade(t<Implode ? 1 : 1-Mathf.Clamp01((t-Implode-1.2f)/1.5f));
            }
            if(!noted && t>Convulse) { noted=true;owner.DeathSound(KaraxAudio.Hum,.7f,1.3f);owner.DeathSound(KaraxAudio.Roar,.45f,1); }
            if(!imploded && t>=Implode)
            {
                imploded=true;
                owner.DeathSound(KaraxAudio.Slam,.45f,1.3f);owner.DeathSound(KaraxAudio.Pulse,.5f,1);
                arena?.Burnt(root.position);arena?.Sparks(holeAt,KaraxArenaVisual.Nova,140);arena?.Debris(holeAt,new Color(.5f,.42f,.65f),50,11,.5f);
                owner.DeathShake(.3f,1);
            }
        }
        static void Place(Transform t,Vector3 at,float size,Camera cam)
        {
            t.localScale=Vector3.one*Mathf.Max(0,size);
            if(!cam) { t.position=at;return; }
            Vector3 toward=(cam.transform.position-at).normalized;t.position=at+toward*1.5f;t.rotation=Quaternion.LookRotation(-toward);
        }

        public void Destroy()
        {
            if(hole) Object.Destroy(hole.gameObject);
            if(sun) Object.Destroy(sun.gameObject);
            Object.Destroy(holeMaterial);Object.Destroy(sunMaterial);
        }
    }
}

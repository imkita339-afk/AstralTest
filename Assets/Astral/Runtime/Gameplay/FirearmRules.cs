using Astral.Core;
using UnityEngine;

namespace Astral
{
    public enum FirearmModel : byte { Carbine, Singularity, Squall, Buckshot }
    // How a round travels. One family per line of the tree: II and its III share it.
    // Comet: I Карабин. Needle: II Упор (its III, Сингулярность, is the hitscan Rift with the same piercing).
    // Swarm: II Манёвр; its III, Шквал, fires Tempest bursts: the middle round flies straight, the outer two
    // bow out in a random plane and converge on it at the aim point.
    // Shrapnel: II Сближение; its III, Картечь, fires Beam: short instant laser pellets.
    public enum FirearmRound : byte { Comet, Needle, Rift, Swarm, Shrapnel, Tempest, Beam }

    public readonly struct RoundBallistics
    {
        public readonly float Speed,Gravity,Radius;
        // Pierce: extra bodies a round passes through; each next one takes PierceFactor of the previous damage.
        public readonly int Pierce,Ricochets;
        public readonly float PierceFactor,RicochetSpeed;
        // Swarm: seeks the nearest body inside a cone, turning at most Seek degrees per second.
        public readonly float Seek,SeekCone,SeekRange;
        public RoundBallistics(float speed,float gravity,float radius,int pierce=0,float pierceFactor=1,int ricochets=0,float ricochetSpeed=1,
            float seek=0,float seekCone=0,float seekRange=0)
        {
            Speed=speed;Gravity=gravity;Radius=radius;Pierce=pierce;PierceFactor=pierceFactor;Ricochets=ricochets;RicochetSpeed=ricochetSpeed;
            Seek=seek;SeekCone=seekCone;SeekRange=seekRange;
        }
        public bool Hitscan => Speed<=0;
    }
    // III Шквал: an outer round flies a quadratic arc from the muzzle to the aim point, bowing out by Bow at its middle,
    // then keeps going straight along the arc's last heading. Server and clients evaluate the same arc.
    public readonly struct TempestArc
    {
        public readonly Vector3 From,Control,To;
        public readonly float Duration;
        public TempestArc(Vector3 from,Vector3 to,Vector3 bow,float speed)
        {
            From=from;To=to;Control=(from+to)*.5f+bow*2;
            float chord=Vector3.Distance(from,to),sag=bow.magnitude;
            // Arc length of a shallow parabola; the round keeps the speed of a straight one along it.
            float length=chord+8f/3f*sag*sag/Mathf.Max(.01f,chord);
            Duration=length/Mathf.Max(1,speed);
        }
        public bool Valid => Duration>0;
        public Vector3 At(float t) { float u=1-t;return u*u*From+2*u*t*Control+t*t*To; }
        public Vector3 Heading(float t) { Vector3 d=2*(1-t)*(Control-From)+2*t*(To-Control);return d.sqrMagnitude>.0001f ? d.normalized : (To-From).normalized; }
    }
    // Stage II choice of the carbine. Each one leads to its stage III gun.
    public enum FirearmTuning : byte { None, Brace, Maneuver, Close }

    public readonly struct FirearmSpec
    {
        public readonly string Name;
        public readonly int Magazine,Burst,Pellets,PelletCap;
        public readonly DamageFormula Shot;
        public readonly float Interval,Reload,FullRange,FalloffRange,FalloffFactor,BurstStep;
        public FirearmSpec(string name,int magazine,DamageFormula shot,float interval,float reload,float fullRange,float falloffRange,float falloffFactor,
            int burst=1,float burstStep=0,int pellets=1,int pelletCap=1)
        {
            Name=name;Magazine=magazine;Shot=shot;Interval=interval;Reload=reload;FullRange=fullRange;FalloffRange=falloffRange;FalloffFactor=falloffFactor;
            Burst=burst;BurstStep=burstStep;Pellets=pellets;PelletCap=pelletCap;
        }
        // Beyond the falloff range a round does not hit.
        public float MaxRange => FalloffRange;
        public float Falloff(float distance) => distance<=FullRange || FalloffRange<=FullRange ? 1 :
            Mathf.Lerp(1,FalloffFactor,Mathf.InverseLerp(FullRange,FalloffRange,distance));
    }

    // Numbers: Docs/Concepts/Weapons/Firearm-And-Arsenal-v1/DESIGN.md.
    public static class FirearmRules
    {
        public static readonly FirearmSpec Carbine=new FirearmSpec("Карабин",7,new DamageFormula(17,gravis:.6f,reson:.4f),.55f,1.45f,20,28,.6f);
        public static readonly FirearmSpec Singularity=new FirearmSpec("Сингулярность",4,new DamageFormula(26,gravis:.8f,reson:.4f),.78f,1.85f,36,36,1);
        public static readonly FirearmSpec Squall=new FirearmSpec("Шквал",12,new DamageFormula(9,gravis:.45f,reson:.15f),.58f,1.30f,12,20,.4f,burst:3,burstStep:.07f);
        public static readonly FirearmSpec Buckshot=new FirearmSpec("Картечь",5,new DamageFormula(4.5f,gravis:.3f,reson:.2f),.78f,1.60f,7,13,.5f,pellets:7,pelletCap:5);
        public const float RatePerReson=.03f;
        public const float MergeCharge=.95f,MergeHoldThreshold=.22f,MergeCost=28,MergeFactor=.8f,MergeMove=.65f;
        public const int StaggerPellets=4;
        public const float StaggerCooldown=2.5f,StaggerDuration=.45f;
        // A gun is light: nothing carries the hero forward, aiming and firing only slow the walk a little.
        public const float AimMove=.86f,ManeuverAimMove=.95f,FireMove=.92f,FireMoveTime=.3f;
        // Шквал: how far the outer rounds bow out from the middle one, as a share of the distance to the aim point.
        public const float TempestBow=.2f,TempestBowMin=.5f,TempestBowMax=2.4f,TempestFocusMin=3;
        public const float SettleTime=.25f,CloseSettleTime=.12f,BraceStill=.25f,BraceTightening=.45f;

        public static FirearmSpec For(FirearmModel model) => model switch
        {
            FirearmModel.Singularity => Singularity,
            FirearmModel.Squall => Squall,
            FirearmModel.Buckshot => Buckshot,
            _ => Carbine
        };
        public static FirearmModel ModelFor(int tier,FirearmTuning tuning) => tier<3 ? FirearmModel.Carbine : tuning switch
        {
            FirearmTuning.Brace => FirearmModel.Singularity,
            FirearmTuning.Maneuver => FirearmModel.Squall,
            FirearmTuning.Close => FirearmModel.Buckshot,
            _ => FirearmModel.Carbine
        };
        public static string TuningName(FirearmTuning tuning) => tuning switch
        {
            FirearmTuning.Brace => "Упор",
            FirearmTuning.Maneuver => "Манёвр",
            FirearmTuning.Close => "Сближение",
            _ => ""
        };
        public static string TuningHint(FirearmTuning tuning) => tuning switch
        {
            FirearmTuning.Brace => "Стой в прицеле 0,25 с — разброс меньше на 45%. Ведёт к «Сингулярности».",
            FirearmTuning.Maneuver => "В прицеле сохраняешь 90% скорости вместо 70%. Ведёт к «Шквалу».",
            FirearmTuning.Close => "Прицел сводится за 0,12 с вместо 0,25 с. Ведёт к «Картечи».",
            _ => ""
        };
        public static string Label(int tier,FirearmTuning tuning)
        {
            if(tier>=3) return "III · "+For(ModelFor(tier,tuning)).Name;
            if(tier==2) return "II · Карабин · "+TuningName(tuning);
            return "I · Карабин";
        }
        public static FirearmRound RoundFor(int tier,FirearmTuning tuning)
        {
            if(tier<2) return FirearmRound.Comet;
            return tuning switch
            {
                FirearmTuning.Brace => tier>=3 ? FirearmRound.Rift : FirearmRound.Needle,
                FirearmTuning.Maneuver => tier>=3 ? FirearmRound.Tempest : FirearmRound.Swarm,
                FirearmTuning.Close => tier>=3 ? FirearmRound.Beam : FirearmRound.Shrapnel,
                _ => FirearmRound.Comet
            };
        }
        public static readonly RoundBallistics CometRound=new RoundBallistics(64,2.4f,.16f);
        public static readonly RoundBallistics NeedleRound=new RoundBallistics(150,0,.1f,pierce:1,pierceFactor:.6f);
        public static readonly RoundBallistics RiftRound=new RoundBallistics(0,0,.14f,pierce:1,pierceFactor:.6f);
        public static readonly RoundBallistics SwarmRound=new RoundBallistics(56,0,.15f,seek:150,seekCone:24,seekRange:16);
        public static readonly RoundBallistics ShrapnelRound=new RoundBallistics(46,7.5f,.13f,ricochets:1,ricochetSpeed:.72f);
        public static readonly RoundBallistics TempestRound=new RoundBallistics(58,0,.16f);
        public static readonly RoundBallistics BeamRound=new RoundBallistics(0,0,.12f);
        public static bool SwarmLike(FirearmRound round) => round==FirearmRound.Swarm || round==FirearmRound.Tempest;
        public static RoundBallistics Ballistics(FirearmRound round) => round switch
        {
            FirearmRound.Needle => NeedleRound,
            FirearmRound.Rift => RiftRound,
            FirearmRound.Swarm => SwarmRound,
            FirearmRound.Shrapnel => ShrapnelRound,
            FirearmRound.Tempest => TempestRound,
            FirearmRound.Beam => BeamRound,
            _ => CometRound
        };
        public static string RoundName(FirearmRound round) => round switch
        {
            FirearmRound.Needle => "Игла разлома",
            FirearmRound.Rift => "Разлом",
            FirearmRound.Swarm => "Рой",
            FirearmRound.Shrapnel => "Осколки",
            FirearmRound.Tempest => "Вихрь",
            FirearmRound.Beam => "Лучи",
            _ => "Комета"
        };
        public static string RoundHint(FirearmRound round) => round switch
        {
            FirearmRound.Needle => "Сверхбыстрая игла пробивает первую цель: вторая получает 60% урона.",
            FirearmRound.Rift => "Мгновенный разрыв пространства: попадание сразу, пробивает первую цель, вторая получает 60%.",
            FirearmRound.Swarm => "Пули вьются спиралью и доворачивают к ближайшему врагу в конусе 24°.",
            FirearmRound.Shrapnel => "Тяжёлые раскалённые осколки один раз рикошетят от стен и пола.",
            FirearmRound.Tempest => "Очередь из трёх: средняя пуля летит прямо, две крайние расходятся дугами и сходятся с ней в точке прицела.",
            FirearmRound.Beam => "Веер мгновенных лазерных лучей на короткой дистанции: попадание сразу, без полёта.",
            _ => "Звёздная комета: быстрый снаряд с лёгким снижением на дальней дистанции."
        };
        public static Color RoundTint(FirearmRound round) => round switch
        {
            FirearmRound.Needle => new Color(.8f,.6f,1),
            FirearmRound.Rift => new Color(.74f,.52f,1),
            FirearmRound.Swarm => new Color(.42f,.96f,.9f),
            FirearmRound.Shrapnel => new Color(1,.56f,.32f),
            FirearmRound.Tempest => new Color(.42f,.96f,.9f),
            FirearmRound.Beam => new Color(1,.38f,.3f),
            _ => new Color(1,.78f,.46f)
        };
        public static Color Tint(FirearmModel model) => model switch
        {
            FirearmModel.Singularity => new Color(.74f,.52f,1),
            FirearmModel.Squall => new Color(.42f,.96f,.9f),
            FirearmModel.Buckshot => new Color(1,.6f,.42f),
            _ => new Color(1,.78f,.46f)
        };
    }
}

using Astral.Core;
using UnityEngine;

namespace Astral
{
    public enum FirearmModel : byte { Carbine, Singularity, Squall, Buckshot }
    // How a round travels.
    // Comet: II Карабин (MarkComet is its charged shot). Rift: III Сингулярность, hitscan and piercing.
    // Tempest: III Шквал bursts: the middle round flies straight, the outer two bow out in a random plane and
    // converge on it at the aim point. Beam: III Картечь, short instant laser pellets.
    // Arrow, Beacon and StarRay belong to the bows (BowRules).
    public enum FirearmRound : byte { Comet, Rift, Tempest, Beam, MarkComet, Arrow, Beacon, StarRay, ChaseMarker, ChaseArrow }

    public readonly struct RoundBallistics
    {
        public readonly float Speed,Gravity,Radius;
        // Pierce: extra bodies a round passes through; each next one takes PierceFactor of the previous damage.
        public readonly int Pierce;
        public readonly float PierceFactor;
        public RoundBallistics(float speed,float gravity,float radius,int pierce=0,float pierceFactor=1)
        { Speed=speed;Gravity=gravity;Radius=radius;Pierce=pierce;PierceFactor=pierceFactor; }
        public bool Hitscan => Speed<=0;
        public Vector3 Step(ref Vector3 velocity,float dt)
        {
            Vector3 acceleration=Vector3.down*Gravity;
            Vector3 step=(velocity+acceleration*(dt*.5f))*dt;
            velocity+=acceleration*dt;
            return step;
        }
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
    // Which stage III gun the carbine became; its handling bonus comes with the gun.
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
        public static string TuningHint(FirearmTuning tuning) => tuning switch
        {
            FirearmTuning.Brace => "Стой в прицеле 0,25 с — разброс меньше на 45%.",
            FirearmTuning.Maneuver => "В прицеле сохраняешь 95% скорости.",
            FirearmTuning.Close => "Прицел сводится за 0,12 с.",
            _ => ""
        };
        public static string Label(int tier,FirearmTuning tuning) => tier>=3 ? "III · "+For(ModelFor(tier,tuning)).Name : "II · Карабин";
        public static FirearmRound RoundFor(int tier,FirearmTuning tuning) => tier<3 ? FirearmRound.Comet : tuning switch
        {
            FirearmTuning.Brace => FirearmRound.Rift,
            FirearmTuning.Maneuver => FirearmRound.Tempest,
            FirearmTuning.Close => FirearmRound.Beam,
            _ => FirearmRound.Comet
        };
        public static readonly RoundBallistics CometRound=new RoundBallistics(64,2.4f,.16f);
        public static readonly RoundBallistics RiftRound=new RoundBallistics(0,0,.14f,pierce:1,pierceFactor:.6f);
        public static readonly RoundBallistics TempestRound=new RoundBallistics(58,0,.16f);
        public static readonly RoundBallistics BeamRound=new RoundBallistics(0,0,.12f);
        public static readonly RoundBallistics ArrowRound=new RoundBallistics(66,5,.16f);
        public static readonly RoundBallistics BeaconRound=new RoundBallistics(38,4,.3f);
        public static RoundBallistics Ballistics(FirearmRound round) => round switch
        {
            FirearmRound.Rift => RiftRound,
            FirearmRound.Tempest => TempestRound,
            FirearmRound.Beam or FirearmRound.StarRay => BeamRound,
            FirearmRound.Arrow => ArrowRound,
            FirearmRound.ChaseMarker => new RoundBallistics(58,3,.32f,BowRules.ChaseArrows-1),
            FirearmRound.ChaseArrow => new RoundBallistics(36,38,.18f),
            FirearmRound.Beacon => BeaconRound,
            _ => CometRound
        };

        // Special attacks (right button, or right after a dash for Шквал).
        // Карабин · Кометная метка: a charged comet leaves a smouldering mark; the next own hit on that enemy blows it up.
        public const float MarkCharge=.8f,MarkCost=24,MarkCooldown=5,MarkTime=6,MarkFactor=1.3f,MarkRadius=3.4f;
        public static readonly DamageFormula MarkBlast=new DamageFormula(18,gravis:.6f,lux:.6f);
        // Шквал · Перекрёстный огонь: the star echo left at the start of a dash fires with the hero.
        public const float EchoTime=1.4f,EchoReachMin=4;
        // Картечь · Отбой: a tap of the right button throws a wide fan and steps the hero back.
        public const float RepelTap=.2f,RepelCost=20,RepelCooldown=4.5f,RepelAngle=44,RepelReach=7.5f,RepelPush=3.6f,RepelPushTime=.26f,RepelStep=11,RepelStepTime=.3f,RepelMaxBody=1.6f;
        public const int RepelRays=13;
        public static string SpecialName(FirearmModel model) => model switch
        {
            FirearmModel.Singularity => "Слияние", FirearmModel.Squall => "Перекрёстный огонь", FirearmModel.Buckshot => "Отбой", _ => "Кометная метка"
        };
        public static string SpecialHint(FirearmModel model) => model switch
        {
            FirearmModel.Singularity => "Удержи ПКМ — остаток магазина объединяется в один мощный Разлом.",
            FirearmModel.Squall => "Выстрели сразу после рывка: герой и его эхо в точке старта бьют очередями в одну точку. Обе тратят патроны.",
            FirearmModel.Buckshot => "Коротко нажми ПКМ — широкий веер лучей отбросит лёгких врагов, а отдача сдвинет героя назад.",
            _ => "Держи прицел до заряда и стреляй: комета оставит метку. Следующее попадание по врагу взорвёт её и заденет соседей."
        };
        public static string RoundName(FirearmRound round) => round switch
        {
            FirearmRound.Rift => "Разлом",
            FirearmRound.Tempest => "Вихрь",
            FirearmRound.Beam => "Лучи",
            FirearmRound.MarkComet => "Кометная метка",
            FirearmRound.Arrow => "Стрела",
            FirearmRound.Beacon => "Маячок",
            FirearmRound.StarRay => "Звёздный луч",
            _ => "Комета"
        };
        public static string RoundHint(FirearmRound round) => round switch
        {
            FirearmRound.Rift => "Мгновенный разрыв пространства: попадание сразу, пробивает первую цель, вторая получает 60%.",
            FirearmRound.Tempest => "Очередь из трёх: средняя пуля летит прямо, две крайние расходятся дугами и сходятся с ней в точке прицела.",
            FirearmRound.Beam => "Веер мгновенных лазерных лучей на короткой дистанции: попадание сразу, без полёта.",
            _ => "Звёздная комета: быстрый снаряд с лёгким снижением на дальней дистанции."
        };
        public static Color RoundTint(FirearmRound round) => round switch
        {
            FirearmRound.Rift => new Color(.74f,.52f,1),
            FirearmRound.Tempest => new Color(.42f,.96f,.9f),
            FirearmRound.Beam => new Color(1,.38f,.3f),
            FirearmRound.MarkComet => new Color(1,.5f,.24f),
            FirearmRound.Arrow or FirearmRound.Beacon or FirearmRound.StarRay => new Color(.7f,.6f,1),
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

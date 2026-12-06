using UnityEngine;

namespace Astral
{
    // Slot 6 belonged to the retired rider in serialized catalogs.
    public enum ImprintKind : byte { Familiar, Guardian, Hunter, ViseWarden, Bastion, Packleader, PackHound=7 }

    public static class ImprintForms
    {
        public static int Tier(ImprintKind kind) => kind switch
        {
            ImprintKind.Familiar => 1,
            ImprintKind.Guardian or ImprintKind.Hunter => 2,
            ImprintKind.ViseWarden or ImprintKind.Bastion or ImprintKind.Packleader => 3,
            _ => 0
        };

        public static ImprintKind Parent(ImprintKind kind) => kind switch
        {
            ImprintKind.ViseWarden or ImprintKind.Bastion => ImprintKind.Guardian,
            ImprintKind.Packleader => ImprintKind.Hunter,
            _ => ImprintKind.Familiar
        };

        public static bool Sentry(ImprintKind kind) =>
            kind==ImprintKind.Guardian || kind==ImprintKind.ViseWarden || kind==ImprintKind.Bastion;

        public static string Name(ImprintKind kind) => kind switch
        {
            ImprintKind.Guardian => "Страж", ImprintKind.Hunter => "Ловчий",
            ImprintKind.ViseWarden => "Тиски", ImprintKind.Bastion => "Бастион",
            ImprintKind.Packleader => "Вожак", ImprintKind.PackHound => "Малая гончая", _ => "Печатник"
        };
        public static string Label(ImprintKind kind) => (Tier(kind)==3 ? "III · " : Tier(kind)==2 ? "II · " : "I · ")+Name(kind);
        public static string Caption(ImprintKind kind) => kind switch
        {
            ImprintKind.Guardian => "Стреляет с места", ImprintKind.Hunter => "Преследует добычу",
            ImprintKind.ViseWarden => "Две встречные волны", ImprintKind.Bastion => "Прыгающее укрытие",
            ImprintKind.Packleader => "Ведёт двух гончих", _ => "Хлыст и фамильяр"
        };
        public static string Controls(ImprintKind kind) => "ЛКМ бьёт хлыстом и указывает помощникам задетых врагов. ПКМ призывает или переносит " + (kind switch
        {
            ImprintKind.Guardian => "Стража. Он поворачивает башню и стреляет с места.",
            ImprintKind.Hunter => "Ловчего. Он догоняет цель и бросается в укус.",
            ImprintKind.ViseWarden => "две статуи. Их встречные волны поражают врагов между ними.",
            ImprintKind.Bastion => "Бастион. Он прыжком занимает позицию и стреляет после посадки. Три удара по укрытию вызывают ответную волну.",
            ImprintKind.Packleader => "всю стаю. Вожак сближается в лоб, малые гончие заходят с боков.",
            _ => "фамильяра. Он следует за хозяином и кусает цель."
        });
    }

    [System.Serializable]
    public struct ImprintHandle
    {
        public GameObject Model;
        public Vector3 Socket;
    }

    [CreateAssetMenu(menuName="Astral/Imprint")]
    public sealed class ImprintAsset : WeaponAsset
    {
        public ImprintHandle[] Handles;
        public ImprintHandle Handle(ImprintKind kind) => Handles!=null && (int)kind<Handles.Length ? Handles[(int)kind] : default;
        public Material Finish;
        public GameObject[] SummonModels;
        [Min(1)] public float OrderRange=10, HuntRadius=6, SentryRange=8, OrderSeconds=5;
        [Min(.1f)] public float BiteRange=1.35f, HuntSpeed=5.5f, AttackInterval=1.1f;
        [Min(.1f)] public float SpecialCost=15, SpecialCooldown=3;
        [Min(.1f)] public float ViseSpan=5, WaveWidth=1.3f, CoverRadius=3.5f, CoverPerHit=12, ReturnRadius=4.5f;

        public GameObject Summon(ImprintKind kind) => SummonModels!=null && (int)kind<SummonModels.Length ? SummonModels[(int)kind] : null;
    }
}

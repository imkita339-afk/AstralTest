using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        public readonly NetworkVariable<bool> AdminInvulnerable=new NetworkVariable<bool>();
        public readonly NetworkVariable<float> AdminHammerGravis=new NetworkVariable<float>();
        readonly List<ulong> adminTargets=new List<ulong>();
        public string HammerBranchName => HammerSpecialization.Value switch {
            HammerBranch.Axe => HammerTechnique.Value==HammerMastery.Spin ? "Топор · вращение" : "Гравимолот-топор",
            HammerBranch.ChargedThrow => HammerTechnique.Value switch {
                HammerMastery.Airburst => "Взрывной бумеранг", HammerMastery.Ricochet => "Бумеранг-рикошет", _ => "Гравимолот-бумеранг" },
            HammerBranch.Vibration => VibrationName(HammerTechnique.Value),
            _ => "Гравимолот"
        };
        internal static string VibrationName(HammerMastery mastery) => mastery switch {
            HammerMastery.Irritation => "Раздражение", HammerMastery.Carapace => "Панцирь", _ => "Вибрация"
        };
        public bool TryAdminEquipSword(int tier,out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции.";return false; }
            if(!Blade || tier<1 || tier>3) { message="Эта ступень меча недоступна.";return false; }
            if(Form.Value==WeaponForm.Heavy) CancelHammerCombat();
            ResetSwordCombat();
            localSwordCharge=false;
            Technique.Value=WeaponTechnique.Strike;
            Form.Value=WeaponForm.Sword;
            Evolution.Value=tier;
            serverNextAttack=0;
            message="Экипировано: "+SwordTierLabel(tier)+". Закрой F1 для боя.";
            return true;
        }
        public bool TryAdminEquipHammer(HammerBranch branch,out string message)
        {
            if(!CanUseAdminPanel || !HammerSpec || !System.Enum.IsDefined(typeof(HammerBranch),branch)) { message="Требуется локальный хост и настройки молота.";return false; }
            if(HasSword) ResetSwordCombat();
            CancelHammerCombat();Form.Value=WeaponForm.Heavy;HammerSpecialization.Value=branch;
            Technique.Value=WeaponTechnique.Strike;Evolution.Value=branch==HammerBranch.Universal ? 1 : 2;HammerTechnique.Value=HammerMastery.None;
            serverNextAttack=0;message="Гравимолот: "+HammerBranchName+". Закрой F1 для боя.";return true;
        }
        public bool TryAdminEquipHammerMastery(HammerMastery mastery,out string message)
        {
            var branch=MasteryBranch(mastery);
            if(branch==HammerBranch.Universal) { message="Недоступная третья прокачка.";return false; }
            if(!TryAdminEquipHammer(branch,out message)) return false;
            HammerTechnique.Value=mastery;Evolution.Value=3;message="III · "+HammerBranchName;return true;
        }
        public bool TryAdminHammerTargets(bool attackers,out string message)
        {
            var run=RunDirector.Instance;
            if(!CanUseAdminPanel || !run || RunDirector.Ended(run.Phase.Value) || run.ActiveEncounters.Value!=0)
            { message="Создай тестовые цели в передышке, после завершения текущего боя.";return false; }
            ClearAdminTargets();CancelHammerCombat();
            run.AdminTraining.Value=true;run.Phase.Value=RunPhase.Combat;
            Vector3 center=SectorWorld.Instance.Position(0);
            Vector3 start=SectorWorld.Instance.FindOpenPoint(0,center+Vector3.back*3,.6f);
            TeleportOwnerClientRpc(start+Vector3.up*.1f);
            for(int i=0;i<3;i++)
            {
                Vector3 point=SectorWorld.Instance.FindOpenPoint(0,center+Vector3.forward*1.5f+Vector3.right*(i-1)*1.45f,.7f);
                var go=Instantiate(AstralSession.Instance.EnemyPrefab,point,Quaternion.identity);
                var enemy=go.GetComponent<AstralEnemy>();enemy.RoleIndex=attackers ? i%Catalog.Enemies.Length : 0;enemy.HomeZoneIndex=0;
                go.GetComponent<NetworkObject>().Spawn();enemy.TrainingTarget.Value=!attackers;enemy.Health.Value=attackers ? 250 : 1000;enemy.HealthCap.Value=enemy.Health.Value;
                adminTargets.Add(enemy.NetworkObjectId);
            }
            run.Remaining.Value=3;Recover(1);
            message=attackers ? "Тест: три противника в стартовой зоне. Прогресс забега приостановлен." : "Тест: три манекена по 1000 HP. Прогресс забега приостановлен.";return true;
        }
        void ClearAdminTargets()
        {
            foreach(ulong id in adminTargets)
                if(NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(id,out var target)) target.Despawn();
            adminTargets.Clear();
        }
        public bool TryAdminEndHammerTest(out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции.";return false; }
            ClearAdminTargets();
            if(RunDirector.Instance.AdminTraining.Value)
            {
                RunDirector.Instance.AdminTraining.Value=false;RunDirector.Instance.Phase.Value=RunPhase.Sanctuary;RunDirector.Instance.Remaining.Value=0;
                foreach(var player in RunDirector.Players) { player.CancelHammerCombat();player.AdminInvulnerable.Value=false;player.AdminHammerGravis.Value=0; }
            }
            message="Тест закончен. Манекены и тестовые бонусы убраны.";return true;
        }
        public bool TryAdminHammerResources(out string message)
        {
            if(!CanUseAdminPanel) { message="Только хозяин экспедиции.";return false; }
            Recover(1);
            message="HP и Поток восстановлены; способности готовы.";return true;
        }
        public bool TryAdminHammerGravis(out string message)
        {
            if(!CanUseAdminPanel || !RunDirector.Instance.AdminTraining.Value) { message="Сначала создай тестовые цели.";return false; }
            AdminHammerGravis.Value=AdminHammerGravis.Value>=200 ? 0 : AdminHammerGravis.Value+50;
            message="Тестовая прибавка Gravis: "+AdminHammerGravis.Value+". Снимается при завершении теста.";return true;
        }
        public bool TryAdminHammerInvulnerability(out string message)
        {
            if(!CanUseAdminPanel || !RunDirector.Instance.AdminTraining.Value) { message="Неуязвимость доступна в тестовой зоне.";return false; }
            AdminInvulnerable.Value=!AdminInvulnerable.Value;
            message="Неуязвимость в тесте: "+(AdminInvulnerable.Value ? "включена" : "выключена");return true;
        }
    }
}

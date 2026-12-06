using System.Collections.Generic;
using Astral.Core;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    public sealed partial class AstralPlayer
    {
        public const int MaxIrritation=5;
        public NetworkList<IrritationMark> IrritationMarks;
        public readonly NetworkVariable<CarapaceGuard> Carapace=new NetworkVariable<CarapaceGuard>();
        internal bool HasVibrationHammer => Form.Value==WeaponForm.Heavy && HammerSpecialization.Value==HammerBranch.Vibration;
        internal bool CarapaceActive => Carapace.Value.Health>0 && CombatTime<Carapace.Value.Until && HasVibrationHammer && HammerTechnique.Value==HammerMastery.Carapace;

        // All direct contacts of a swing share these sets, even when the hits land on different frames.
        sealed class VibrationSwing
        {
            public readonly HashSet<ulong> Echoed=new HashSet<ulong>();
            public readonly HashSet<ulong> Struck=new HashSet<ulong>();
            public float ShieldGranted;
        }

        void ApplyVibration(VibrationSwing swing,ulong directId,AstralEnemy direct,Vector3 center,float hit,PlanetAttack attack)
        {
            swing.Struck.Add(directId);
            if(HammerTechnique.Value==HammerMastery.Irritation && Alive(direct)) AddIrritation(directId);
            VibrationPulseClientRpc(center,HammerSpec.VibrationRadius,HammerTechnique.Value,Hammer.Value.Sequence);
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(enemy==direct || !Alive(enemy)) continue;
                ulong id=enemy.NetworkObjectId;
                if(swing.Echoed.Contains(id) || !enemy.TryBodySphere(center,HammerSpec.VibrationRadius,out var contact)) continue;
                if(enemy.TakeWeaponDamage(hit*HammerSpec.VibrationDamageShare,this,DamageMove.Vibration,center,attack,contact)<=0) continue;
                swing.Echoed.Add(id);swing.Struck.Add(id);
            }
            if(HammerTechnique.Value!=HammerMastery.Carapace) return;
            float capacity=HammerSpec.CarapaceBase+HammerSpec.CarapacePerEnemy*(swing.Struck.Count-1);
            // A new swing refreshes the shield. Later contacts add only the extra coverage they earned.
            float hp=swing.ShieldGranted==0 ? capacity : Carapace.Value.Health+capacity-swing.ShieldGranted;
            swing.ShieldGranted=capacity;
            Carapace.Value=new CarapaceGuard{Health=hp,Until=CombatTime+HammerSpec.CarapaceDuration};
        }

        int IrritationIndex(ulong id)
        {
            for(int i=0;i<IrritationMarks.Count;i++) if(IrritationMarks[i].Target==id) return i;
            return -1;
        }
        internal int IrritationStacks(ulong id)
        {
            int index=IrritationIndex(id);
            return index<0 ? 0 : IrritationMarks[index].Stacks;
        }
        void AddIrritation(ulong id)
        {
            int index=IrritationIndex(id);
            if(index<0) { IrritationMarks.Add(new IrritationMark{Target=id,Stacks=1});return; }
            var mark=IrritationMarks[index];
            if(mark.Stacks>=MaxIrritation) return;
            mark.Stacks++;IrritationMarks[index]=mark;
        }
        void DetonateIrritation(ulong id,AstralEnemy enemy,Vector3 point,float bodyRadius,PlanetAttack attack)
        {
            int index=IrritationIndex(id);
            if(index<0) return;
            int stacks=IrritationMarks[index].Stacks;
            IrritationMarks.RemoveAt(index);
            if(Alive(enemy)) enemy.TakeWeaponDamage(stacks*HammerOrdinaryDamage*HammerSpec.IrritationDamagePerStack,
                this,DamageMove.Airburst,transform.position,attack,point);
            IrritationFractureClientRpc(point,bodyRadius,(byte)stacks);
        }

        float AbsorbCarapace(float incoming)
        {
            if(!CarapaceActive) return incoming;
            var shield=Carapace.Value;
            float absorbed=Mathf.Min(shield.Health,incoming);
            shield.Health-=absorbed;Carapace.Value=shield.Health>0 ? shield : default;
            return incoming-absorbed;
        }
        void TickVibrationEffects()
        {
            if(IrritationMarks.Count==0 && Carapace.Value.Health<=0) return;
            if(!HasVibrationHammer || !HammerAllowed) { ClearVibrationEffects();return; }
            if(Carapace.Value.Health>0 && !CarapaceActive) Carapace.Value=default;
            for(int i=IrritationMarks.Count-1;i>=0;i--)
                if(HammerTechnique.Value!=HammerMastery.Irritation ||
                    !NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(IrritationMarks[i].Target,out var obj) ||
                    !obj.TryGetComponent<AstralEnemy>(out var target) || !Alive(target)) IrritationMarks.RemoveAt(i);
        }
        void ClearVibrationEffects()
        {
            if(IrritationMarks.Count>0) IrritationMarks.Clear();
            if(Carapace.Value.Health>0) Carapace.Value=default;
        }
        [ClientRpc] void VibrationPulseClientRpc(Vector3 center,float radius,HammerMastery mastery,int sequence) =>
            WeaponSwingVfx.Vibration(this,center,radius,mastery,sequence);
        [ClientRpc] void IrritationFractureClientRpc(Vector3 center,float bodyRadius,byte charges) =>
            WeaponSwingVfx.Fracture(this,center,bodyRadius,charges);
    }
}

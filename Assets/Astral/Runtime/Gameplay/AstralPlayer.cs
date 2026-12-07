using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Astral.Core;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Astral
{
    [RequireComponent(typeof(CharacterController))]
    public sealed partial class AstralPlayer : NetworkBehaviour
    {
        public static AstralPlayer Local { get; private set; }
        public readonly NetworkVariable<float> Health=new NetworkVariable<float>(120);
        internal IncomingDamageFeedback IncomingDamage;
        public readonly NetworkVariable<float> Flow=new NetworkVariable<float>(60);
        public NetworkList<InventoryItemState> Items;
        public readonly NetworkVariable<int> FieldRevision=new NetworkVariable<int>();
        bool inventoryDirty,publishing;
        int nextItemId;
        public int InventoryRevision { get; private set; }
        public float LastActionTime { get; private set; }
        public readonly NetworkVariable<int> ActionSequence=new NetworkVariable<int>();
        void OnAction(int old,int value) { LastActionTime=Time.time; }
        void MarkAction() { LastActionTime=Time.time;ActionSequence.Value++; }
        public readonly NetworkVariable<FixedString128Bytes> Offers=new NetworkVariable<FixedString128Bytes>();
        public readonly NetworkVariable<int> PendingReward=new NetworkVariable<int>();
        public readonly NetworkVariable<ItemKind> RewardKind=new NetworkVariable<ItemKind>();
        public readonly NetworkVariable<bool> BossRewardClaimed=new NetworkVariable<bool>();
        public readonly NetworkVariable<bool> PlanetariumClaimed=new NetworkVariable<bool>();
        public readonly NetworkVariable<RoomKind> RewardSource=new NetworkVariable<RoomKind>();
        public readonly NetworkVariable<int> RewardDraft=new NetworkVariable<int>();
        readonly HashSet<string> acquiredPlanets=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public readonly NetworkVariable<WeaponForm> Form=new NetworkVariable<WeaponForm>();
        public readonly NetworkVariable<WeaponTechnique> Technique=new NetworkVariable<WeaponTechnique>();
        public WeaponTechnique ActiveTechnique => Evolution.Value>=2 ? Technique.Value : WeaponTechnique.Strike;
        public DamageFormula WeaponImpact(bool alternate) => HasSword ? SwordFormula(alternate) : Form.Value==WeaponForm.Imprint ? (alternate ? SummonFormula(ImprintNode.Value) : SealFormula) : UsesMagazine ? Gun.Shot : CombatDamage.Weapon(Weapon.Damage,ActiveTechnique,alternate);
        public readonly NetworkVariable<int> Evolution=new NetworkVariable<int>();
        public readonly List<InventoryItem> Inventory=new List<InventoryItem>();
        public GraphResult Build { get; private set; }=new GraphResult();
        public CombatStats Stats => new CombatStats(Build);
        public float MaxHealth => MaxHealthAt(Stats.Totum);
        public float MaxFlow => MaxFlowAt(Stats.Lux);
        internal float MaxHealthAt(float totum) => Catalog.BaseHealth+totum*StarProgression.HealthPerPoint;
        internal float MaxFlowAt(float lux) => Catalog.BaseFlow+lux*StarProgression.FlowPerPoint;
        public float DashRemaining => Motor ? Motor.DashRemaining : 0;
        public CharacterMotor Motor { get; private set; }
        public WeaponAsset Weapon => Catalog.Weapon(Form.Value);
        public bool CanUseAdminPanel => IsSpawned && IsServer && IsOwner && OwnerClientId==Unity.Netcode.NetworkManager.ServerClientId;
        GameCatalog Catalog => AstralSession.Instance.Catalog;
        CharacterController controller;
        OrbitCamera orbitCamera;
        NebulaHeroVisual heroVisual;
        float nextAttack, serverNextAttack, serverNextDash;
        float invulnerableUntil, guardUntil, parryUntil, nextGuard, nextInteract, nextDrone;
        int reportedVictories;
        bool profileReceived;
        Transform visual, drone;
        void Awake()
        {
            Items=new NetworkList<InventoryItemState>();
            SwordEchoes=new NetworkList<SwordStroke>();
            ImprintSummons=new NetworkList<ImprintSummon>();
            ChaseMarks=new NetworkList<WeaponMark>();
            IrritationMarks=new NetworkList<IrritationMark>(null,NetworkVariableReadPermission.Owner);
            TreasureStars=new NetworkList<TreasureStarState>(null,NetworkVariableReadPermission.Owner);
            controller=GetComponent<CharacterController>();
            Motor=GetComponent<CharacterMotor>() ?? gameObject.AddComponent<CharacterMotor>();Motor.Initialize(Catalog.Movement);
            Motor.Dashed+=OnLocalDash;
            var placeholder=transform.Find("Visual");if(placeholder) placeholder.gameObject.SetActive(false);
            var hero=new GameObject("Nebula Hero"){layer=2};hero.transform.SetParent(transform,false);hero.transform.localPosition=Vector3.up*.92f;
            visual=hero.transform;
            heroVisual=hero.AddComponent<NebulaHeroVisual>();heroVisual.Owner=this;heroVisual.Initialize(Catalog.HeroAppearance);
        }
        public override void OnNetworkSpawn()
        {
            ResetInventoryDragState();
            Items.OnListChanged+=OnItems;FieldRevision.OnValueChanged+=OnFieldRevision;ActionSequence.OnValueChanged+=OnAction;
            if(IsServer)
            {
                PublishBoard(); Health.Value=MaxHealth; Flow.Value=MaxFlow;
            }
            else ReadItems();
            if(IsOwner)
            {
                Local=this;
                Motor.Landed+=OnLocalLanding;
                Motor.Jumped+=OnPlanetLocalJump;
                var camera=Camera.main;
                if(camera) { orbitCamera=camera.GetComponent<OrbitCamera>(); orbitCamera.Target=transform; }
                ProfileServerRpc(AstralSession.Instance.Victories);
            }
        }
        void AddStarter(string id,Cell cell)
        {
            var asset=Catalog.Star(id); if(asset) Inventory.Add(new InventoryItem(nextItemId++,asset.Spec,cell));
        }
        [ServerRpc] void ProfileServerRpc(int victories)
        {
            if(profileReceived) return;
            profileReceived=true; reportedVictories=Mathf.Clamp(victories,0,10000);
        }
        void OnItems(NetworkListEvent<InventoryItemState> change) { if(!publishing) inventoryDirty=true; }
        // NetworkList's Full delta intentionally skips OnListChanged. The revision also
        // invalidates derived state after a full snapshot or a late client synchronization.
        void OnFieldRevision(int old,int value) { if(!publishing) inventoryDirty=true; }
        void ReadItems()
        {
            Inventory.Clear();
            foreach(var item in Items)
            {
                var asset=Catalog.Star(item.Definition.ToString());if(!asset) continue;
                Inventory.Add(item.Restore(asset.Spec));
                nextItemId=Mathf.Max(nextItemId,item.Id+1);
            }
            Build=FreeField.Evaluate(Inventory,Build);inventoryDirty=false;InventoryRevision++;
        }
        void PublishBoard()
        {
            FreeField.RememberLinks(Inventory);Build=FreeField.Evaluate(Inventory,Build);InventoryRevision++;publishing=true;
            bool newPlanet=false;
            try
            {
                for(int i=0;i<Inventory.Count;i++)
                {
                    var item=Inventory[i];var state=InventoryItemState.Capture(item);
                    if(item.IsPlanet && acquiredPlanets.Add(item.Spec.Id)) newPlanet=true;
                    if(i<Items.Count) { if(!Items[i].Equals(state)) Items[i]=state; } else Items.Add(state);
                }
                while(Items.Count>Inventory.Count) Items.RemoveAt(Items.Count-1);
                FieldRevision.Value++;
            }
            finally { publishing=false; }
            if(newPlanet) RefreshPlanetRewardAvailability();
            Health.Value=Mathf.Min(Health.Value,MaxHealth);Flow.Value=Mathf.Min(Flow.Value,MaxFlow);
            if(methuselahBossSeen) UpdateMethuselah(false);
        }
        public bool CanEditField => IsSpawned && Health.Value>0 && RunDirector.Instance && !RunDirector.Ended(RunDirector.Instance.Phase.Value);
        public void MoveItem(int id,float x,float y,bool onField) => MoveItemServerRpc(id,x,y,onField);
        [ServerRpc] void MoveItemServerRpc(int id,float x,float y,bool onField)
        {
            if(!CanEditField || !float.IsFinite(x) || !float.IsFinite(y) || Mathf.Abs(x)>4 || Mathf.Abs(y)>4) return;
            if(ApplyDirectInventoryMove(id,x,y,onField)) PublishBoard();
        }
        public void MoveStar(int id,Cell cell) => MoveItem(id,(cell.X-3)*.38f,(cell.Y-3)*.38f,cell.X>=0 && cell.Y>=0);
        void OfferPlanets(RoomKind source)
        {
            if(!IsServer || PendingReward.Value>0) return;
            RewardSource.Value=source;RewardKind.Value=ItemKind.Planet;PendingReward.Value=1;GenerateOffers();
        }
        void GenerateOffers()
        {
            RewardDraft.Value++;
            var rng=new System.Random(RunDirector.Instance.Seed.Value^((int)OwnerClientId*397)^(RewardDraft.Value*31));
            var indices=StarProgression.Draft(StarSpecs,RewardKind.Value,rng,ownedPlanets:acquiredPlanets);
            Offers.Value=new FixedString128Bytes(string.Join(",",indices));
            if(indices.Length==0) CloseExhaustedPlanetRewards();
        }
        void RefreshPlanetRewardAvailability()
        {
            if(!Catalog.Stars.Any(asset=>asset && asset.Spec.Kind==ItemKind.Planet && !acquiredPlanets.Contains(asset.Spec.Id)))
                CloseExhaustedPlanetRewards();
            else if(PendingReward.Value>0 && RewardIndices.Any(i=>acquiredPlanets.Contains(Catalog.Stars[i].Spec.Id)))
                GenerateOffers();
        }
        void CloseExhaustedPlanetRewards()
        {
            BossRewardClaimed.Value=true;PlanetariumClaimed.Value=true;PendingReward.Value=0;Offers.Value=default;
        }
        public int[] RewardIndices => Offers.Value.ToString().Split(',').Where(s=>int.TryParse(s,out _)).Select(int.Parse).ToArray();
        public void TakeReward(int index) => TakeRewardServerRpc(index,RewardDraft.Value);
        [ServerRpc] void TakeRewardServerRpc(int index,int draft)
        {
            if(Health.Value<=0 || RunDirector.Instance.Phase.Value!=RunPhase.Sanctuary || draft!=RewardDraft.Value || PendingReward.Value==0 ||
                index<0 || index>=Catalog.Stars.Length || !RewardIndices.Contains(index) || acquiredPlanets.Contains(Catalog.Stars[index].Spec.Id)) return;
            if(RewardSource.Value==RoomKind.Planetarium) PlanetariumClaimed.Value=true;
            PendingReward.Value=0;Offers.Value=default;
            StoreReward(index);
        }
        void StoreReward(int index)
        {
            Inventory.Add(new InventoryItem(nextItemId++,Catalog.Stars[index].Spec,new Cell(-1,-1)));
            PublishBoard();
        }
        public void ReplaceReward(int index,int slot) => TakeReward(index);
        public bool TryAdminGiveStar(int index,int amount,int replaceSlot,out string message)
        {
            if(!CanUseAdminPanel) { message="Выдача доступна только хозяину экспедиции.";return false; }
            if(index<0 || index>=Catalog.Stars.Length || !Catalog.Stars[index] || amount<1 || amount>100)
            { message="Выбери предмет и количество от 1 до 100.";return false; }
            var asset=Catalog.Stars[index];
            for(int i=0;i<amount;i++) Inventory.Add(new InventoryItem(nextItemId++,asset.Spec,new Cell(-1,-1)));
            PublishBoard();message="В Хранилище: "+asset.Spec.Name+" × "+amount;return true;
        }
        public void ChooseForm(WeaponForm form) => EvolveServerRpc((int)form,0);
        // Run start: every player picks one weapon form, which begins at stage I (no branch yet).
        public void ChooseStartingWeapon(WeaponForm form) => EvolveServerRpc(StartingWeaponCode,(int)form);
        const int StartingWeaponCode=-6;
        public bool CanChooseWeaponAtStart => Evolution.Value==0 && Health.Value>0 && RunDirector.Instance && RunDirector.Instance.IsSpawned &&
            !RunDirector.Ended(RunDirector.Instance.Phase.Value);
        public bool WeaponUnlocked(WeaponAsset weapon) => weapon && weapon.Form!=WeaponForm.Core && weapon.UnlockVictories<=(IsServer ? reportedVictories : AstralSession.Instance.Victories);
        // The carbine is not a start: it grows out of the bow at stage II.
        public static bool StartingForm(WeaponForm form) => form!=WeaponForm.Core && form!=WeaponForm.Firearm;
        bool EquipStartingWeapon(WeaponForm form)
        {
            if(!CanChooseWeaponAtStart || !StartingForm(form) || !Enum.IsDefined(typeof(WeaponForm),form)) return false;
            var weapon=Catalog.Weapon(form);
            if(!weapon || weapon.Form!=form || weapon.UnlockVictories>reportedVictories) return false;
            if(form==WeaponForm.Heavy && !HammerSpec) return false;
            if(form==WeaponForm.Sword && !Blade) return false;
            if(form==WeaponForm.Imprint && !ImprintSpec) return false;
            if(HasSword) ResetSwordCombat();
            ResetImprint();ImprintNode.Value=ImprintKind.Familiar;
            GunTuning.Value=FirearmTuning.None;ResetBow();
            if(Form.Value==WeaponForm.Heavy) CancelHammerCombat();
            Technique.Value=WeaponTechnique.Strike;
            if(form==WeaponForm.Heavy) { HammerSpecialization.Value=HammerBranch.Universal;HammerTechnique.Value=HammerMastery.None; }
            Form.Value=form;Evolution.Value=1;serverNextAttack=0;
            return true;
        }
        public void ChooseTechnique(WeaponTechnique technique) => EvolveServerRpc(-1,(int)technique);
        public void ChooseHammerBranch(HammerBranch branch) => EvolveServerRpc(-4,(int)branch);
        public void MasterWeapon() => EvolveServerRpc(-2,0);
        public void ChooseHammerMastery(HammerMastery mastery) => EvolveServerRpc(-3,(int)mastery);
        [ServerRpc] void EvolveServerRpc(int form,int choice)
        {
            var run=RunDirector.Instance;
            if(Health.Value<=0) return;
            if(form==StartingWeaponCode) { EquipStartingWeapon((WeaponForm)choice);return; }
            if(form==(int)WeaponForm.Sword && CanChooseSwordAtStart) { EquipFirstSword();return; }
            if(HasSword)
            {
                if(form==-5 && choice==Evolution.Value+1 && CanAdvanceSword)
                { ResetSwordCombat();Evolution.Value=choice; }
                return;
            }
            if(run.Phase.Value!=RunPhase.Sanctuary || (Evolution.Value==0 ? !run.FloorCleared : !EvolutionPending)) return;
            if(Evolution.Value==0 && form>0 && Enum.IsDefined(typeof(WeaponForm),form) && StartingForm((WeaponForm)form))
            {
                var weapon=Catalog.Weapon((WeaponForm)form);
                if(weapon.Form!=(WeaponForm)form || weapon.UnlockVictories>reportedVictories) return;
                if(weapon.Form==WeaponForm.Imprint && !ImprintSpec) return;
                ResetImprint();ImprintNode.Value=ImprintKind.Familiar;
                GunTuning.Value=FirearmTuning.None;ResetBow();
                Form.Value=(WeaponForm)form; Evolution.Value=1;
            }
            else if(Evolution.Value==1 && Form.Value==WeaponForm.Heavy && form==-4 &&
                (choice==(int)HammerBranch.ChargedThrow || choice==(int)HammerBranch.Axe || choice==(int)HammerBranch.Vibration))
            { CancelHammerCombat();HammerSpecialization.Value=(HammerBranch)choice;Evolution.Value=2; }
            else if(HasImprint && form==ImprintBranchCode && CanEvolveImprint(choice))
            { ResetImprint();ImprintNode.Value=(ImprintKind)choice;Evolution.Value=ImprintForms.Tier(ImprintNode.Value); }
            else if(HasBow && form==BowStageCode && choice>=0 && choice<=(int)BowStage.Glade && BowRules.Tier((BowStage)choice)==Evolution.Value+1 &&
                BowRules.Parent((BowStage)choice)==BowNode.Value)
            { ResetBow();BowNode.Value=(BowStage)choice;Evolution.Value++; }
            else if(HasBow && form==CarbineCode && Evolution.Value==1)
            { ResetBow();GunTuning.Value=FirearmTuning.None;Form.Value=WeaponForm.Firearm;Evolution.Value=2; }
            else if(HasFirearm && form==FirearmTuningCode && Evolution.Value==2 &&
                choice>=(int)FirearmTuning.Brace && choice<=(int)FirearmTuning.Close)
            { gunServerCharge=-1;ResetBow();GunTuning.Value=(FirearmTuning)choice;Evolution.Value=3; }
            else if(Evolution.Value==1 && Form.Value!=WeaponForm.Heavy && Form.Value!=WeaponForm.Imprint && !UsesMagazine && form==-1 && Enum.IsDefined(typeof(WeaponTechnique),choice))
            { Technique.Value=(WeaponTechnique)choice;Evolution.Value=2; }
            else if(Evolution.Value==2 && Form.Value!=WeaponForm.Heavy && !HasImprint && !UsesMagazine && form==-2) { ResetImprint();Evolution.Value=3; }
            else if(Evolution.Value==2 && Form.Value==WeaponForm.Heavy && form==-3 && ValidHammerMastery((HammerMastery)choice,HammerSpecialization.Value))
            { CancelHammerCombat();HammerTechnique.Value=(HammerMastery)choice;Evolution.Value=3; }
        }
        bool wasSimulationPaused;
        void Update()
        {
            if(!IsSpawned || !RunDirector.Instance || !RunDirector.Instance.IsSpawned || RunDirector.WaitingForFloor) return;
            if(IsOwner) CheckReviveInput();
            if(AstralSession.SimulationPaused) { wasSimulationPaused=true;return; }
            if(wasSimulationPaused)
            {
                wasSimulationPaused=false;
                if(!Input.GetMouseButton(1) || Input.GetMouseButtonUp(1))
                {
                    if(hammerRight) SuppressHammerInput();
                    if(localSwordCharge) SuppressSwordInput();
                }
            }
            if(inventoryDirty) ReadItems();
            if(IsServer)
            {
                TickRevival();
                Flow.Value=Mathf.Min(MaxFlow,Flow.Value+Catalog.FlowRegen*Time.deltaTime);
                if(transform.position.y<-22 && Health.Value>0)
                {
                    ReceiveDamage(CombatDamage.VoidFall(MaxHealth));
                    TeleportOwnerClientRpc(RunDirector.Instance.SafePosition);
                }
                TickPlanets();TryClaimBossReward();
                TickMars();
                TickQueuedImpacts();
                TickHammer();
                TickSword();
                TickImprint();
                TickFirearm();
                TickBattlePlanets();
                FlushBattleCues();
            }

            if(!IsOwner || !orbitCamera) return;
            Motor.Drift=Health.Value>0 ? AstralEnemy.AnomalyDrift(transform.position)+AstralEnemy.KaraxDrift(transform.position) : Vector3.zero;
            if(Health.Value<=0 || RunDirector.Ended(RunDirector.Instance.Phase.Value) || AstralHUD.CapturesInput)
            { SuppressHammerInput();SuppressSwordInput();SuppressFirearmInput();ApplyGravity();return; }
            orbitCamera.AimFov=0;
            Move();
            if(Form.Value==WeaponForm.Heavy) ReadHammerInput();
            else if(HasSword) ReadSwordInput();
            else if(Form.Value==WeaponForm.Imprint) ReadImprintInput();
            else if(HasFirearm) ReadFirearmInput();
            else if(HasBow) ReadBowInput();
            else if(Input.GetMouseButton(0) && Time.time>=nextAttack)
            {
                nextAttack=Time.time+Weapon.Interval/((1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint)*PlanetOrdinaryRate);
                Vector3 aim=orbitCamera.WeaponSightline(transform.position+Vector3.up,Weapon.Range);
                // The remote owner can load the swing while the accepted attack travels back.
                if(!IsServer && heroVisual && RunDirector.Instance.Phase.Value==RunPhase.Combat && Flow.Value>=Weapon.FlowCost)
                    heroVisual.WeaponGesture(aim,-3.25f,.11f);
                AttackServerRpc(aim,false);ApplyFormWeight(aim,false);
            }
            if(Form.Value!=WeaponForm.Heavy && !HasSword && Form.Value!=WeaponForm.Imprint && !UsesMagazine && Input.GetMouseButtonDown(1))
            {
                if(Evolution.Value>=3)
                {
                    Vector3 aim=orbitCamera.WeaponSightline(transform.position+Vector3.up,Weapon.Range*1.7f);
                    if(Flow.Value>=Weapon.FlowCost+24) ApplyFormWeight(aim,true);
                    AttackServerRpc(aim,true);
                }
                else GuardServerRpc();
            }
            if(Input.GetKeyDown(KeyCode.F)) GuardServerRpc();
            if(Input.GetKeyDown(KeyCode.E)) Interact();
            ReadKaraxInput();
            if(Input.GetKeyDown(KeyCode.Q)) RecallServerRpc();
        }
        void ApplyGravity()
        {
            var input=new MotorInput{Hover=WellActive};
            DriveSwordMovement(ref input);
            Motor.Tick(input,Catalog.MoveSpeed,Catalog.SprintMultiplier,Catalog.JumpHeight,Catalog.DashSpeed,Catalog.DashCooldown,Time.deltaTime);
        }
        void Move()
        {
            Vector3 forward=orbitCamera.Forward,right=Vector3.Cross(Vector3.up,forward);
            var input=new MotorInput{Move=forward*Input.GetAxisRaw("Vertical")+right*Input.GetAxisRaw("Horizontal"),Sprint=Input.GetKey(KeyCode.LeftShift),JumpPressed=Input.GetKeyDown(KeyCode.Space),JumpHeld=Input.GetKey(KeyCode.Space),DashPressed=Input.GetKeyDown(KeyCode.LeftControl),Hover=WellActive};
            float speed=Catalog.MoveSpeed*(1+Stats[AttributeKind.Reson]*StarProgression.MovePerPoint)*HammerMoveFactor*PlanetMoveMultiplier*FirearmMoveFactor*MeleeMoveFactor;
            TickWeaponWeight();
            bool thrust=DriveSwordMovement(ref input);
            Motor.Tick(input,speed,Catalog.SprintMultiplier,Catalog.JumpHeight,Catalog.DashSpeed,Catalog.DashCooldown,Time.deltaTime);
            Vector3 movement=Motor.Velocity;movement.y=0;
            // A drawn gun keeps the hero square to the camera, so strafing reads as aiming.
            Vector3 look=Input.GetMouseButton(0) || Input.GetMouseButton(1) || HammerBusy || UsesMagazine ? forward : movement;
            if(thrust || HasSword && Sword.Value.Action==SwordAction.Slash) look=Vector3.ProjectOnPlane(Sword.Value.Aim,Vector3.up);
            if(HasImprint)
            {
                var lash=VisibleLash;
                if(lash.Side!=0 && CombatTime<lash.Started+lash.Duration*.78f) look=Vector3.ProjectOnPlane(lash.Aim,Vector3.up);
            }
            if(look.sqrMagnitude>.01f) transform.rotation=Quaternion.Slerp(transform.rotation,Quaternion.LookRotation(look),1-Mathf.Exp(-18*Time.deltaTime));
        }
        void OnLocalDash()
        {
            if(!IsSpawned || !IsOwner || Health.Value<=0) return;
            PlayOwnMovement(GameSound.Dash);
            CancelLocalFirearmCharge();WeaponDashLocal();
            DashServerRpc(Motor.DashDirection,orbitCamera ? orbitCamera.Forward : transform.forward);
        }
        [ServerRpc] void DashServerRpc(Vector3 direction,Vector3 aim)
        {
            if(Health.Value<=0 || Time.time<serverNextDash || !PlanetFinite(direction) || !PlanetFinite(aim) ||
                direction.sqrMagnitude>2 || aim.sqrMagnitude>2) return;
            // A dash keeps a held weapon charge (sword, hammer); it still cancels a committed swing.
            if(Hammer.Value.Action!=HammerAction.Charge) InterruptHammer();
            CancelGunCharge();WeaponDashServer(direction);
            serverNextDash=Time.time+Catalog.DashCooldown; invulnerableUntil=Time.time+.16f;MarkAction();TriggerDashItems();
            BeginBattleDash(direction,aim);
            RemoteMovementSoundClientRpc(GameSound.Dash,255);
            Flow.Value=Mathf.Min(MaxFlow,Flow.Value+Catalog.DashFlow);
        }
        void TriggerDashItems() { QueueMars();QueuePlanetDash(); }
        [ServerRpc] void GuardServerRpc()
        {
            if(Health.Value<=0 || Time.time<nextGuard) return;
            if(!InterruptHammer()) return;
            if(Sword.Value.Action==SwordAction.Thrust || Sword.Value.Action==SwordAction.Slash) return;
            CancelSwordCharge();
            MarkAction();nextGuard=Time.time+.85f; guardUntil=Time.time+.6f; parryUntil=Time.time+Weapon.ParryWindow;
            EffectClientRpc(transform.position+Vector3.up,CosmicVisuals.Mint,.6f);
        }
        public void ReceiveDamage(float damage) => ReceiveDamage(damage, transform.position);

        internal void ReceiveDamage(float damage, Vector3 source)
        {
            if(!IsServer || Health.Value<=0 || !(damage>0) || !float.IsFinite(damage) || Time.time<invulnerableUntil) return;
            if(AdminInvulnerable.Value && RunDirector.Instance.AdminTraining.Value) return;
            if(Time.time<parryUntil)
            {
                Flow.Value=Mathf.Min(MaxFlow,Flow.Value+Catalog.ParryFlow); invulnerableUntil=Time.time+.2f;
                PlayerSoundClientRpc(GameSound.Parry,transform.position+Vector3.up);
                EffectClientRpc(transform.position+Vector3.up,Color.white,1.5f); return;
            }
            float before=Health.Value;
            float reduction=Time.time<guardUntil ? Weapon.BlockReduction : 0;
            float after=CombatDamage.HealthAfterHit(before,AbsorbImprintCover(AbsorbPlanetShield(AbsorbCarapace(damage*(1-Mathf.Clamp01(reduction))))));
            if(after<=0 && TryNucleus())
            {
                NotifyPlanetDamageTaken(damage);
                return;
            }
            Health.Value=after;
            if(after>=before) return;
            NotifyPlanetDamageTaken(before-after);
            if(after<=0) { CancelHammerCombat();ResetSwordCombat();ResetImprint(); }
            Vector3 towardSource=source-transform.position;
            towardSource.y=0;
            HurtClientRpc(before,after,MaxHealth,towardSource.sqrMagnitude>.04f ? towardSource.normalized : Vector3.zero);
        }
        [ClientRpc] void HurtClientRpc(float before, float after, float maximum, Vector3 towardSource)
        {
            IncomingDamage.Record(before,after,maximum,towardSource,Time.unscaledTime);
            // The hero feels the hit: a kick away from the source, scaled by the share of health lost.
            if(IsOwner && orbitCamera && orbitCamera.Target==transform)
                orbitCamera.Shake(.06f+.3f*Mathf.Clamp01((before-after)/Mathf.Max(1,maximum)),.26f,-towardSource);
            GameplayAudio.Play(GameSound.Hurt,NetworkObjectId,transform.position+Vector3.up,IsOwner);
        }
        Vector3 RaisedMeleeAim(Vector3 aim)
        {
            Vector3 flat=Vector3.ProjectOnPlane(aim,Vector3.up);
            if(flat.sqrMagnitude<.0001f) flat=transform.forward;
            return (flat+Vector3.up*Mathf.Clamp(aim.y,0,flat.magnitude*.7f)).normalized;
        }
        [ServerRpc] void AttackServerRpc(Vector3 aim,bool alternate)
        {
            if(Form.Value==WeaponForm.Heavy || HasSword || Form.Value==WeaponForm.Imprint || UsesMagazine) return;
            if(Health.Value<=0 || Time.time<serverNextAttack || RunDirector.Instance.Phase.Value!=RunPhase.Combat) return;
            if(!float.IsFinite(aim.x) || !float.IsFinite(aim.y) || !float.IsFinite(aim.z) || aim.sqrMagnitude<.01f || aim.sqrMagnitude>4) return;
            NotePlanetAim(aim);
            if(alternate && Evolution.Value<3) return;
            float cost=Weapon.FlowCost+(alternate ? 24 : 0);
            if(Flow.Value<cost) return;
            MarkAction();Flow.Value-=cost;
            var planetAttack=BeginPlanetAttack(alternate,aim,cost);
            serverNextAttack=Time.time+Weapon.Interval/((1+Stats[AttributeKind.Reson]*StarProgression.AttackPerPoint)*(alternate ? PlanetSpecialRate : PlanetOrdinaryRate))*(alternate ? 1.4f : 1);
            bool ranged=Form.Value==WeaponForm.Emitter;
            float range=Weapon.Range*(alternate ? 1.7f : 1)+(ranged ? 0 : MeleeReachPadding), angle=(ranged ? 16 : Weapon.Arc+MeleeArcPadding)*.5f;
            Vector3 source=transform.position+Vector3.up;
            Vector3 direction=aim.normalized;
            if(!ranged) direction=RaisedMeleeAim(direction);
            var technique=ActiveTechnique;
            var stats=Stats;
            float damage=WeaponImpact(alternate).Evaluate(stats);
            float decay=technique==WeaponTechnique.Decay ? CombatDamage.DecayTick.Evaluate(stats) : 0;
            PresentNonHammerAttack(source,direction,range,angle*2,alternate,technique);
            var contacts=new List<(AstralEnemy Enemy,Vector3 Point)>();
            foreach(var enemy in AstralEnemy.Snapshot)
            {
                if(!enemy.IsSpawned || enemy.Health.Value<=0) continue;
                if(!enemy.TryBodySector(source,direction,range,angle,out var contact,out _)) continue;
                contacts.Add((enemy,contact));
            }
            // Targets are struck in swing order with a short beat between them; Flow grows per target.
            if(StrikeSector(source,direction,contacts,damage,decay,alternate,ranged,technique,planetAttack)==0) PlayerSoundClientRpc(GameSound.Miss,source);
            if(alternate && Form.Value==WeaponForm.Aegis) { guardUntil=Time.time+1.5f; parryUntil=Time.time+.3f; }
        }
        [ServerRpc] void InteractServerRpc()
        {
            if(Health.Value<=0 || Time.time<nextInteract) return;
            nextInteract=Time.time+1;
            if(Vector3.Distance(transform.position,SectorWorld.Instance.PortalPosition)<4) RunDirector.Instance.NextSector(this);
        }
        [ServerRpc] void RecallServerRpc()
        {
            if(RunDirector.Instance.Phase.Value==RunPhase.Sanctuary) TeleportOwnerClientRpc(RunDirector.Instance.SafePosition);
        }
        public void Recover(float fraction)
        {
            if(!IsServer) return;
            Health.Value=Mathf.Min(MaxHealth,Health.Value+MaxHealth*fraction); Flow.Value=MaxFlow;
        }
        [ClientRpc] public void TeleportOwnerClientRpc(Vector3 position)
        {
            if(IsOwner) TeleportBody(position);
        }
        void TeleportBody(Vector3 position)
        {
            controller.enabled=false;transform.position=position;
            if(TryGetComponent<OwnerNetworkTransform>(out var sync) && sync.IsSpawned)
            {
                if(IsOwner) sync.Teleport(position,transform.rotation,transform.localScale);
                else if(IsServer) sync.ShowServerBlink(position);
            }
            controller.enabled=true;Motor.ResetMotion();Physics.SyncTransforms();
            secondJumpForPlanets=false;
        }
        [ClientRpc] void EffectClientRpc(Vector3 position,Color color,float size)
        {
            if(!IsOwner) color.a*=Catalog.FriendlyEffectOpacity;
            CosmicVisuals.Burst(position,color,size);
        }
        public override void OnNetworkDespawn()
        {
            holdingRevive=false;
            reviveTarget=null;
            if(heroVisual) heroVisual.DismissSummonViews();
            ClearTreasureVisuals();
            Motor.Landed-=OnLocalLanding;
            Motor.Jumped-=OnPlanetLocalJump;
            PlanetBattleVfx.ClearOwner(this);
            IncomingDamage=default;
            ResetInventoryDragState();
            DisposeHammer();
            Items.OnListChanged-=OnItems;FieldRevision.OnValueChanged-=OnFieldRevision;ActionSequence.OnValueChanged-=OnAction;
            pendingMars.Clear();
            foreach(var effect in marsVisuals.Values) if(effect) effect.Resolve(false);marsVisuals.Clear();
            if(IsOwner && Local==this) Local=null;
        }
    }
}

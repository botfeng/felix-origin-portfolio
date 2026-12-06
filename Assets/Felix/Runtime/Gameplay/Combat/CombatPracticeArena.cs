#nullable enable

using System;
using System.Globalization;
using System.Text;
using Felix.Core.Combat;
using Felix.Core.Skills;
using Felix.Data;
using Felix.Runtime.AI;
using Felix.Runtime.Adventure;
using Felix.Runtime.Gameplay.Bootstrap;
using Felix.Runtime.Cameras;
using Felix.Runtime.Characters;
using Felix.Runtime.Input;
using Felix.Runtime.Skills;
using TMPro;
using L = Felix.Runtime.UI.GameLanguage;
using UnityEngine;

namespace Felix.Runtime.Combat
{
    [DefaultExecutionOrder(10)]
    public sealed class CombatPracticeArena : MonoBehaviour
    {
        [SerializeField] private ThirdPersonPlayerController player = null!;
        [SerializeField] private ThirdPersonCameraRig cameraRig = null!;
        [SerializeField] private DevelopmentTestSafetyZone movementSafety = null!;
        [SerializeField] private CombatantProfile profile = null!;
        [SerializeField] private MeleeSkillLoadout swordsmanLoadout = null!;
        [SerializeField] private GameObject skillHud = null!;
        [SerializeField] private TMP_Text skillReadout = null!;
        [SerializeField] private Transform spawn = null!;
        [SerializeField] private GameObject arena = null!;
        [SerializeField] private GameObject entry = null!;
        [SerializeField] private GameObject probePanel = null!;
        [SerializeField] private GameObject controls = null!;
        [SerializeField] private TMP_Text drillTitle = null!;
        [SerializeField] private TMP_Text objective = null!;
        [SerializeField] private TMP_Text readout = null!;
        [SerializeField] private Drill[] drills = Array.Empty<Drill>();

        [SerializeField] private HitStopController? hitStop;

        private AdventureTrial? adventure;
        private EquipmentAppearance? practiceAppearance;
        private RangedCombat? ranged;
        private PrimaryAttackSequence? primary;
        private bool shoulderAfterPrimary;
        internal static readonly bool LegacyPrimary = Array.IndexOf(Environment.GetCommandLineArgs(), "-felixLegacyPrimary") >= 0;
        private string practiceClass = Felix.Core.Adventure.TrialCharacter.Swordsman;
        internal string ClassId => adventure?.Character.ClassId ?? practiceClass;
        internal bool IsRanged => ranged != null;
        internal float ChargeFraction => ranged?.ChargeFraction ?? 0f;
        internal bool Charging => ranged?.Charging == true;
        internal bool ManualAimActive => ranged?.ManualAimActive == true && input.ChargeHeld &&
            cameraRig.AllowsCombatInput && !HitStopController.IsMenuPaused;
        internal int FlyingCount => ranged?.InFlight ?? 0;
        private void OnApplicationFocus(bool focused)
        {
            if (focused) return;
            CancelPrimary();
            ranged?.Interrupt();
        }
        public event Action<Guid,ProjectileEnd>? ProjectileEnded;
        public void CyclePracticeClass()
        {
            if(!IsInArena || adventure!=null || HitStopController.IsFrozen) return;
            practiceClass=practiceClass==Felix.Core.Adventure.TrialCharacter.Swordsman ? Felix.Core.Adventure.TrialCharacter.Mage :
                practiceClass==Felix.Core.Adventure.TrialCharacter.Mage ? Felix.Core.Adventure.TrialCharacter.Archer : Felix.Core.Adventure.TrialCharacter.Swordsman;
            ResetEncounter();
        }
        private TrialPauseMenu menus = null!;
        private PlayerInputAdapter input = null!;
        private MeleeAttackBehaviour? attack;
        private MeleeSkillController? skills;
        private int rejectedSlot, previousHitSlot, previousHitIndex;
        private float previousHitDamage, criticalNoticeUntil;
        private string rejectionKey = string.Empty;
        private string DeathNotice => L.Get(adventure != null ? "skill.respawn" : "skill.reset");
        private bool hasHit;
        private int activeSlot;
        private float lastDamageTaken;
        private readonly StringBuilder skillText = new();
        private int drillIndex;
        private AttackPhase displayedPhase;
        private Vector3 returnPosition;
        private Vector3 returnFacing;
        private bool restoreMovementSafety;

        public bool IsInArena { get; private set; }
        public EnemyTrialEncounter? ActiveEnemyTrial => IsInArena ? CurrentDrill.Encounter : null;
        public MeleeSkillController? ActiveSkills => skills;
        public string SkillNotice => rejectionKey.Length == 0
            ? Time.unscaledTime < criticalNoticeUntil ? L.Format("rpg.hitCritical", previousHitDamage) : string.Empty
            : rejectedSlot < 0 ? DeathNotice :
            L.Format("skill.fail",skills!.SkillName(rejectedSlot),L.Get(rejectionKey));
        public bool IsAdventure => adventure != null;
        public bool HitStopEnabled => hitStop != null && hitStop.IsEnabled;

        public void SetHitStopEnabled(bool value) => hitStop?.SetEnabled(value);
        private Drill CurrentDrill => drills[drillIndex];
        private Transform CurrentSpawn => CurrentDrill.Spawn != null ? CurrentDrill.Spawn : spawn;

        private void Awake() => input = player.GetComponent<PlayerInputAdapter>();
        private void OnEnable()
        {
            if(player!=null && player.TryGetComponent<Felix.Runtime.Presentation.TrialActorVisual>(out var visual)) visual.PoseApplied+=ApplyRangedPose;
        }
        private void ApplyRangedPose()
        {
            if (ranged?.Mount == null || skills == null || skills.Owner.IsDead) return;
            var reviewed = player.GetComponent<Felix.Runtime.Presentation.TrialActorVisual>();
            if (reviewed != null && reviewed.Reviewed != null)
            {
                reviewed.AimReviewed(ranged.ArcherFrame, ranged.VisualAim(Camera.main));
                return;
            }
            Transform weapon = ranged.Mount.parent;
            var visual = player.GetComponent<Felix.Runtime.Presentation.TrialActorVisual>();
            if (ClassId == Felix.Core.Adventure.TrialCharacter.Archer && visual != null &&
                visual.FitHeroArcher(weapon,ranged.ArcherFrame,ranged.Raise,cameraRig.Pitch)) return;
            if (player.IsDodging) return;
            ClassWeapon.Pose(player.transform.Find("PoseRoot"), weapon, ClassId, ranged.DrawPose, ranged.Raise, ranged.Recoil, cameraRig.Pitch);
            if (visual != null) visual.FitHeroRanged(weapon, ClassId, ranged.DrawPose, ranged.Raise, ranged.Recoil);
        }

        private void Start()
        {
            GameSession? session = FindAnyObjectByType<GameSession>();
            menus = gameObject.AddComponent<TrialPauseMenu>();
            menus.Initialize(input, cameraRig, hitStop!, FindAnyObjectByType<Felix.Runtime.Presentation.TrialBattleHud>().transform);
            if (session?.Adventure == null) return;
            int index = Array.FindIndex(drills, drill => drill.Encounter != null);
            if (index < 0) throw new InvalidOperationException("Adventure requires Ash Court.");
            adventure = gameObject.AddComponent<AdventureTrial>();
            adventure.Initialize(session, this, player, cameraRig, menus);
            EnterArena(index);
        }

        public void EnterArena()
        {
            if (adventure == null) EnterArena(0);
        }

        private void EnterArena(int index)
        {
            if (IsInArena)
            {
                return;
            }

            if (attack == null)
            {
                var owner = player.gameObject.AddComponent<CombatantBehaviour>();
                owner.Initialize(profile, CombatFaction.Player);
                attack = player.gameObject.AddComponent<MeleeAttackBehaviour>();
            }
            attack.enabled = true;
            attack.HitLanded += OnHitLanded;
            attack.FirstImpactInWindow += OnImpact;
            returnPosition = player.transform.position;
            returnFacing = player.transform.forward;
            restoreMovementSafety = movementSafety.enabled;
            movementSafety.enabled = false;
            IsInArena = true;
            arena.SetActive(true);
            entry.SetActive(false);
            probePanel.SetActive(false);
            controls.SetActive(adventure == null);
            skillHud.SetActive(adventure == null);
            drillIndex = index;
            ResetEncounter();
        }

        public void NextDrill()
        {
            if (!IsInArena || adventure != null)
            {
                return;
            }

            CurrentDrill.Deactivate();
            drillIndex = (drillIndex + 1) % drills.Length;
            ResetDrill();
        }

        public void SelectEnemyTrial()
        {
            if (!IsInArena || adventure != null)
            {
                return;
            }

            int next = Array.FindIndex(drills, drill => drill.Encounter != null);
            if (next >= 0 && next != drillIndex)
            {
                CurrentDrill.Deactivate();
                drillIndex = next;
                ResetDrill();
            }
        }

        public void ResetDrill()
        {
            if (adventure == null) ResetEncounter();
        }

        internal void LockAdventureInput(bool locked)
        {
            if (locked) CancelPrimary();
            player.SetCombatInputLocked(locked || skills?.Owner.IsDead == true);
        }

        internal void RebindAdventureClass()
        {
            if (adventure == null) return;
            Vector3 position = player.transform.position;
            Vector3 facing = player.transform.forward;
            ResetEncounter();
            player.ResetAt(position, facing);
            Physics.SyncTransforms();
        }

        internal void CancelAdventureActions()
        {
            CancelPrimary();
            attack?.Cancel();
            ranged?.Clear();
            cameraRig.SetShoulderAim(false);
            Felix.Runtime.Presentation.CombatVfx.ClearScene(gameObject.scene);
        }

        internal void RespawnAdventure()
        {
            if (adventure != null && skills?.Owner.IsDead == true) ResetEncounter();
        }

        private void ResetEncounter()
        {
            if (!IsInArena)
            {
                return;
            }

            menus.Close();
            hitStop?.Cancel();
            Felix.Runtime.Presentation.CombatVfx.ClearScene(gameObject.scene);
            primary?.Dispose();
            primary = null;
            attack!.Cancel();
            UnbindPlayerLife();
            skills?.Dispose();
            adventure?.ClearDrops();
            attack.Owner.ResetForValidation(adventure?.Character.Stats);
            cameraRig.SetShoulderAim(false);
            ranged?.Dispose();
            ranged=null;
            var characterView = player.GetComponent<Felix.Runtime.Presentation.TrialActorVisual>();
            characterView?.Reviewed?.SetClass(ClassId);
            characterView?.HideLegacyEquipment();
            var kit=RangedLoadout.For(ClassId);
            if (adventure==null && (kit!=null || practiceAppearance!=null))
            {
                practiceAppearance ??= new EquipmentAppearance(player.transform.Find("PoseRoot"));
                practiceAppearance.SetClass(ClassId,false);
            }
            if (kit != null)
            {
                ranged=new RangedCombat(kit,player,attack.Owner,CurrentDrill.Encounter!=null ? hitStop! : null!,(hit,slot)=>{OnHitLanded(hit);previousHitSlot=slot;});
                ranged.Ended+=(id,reason)=>ProjectileEnded?.Invoke(id,reason);
                ranged.Mount=characterView?.Reviewed?.Muzzle(ClassId==Felix.Core.Adventure.TrialCharacter.Archer) ?? player.transform.Find("PoseRoot/LeftShoulder/"+(ClassId==Felix.Core.Adventure.TrialCharacter.Mage ? "Runic codex" : "Ash longbow")+"/Cast point");
                skills=new MeleeSkillController(attack,swordsmanLoadout,kit,ranged,adventure?.StartingResource);
            }
            else skills = new MeleeSkillController(attack, adventure?.StartingSwordTechniques ?? swordsmanLoadout);
            skills.GrowthOwner=adventure?.Character;
            shoulderAfterPrimary = false;
            if (!LegacyPrimary && PrimaryAttackCatalog.Load().Find(ClassId) is { } chain)
                primary = new PrimaryAttackSequence(chain, player, attack, ranged, skills);
            if (characterView != null) characterView.PrimarySequence = primary;
            player.BeforeFootDodge = primary != null ? primary.CancelForDodge : null;
            player.BeforeFootTravel = primary != null ? primary.ResumeMovement : null;
            skills.Owner.Hit += OnPlayerHit;
            skills.Owner.Died += OnPlayerDefeated;
            player.SetCombatInputLocked(false);
            lastDamageTaken = 0f;
            rejectionKey = string.Empty;
            hasHit = false;
            CurrentDrill.Reset();
            ResetPosition();
            // Ash Court opts into hit stop. The static drills retain their continuous timing.
            attack.SetHitStop(CurrentDrill.Encounter != null ? hitStop : null);
            if (adventure?.InSpring != true && CurrentDrill.Encounter is { } encounter)
                encounter.Begin(attack.Owner, hitStop, adventure != null ? adventure.ReceiveReward : null);
            RefreshReadout();
            RefreshSkillReadout();
        }

        public void LeaveArena()
        {
            if (!IsInArena || adventure != null)
            {
                return;
            }

            StopCombat();
            player.ResetAt(returnPosition, returnFacing);
            movementSafety.enabled = restoreMovementSafety;
            arena.SetActive(false);
            controls.SetActive(false);
            probePanel.SetActive(true);
            entry.SetActive(true);
        }

        private void OnDisable()
        {
            if(player!=null && player.TryGetComponent<Felix.Runtime.Presentation.TrialActorVisual>(out var visual)) visual.PoseApplied -= ApplyRangedPose;
            if (IsInArena)
            {
                StopCombat();
            }
        }

        private void StopCombat()
        {
            CancelPrimary();
            primary?.Dispose();
            primary = null;
            if (player != null)
            {
                player.BeforeFootDodge = null;
                player.BeforeFootTravel = null;
                if (player.TryGetComponent<Felix.Runtime.Presentation.TrialActorVisual>(out var visual))
                    visual.PrimarySequence = null;
            }
            hitStop?.Cancel();
            Felix.Runtime.Presentation.CombatVfx.ClearScene(gameObject.scene);
            cameraRig.SetShoulderAim(false);
            ranged?.Dispose(); ranged=null;
            practiceAppearance?.SetClass(Felix.Core.Adventure.TrialCharacter.Swordsman,false);
            practiceAppearance?.Dispose();practiceAppearance=null;
            IsInArena = false;
            CurrentDrill.Deactivate();
            UnbindPlayerLife();
            skills?.Dispose();
            skills = null;
            if (player != null)
            {
                player.SetCombatInputLocked(false);
            }
            if (skillHud != null)
            {
                skillHud.SetActive(false);
            }
            if (attack != null)
            {
                attack.HitLanded -= OnHitLanded;
                attack.FirstImpactInWindow -= OnImpact;
                attack.Cancel();
                attack.enabled = false;
            }
        }

        private void Update()
        {
            bool allowed = IsInArena && cameraRig.AllowsCombatInput && !HitStopController.IsMenuPaused;
            bool groundPrimary = allowed && player.IsGrounded && !player.IsRiding && !player.IsDodging &&
                skills?.Owner is { IsDead: false, IsRetired: false } actor && !actor.Statuses.BlocksAttacks;
            if (!groundPrimary) CancelPrimary();
            if (ranged != null && (!cameraRig.AllowsCombatInput || HitStopController.IsMenuPaused ||
                !input.ChargeHeld || (ranged.ShoulderHeld && !ranged.ManualAimActive)))
            {
                CancelRangedAim();
            }
            if (!IsInArena || HitStopController.IsFrozen || Time.deltaTime <= 0f)
            {
                if (groundPrimary && primary?.InProgress == true && input.MenuTransitionFrame != Time.frameCount &&
                    input.TryReadAttackPress(out var stoppedPointer) && cameraRig.AllowsAttackPress(stoppedPointer))
                    primary.BufferPress();
                return;
            }

            bool inputFrame = input.MenuTransitionFrame != Time.frameCount;
            bool primaryPress = inputFrame && input.TryReadAttackPress(out Vector2 pointer) && cameraRig.AllowsAttackPress(pointer);
            int skillSlot = 0;
            bool skillPress = inputFrame && allowed && !primaryPress && input.TryReadSkillPress(out skillSlot);
            skills!.Tick(Time.deltaTime);
            bool earlySkill = skillPress && primary?.InProgress == true;
            bool skillStarted = earlySkill && UseSkill(skillSlot) == SkillUseResult.Started;
            if (ranged != null)
            {
                if (!input.ChargeHeld) shoulderAfterPrimary = false;
                if (inputFrame && allowed && input.ChargePressed && input.ChargeHeld && primary?.InProgress == true)
                    shoulderAfterPrimary = true;
            }
            ranged?.Tick(Time.deltaTime);
            if (primary?.AfterCombatTick(groundPrimary && inputFrame && !shoulderAfterPrimary && !skillStarted) is { } next)
                ReportSkill(0, next);
            if (!inputFrame) return;
            if (adventure==null && cameraRig.AllowsCombatInput && UnityEngine.InputSystem.Keyboard.current?.tabKey.wasPressedThisFrame==true)
            { CyclePracticeClass(); return; }
            if (ranged!=null && cameraRig.AllowsCombatInput)
            {
                if (input.ChargeHeld && (input.ChargePressed || shoulderAfterPrimary) && primary?.InProgress != true)
                {
                    shoulderAfterPrimary = false;
                    primary?.Cancel();
                    ranged.BeginAim();
                }
                cameraRig.SetShoulderAim(ManualAimActive);
                if (input.ChargeReleased && !input.ChargeHeld) return;
            }
            if (player.transform.position.y < (adventure?.Region?.Area is { Authored: true } area ? area.fallLimit : CurrentSpawn.position.y - 5f))
            {
                attack!.Cancel();
                ResetPosition();
                return;
            }

            if (primaryPress)
            {
                if (ranged != null && ManualAimActive)
                {
                    SkillUseResult result = ranged.FireAimed(skills.Execution, out int shotSlot);
                    ReportSkill(shotSlot, result);
                }
                else if (groundPrimary && primary != null)
                {
                    if (!shoulderAfterPrimary && primary.Press() is { } result) ReportSkill(0, result);
                }
                else if (primary == null || player.IsRiding || !player.IsGrounded)
                    UseSkill(0);
            }
            else if (skillPress && !earlySkill)
            {
                UseSkill(skillSlot);
            }
        }

        private void CancelPrimary()
        {
            primary?.Cancel();
            shoulderAfterPrimary = false;
        }

        internal void CancelRangedAim()
        {
            if (ranged?.ShoulderHeld == true) ranged.CancelCharge();
            cameraRig.SetShoulderAim(false);
        }

        internal void SetPracticeOpponentForSpring(bool hidden)
        {
            if (ActiveEnemyTrial is not { } encounter) return;
            if (hidden) encounter.DismissPracticeOpponent();
            else if (encounter.Enemy == null && adventure != null && attack != null)
                encounter.Begin(attack.Owner, hitStop, adventure.ReceiveReward);
        }

        private void LateUpdate()
        {
            if (!IsInArena)
            {
                return;
            }

            bool changed = displayedLanguage != L.Current || displayedPhase != attack!.Phase;
            foreach (PracticeTarget target in CurrentDrill.Targets)
            {
                changed |= target.UpdatePresentation();
            }
            if (changed || CurrentDrill.Encounter != null)
            {
                RefreshReadout();
            }
            RefreshSkillReadout();
        }

        private void OnPlayerHit(DamageResult result)
        {
            lastDamageTaken = result.AppliedDamage;
            if (result.AppliedDamage > 0f) CancelPrimary();
        }

        private void OnPlayerDefeated(DamageResult result)
        {
            CancelPrimary();
            menus.Close();
            ranged?.Clear();
            cameraRig.SetShoulderAim(false);
            hitStop?.Cancel();
            attack?.Cancel();
            player.SetCombatInputLocked(true);
            rejectedSlot = -1;
            rejectionKey = "skill.dead";
        }

        private void UnbindPlayerLife()
        {
            if (skills != null)
            {
                skills.Owner.Hit -= OnPlayerHit;
                skills.Owner.Died -= OnPlayerDefeated;
            }
        }

        private SkillUseResult UseSkill(int slot)
        {
            var result = skills!.Use(slot, player.transform.forward, slot > 0 && primary != null ? primary.CancelForSkill : null);
            ReportSkill(slot, result);
            return result;
        }

        private void ReportSkill(int slot,SkillUseResult result)
        {
            if (result == SkillUseResult.Started)
            {
                adventure?.RecordTrainingCast(slot);
                activeSlot = slot;
                rejectionKey = string.Empty;
                hasHit = false;
                return;
            }

            string reason = result switch
            {
                SkillUseResult.Cooldown => "skill.cooldown",
                SkillUseResult.InsufficientResource => "skill.insufficient",
                SkillUseResult.ActionBlocked => "skill.blocked",
                SkillUseResult.Dead => "skill.dead",
                _ => "skill.invalid"
            };
            rejectedSlot = slot;
            rejectionKey = reason;
        }

        private void OnImpact(MeleeImpact impact)
        {
            if (ActiveEnemyTrial != null) cameraRig.PlayImpactShake(impact.Strength);
        }

        private void OnHitLanded(DamageResult hit)
        {
            hasHit = true;
            previousHitSlot = activeSlot;
            previousHitIndex = hit.HitIndex + 1;
            previousHitDamage = hit.AppliedDamage;
            criticalNoticeUntil = hit.IsCritical ? Time.unscaledTime + 1.1f : 0f;
        }

        private void RefreshSkillReadout()
        {
            MeleeSkillController current = skills!;
            skillText.Clear();
            if(adventure==null) skillText.AppendLine(L.Get("practice.swap"));
            skillText.AppendFormat(CultureInfo.InvariantCulture, L.Get("skill.hp"),
                current.Owner.CurrentHealth, current.Owner.MaximumHealth, current.ResourceLabel,
                current.CurrentResource, current.MaximumResource);
            skillText.Append(L.Get("key.lmb")).Append("  ").Append(current.SkillName(0)).AppendLine();
            for (int slot = 1; slot <= 3; slot++)
            {
                float remaining = current.Cooldown(slot);
                skillText.AppendFormat(CultureInfo.InvariantCulture, "{0}  {1} ({2:0})  ", slot,
                    current.SkillName(slot), current.SkillCost(slot));
                if (remaining > 0f)
                {
                    skillText.AppendFormat(CultureInfo.InvariantCulture, "{0:0.0}s", Mathf.Ceil(remaining * 10f) / 10f);
                }
                else
                {
                    skillText.Append(L.Get("skill.ready"));
                }
                skillText.AppendLine();
            }
            skillText.AppendLine(SkillNotice);
            if (hasHit) skillText.Append(L.Format("skill.hit",current.SkillName(previousHitSlot),previousHitIndex,previousHitDamage));
            string text = skillText.ToString();
            if (skillReadout.text != text)
            {
                skillReadout.text = text;
            }
        }

        private void ResetPosition()
        {
            Transform point = CurrentSpawn;
            if (adventure != null && ActiveEnemyTrial is { } encounter)
            {
                Vector3 camp = adventure.SetCamp(encounter.transform.position);
                Vector3 facing = adventure.World != null ? Vector3.forward : encounter.SpawnPosition - camp;
                facing.y = 0f;
                player.ResetAt(camp, facing.normalized);
            }
            else player.ResetAt(point.position, point.forward);
            Physics.SyncTransforms();
        }

        private string displayedLanguage = string.Empty;

        private void RefreshReadout()
        {
            displayedLanguage = L.Current;
            displayedPhase = attack!.Phase;
            drillTitle.text = L.Caption(CurrentDrill.Title);
            objective.text = L.Caption(CurrentDrill.Objective);
            string text = L.Format("practice.attack",L.Caption(displayedPhase.ToString()));
            foreach (PracticeTarget target in CurrentDrill.Targets)
            {
                text += "\n" + target.Readout;
            }
            if (CurrentDrill.Encounter is { } encounter)
            {
                string raider = L.Get("practice.unavailable");
                if (encounter.Enemy is { } enemy)
                {
                    raider = L.Format("practice.enemyHP",enemy.Combatant.CurrentHealth,enemy.Combatant.MaximumHealth);
                    raider = enemy.State == EnemyState.Dead ? L.Format("practice.defeated",Math.Ceiling(encounter.RespawnRemaining)) :
                        raider + (
                        enemy.Phase == AttackPhase.Windup ? "  |  "+L.Caption("WINDUP") : "  |  "+L.Caption(enemy.State.ToString()));
                }
                text += "\n"+raider+"\n"+L.Format("practice.reward",encounter.RewardCount,lastDamageTaken);
            }
            readout.text = text;
        }

        [Serializable]
        private sealed class Drill
        {
            [SerializeField] private string title = string.Empty;
            [SerializeField] private string objective = string.Empty;
            [SerializeField] private GameObject layout = null!;
            [SerializeField] private PracticeTarget[] targets = Array.Empty<PracticeTarget>();
            [SerializeField] private Transform? spawn;
            [SerializeField] private EnemyTrialEncounter? encounter;

            public string Title => title;
            public string Objective => objective;
            public PracticeTarget[] Targets => targets;
            public Transform? Spawn => spawn;
            public EnemyTrialEncounter? Encounter => encounter;

            public void Reset()
            {
                foreach (PracticeTarget target in targets)
                {
                    target.Reset();
                }
                layout.SetActive(true);
            }

            public void Deactivate()
            {
                foreach (PracticeTarget target in targets)
                {
                    target.Unsubscribe();
                }
                if (layout != null)
                {
                    layout.SetActive(false);
                }
            }
        }

        [Serializable]
        private sealed class PracticeTarget
        {
            private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
            private static readonly Color ReadyColor = new(0.2f, 0.82f, 0.69f);
            private static readonly Color HitColor = new(1f, 0.48f, 0.15f);
            private static readonly Color DefeatedColor = new(0.28f, 0.3f, 0.34f);

            [SerializeField] private string label = string.Empty;
            [SerializeField] private CombatantBehaviour actor = null!;
            [SerializeField] private Renderer body = null!;

            private MaterialPropertyBlock? materialProperties;
            private Combatant? life;
            private float lastDamage;
            private float flashUntil;
            private bool dirty;

            public string Readout => L.Format("practice.target",L.Caption(label),life!.CurrentHealth,life.MaximumHealth) +
                (lastDamage > 0f ? $"  |  -{lastDamage:0.#}" : string.Empty) +
                (life.IsDead ? "  |  "+L.Get("skill.dead") : string.Empty);

            public void Reset()
            {
                Unsubscribe();
                actor.ResetForValidation();
                life = actor.State;
                life.Hit += OnHit;
                life.Died += OnDeath;
                lastDamage = 0f;
                flashUntil = 0f;
                dirty = false;
                SetColor(ReadyColor);
            }

            public void Unsubscribe()
            {
                if (life != null)
                {
                    life.Hit -= OnHit;
                    life.Died -= OnDeath;
                    life = null;
                }
            }

            public bool UpdatePresentation()
            {
                if (flashUntil > 0f && Time.time >= flashUntil)
                {
                    flashUntil = 0f;
                    SetColor(ReadyColor);
                }
                bool changed = dirty;
                dirty = false;
                return changed;
            }

            private void OnHit(DamageResult result)
            {
                lastDamage = result.AppliedDamage;
                flashUntil = Time.time + 0.22f;
                SetColor(HitColor);
                dirty = true;
            }

            private void OnDeath(DamageResult result)
            {
                flashUntil = 0f;
                SetColor(DefeatedColor);
            }

            private void SetColor(Color color)
            {
                materialProperties ??= new MaterialPropertyBlock();
                body.GetPropertyBlock(materialProperties);
                materialProperties.SetColor(BaseColor, color);
                body.SetPropertyBlock(materialProperties);
            }
        }
    }
}

using System;
using Felix.Core.Adventure;
using Felix.Runtime.Adventure;
using Felix.Runtime.Characters;
using Felix.Runtime.Combat;
using UnityEngine;

namespace Felix.Runtime.Presentation
{
    // The licensed package supplies the concrete adapter when installed.
    public abstract class ReviewedActor : MonoBehaviour
    {
        public static Func<GameObject, ReviewedActor> Bind;
        public static Action<ReviewedActor,GameObject> BindFormalPresentation;
        public abstract Animator Animator { get; }
        public abstract Transform Model { get; }
        public abstract Transform Muzzle(bool bow);
        public abstract GameObject Sword { get; }
        private Transform nocturne, nocturneTip;
        private GameObject correctedSword;
        private GameObject HeldSword => correctedSword ? correctedSword : Sword;
        internal Transform SwordTip => nocturne && nocturne.gameObject.activeInHierarchy ? nocturneTip :
            HeldSword && HeldSword.activeInHierarchy ? HeldSword.transform.Find("FX_WeaponTip") : null;
        private Vector3 swordSize;
        private bool useNocturne, weaponReady = true;
        private bool blendedTravel, usesReviewedMotion;
        private bool dialogueUnarmed;
        internal bool UsesArt033Motion { get; private set; }
        private string art033PreviousPose, art033GroundBeat;
        private float art033GroundBeatUntil;
        private float art033LandingSpeed;
        private AnimatorOverrideController forwardDodgeController;
        internal const string ForwardDodgeResource = "Felix/Player/ForwardDodge";
        private static readonly int CreationIdle = UnityEngine.Animator.StringToHash("Base Layer.CreationIdle");
        public Action<GameObject> SyncStoredSword;
        public Action HidePreviewEquipment;
        private HeroArmPresentation groundArms;
        private float lastArmedAt = float.NegativeInfinity;
        private static readonly int GroundTravel = UnityEngine.Animator.StringToHash("GroundTravel");
        private static readonly int TravelRate = UnityEngine.Animator.StringToHash("TravelRate");
        public bool GameplayOwnsTravel { get; private set; }
        private bool hasTravelRate;
        private uint primaryMotionSerial;
        private uint tracedPrimaryMotion;
        [Serializable] private class HeroSelection { public string hero = "Hero_A"; }
        public static string CreatedHeroKey(HeroIdentity identity, string classId) =>
            identity == HeroIdentity.Legacy || !TrialCharacter.IsClass(classId) ? null :
                "Created_" + identity + "_" + classId.Substring("class.".Length);

        internal static ReviewedActor SpawnHero(Transform parent, HeroIdentity identity = HeroIdentity.Legacy,
            string classId = TrialCharacter.Swordsman)
        {
            if (CreatedHeroKey(identity, classId) is { } key && Spawn(parent, key) is { } created)
            {
                created.ConfigureHeroPresentation();
                return created;
            }
            var config = Resources.Load<TextAsset>("HeroSelection");
            var actor = config ? Spawn(parent, JsonUtility.FromJson<HeroSelection>(config.text).hero) : null;
            if (actor && actor.Sword)
            {
                var starter = Resources.Load<GameObject>(ReviewedSwordGrip.Resource);
                actor.correctedSword = ReviewedSwordGrip.Attach(actor.Animator, starter);
                if (actor.correctedSword) actor.Sword.SetActive(false);
            }
            if (actor) actor.ConfigureHeroPresentation();
            return actor;
        }

        private void ConfigureHeroPresentation()
        {
            if (!Animator || !Animator.avatar || !Animator.avatar.isHuman) return;
            GameplayOwnsTravel = GetComponentInParent<ThirdPersonPlayerController>() != null;
            if (GameplayOwnsTravel && !CombatPracticeArena.LegacyPrimary && name.StartsWith("Created_", StringComparison.Ordinal))
            {
                string key = name.Substring("Created_".Length).Replace("(Clone)", "").Trim();
                var controller = Resources.Load<RuntimeAnimatorController>("Art034/Controllers/" + key);
                if (controller) Animator.runtimeAnimatorController = controller;
            }
            UsesArt033Motion = Animator.HasState(0, UnityEngine.Animator.StringToHash("Base Layer.Rise"));
            foreach (var parameter in Animator.parameters)
                if (parameter.nameHash == TravelRate && parameter.type == AnimatorControllerParameterType.Float)
                    hasTravelRate = true;
            forwardDodgeController = BindForwardDodge(Animator);
            if (usesReviewedMotion) return;
            groundArms = gameObject.AddComponent<HeroArmPresentation>();
            groundArms.Initialize(Animator, transform);
        }

        internal static AnimatorOverrideController BindForwardDodge(Animator animator)
        {
            var source = animator.runtimeAnimatorController;
            var motion = Resources.Load<AnimationClip>(ForwardDodgeResource);
            if (!source || !motion) return null;
            foreach (var clip in source.animationClips)
            {
                if (clip.name is not ("Dodge" or "Evade")) continue;
                // Both licensed player controllers reserve this clip for the base-layer dodge state.
                var controller = new AnimatorOverrideController(source);
                controller[clip] = motion;
                animator.runtimeAnimatorController = controller;
                return controller;
            }
            return null;
        }

        private void OnDestroy()
        {
            if (forwardDodgeController) Destroy(forwardDodgeController);
        }

        internal void Loadout(TrialInventory inventory,string id,bool swordSample = false)
        {
            SetClass(id);
            if (!HeldSword) return;
            if (swordSize == Vector3.zero) swordSize = HeldSword.transform.localScale;
            bool armed = inventory.Worn.TryGetValue(TrialSlot.MainWeapon,out var item);
            useNocturne = id == TrialCharacter.Swordsman &&
                (swordSample || (armed && item.DefinitionId == EquipmentAppearance.NocturneItem));
            if (useNocturne && !nocturne)
            {
                nocturne = EquipmentAppearance.CreateNocturne(HeldSword.transform.parent);
                if (nocturne) nocturneTip = FindTip(nocturne, "BladeTip");
            }
            ApplyWeaponVisibility();
            SyncStoredSword?.Invoke(useNocturne && nocturne ? nocturne.gameObject : HeldSword);
            bool rare = armed && inventory.Definition(item).Quality == TrialQuality.Rare;
            HeldSword.transform.localScale = rare ? Vector3.Scale(swordSize,new Vector3(1.15f,1.12f,1f)) : swordSize;
        }
        private void ApplyWeaponVisibility()
        {
            if (correctedSword && Sword && Sword.activeSelf) Sword.SetActive(false);
            if (HeldSword) HeldSword.SetActive(weaponReady && equipped == TrialCharacter.Swordsman && !(useNocturne && nocturne));
            if (nocturne) nocturne.gameObject.SetActive(weaponReady && useNocturne);
        }

        internal void SetWeaponReady(bool ready)
        {
            if (weaponReady == ready) return;
            weaponReady = ready;
            Equip(ready ? equipped : "");
            ApplyWeaponVisibility();
        }

        internal void SetDialogueUnarmed(bool active)
        {
            dialogueUnarmed = active;
            if (active) SetWeaponReady(false);
        }

        private static Transform FindTip(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform child in root)
                if (FindTip(child, name) is { } result) return result;
            return null;
        }

        public abstract void Equip(string classId);
        public abstract void QuickBow(float phase);
        public virtual void SetPrimaryBow(bool visible, float pull, float recoil, bool nocked) { }
        public abstract void Seat(Transform seat);
        public abstract void Aim(Vector3 direction);
        private string state;
        private bool drawing;
        private float cancelUntil, lastYaw;
        private string equipped;
        internal static ReviewedActor Spawn(Transform parent, string key)
        {
            if (Bind == null || string.IsNullOrEmpty(key)) return null;
            var formal = HeroMotionSet.Find(key);
            var prefab = formal ? formal : Resources.Load<GameObject>("Felix/Visuals/" + key);
            if (!prefab) return null;
            var view = Bind(Instantiate(prefab, parent, false));
            view.lastYaw = parent.eulerAngles.y;
            view.blendedTravel = key.StartsWith("Created_", StringComparison.Ordinal);
            view.usesReviewedMotion = formal != null;
            if (formal) BindFormalPresentation?.Invoke(view, view.gameObject);
            return view;
        }
        public bool HasFormalPresentation => usesReviewedMotion;
        internal bool HasCreationIdle => usesReviewedMotion && Animator.HasState(0, CreationIdle);

        internal void Play(string next)
        {
            if (state == next || !Animator.HasState(0, UnityEngine.Animator.StringToHash("Base Layer." + next))) return;
            state = next;
            float blend = next == "Dodge" ? .035f : next.EndsWith("Loose") || next.EndsWith("Shot") ? 0f :
                next.Contains("_N", StringComparison.Ordinal) ? .035f :
                UsesArt033Motion && next is "JumpStart" or "JumpRun" or "Land" or "LandHard" ? .045f : .07f;
            Animator.CrossFadeInFixedTime(next, blend, 0, 0f);
        }
        internal void SetClass(string id)
        {
            if (equipped == id) return;
            equipped = id;
            Equip(weaponReady ? id : "");
            ApplyWeaponVisibility();
        }
        internal void AnimateHero(string pose, float speed, bool riding, ArcherMotionFrame frame, Vector3 direction,
            ThirdPersonPlayerController player, PrimaryAttackSequence sequence)
        {
            Aim(direction);
            float yaw = transform.parent.eulerAngles.y;
            float turning = Mathf.DeltaAngle(lastYaw, yaw) / Mathf.Max(Time.deltaTime, .001f);
            lastYaw = yaw;
            bool bow = equipped == "class.archer";
            bool released = frame.ReleasedSlot >= 0 && frame.ReleaseAge < (frame.ReleasedSlot == 4 ? .42f : .28f);
            if (drawing && !frame.Charging && !released && frame.PendingSlot < 0) cancelUntil = Time.time + .32f;
            drawing = frame.Charging;
            bool swinging = equipped == TrialCharacter.Swordsman && pose is "Slash" or "Heavy Slash" or "Sweep" or "Triple Slash";
            bool interrupted = pose is "Death" or "Hit" or "Dodge" or "Jump" or "Airborne";
            string primaryAction = sequence?.Action;
            bool authoredPrimary = !riding && !dialogueUnarmed && !interrupted && primaryAction != null &&
                Animator.HasState(0, UnityEngine.Animator.StringToHash("Base Layer." + primaryAction));
            bool acting = authoredPrimary || swinging || frame.Charging || released || frame.PendingSlot >= 0 || frame.Shoulder;
            if (acting) lastArmedAt = Time.time;
            // Once free to move again, leave both arms free for the exploration gait.
            float readyWindow = !riding && speed > .35f ? .45f : 2.6f;
            SetWeaponReady(!dialogueUnarmed && pose != "Death" && (acting || Time.time - lastArmedAt < readyWindow));
            bool quick = bow && !authoredPrimary && !interrupted && !frame.Charging &&
                ((released && frame.ReleasedSlot != 4) || (frame.PendingSlot >= 0 && frame.PendingSlot != 4));
            if (bow) QuickBow(quick ? (released ? Mathf.Clamp01((.08f + frame.ReleaseAge) / .36f) : .14f) : -1f);
            if (bow && authoredPrimary)
            {
                sequence.BowPresentation(out float pull, out float recoil, out bool nocked);
                SetPrimaryBow(true, pull, recoil, nocked);
            }
            else if (bow) SetPrimaryBow(false, 0f, 0f, false);
            string beat;
            if (authoredPrimary)
            {
                beat = primaryAction;
                if (primaryMotionSerial != sequence.ActionSerial && state == beat) state = string.Empty;
                primaryMotionSerial = sequence.ActionSerial;
            }
            else if (pose is "Death" or "Hit" or "Dodge")
                beat = pose == "Hit" ? "HeroHit" : pose;
            else if (!riding && (pose == "Jump" || pose == "Airborne" || pose == "Land")) beat = pose == "Jump" ? "JumpStart" : pose;
            else if (equipped == "class.swordsman" && pose is "Slash" or "Heavy Slash" or "Sweep" or "Triple Slash")
                beat = riding ? "RideSword" : pose == "Heavy Slash" ? "SwordHeavy" : pose == "Sweep" ? "SwordSweep" : "Sword";
            else if (bow && !quick && (frame.Charging || released || frame.PendingSlot >= 0 || Time.time < cancelUntil || frame.Shoulder))
            {
                beat = frame.Charging ? (frame.Charge >= 1f ? "BowHold" : "BowDraw") :
                    released ? (frame.ReleasedSlot == 4 ? "BowLoose" : "BowShot") :
                    frame.PendingSlot == 4 ? "BowHold" : Time.time < cancelUntil ? "BowCancel" : "BowReady";
                if (riding) beat = "Ride" + beat;
            }
            else if (!bow && equipped == "class.mage" && (frame.Charging || released || frame.PendingSlot >= 0))
                beat = riding ? "RideCastBook" : "CastBook";
            else beat = riding ? "Ride" : speed > .22f ? (blendedTravel || speed > 3f ? "Run" : "Walk") :
                Mathf.Abs(turning) > 60f ? (turning > 0 ? "TurnRight" : "TurnLeft") : "Neutral";
            if (UsesArt033Motion && player && !riding)
                beat = ApplyArt033Timing(pose, beat, speed, player);
            if (blendedTravel && GameplayOwnsTravel)
            {
                Animator.SetFloat(GroundTravel, speed);
                if (hasTravelRate)
                {
                    // Calibrated against the backwards foot travel of the current ART-022 run cycle.
                    bool male = name.Contains("_Male_", StringComparison.Ordinal);
                    float fullRunRate = UsesArt033Motion ? (male ? 1.18f : 1.14f) : (male ? 1.12f : 1.11f);
                    float walkRate = UsesArt033Motion ? 1.15f : 1f;
                    Animator.SetFloat(TravelRate, speed < 2.05f ? Mathf.Clamp(speed / 2.05f, .43f, 1f) * walkRate :
                        Mathf.Lerp(walkRate, fullRunRate, Mathf.InverseLerp(2.05f, 7f, speed)));
                }
            }
            else if (blendedTravel && beat == "Run") Animator.SetFloat(GroundTravel, speed, .12f, Time.deltaTime);
            if (groundArms)
                groundArms.ShowGroundPose(!riding && !weaponReady && beat is "Run" or "Walk" or "Neutral", speed > .22f);
            Play(beat);
            if (authoredPrimary && PrimaryAttackSequence.TraceEnabled && tracedPrimaryMotion != sequence.ActionSerial)
            {
                int hash = UnityEngine.Animator.StringToHash(primaryAction);
                if (Animator.GetCurrentAnimatorStateInfo(0).shortNameHash == hash ||
                    Animator.GetNextAnimatorStateInfo(0).shortNameHash == hash)
                {
                    tracedPrimaryMotion = sequence.ActionSerial;
                    PrimaryAttackSequence.Trace("pose", primaryAction, (int)tracedPrimaryMotion);
                }
            }
        }

        private string ApplyArt033Timing(string pose, string beat, float speed, ThirdPersonPlayerController player)
        {
            string previous = art033PreviousPose;
            art033PreviousPose = pose;
            if (pose == "Jump" || pose == "Airborne")
                return player.AirPhase == PlayerAirPhase.Takeoff ? speed > 2f ? "JumpRun" : "JumpStart" :
                    player.AirPhase == PlayerAirPhase.Rising ? "Rise" : "Airborne";
            if (pose == "Land")
            {
                if (player.LandingSpeed > 0f) art033LandingSpeed = player.LandingSpeed;
                return art033LandingSpeed >= 9.5f ? "LandHard" : "Land";
            }
            if (pose != "Idle" && pose != "Run")
            {
                art033GroundBeat = null;
                return beat;
            }
            if (beat is not ("Run" or "Walk" or "Neutral" or "TurnLeft" or "TurnRight"))
            {
                art033GroundBeat = null;
                return beat;
            }
            if (dialogueUnarmed && player.IsGrounded && speed < .25f) return "Converse";
            if (previous == "Dodge") SetGroundBeat("Recover", .16f);
            else if (previous == "Run" && pose == "Idle" && beat == "Neutral") SetGroundBeat("Brake", .16f);
            else if (previous == "Idle" && pose == "Run" && speed < 2.8f) SetGroundBeat("PushOff", .13f);
            if (art033GroundBeat == "Brake" && speed > 1f) art033GroundBeat = null;
            if (Time.time < art033GroundBeatUntil && art033GroundBeat != null) return art033GroundBeat;
            return beat;
        }

        private void SetGroundBeat(string beat, float duration)
        {
            art033GroundBeat = beat;
            art033GroundBeatUntil = Time.time + duration;
        }
    }
}

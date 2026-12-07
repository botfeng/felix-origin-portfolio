# Engineering case study

[中文技术总结](PORTFOLIO_CN.md) · [Project home](../README.md)

Gameplay showcase · [YouTube](https://youtu.be/nPqSEPD28CI) · [Bilibili](https://www.bilibili.com/video/BV1MUkQzSEsa/)

**Independent Developer & Technical Lead**

I led FELIX: Origin from concept and early prototype through a complete playable Spring chapter and reviewable Windows candidates. I defined requirements, selected the architecture and technologies, coordinated parallel workstreams, and owned playtest acceptance and release decisions. The game was built with AI-assisted development and incorporates licensed third-party assets.

Each case documents a design decision I directed and the evidence used to evaluate its implementation.

## 1. Rebuilding normal attacks across three classes

- **Problem.** Single attacks provided limited chaining, while two existing weapon paths already owned their own damage and projectile timing.
- **Design decision.** I specified a single queued intent, legal interruption windows and gameplay-owned contacts. I asked for the revised chains to stay within ±10% of baseline sustained damage.
- **Implementation.** A shared catalog routes stages through the existing damage paths and gives Archer stage four two independently resolved release events. [Sequence](../Assets/Felix/Runtime/Gameplay/Combat/PrimaryAttackSequence.cs) · [Config](../Assets/Felix/Resources/PrimaryAttackChains.json) · [Hit sequence](../Assets/Felix/Runtime/Core/Combat/CombatHitSequence.cs)
- **Validation.** A fixed 60 Hz fixture used the same 1.85 m target and 20 accepted attacks per class. Release traces checked the full sequence for all six character variants.
- **Result.** Delivered 13 normal attack combo stages across three classes with 26 integrated clips. Sustained damage moved −3.5% for Swordsman, +1.2% for Mage and +1.3% for Archer. [Measurements](COMBAT.md)

## 2. Coordinating character movement and animation

- **Problem.** The character controller and visual layer had overlapping responsibilities. A change to an attack pose could disturb locomotion or the existing mounted and aiming poses.
- **Design decision.** I directed the movement controller to own gameplay displacement and the character adapter to own player animation playback. I required the already accepted movement and riding behavior to carry forward.
- **Implementation.** Character bindings select six role-specific Animator controllers. The editor checks clip IDs, durations and contact markers while the existing movement code handles collisions. [Movement controller](../Assets/Felix/Runtime/Characters/ThirdPersonPlayerController.cs) · [Character adapter](../Assets/Felix/Runtime/Gameplay/Presentation/ReviewedActor.cs) · [Editor validator](../Assets/Felix/Editor/PrimaryAttackIntegration.cs)
- **Validation.** The editor validated the six bindings and preserved movement layers. The final Windows run recorded each expected Animator state and gameplay contact or release.
- **Result.** The project can update motion and recover an earlier attack presentation without changing movement physics or adding an animation-triggered damage path. [Animation integration](ANIMATION.md)

## 3. Separating aim assist from manual shooting

- **Problem.** Ranged play needed automatic targeting for normal attacks and a deliberate aiming mode for precision, with clear transitions after cancellation, firing and menus.
- **Design decision.** I specified ordinary attacks with aim assist and no persistent crosshair, plus intentional right-shoulder charge aiming with a manual weak-point opportunity.
- **Implementation.** Each release rechecks range, heading and occlusion, favors still-valid targets and falls back to the player’s facing direction. The runtime owns the aiming state. [RangedCombat](../Assets/Felix/Runtime/Gameplay/Combat/RangedCombat.cs) · [Input adapter](../Assets/Felix/Runtime/Input/PlayerInputAdapter.cs)
- **Validation.** Earlier Windows integration checks exercised 17 aiming and reticle conditions for each of four ranged profiles. In the later final candidate, the Archer cave run recorded two actual enemies defeated.
- **Result.** Normal shots and precision aiming support distinct inputs and camera behavior while using the same projectile pipeline. [Recorded checks](VERIFICATION.md)

## 4. Keeping quest progress across world changes

- **Problem.** Reworking areas could invalidate recorded scene locations, interrupt quests or repeat rewards after loading.
- **Design decision.** I coordinated world and quest work around stable IDs and authored scene markers. I required version-aware migration and controlled recovery for older save data.
- **Implementation.** The runtime loads authored regions additively, resolves saved locations, and updates durable chapter events. Versioned JSON snapshots use temporary files, atomic replacement and backup recovery. [World coordinator](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureWorld.cs) · [Campaign state](../Assets/Felix/Runtime/Core/Adventure/CampaignProgress.cs) · [Save store](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureSaveStore.cs)
- **Validation.** Candidate fixtures covered v6, v7 and v8 saves, legal checkpoints, persistent chapter state and one-time reward recovery. Current chapter data contains 40 stages and 13 encounters.
- **Result.** The Spring chapter integrates a residence, travel, exploration and combat while keeping character and campaign progress portable across the authored world. [World and content](WORLD_SYSTEM.md) · [Save system](SAVE_SYSTEM.md)

## 5. Running parallel AI workstreams with verifiable handoffs

- **Problem.** Code, assets and tests came from parallel AI-assisted tasks that could conflict over shared files, motion versions or integration timing.
- **Design decision.** I directed separate Unity, 2D and 3D workstreams with explicit file ownership, stable interfaces, asset rights checks and one formal integration path.
- **Implementation.** Handoffs recorded stable IDs, GUID and hash checks, workload assumptions, acceptance criteria and rollback points. I reviewed candidate changes, made asset and tooling decisions, and owned Git publication and release approval. [Workflow](DEVELOPMENT_WORKFLOW.md) · [Editor validator](../Assets/Felix/Editor/PrimaryAttackIntegration.cs)
- **Validation.** Separate source checks, automated tests and standalone Windows samples supported actual playtests. The independent snapshot runs 26 existing core tests without Unity. The original Windows cave sample measured 59.85 FPS average and 16.68 ms P95 across 11.53 seconds at 1920×1080 Medium on an RTX 4060 Laptop GPU.
- **Result.** The process produced a reproducible domain test slice, auditable candidate handoffs and a public showcase with the licensed production inputs held separately. [Core verification](BUILD_GUIDE.md) · [Performance conditions](RENDERING.md)

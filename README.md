# FELIX: Origin · 菲利克斯：起源

**English** · [简体中文](README_CN.md)

An independently developed, AI-assisted third-person 3D action RPG built with Unity. This offline Windows prototype follows an Academy trainee into the Spring region, combining investigation, exploration and real-time combat.

**[Watch on YouTube](https://youtu.be/nPqSEPD28CI)** · [Engineering case study](docs/PORTFOLIO.md) · [System architecture](docs/ARCHITECTURE.md) · [Build guide](docs/BUILD_GUIDE.md)

## Project Ownership & Engineering Contributions

**Independent Developer & Technical Lead.** I led the project from concept and initial prototype through a playable chapter and verified Windows candidates. I set the requirements, chose the architecture, coordinated parallel agents and owned playtest and release decisions. The game incorporates licensed third-party assets.

- **Designed the combat refactor.** I defined input buffering, cancellation and animation timing contracts for three classes. Controlled same-target tests kept sustained normal-attack damage within 3.5% of the previous baseline. [Combat design and results](docs/COMBAT.md)
- **Integrated the chapter and save lifecycle.** I coordinated scene, quest and asset work around stable IDs and scoped contracts. The Spring chapter has 40 configured stages and 13 encounters, with versioned world state and legacy save handling. [World system](docs/WORLD_SYSTEM.md) · [Save system](docs/SAVE_SYSTEM.md)
- **Directed verification and delivery.** I set optimization constraints, reviewed Windows frame-time samples and playtest outcomes, and managed Git and candidate handoffs. The public source includes a separately runnable core test suite. [Verification](docs/VERIFICATION.md) · [Case studies](docs/PORTFOLIO.md)

## Gameplay Showcase

[![Watch the FELIX: Origin gameplay showcase on YouTube. A mage faces the Beacon Sentinel.](media/screenshots/05-boss.jpg)](https://youtu.be/nPqSEPD28CI)

**[Watch on YouTube](https://youtu.be/nPqSEPD28CI)** · [Watch on Bilibili](https://www.bilibili.com/video/BV1MUkQzSEsa/)

## What you can play

- **Create a character.** The three playable classes are Swordsman, Mage and Archer. Each supports a male and a female character variant, for six playable appearances. Third-person movement, camera controls and live 3D previews use the same character setup as world gameplay.
- **Fight, aim and adapt.** Swordsman and Mage have four-stage ground attacks. Archer has five, including a two-projectile fourth stage. Combat includes input buffering, cancellable recovery windows, automatic target selection, right-shoulder manual charge aiming, melee and projectile collisions, weak points, enemy navigation and boss encounters.
- **Progress through Spring.** The Academy and the continuous Spring/Winter landscape use separate scene boundaries. Spring includes a four-quest first chapter, an Academy-to-home portal, side activities, a mapped cave, quests, NPCs and encounters. The snowy pass can open after the chapter. Winter has no playable second chapter in this candidate.
- **Build and recover a character.** Data-driven classes and skills support equipment, inventory, vendors, a workshop and home storage. Versioned local saves persist character, quest and world state, with migration and recovery paths.

This portfolio covers a Windows prototype with the complete playable Spring chapter and revised normal attack combos. A later graphics experiment remains separate from the gameplay build shown here. [Verification scope](docs/VERIFICATION.md)

## Gameplay gallery

| Character creation | Archer facing a cave enemy |
| :---: | :---: |
| ![Live character creation preview](media/screenshots/01-creation.jpg) | ![Archer aiming at an enemy in a live encounter](media/screenshots/04-combat.jpg) |
| **Spring village** | **Spring surface map** |
| ![A playable Spring village and its outskirts](media/screenshots/03-spring.jpg) | ![Spring surface map with waypoints](media/screenshots/07-map.jpg) |
| **Character and growth** | **Field inventory** |
| ![Live character and growth screen](media/screenshots/06-growth.jpg) | ![Inventory with bag and equipment tabs](media/screenshots/08-inventory.jpg) |

The screenshots are from the standalone Windows game with its interface set to English. [See all seven frames and their source notes](media/screenshots/README.md)

## Engineering

| Area | Implementation |
| --- | --- |
| Module boundaries | A Unity-free C# core underpins authored content and runtime adapters. Editor tools own asset intake, validation and packaging. [Architecture](docs/ARCHITECTURE.md) |
| Combat timing | Game-owned contact windows and one-slot buffering drive animation and existing damage systems. [Combat](docs/COMBAT.md) · [Animation](docs/ANIMATION.md) |
| World and persistence | Additive scene loading, named gameplay markers and durable quest events are backed by versioned JSON snapshots, atomic replacement and backup recovery. [World](docs/WORLD_SYSTEM.md) · [Saves](docs/SAVE_SYSTEM.md) |
| Integration and performance | GUID and hash checks gate private art intake. Targeted Unity tests, Windows Player traces, profiling samples and owner playthroughs provide different kinds of evidence. [Rendering](docs/RENDERING.md) · [Workflow](docs/DEVELOPMENT_WORKFLOW.md) |

**Stack.** Unity 6.3 LTS (6000.3.29f1), C#, URP 17.3.0, Input System, AI Navigation and NavMesh, Humanoid Animator and selected PlayableGraphs, Unity Test Framework, HLSL project shaders with Unity Shader Graph assets, JSON, Git/Git LFS and Blender. The Windows game runs offline.

### Source tour

| Area | Start with |
| --- | --- |
| C# domain logic | [Core source](Assets/Felix/Runtime/Core/) · [Combatant and damage state](Assets/Felix/Runtime/Core/Combat/Combatant.cs) |
| Combat state and hit timing | [CombatAttack](Assets/Felix/Runtime/Core/Combat/CombatAttack.cs) · [Hit deduplication](Assets/Felix/Runtime/Core/Combat/CombatHitSequence.cs) |
| Combos and input buffering | [PrimaryAttackSequence](Assets/Felix/Runtime/Gameplay/Combat/PrimaryAttackSequence.cs) · [Runtime input routing](Assets/Felix/Runtime/Gameplay/Combat/CombatPracticeArena.cs) |
| Data-driven settings | [Normal attack config](Assets/Felix/Resources/PrimaryAttackChains.json) · [Config loader](Assets/Felix/Runtime/Data/PrimaryAttackCatalog.cs) · [Chapter stages](Assets/Felix/Resources/M11Chapter.json) |
| Save and version migration | [Save store, recovery and schema checks](Assets/Felix/Runtime/Gameplay/Adventure/AdventureSaveStore.cs) · [Core schema and legacy field handling](Assets/Felix/Runtime/Core/Adventure/TrialCharacter.cs) |
| Automated tests | [Existing NUnit fixtures](Assets/Felix/Tests/EditMode/) · [Standalone test project](dotnet/Felix.Core.Tests/Felix.Core.Tests.csproj) |
| Unity editor tools | [Animation binding and timing validator](Assets/Felix/Editor/PrimaryAttackIntegration.cs) |

## Results

| Evidence | Recorded result |
| --- | --- |
| Combat content | Six appearances, 13 normal attack combo stages and 26 integrated animation clips. All six profiles reached their intended Animator states in Windows checks. [Animation](docs/ANIMATION.md) |
| Spring chapter | Four quests, 40 configured stages and 13 encounter groups. [Chapter record](docs/VERIFICATION.md) |
| Sustained primary damage | Swordsman −3.5%, Mage +1.2%, Archer +1.3%, compared on the same target at fixed 60 Hz. [Method and exact DPS](docs/COMBAT.md) |
| Windows performance | 59.85 FPS average and 16.68 ms P95 in an 11.53 s cave-combat sample. RTX 4060 Laptop, i7-14650HX, D3D11, 1920×1080, Medium, Render Scale 1.0, 60 FPS cap. [Scope and other samples](docs/RENDERING.md) |

## Development workflow

Scoped assignments, shared integration contracts and separate candidate reviews keep changes attributable across gameplay, tooling and art. [Development workflow](docs/DEVELOPMENT_WORKFLOW.md) · [Third-party notices](THIRD_PARTY_NOTICES.md)

## Source and running the game

Build the C# core and run 26 existing tests with the .NET SDK. The complete Unity project requires licensed assets and private handoffs, so this source snapshot cannot produce the Windows player. [Build and test guide](docs/BUILD_GUIDE.md) · [Engineering document index](docs/README.md)

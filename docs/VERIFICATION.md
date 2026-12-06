# Recorded verification

[Documentation index](README.md) · [Build and test commands](BUILD_GUIDE.md)

## Standalone C# tests

The Release build completed with zero warnings and errors using SDK 11.0.100 and the .NET 10 runtime on Windows. NUnit reported **26 passed, 0 failed, 0 skipped** over four existing fixtures. [Commands](BUILD_GUIDE.md)

| Fixture | Passed |
| --- | ---: |
| [CombatAttackTests](../Assets/Felix/Tests/EditMode/CombatAttackTests.cs) | 17 |
| [CombatFoundationTests](../Assets/Felix/Tests/EditMode/CombatFoundationTests.cs) | 6 |
| [EnemyBrainTests](../Assets/Felix/Tests/EditMode/EnemyBrainTests.cs) | 2 |
| [SceneTransitionGuardTests](../Assets/Felix/Tests/EditMode/SceneTransitionGuardTests.cs) | 1 |

## Windows candidate and content

- The protected candidate uses Unity 6.3 LTS, Windows x64 Mono and the integrated Spring chapter. The candidate manifest contains 174 files. Six character profiles recorded the intended Animator states and gameplay contact events in Windows; both Archer variants recorded two releases at their fourth stage.
- The candidate configuration has thirteen normal attack combo stages (4 Swordsman, 4 Mage, 5 Archer), 26 corresponding player clips across six appearances, 40 chapter steps and 13 encounter groups. [Attack configuration](../Assets/Felix/Resources/PrimaryAttackChains.json) · [Chapter configuration](../Assets/Felix/Resources/M11Chapter.json)
- The fixed 60 Hz PlayMode fixture used the same target at 1.85 m, 20 accepted inputs per class and disabled hit stop. The original pre-combo DPS was 40.00, 43.64, and 49.09. The new chains measured 38.60, 44.16 and 49.72. [Method and controls](COMBAT.md)
- Earlier Windows integration exercised 17 aim and reticle conditions each for four ranged variants, including normal movement and attacks, charging, firing, cancellation and overlays. The later candidate's Archer cave run recorded two defeated enemies. [Ranged implementation](../Assets/Felix/Runtime/Gameplay/Combat/RangedCombat.cs)
- Engine and Windows checks verify specific interactions. Full chapter time, broad performance, controller feel and eventual release readiness are separate owner reviews. [Performance scope](RENDERING.md)

## Internal milestone references

M11 identifies the Spring-world candidate. S02.2 names the subsequent ground combo integration. ART-030.2 names a separate graphics comparison outside the gameplay candidate used here.

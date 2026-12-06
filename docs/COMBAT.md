# Combat

[Documentation index](README.md) · [Animation contract](ANIMATION.md)

The S02.2 candidate adds data-driven ground chains to the existing melee and ranged paths. Swordsman and Mage each have four attacks. Archer has five, with two separately emitted projectiles in N4.

## Timing and input

[PrimaryAttackChains.json](../Assets/Felix/Resources/PrimaryAttackChains.json) describes attack IDs, durations, contacts, connectors, recovery timing, range factors, short movement and action cancellation. [PrimaryAttackSequence](../Assets/Felix/Runtime/Gameplay/Combat/PrimaryAttackSequence.cs) tracks the current action and at most one buffered click. [CombatPracticeArena](../Assets/Felix/Runtime/Gameplay/Combat/CombatPracticeArena.cs) routes input and the existing skill or dodge entry points. Late or missing input preserves natural recovery. When the chain stops or an action interrupts it, the next valid chain starts at N1 after the applicable lock.

```mermaid
stateDiagram-v2
    [*] --> Idle
    Idle --> Windup: eligible primary click
    Windup --> Contact: gameplay clock reaches contact
    Windup --> Recovery: permitted interruption
    Contact --> Contact: another declared contact
    Contact --> Recovery: final contact window
    Contact --> Recovery: permitted interruption
    Recovery --> Windup: one buffered click at link time
    Recovery --> Idle: natural recovery or reset
```

A skill or dodge can interrupt in its configured window. A cancellation before contact prevents the pending damage or projectile. A launched projectile continues independently, and the original recovery lock constrains repeated N1 cancels. Ground, mounted, airborne, and manual charge modes keep their existing distinct entry conditions.

## Hits, aiming and feedback

- [CombatAttack](../Assets/Felix/Runtime/Core/Combat/CombatAttack.cs), [CombatHitSequence](../Assets/Felix/Runtime/Core/Combat/CombatHitSequence.cs), and [MeleeAttackBehaviour](../Assets/Felix/Runtime/Gameplay/Combat/MeleeAttackBehaviour.cs) drive melee windows, target deduplication and application to the combatant.
- [RangedCombat](../Assets/Felix/Runtime/Gameplay/Combat/RangedCombat.cs) revalidates distance, heading and visibility for each shot, favors a still-legal current target, and falls back to the player’s facing direction. An individually emitted projectile resolves through the existing collision and damage code. Normal shots are aim-assisted. Holding the original aim input enters the right-shoulder camera and retains manual weak-point targeting.
- [Combatant](../Assets/Felix/Runtime/Core/Combat/Combatant.cs) and its runtime adapter keep health, modifiers and applied damage authoritative. Scene animation markers provide synchronization data used by the editor validator. They do not apply damage.
- Enemy movement is driven by runtime AI and NavMesh. Enemy actions, telegraphs and animation presentation share the gameplay state. [EnemyTrialEncounter](../Assets/Felix/Runtime/Gameplay/AI/EnemyTrialEncounter.cs) · [CombatantBehaviour](../Assets/Felix/Runtime/Gameplay/Combat/CombatantBehaviour.cs)

## Measured sustained damage

A fixed 60 Hz technical fixture used the same loadout, target at 1.85 m, and 20 accepted actions per class, with hit stop disabled. The old attack route and the complete S02.2 chains ran under the same test conditions.

| Class | Previous DPS | Combo DPS | Difference | Combo hit events |
| --- | ---: | ---: | ---: | ---: |
| Swordsman | 40.00 | 38.60 | −3.5% | 20 |
| Mage | 43.64 | 44.16 | +1.2% | 20 |
| Archer | 49.09 | 49.72 | +1.3% | 24 |

The focused test also covered a dodge before and after contact, skill resource consumption, holding the primary button and returning to N1 after a gap. [Recorded candidate](VERIFICATION.md) · [Runnable core combat tests](../Assets/Felix/Tests/EditMode/CombatAttackTests.cs)

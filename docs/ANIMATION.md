# Animation and character presentation

[Documentation index](README.md) · [Combat timing](COMBAT.md)

The game presents six player appearances from licensed Knight, Warlock and Archer variants, each with a male and female Avatar. The character selector, previews and world player use the same stable appearance key. S02.2 retains the approved ART-033.2 locomotion baseline and adds 26 Humanoid attack clips bound to six ART-034 controller variants. The 13 gameplay actions are shared across both versions of each class.

## Runtime ownership

[ReviewedActor](../Assets/Felix/Runtime/Gameplay/Presentation/ReviewedActor.cs) coordinates the Humanoid Animator for promoted player appearances. It selects the expected controller and plays the gameplay-requested action. [TrialActorVisual](../Assets/Felix/Runtime/Gameplay/Presentation/TrialActorVisual.cs) connects appearance, equipment and gameplay state. The S02.1 controller retains authority over actual movement, grounding and collisions. Dedicated PlayableGraphs serve selected NPC, narrative and older Generic visual paths. [NarrativeActorMotion](../Assets/Felix/Runtime/Gameplay/Presentation/NarrativeActorMotion.cs) · [FieldNpcVisual](../Assets/Felix/Runtime/Gameplay/Presentation/FieldNpcVisual.cs)

The ART-019.2 binding remains active for aiming and bow presentation. Ground combos, riding and locomotion share the runtime's action gates. Contacts and projectile releases derive from gameplay time. Optional clip markers give animators a synchronization reference with no gameplay receiver. For Archer N4, marker indices 0 and 1 identify separate releases and the bow display reads the same attack progress.

## Import and verification

- Handoffs provide the original GUID, Humanoid Avatar, root transform settings, contact markers and controller bindings. The approved ART-034 root-height correction is in the final candidate.
- [PrimaryAttackIntegration](../Assets/Felix/Editor/PrimaryAttackIntegration.cs) checks the six controller roles, clip IDs and durations, marker indices and timing, and equivalence of retained movement and weapon layers.
- The complete project restores its runtime clips from a verified, licensed handoff. Owner review in Windows checks foot contact, hand grip and effects in motion.
- The archived candidate accepts `-felixLegacyPrimary` to restore previous attack behavior and bindings. [Recorded candidate](VERIFICATION.md)

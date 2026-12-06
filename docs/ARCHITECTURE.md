# Implemented architecture

[Documentation index](README.md)

FELIX: Origin is a single-player Unity application. The gameplay domain, authored content, and Unity scene adapters have explicit assembly boundaries. This overview describes the full prototype architecture. The portfolio includes the complete engine-independent core and a selection of Unity adapters.

## Assembly boundaries

```mermaid
flowchart TB
    Editor["Felix.Editor · staging, verification, builds"] --> Runtime
    Editor --> Data
    Editor --> Core
    Edit["Felix.Tests.EditMode"] --> Core
    Edit --> Data
    Edit --> Runtime
    Edit --> Editor
    Play["Felix.Tests.PlayMode"] --> Core
    Play --> Data
    Play --> Runtime
    Runtime["Felix.Runtime · input, scene, physics, presentation, saves"] --> Data
    Runtime --> Core
    Data["Felix.Data · authored definitions and tuning adapters"] --> Core
    Core["Felix.Core · C# domain rules"]
```

| Layer | Implemented responsibility | Representative source |
| --- | --- | --- |
| Core | Combatant, damage results, hit windows, campaign and character state, and item transactions. `noEngineReferences` is enabled in the assembly definition. | [Assembly](../Assets/Felix/Runtime/Core/Felix.Core.asmdef) · [Combatant](../Assets/Felix/Runtime/Core/Combat/Combatant.cs) · [CampaignProgress](../Assets/Felix/Runtime/Core/Adventure/CampaignProgress.cs) |
| Data | ScriptableObject definitions and data adapters turn serialized configuration into typed values used by gameplay. | [MeleeAttackDefinition](../Assets/Felix/Runtime/Data/MeleeAttackDefinition.cs) · [PrimaryAttackCatalog](../Assets/Felix/Runtime/Data/PrimaryAttackCatalog.cs) |
| Runtime | Lifecycle, input, movement, physics, scene loading, UI, audio, animation and local persistence. | [GameBootstrap](../Assets/Felix/Runtime/Gameplay/Bootstrap/GameBootstrap.cs) · [GameSession](../Assets/Felix/Runtime/Gameplay/Bootstrap/GameSession.cs) |
| Editor | Stages scenes, verifies content contracts, bakes navigation and assembles Windows builds. Some character and integration utilities live under the separate `Assets/FelixM0943/Editor` path. | [Combat integration](../Assets/Felix/Editor/PrimaryAttackIntegration.cs) |
| Tests | EditMode tests cover core rules and adapters. PlayMode tests cover Unity lifecycle, scene and combat integration. Some tests use assets from the licensed environment. | [EditMode](../Assets/Felix/Tests/EditMode/) · [Recorded PlayMode checks](VERIFICATION.md) |

## Runtime data flow

```mermaid
flowchart LR
    Menu["Boot and main menu"] --> Session["GameBootstrap / GameSession"]
    Session --> Trial["AdventureTrial"]
    Trial --> World["AdventureWorld"]
    World --> Scene["Region scene, map, authored sockets"]
    World --> Chapter["SpringChapter and encounter catalog"]
    Chapter --> Progress["FieldJournal / CampaignProgress"]
    Session --> Input["PlayerInputAdapter"]
    Input --> Combat["CombatPracticeArena / PrimaryAttackSequence"]
    Combat --> Rules["CombatAttack / Combatant / RangedCombat"]
    Rules --> Progress
    Combat --> View["ReviewedActor and combat HUD"]
    Progress --> Save["TrialCharacter snapshot / AdventureSaveStore"]
    Save --> Disk["Versioned local JSON"]
```

A session loads the active region while the runtime keeps the player and shared state. Region and encounter JSON use named IDs that resolve through the authored world. Player intent arrives through the Input System. Gameplay updates the combat domain and publishes state consumed by the visual avatar and HUD. Character and world state become a versioned snapshot at save points. Local JSON, stable IDs and the stage contracts support loading on a future build without serializing scene-object addresses. [Scene management](WORLD_SYSTEM.md) · [State and recovery](SAVE_SYSTEM.md)

The runtime uses Unity packages and installed assets. Codex and Blender are development tools. The offline Windows Player does not need an AI account, cloud inference or an AI development session.

# World system

[Documentation index](README.md) · [Chapter content record](VERIFICATION.md)

The Academy loads separately from the Spring and Winter landscape. Spring and Winter share the authored `Adventure027` scene, with the mountain pass providing continuous terrain between them. The Spring chapter has four quests, 40 configured stages and 13 encounter groups. Winter geometry and the conditional passage are present. Chapter 2 content remains outside this candidate.

| Component | Responsibility |
| --- | --- |
| [Campaign.json](../Assets/Felix/Resources/Campaign.json) and [CampaignDefinition](../Assets/Felix/Runtime/Gameplay/Adventure/CampaignDefinition.cs) | Region IDs, scene names, connectivity, unlocks and save points |
| [AdventureWorld](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureWorld.cs) | Additive region load and unload, travel gating, arrival placement, and restoration of player and shared state |
| [SpringAuthoredScene](../Assets/Felix/Runtime/Gameplay/Adventure/SpringAuthoredScene.cs) and [ChapterPlacement](../Assets/Felix/Runtime/Gameplay/Adventure/ChapterPlacement.cs) | Resolve authored objects and named gameplay positions |
| [SpringChapter](../Assets/Felix/Runtime/Gameplay/Adventure/SpringChapter.cs) and [M11Chapter.json](../Assets/Felix/Resources/M11Chapter.json) | Task stages, event conditions, investigations, localized dialogue and rewards |
| [AdventureSpring](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureSpring.cs) and [SpringEncounterCatalog](../Assets/Felix/Runtime/Gameplay/Adventure/SpringEncounterCatalog.cs) | Household services, local events, encounter lifecycles and enemy placement |
| [SceneInteractions](../Assets/Felix/Runtime/Gameplay/Adventure/SceneInteractions.cs) | Nearby, eligible E-key interactions with world presentation |
| [M11MapSheet](../Assets/Felix/Runtime/Gameplay/Adventure/M11MapSheet.cs), [MapAtlas](../Assets/Felix/Runtime/Gameplay/Adventure/MapAtlas.cs) and [MapRadar](../Assets/Felix/Runtime/Gameplay/Adventure/MapRadar.cs) | Survey-to-world projection, surface and cave context, markers and radar |

The Academy–home portal pair uses scene anchors for the first visit and subsequent safe arrival. Map fast travel checks awakening, unlock and discovered checkpoint state. A region change updates state and retires the previous scene. The first chapter controls pass access and preserves that unlock in the save; it does not require a second world load at the snowy boundary.

During authoring, the internal M11WorldBuild tool derives a playable scene from the licensed source, verifies scene references and named portal anchors, and bakes bounded navigation sectors using scene colliders. Stable encounter and quest IDs let the authored scene change without rewriting progression. The source environment and derived scene require licensed local restoration. [Build and content dependencies](BUILD_GUIDE.md) · [Chapter verification](VERIFICATION.md)

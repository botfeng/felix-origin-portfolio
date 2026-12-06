# Save system

[Documentation index](README.md) · [World state](WORLD_SYSTEM.md)

[TrialSaveData](../Assets/Felix/Runtime/Core/Adventure/TrialCharacter.cs) defines schema **v9**. The runtime saves a plain JSON snapshot of the stable hero identity and class, level and experience, talent and progression, item rolls and instance IDs, equipment, inventory, house storage, skills, companion and mount state, quest journal and campaign flags. Region and checkpoint keys are persisted alongside world state. The snapshot does not need live Unity objects.

## Serialization and recovery

[AdventureSaveStore](../Assets/Felix/Runtime/Gameplay/Adventure/AdventureSaveStore.cs) owns disk I/O. Manual and beacon checkpoints use separate paths. A normal write serializes into a temporary file next to the target, checks it, then uses `File.Replace` with a backup when a target exists or `File.Move` for the first write. In-process writes use a lock. Title-screen reads distinguish missing, usable, corrupt, unsupported and unavailable data. Load checks readable primary and backup files and chooses the current recoverable checkpoint. An explicit recovery action preserves the displaced original where available. Unsupported future schemas are surfaced to the player.

Readers handle earlier fields with version-aware defaults. M11 contains authored fixtures for v6, v7 and v8. A legacy location can resolve to a legal checkpoint when its original coordinates are unsuitable for the current map. Known completed rewards, hero progression and explicit prior talent are preserved. The first new talent result is saved before presentation. Opening progress is written separately so the player can resume the prologue.

## Stable IDs and isolated evidence

[CampaignProgress](../Assets/Felix/Runtime/Core/Adventure/CampaignProgress.cs) records distinct events and actual unlocks. Chapter encounters and rewards use those IDs to preserve valid completion, prevent repeat credit and continue interrupted stages. [HomeStorage](../Assets/Felix/Runtime/Core/Adventure/HomeStorage.cs) reuses item and capacity rules when moving stock, including rolled and enhanced equipment. [SpringChapter](../Assets/Felix/Runtime/Gameplay/Adventure/SpringChapter.cs) · [Recorded migration checks](VERIFICATION.md)

Candidate and compatibility shortcuts use a separate absolute `-felixVerificationSaves` root populated with synthetic or copied review fixtures. Owner saves, receipts and raw working saves stay local. Gallery captures also used isolated slots in the existing Windows Player. [Candidate use](BUILD_GUIDE.md)

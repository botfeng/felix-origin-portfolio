# Publication checklist

[Project home](../README.md) · [License notes](../THIRD_PARTY_NOTICES.md)

Use the independent snapshot directory as the new repository root. The original development repository stays private with its existing branches, assets and history. This snapshot is prepared for review before GitHub publication.

1. Review the [file manifest](SNAPSHOT_MANIFEST.tsv), source links and screenshot selection. Confirm the author identity and the license decision for the project’s own code. The manifest covers every payload file and omits its own digest.
2. After approval, initialize a fresh repository on the main branch in the snapshot directory. Stage the review set, check that the generated test outputs are ignored, and make the first commit **Initial portfolio snapshot of FELIX: Origin**.
3. After separate authorization, create **felix-origin-portfolio** on GitHub and push its new main branch. The default rendered homepage is the English README.
4. If approved, use the optional prerelease tag **v0.1.0-portfolio.1**. A Windows binary upload requires its own distribution review.
5. Replace the planned-video notice after the Bilibili and YouTube URLs are real and the uploaded media and subtitle tracks have been reviewed.

After approval, run these commands in the snapshot root and review the staged paths before committing:

```sh
git init -b main
git add -- .
git diff --cached --name-only
git diff --cached --check
git commit -m "Initial portfolio snapshot of FELIX: Origin"
```

Suggested description: **An independently developed, AI-assisted 3D action RPG built with Unity, featuring modular combat, character progression, quest systems, and persistent world state.**

Suggested topics: unity, csharp, action-rpg, game-development, software-engineering, game-architecture, ai-assisted-development, codex.

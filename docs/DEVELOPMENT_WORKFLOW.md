# Development workflow

[Documentation index](README.md) · [Portfolio case study](PORTFOLIO.md)

One project owner leads product decisions and release acceptance. The numbered roles in earlier handoffs are AI-assisted workstreams for Unity integration, 2D art and 3D art. The owner defines scope, chooses technologies and assets, reviews quality, and tests candidates. The project uses AI-assisted development and asset production tools such as Blender.

```mermaid
flowchart LR
    Owner["Owner · goals, constraints, acceptance"] --> Contract["Shared contract · stable IDs, engine, timing, rights"]
    Contract --> Unity["Unity integration · code, tools and validation"]
    Contract --> TwoD["2D art · icons, maps and images"]
    Contract --> ThreeD["3D art · Blender, models and animation"]
    TwoD --> Gate["Source checks, GUIDs, previews and licensing"]
    ThreeD --> Gate
    Gate --> Unity
    Unity --> Build["One Windows candidate and evidence"]
    Build --> Review["Owner evaluates real scenarios"]
    Review -->|Issues| Contract
    Review -->|Approved| Release["Owner authorizes publication or archival"]
```

## Engineering controls

1. Review the current source and approved decisions. Record IDs, data ownership, fixture inputs, dependencies and acceptance criteria before parallel work.
2. Use one integration owner for the formal Unity project and keep independent art and verification projects. Check the original metadata GUIDs, package hashes, animation contacts, legal sources and dependencies before integration.
3. Run EditMode or PlayMode verification for the intended technical behaviors and use isolated save copies for standalone Windows checks. Record the exact scenario and configuration. Owner review covers gameplay feel, continuity, controls and presentation.
4. Keep the approved build and a separate candidate with a manifest. Play-test acceptance, Git publication and promotion to Current are separate decisions. The public showcase carries reviewed source documents and rendered gameplay images. Private production dependencies remain in the authorized environment.

[Verification record](VERIFICATION.md) · [Publication checklist](PUBLICATION.md) · [Asset attribution](../THIRD_PARTY_NOTICES.md)

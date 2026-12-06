# Rendering and performance

[Documentation index](README.md) · [Verification scope](VERIFICATION.md)

The build uses Unity URP 17.3.0. Windows D3D11 is the reference performance path. Medium uses Render Scale 1.0, a 34 m base shadow distance and the SRP Batcher. The PC renderer asset selects Forward+. Individual regions can override the renderer, including Forward in the Academy. [Medium URP asset](../Assets/Settings/PC_Medium_RPAsset.asset) · [Renderer](../Assets/Settings/PC_Renderer.asset) · [Quality settings](../ProjectSettings/QualitySettings.asset)

## Integrated work

- [AuthoredRegionLighting](../Assets/Felix/Runtime/Gameplay/Adventure/AuthoredRegionLighting.cs) applies region-specific renderer and tone settings. [SpringLighting](../Assets/Felix/Runtime/Gameplay/Adventure/SpringLighting.cs) configures outdoor, interior and mountain visual states.
- The current scene derives from the approved ART-027 world and ART-029 lighting and environment work. Release profiling led to limiting shadow projection from small distant Academy props. Medium keeps Render Scale 1.0. [Academy shadow budget](../Assets/Felix/Runtime/Gameplay/Adventure/AcademyShadowBudget.cs)
- Character previews use a dedicated RenderTexture camera. Legacy character and combat visuals use HLSL-backed shaders. Imported Shader Graph template assets retain their own terms.

## Previously measured Windows Player samples

All rows used a laptop RTX 4060, Intel i7-14650HX, 1920×1080, D3D11, Medium and Render Scale 1.0.

| Build and scenario | Sample length | Frame limit | Average FPS | P95 frame time |
| --- | ---: | ---: | ---: | ---: |
| M11, Academy fountain fixed view | 10 s after warm-up | Uncapped | 154.09 | 7.51 ms |
| M11 baseline audit, Spring trade road while moving | 37.45 s | Uncapped | 202.94 | 6.89 ms |
| S02.2, shallow cave combat and follow-up attacks | 11.53 s, 690 frames | 60 FPS | 59.85 | 16.68 ms |

The cave sample reached 42.77 ms on its slowest frame and did not provide engine CPU or GPU timing breakdown. The rows represent individual scenes and sampling conditions. [Recorded verification](VERIFICATION.md)

## Independent graphics previews

ART-030.2 remains a separate graphics candidate. The D3D11 Render Graph volumetric-light experiment and APV investigation were isolated evaluations and are outside the shipped S02.2 candidate.

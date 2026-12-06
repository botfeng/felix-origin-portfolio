# Build and verification guide

[Documentation index](README.md) · [Third-party notices](../THIRD_PARTY_NOTICES.md)

## Run the engine-independent core

Install a .NET 10 SDK or a later SDK with the .NET 10 runtime. From the snapshot root run:

```sh
dotnet build dotnet/Felix.Core/Felix.Core.csproj --configuration Release
dotnet test dotnet/Felix.Core.Tests/Felix.Core.Tests.csproj --configuration Release
```

The projects compile the selected source at its original paths. The library project uses the same C# core as the game and builds without engine assemblies. The test project runs pre-existing combat, enemy-brain and scene transition fixtures. Its first package restore needs the configured NuGet source. [Core project](../dotnet/Felix.Core/Felix.Core.csproj) · [Test project](../dotnet/Felix.Core.Tests/Felix.Core.Tests.csproj)

## Inspect Unity integration

Selected Unity code, editor validators, data and package manifests are provided for review. The full playable project requires Unity 6000.3.29f1 and its authorized scenes, avatars, animations, textures, maps, original GUID metadata and additional runtime files. This snapshot supports the core commands above. It does not provide a full Unity build or the Windows executable. [Input and combat](COMBAT.md) · [Animation validation](ANIMATION.md) · [World and content](WORLD_SYSTEM.md) · [Package manifest](../Packages/manifest.json)

The full project's Unity PlayMode and standalone Windows checks referenced in the documentation ran on the private candidate and are distinct from the standalone NUnit tests. [Verification scope](VERIFICATION.md)

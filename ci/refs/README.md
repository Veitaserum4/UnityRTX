Reference-only `UnityEngine.UI.dll`s for building without a game (`scripts/ci/package.ps1`):
public API metadata, no code. Unity's modules come from BepInEx's NuGet packages, but UI has none.

- `net472/`: from DUSK (Unity 2018.2), the oldest game the net472 build serves
- `netstandard2.1/`: from Risk of Rain 2 (Unity 2021.3), the oldest the netstandard 2.1 build serves

Made with JetBrains Refasmer (`dotnet tool install -g JetBrains.Refasmer.CliTool`):

    refasmer -p --omit-non-api-members=true -o net472/UnityEngine.UI.dll <game>_Data/Managed/UnityEngine.UI.dll

Reference-only `UnityEngine.UI.dll`s for building without a game (`scripts/ci/package.ps1`):
public API metadata, no code. Unity's modules come from BepInEx's NuGet packages, but UI has none.

- `net472/`: from DUSK (Unity 2018.2); UI's API the plugin uses is unchanged up to the 2020.3 the
  net472 build compiles against
- `netstandard2.1/`: from ULTRAKILL (Unity 2022.3), the oldest the netstandard 2.1 build serves

Made with JetBrains Refasmer (`dotnet tool install -g JetBrains.Refasmer.CliTool`):

    refasmer -p --omit-non-api-members=true -o net472/UnityEngine.UI.dll <game>_Data/Managed/UnityEngine.UI.dll

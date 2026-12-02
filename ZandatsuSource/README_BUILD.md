# Zandatsu 0.7.0 — portable source package for Nomad porting

This package was shared by StainlessHalo for work on an experimental Blade & Sorcery: Nomad port.
The source is version 0.7.0. The DLLs in `references` are **PC Blade & Sorcery 1.3.2 reference assemblies**, not Nomad assemblies. They are used only at compile time; Nomad supplies its own game and Unity assemblies at runtime.

## Requirements

- .NET SDK 8.0 or newer.
- Internet access for the first NuGet restore of `Microsoft.NETFramework.ReferenceAssemblies` 1.0.3.
- No Blade & Sorcery installation is required to compile.

## Build

Open a terminal in this folder and run:

```bash
dotnet build -c Release
```

Or restore and build separately:

```bash
dotnet restore
dotnet build -c Release --no-restore
```

Output:

```text
bin\Release\Zandatsu.dll
```

All source files are under `src`. The project has no absolute game paths and does not copy files into a game installation.

## Files for the Nomad mod folder

Create a folder named `Zandatsu` and copy only these runtime files into it:

```text
Zandatsu.dll                  (your newly built file)
manifest.json
HotSteel.png
BurnEdge.png
thumbnail.png
caps\bone.png
caps\ceramic.png
caps\fabric.png
caps\fruit.png
caps\paper.png
caps\stone.png
caps\straw.png
caps\wicker.png
caps\wood.png
```

Install that `Zandatsu` folder using the normal Nomad mod installation method.

**Do not copy these into the mod folder:**

- `references` or any DLL from it;
- `src`, `bin`, `obj`, or the `.csproj`;
- `zandatsu.shaders` from the PC release.

## Nomad limitations

- This is an experimental port target, not a verified standalone Nomad build.
- The PC shader bundle and its advanced burnt-rim shader must be omitted. The mod has a simple-rim fallback when `zandatsu.shaders` is absent.
- Compressed-mesh capture uses a geometry shader writing to a GPU buffer and requires D3D11.1. It is not supported or verified on Nomad. Without `zandatsu.shaders`, compressed models such as some tables, crates, chairs, lamps and fruit will not be sliced; breakable objects should retain their normal game behaviour.
- Test on Nomad before publishing. Pay particular attention to cut props, bows, repeated debris cuts, lighting, performance and memory use.

## Notes

The project targets .NET Framework 4.7.2 through reference assemblies, as the PC project does. No game DLL should be redistributed as part of the compiled mod itself.

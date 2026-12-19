# Build and release

## Build

Needs Windows, the .NET SDK, and Graveyard Keeper 2 with BepInEx installed.

```powershell
dotnet build src\GK2Coop\GK2Coop.csproj -c Release
```

**Where the game is.** [Directory.Build.props](../Directory.Build.props), which every project
here reads, sets `GamePath` to Steam's default library. A game elsewhere goes into `dev.props`
next to it (git ignores it; `Directory.Build.props` shows its content). The scripts' game-folder
parameters default to the same value (`dotnet msbuild … -getProperty:GamePath`); `-p:GamePath=…`
on a build, or the parameter on a script, still overrides it.

The project targets .NET Framework 4.7.2 and references the game's own DLLs from
`<GamePath>\GraveyardKeeper2_Data\Managed` (the demo's data folder also works), and BepInEx from
`artifacts\bepinex-5.4.23.5` when that is there, else from the game folder.
`scripts\Install-Mod.ps1` builds and installs into a game folder.

## Version numbers

| Number | Where | Used for |
| --- | --- | --- |
| Mod version | `Plugin.Version` in [Plugin.cs](../src/GK2Coop/Plugin.cs) **and** `<Version>` in [GK2Coop.csproj](../src/GK2Coop/GK2Coop.csproj) | Handshake message, lobby, menu (`Plugin.Version`); DLL version, Workshop updater (csproj) |
| Protocol | `CoopSession.ProtocolVersion` | Players with different protocols refuse each other |

The two mod versions must be equal; the build target `CheckPluginVersion` fails the build
otherwise. Bump the protocol whenever any `GK2Coop.*` message changes what it carries.

## Release

The Shared Co-op fork publishes its experimental ZIP with
`scripts\Build-SharedPackage.ps1`. It builds Release and writes
`dist\GK2SharedCoop-<version>-experimental.zip`. The archive contains the mod
DLL, notices, version metadata, credits, changelog, installation guide, Windows
server launcher, sample server config, server guide and optional Epic overlay helper.
The packaged Markdown links to the matching GitHub tag for source and feature guides.
The destination game needs BepInEx 5. Keep the host, dedicated server and guests on the same build.

Before publishing, run both offline checks in [Testing](testing.md), regenerate the
guides, and check the version, protocol, feature notes and upgrade steps in the
README, changelog, install guide, session page and server guide. Attach the same
verified ZIP to both releases and include its SHA-256 checksum on GitHub.

### Inherited packaging and Workshop tooling

These scripts are retained for development and Workshop experiments. Use the
Shared Co-op ZIP above for public GitHub releases. Its installation guide is
`package/INSTALL-SHARED.txt`.

1. `scripts\Build-Package.ps1` needs BepInEx 5.4.23.5 x64 extracted into
   `artifacts\bepinex-5.4.23.5` (not in git; it goes into the zip). It builds Release and writes `artifacts\GK2Coop-0.1.0-dev.zip` (a
   fixed file name; the version is in the DLL). Contents: BepInEx and the loader, the plugin,
   the licenses in the plugin folder, `INSTALL-GK2COOP.txt` and `GK2Coop-Guides\`. No settings
   file: BepInEx writes the defaults (they match `package\com.fabio.gk2coop.cfg`), and an update
   keeps the player's settings. Zip paths use `/`.
2. `scripts\Build-WorkshopItem.ps1` builds the zip, then lays out `artifacts\workshop-item` for
   the game's Workshop uploader: no config folder, the Workshop guide, and the preview picture
   from `media\workshop-preview.jpg`.
3. Player guides: edit [tests/guides.py](../tests/guides.py), then `python tests/Generate-Guides.py`
   writes `package\INSTALL.txt`, `package\WORKSHOP-INSTALL.txt` and `package\guides\*`. Button
   names come from the translation tables.
4. README: update "This version is for Graveyard Keeper 2 version …" when the supported game
   version changes.

Commit messages: `<version>: <what changed for players>`, then a bullet list (see `git log`).

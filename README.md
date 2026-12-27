# ImprovedGarrisons.CoopCompat (handover repo)

Handover repo for [Coodsz](https://github.com/Coodsz)'s **Improved Garrisons Coop Compat**
(`DedicatedServer.IGCoopCompat`), the server-only [Bannerlord Coop](https://github.com/Bannerlord-Coop-Team/BannerlordCoop)
module that makes [Improved Garrisons](https://steamcommunity.com/sharedfiles/filedetails/?id=2859265386) work on a
Coop dedicated server with CoopModPatch.

Upstream source: [`Coodsz/Coodsz-Coop-Tools`](https://github.com/Coodsz/Coodsz-Coop-Tools) →
`compat/ImprovedGarrisonsCoopCompat/`.

## Branches

| Branch | What it is |
|---|---|
| `main` (default) | Clean import of Coodsz's current **v1.0.0** module (upstream commit `85f4ae5`, 2026-11-19), plus this repo's README, `.gitignore` and the full GPL-3.0 `LICENSE`. Nothing of ours. |

Coodsz's progress is expected as a pull request against `main`; after it is merged we take over maintenance.

## What the module does

A server-only module (module id `DedicatedServer.IGCoopCompat`) for Bannerlord Coop
dedicated servers running Improved Garrisons with CoopModPatch. Players do not need it, and it stores nothing in
the save. See `README.txt` (Coodsz's, unmodified) for the full description. In short:

- **Player town settings survive.** Improved Garrisons drops the settings of every town the main hero's clan does
  not own; on a dedicated server the main hero owns nothing, so every player's settings were wiped and
  CoopModPatch then saved the empty list over its settings file. The load cleanup is skipped on the server, and an
  owner change drops settings only when a town goes to another clan.
- **Saved settings are restored after Improved Garrisons loads its save data**, so CoopModPatch's restore is not
  undone by a late IG load.
- **Only a town's owner can change its garrison.** CoopModPatch runs any player's IG request for any town; this
  module refuses requests for another clan's town, checks every copy target, narrows "copy to all" to the
  requester's own clan, and refuses unknown senders. Only when Coop's player list cannot be reached by reflection
  are requests let through.
- **Another mod's party sizes count again.** Improved Garrisons' party size model starts from the game's own one
  instead of the model loaded before it (e.g. TAOM's); it now builds on the previous model and keeps its own
  special parties and multipliers.

Every hook is optional: if a future Improved Garrisons or CoopModPatch renames something, that part is left alone
and the server log says so. A healthy start logs `[IGCoopCompat] ready (4 of 4 hooks)`.

Built for **Improved Garrisons 4.2.0.7** and **CoopModPatch 0.7.1 (Coop 0.1.6)**. It calls their code by name; none
of their code is copied here.

## Layout (files at the root are the module folder)

| File | What it is |
|---|---|
| `SubModule.cs` | The module: Harmony hooks on Improved Garrisons and CoopModPatch. |
| `OwnerRules.cs` | Plain rules (no game types) for the owner check and copy targets; testable off-game. |
| `PartySizeHandBack.cs`, `PartySizeHandBackRules.cs` | Party size hand-back, shared with Coodsz's client add-on and TAOM server tool. |
| `SubModule.xml` | Module manifest (`DedicatedServer.IGCoopCompat`, depends optionally on Coop/CoopNightly/ImprovedGarrisons/CoopModPatch). |
| `ImprovedGarrisonsCoopCompat.csproj` | .NET 6 project; references the dedicated server's game DLLs and `0Harmony` with `Private=false`. |
| `build.ps1` | Windows build script (`dotnet build -c Release -o bin\Release`, optional `-ServerRoot`). |
| `CopyMark.cs` | Harmless build-marker metadata Coodsz uses to identify his builds. |
| `README.txt`, `LICENSE.txt` | Coodsz's module readme and licence notice, unmodified. |
| `LICENSE` | Full GPL-3.0 text (from upstream). |

## Build

Windows with the .NET SDK, against a Coop dedicated server's `engine\bin\Win64_Shipping_Server` DLLs:

```powershell
.\build.ps1 -ServerRoot "C:\path\to\DedicatedServer"
```

`build.ps1` also copies the built module and manifest into
`..\..\src\CoodszHost\PatchModules\DedicatedServer.IGCoopCompat` — a path that only exists inside
`Coodsz-Coop-Tools`. In this standalone repo that final copy needs the path adjusted or skipped; the `bin\Release`
output next to the module is what you install.

No build has been run in this repo yet: the import is byte-identical to upstream, and the machine that staged it
has no .NET SDK.

## Licence

GPL-3.0. `LICENSE` is the full text; `LICENSE.txt` is Coodsz's module notice. The module comes from Coodsz's
`Coodsz-Coop-Tools`; Improved Garrisons and CoopModPatch are not included and keep their own terms — none of their
code is copied here.

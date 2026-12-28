# ImprovedGarrisons.CoopCompat

Handover repo for [Coodsz](https://github.com/Coodsz)'s **Improved Garrisons Coop Compat**, the module that makes
[Improved Garrisons](https://steamcommunity.com/sharedfiles/filedetails/?id=2859265386) work in
[Bannerlord Coop](https://github.com/Bannerlord-Coop-Team/BannerlordCoop). Unofficial, GPL-3.0. Improved Garrisons is
by Sidies; no code from it or from CoopModPatch is in this repo, only their names.

Upstream source: [`Coodsz/Coodsz-Coop-Tools`](https://github.com/Coodsz/Coodsz-Coop-Tools) (`compat/ImprovedGarrisonsCoopCompat/`).

## Branches

| Branch | What it is |
|---|---|
| `V2` (default) | Active work. `v2/` is Coodsz's v2.0 handover: client and server modules for **Bannerlord 1.5.7** that sync the eight recruitment settings of a fief on a Coop dedicated server (Coop 0.1.8 / 0.1.9, or a nightly with `Coop.Api`; Improved Garrisons 4.3.1.0). The files at the root are the older v1.0.0 module, kept for reference. |
| `main` | Clean import of Coodsz's original **v1.0.0** (`DedicatedServer.IGCoopCompat`, server-only module for Bannerlord 1.4.8 and Improved Garrisons 4.2.0.7, upstream commit `85f4ae5`) plus this repo's README, `.gitignore` and GPL-3.0 `LICENSE`. Nothing of ours. |

## Working on v2 (where new work goes)

Read `v2/AGENTS.md` first, then `v2/HANDOVER.md` in full (design, open work in order, traps) and `v2/GUIDE.md`.
Requirements: Bannerlord 1.5.7, Improved Garrisons 4.3.1.0, Coop 0.1.8 client / 0.1.9 server or a nightly with
`Coop.Api`, the .NET 8 SDK, and the official dedicated server.

- Unit tests (no game needed, run on Linux): `dotnet test v2/tests/unit -c Release`
  (export `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1` on a host without ICU)
- Module build (Windows): `v2\Build.ps1 -GameRoot "<1.5.7>" -ClientCoopBin "<Coop client bin>" -ServerRoot "<dedicated server>"`;
  add `-ClientCoopApiBin` and `-ServerCoopApiBin` for a Coop build with the API
- Real-DLL type check (PowerShell 7): `v2/tests/Test-LoadTypes.ps1 -Dll <built server DLL> -Engine "<server>\engine"`

State at the v2 handover (PR #1, merged): 130 of 130 unit tests pass; the server build against Coop 0.1.9 server
DLLs and the client build against 0.1.8 client DLLs succeed. Verified afterwards (2026-12-28) against the Coop nightly
`CoopNightly` v0.1.10 (`0.1.10+4f04345`, 2026-12-27): the `Coop.Api` variant builds and its embedded network DLL
loads against the nightly client and server bins (build with a 0.1.9/0.1.8 Coop bin as the base and the nightly as
`-ClientCoopApiBin` / `-ServerCoopApiBin`). `Prepare-ImprovedGarrisonsServer.ps1` and `Test-LoadTypes.ps1` under pwsh
were not run. In game it was played once with one player on Coop 0.1.8 (2026-11-27); it has never been played on
0.1.9 or with two players. Recruiter, transfer, guard and patrol parties, orders, training, templates and the log are
not synced yet.

## Open work

GitHub Issues labelled `v2` hold the findings from the PR #1 review: server tick robustness, tests for the
`COOP_COMPAT_SERVER` branch, single-player activation, ownership from the hero's current clan, Harmony binding
fragility, docs, and the two-player 0.1.9 run. The full review text is `PR1-REVIEW.md` (kept out of git).

## v1 module (files at the root of `V2`)

The old server-only module for **Bannerlord 1.4.8 / Improved Garrisons 4.2.0.7 with CoopModPatch** (Coop 0.1.6):
it keeps every player's town settings on a dedicated server (the load cleanup is skipped, settings are restored after
IG loads its save data, only the owning clan may change a garrison, copy-to-all is narrowed to the requester's clan)
and hands back party sizes to a mod loaded before Improved Garrisons. Files: `SubModule.cs`, `OwnerRules.cs`,
`PartySizeHandBack*.cs`, `SubModule.xml`, `README.txt` (Coodsz's description), `CopyMark.cs`, `ImprovedGarrisonsCoopCompat.csproj`.
Build on Windows against a dedicated server's game DLLs:

```powershell
.\build.ps1 -ServerRoot "C:\path\to\DedicatedServer"
```

`build.ps1`'s final copy into `..\..\src\CoodszHost\PatchModules\DedicatedServer.IGCoopCompat` only resolves inside
`Coodsz-Coop-Tools`; the `bin\Release` output next to the module is what you install.

## Licence

GPL-3.0. `LICENSE` is the full text, `LICENSE.txt` is Coodsz's module notice, `v2/LICENSE` is the same GPL text for
the v2 module. Improved Garrisons and CoopModPatch are not open source and are not included: never copy their code
or upload the prepared Improved Garrisons DLL.

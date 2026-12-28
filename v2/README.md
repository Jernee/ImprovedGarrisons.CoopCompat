# Improved Garrisons Coop Compat

Makes the recruitment settings of the [Improved Garrisons](https://steamcommunity.com/sharedfiles/filedetails/?id=2859265386) mod work in Bannerlord Coop on the official dedicated server. The server keeps the settings and uses them, and every player of the clan that owns a town sees the same values.

Taking this over? Start with [HANDOVER.md](HANDOVER.md) and [GUIDE.md](GUIDE.md).

## What works

- In a town or castle your clan owns, the recruitment limit and the regional, prisoner, vanilla, elite and template recruitment options go to the server, are used there and are saved with the world.
- A rejoin or a server restart shows the saved values, not the empty defaults.
- Every change is sent, also when you close the panel, leave town or pick another fief right after. Resetting a fief and copying its settings to other fiefs count too.
- If a clanmate changed the same setting first, their value stays and your panel shows it. Changes to different settings never undo each other.
- The server checks that your clan owns the fief before it changes anything.
- Party sizes of a mod loaded before Improved Garrisons count again.

## What doesn't work yet

- Recruiter and transfer parties, patrols and other orders, training settings, templates and the log aren't synced.
- Hosting from the game's own menu isn't tested. Use the dedicated server.

It was played on Coop 0.1.8 with Bannerlord 1.5.7 and Improved Garrisons 4.3.1.0. Newer Coop versions haven't been played yet.

## Install

**Players** put `DedicatedServer.CoodszCoopCompat.Client` into the game's Modules folder and load it after Coop and Improved Garrisons.

**The host** needs a prepared copy of Improved Garrisons, because the mod's own server file is for an older game version.

1. Stop the server.
2. Copy the `DedicatedServer.CoodszCoopCompat` folder into the server's `engine\Modules` folder.
3. Run `Prepare-ImprovedGarrisonsServer.ps1` from that folder in PowerShell. It asks for four paths.
   - `SourceModule` is the original Improved Garrisons 4.3.1.0 folder
   - `GameRoot` is a Bannerlord 1.5.7 folder
   - `ServerModules` is the server's `engine\Modules` folder
   - `CecilDll` is the path of `Mono.Cecil.dll` in the Coop module's bin folder
4. Turn on Improved Garrisons and `DedicatedServer.CoodszCoopCompat` in the server's mod list, with Improved Garrisons first.
5. Start the server.

The script makes its own copy and leaves the original alone. Add `-PrepareInstalled` when Improved Garrisons is already in the server's Modules folder and `SourceModule` points at that copy. The prepared copy is for your own server. Don't upload it, Improved Garrisons isn't ours.

## Credits

Improved Garrisons is by Sidies. This module is by Coodsz, under [GPL-3.0](LICENSE). It has no code from Improved Garrisons or CoopModPatch, only their names.

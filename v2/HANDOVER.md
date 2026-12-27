# Improved Garrisons Coop Compat, handover

This is everything I built for Improved Garrisons in co-op on Bannerlord 1.5.7. The one in my public tools repo is an older server module for Bannerlord 1.4.8. This one is newer, and it is yours to take over. State of 2026-12-27.

New here? [GUIDE.md](GUIDE.md) shows how to work on this with your agents, with prompts you can paste. The rules for the agents are in [AGENTS.md](AGENTS.md).

## 1. The short version

- **Done:** the eight recruitment settings of a fief. The server stores them, uses them and saves them with the world.
- **Not done:** everything else in the mod. Recruiter, transfer, guard and patrol parties, orders, training, templates and the log aren't synced.
- Played on 2026-11-27 with one player on the official dedicated server, Coop 0.1.8, Bannerlord 1.5.7 and Improved Garrisons 4.3.1.0.
- **Not played on Coop 0.1.9 or a nightly.** It builds, and the server's network part loads against both. That isn't the same as working.
- It still uses Coop's own classes, not the new Coop API. Moving it to the API is the most useful step after the first game, and your Diplomacy repo already shows how.

## 2. How it works

There is one module for the server and one for the players, both built from the same source.

| Piece | File in `src` | What it does |
|---|---|---|
| Start | `CompatSubModule.cs` | Starts the parts below when a game starts |
| Network loader | `GarrisonNetworkLoader.cs` | The network code is a second DLL inside the first one. This loads it once Coop is there and picks the build that fits that Coop |
| Session | `Network/GarrisonSession.cs` | Watches for Coop's connection and starts the player's half or the server's half |
| Player's PC | `Network/GarrisonRecruitmentClient.cs` | Sends changes and shows the server's answers |
| The rules on the PC | `Network/GarrisonRecruitmentLedger.cs` | What the player still wants, what the server said last and what to send next. No game code in it, so the tests can run all of it |
| Catching clicks | `Network/GarrisonRecruitmentEdits.cs` | Patches the mod's setters, its reset and its copy buttons |
| Panel | `Network/GarrisonRecruitmentPanel.cs` | Repaints the open panel after an answer |
| Server | `Network/GarrisonRecruitmentServer.cs`, `Network/GarrisonRecruitmentSync.cs` | Takes the player from the connection, checks the owner, the old value and the limit, then answers |
| The mod's settings | `Network/GarrisonRecruitment.cs` | Reads and writes the settings rows of Improved Garrisons by name |
| Save | `Server/GarrisonRecruitmentSave.cs` | Keeps the settings in the campaign save under `coodsz_ig_recruitment_v1` |
| Data folder | `Server/GarrisonSaveDirectory.cs` | Improved Garrisons keeps its files in the server's data folder, not in Documents |
| Ownership | `Ownership/SubModule.cs`, `Ownership/OwnerRules.cs` | Keeps the players' settings where the mod would drop them, because the server's own hero owns no towns |
| Party sizes | `Ownership/PartySizeHandBack.cs` | Lets Improved Garrisons build on the party sizes of a mod loaded before it |

**One change, step by step.** The PC sends the fief, the setting, the value the player was looking at, the new value and a number that counts up. The server writes it only when the fief belongs to the player's clan and still has that old value. Then it answers with all eight values. So a clanmate who was faster keeps their value, and a message that arrives twice does nothing the second time.

**The wire format.** Both messages are in `Network/GarrisonRecruitmentMessages.cs`. The setting numbers 1 to 8 are in `Network/GarrisonRecruitmentRules.cs`. The save uses the same order, so never change it.

## 3. Coop versions and the Coop API

Coop moved its message types to `Coop.Api` after 0.1.9. That is why the network part can be built twice, once for each kind of Coop. `Build.ps1` puts both into the module when you give it the two API folders, and the loader takes the right one.

The API build is only a rename so it compiles. It still uses `INetwork`, `IMessageBroker` and `ContainerProvider`, and finds the player through `IPlayerManager` and `IObjectManager` by name. Any Coop update can break that.

**The clean way is a real addon**, like `v2/Addon` in your Diplomacy repo.

| Here now | With the Coop API |
|---|---|
| `GarrisonSession` looks for the connection twice a second | A `CoopHandler` that starts and stops with the session |
| `INetwork` and `IMessageBroker` | `ICoopNetwork` |
| `Coop.ClanOf` in `Ownership/SubModule.cs`, by name | `ICoopPlayers` and `ICoopObjects` |
| The PC asks for a fief when its panel opens | Keep it, or send a player's fiefs at `PlayerJoined` |

The ledger, the rules, the save and the patches on Improved Garrisons can stay as they are. The official guide is [doc/CoopAddonReadme.md](https://github.com/Bannerlord-Coop-Team/BannerlordCoop/blob/development/doc/CoopAddonReadme.md).

## 4. Build and test

You need the .NET 8 SDK or newer, Bannerlord 1.5.7, a Coop client and the official dedicated server.

```powershell
.\Build.ps1 -GameRoot "<Bannerlord 1.5.7>" -ClientCoopBin "<Coop client module>\bin\Win64_Shipping_Client" -ServerRoot "<dedicated server>"
```

These two Coops have to be 0.1.9 or older. For a Coop with the API, also add `-ClientCoopApiBin` and `-ServerCoopApiBin`, the bin folder with `Coop.Api.dll` on each side. The zip lands in `artifacts`. The build prints warnings about two versions of the same DLL. Those are harmless.

| Check | What it needs |
|---|---|
| `dotnet test tests/unit` | Nothing from the game |
| `tests/Test-LoadTypes.ps1` in PowerShell 7 | The built server DLL and the server's `engine` folder. Run it after every build, once for each Coop version |

**What passed on this code, 2026-12-27**

- 130 of 130 unit tests. They run the real client and server code against stand ins for the game, with random play and a clanmate.
- The build, with the 0.1.8 client, the 0.1.9 server and nightlies with the API.
- `Test-LoadTypes.ps1` against the 0.1.9 server and the nightly server from 2026-12-20.

I couldn't run `Prepare-ImprovedGarrisonsServer.ps1` again, because Improved Garrisons isn't installed here right now.

**What passed in the game, 2026-11-27.** One player on the official 0.1.8 server. A small helper module called the same code the mod's panel calls, so nobody dragged the slider by hand. Since then the code only got the renames for the Coop API, some changed comments and a new folder layout.

- Two changes in the same moment both arrived, and the last one counted
- A limit that is too high was refused and the panel went back
- Looking at a fief nobody set up changed nothing
- Leaving and joining again showed the saved values
- After a save, a server stop and a new start the values were still there
- Copy to another fief and Reset Settings

## 5. What is left, in this order

1. **Play it on Coop 0.1.9** with two players. The log lines to look for are in section 6.
2. **Try what no game test has covered.** Two clanmates who change the same fief, the real slider with the mouse, picking a fief in the mod's own list, and a town that is conquered while its panel is open.
3. **Move it to the Coop API** (section 3), then play it on the first Coop release that has the API.
4. **Sync the rest of the mod**, one feature at a time. The server does the work and the PCs only ask.
   - Training settings first. They are in the same settings row of a fief, so most of the code is there.
   - Templates
   - Orders and transfers. These move real troops, so the server has to check the owner and the troops again.
   - Recruiter, guard and patrol parties. Only the server may create them, and every player has to see them. This is the biggest part.
   - The log
5. **Make the host's setup easier.** Today a host runs a PowerShell script by hand.
6. **Publishing.** The ids `DedicatedServer.CoodszCoopCompat` and `DedicatedServer.CoodszCoopCompat.Client` also come with my Coop and Friends launcher. Pick your own ids before you publish, so players don't end up with two mods with the same id. Trap 6 says what to watch out for.

**About CoopModPatch.** That mod used to sync the orders and parties. As far as I know it doesn't work on current Coop, so don't build on it. I found no licence for it, so never copy its code. When its Improved Garrisons part is loaded, this module leaves the recruitment sync to it. `Ownership/SubModule.cs` also checks its requests. You can take that out once nobody uses it.

## 6. Log lines to look for

| Where | Line |
|---|---|
| Server | `Improved Garrisons is using the dedicated server save directory.` |
| Server and PC | `Improved Garrisons standalone recruitment synchronization ready.` |
| PC, after the first answer | `IG host pack support confirmed for town_ES1` |
| Server, after a change | `IG town_ES1 MaxRecruitThreshold=410` |
| Server, after a restart | `Restored IG town_ES1` |

`recruitment synchronization failed` or `recruitment synchronization stopped` means it is off for that game. The text behind it says why.

## 7. Traps we already fell into

1. **No Coop types in the outer DLL.** The game reads all types of a module before Coop's network is loaded. One class with a Coop interface can stop the whole module. That is why the network part is a second DLL inside.
2. **The server needs `0Harmony.dll` next to the module.** Use the copy that comes with Coop. `Build.ps1` does that.
3. **Don't use a player's connection as a normal dictionary key.** Two connections from the same address count as equal. `GarrisonRecruitmentServer.cs` compares the object itself.
4. **Improved Garrisons makes a default row for every fief you own.** So the values on a player's PC say nothing about what the server has.
5. **It keys its settings by the town's translated name.** Only send `StringId`, never the name.
6. **Renaming has three traps.** Class names and the names of the inner DLLs are also written as text, so search for `CoodszCoopCompat` in quotes. Keep the save name `coodsz_ig_recruitment_v1`, or worlds that already use it lose their settings. And Coop's join check skips ids that start with `DedicatedServer.`. With other ids the server and the players need matching mods.
7. **Our own writes look like clicks.** `SuppressEditNotes` keeps a repaint of the panel from being sent back to the server.
8. **The prepare script only knows version 4.3.1.0.** It checks the file and stops on any other. After an update of the mod, first check every name in `GarrisonRecruitment.cs`, `GarrisonRecruitmentEdits.cs` and `GarrisonRecruitmentPanel.cs`, then the script.

## 8. Licence

GPL-3.0, the same as your Diplomacy repo. Improved Garrisons is by Sidies and I know of no open licence for it, so don't copy its code or files into this repo, and never upload the prepared DLL. The stand ins in `tests/harness` only have its names.

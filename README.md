A host menu for Invokyr. Spawn any item, run party commands, and keep automatic save backups. Only the host needs it.

## What it does

- **Spawn items.** Search the item list, pick an amount, and the item appears in front of you for everyone in the lobby.
- **Run host commands.** Heal, revive, teleport, deal with monsters and hazards, add coins, change the score multiplier, hand out upgrades and inventory slots.
- **Back up saves.** Every time the game writes a save that still contains a run, a copy goes to `Documents\InvokyrBackups`. A command in the menu restores one.

## Controls

Press **F6** in a game you are hosting. The game ignores your keys while the menu is open.

| Key | Does |
|---|---|
| Type | Search |
| Up / Down | Pick |
| Left / Right | Amount to spawn |
| Enter | Spawn the item or run the command |
| Tab | Switch list: standard items, everything loaded, commands |
| F7 | Add or remove a favorite |
| Backspace / Delete | Erase the search |
| F6 or Esc | Close |

Favorites and recent picks show at the top of each list.

## Commands

- **Coins:** add 100, 1,000 or 10,000.
- **Heal and revive:** yourself, one player, or everyone.
- **Invincibility:** 60 seconds for yourself, one player, or everyone.
- **Curses:** clear curses and status effects for yourself, one player, or everyone.
- **Monsters:** remove, kill, freeze or unfreeze every monster.
- **Hazards:** clear poison fog, blizzard, thunderstorm and lava.
- **Teleport:** bring everyone to you, bring one player, send everyone to a player, or send yourself or everyone to spawn or the end room.
- **Score multiplier:** x1, x2, x3 or x5.
- **Upgrades:** raise one upgrade a level for everyone, or max all upgrades for yourself, one player, or everyone.
- **Inventory slots:** add a slot for yourself, one player, or everyone, up to 6.
- **Idols:** send all idols to the game room.
- **Last Chance Clock:** turn it on for one free retry, or keep it re-arming after every use. The game ignores the clock in custom sessions.
- **Restore save:** pick a backup. It is put back in place, and you load it from the main menu.

## Item names

The menu shows readable names instead of the game's internal ones. Two files appear in `BepInEx\config` after you open the menu once:

- `max.invokyr.itemspawner.itemlist.txt` lists every item the spawner can see, with its internal name.
- `max.invokyr.itemspawner.names.txt` is where you rename items yourself, one per line, such as `Data-Guitar = Six String`.

The "everything loaded" list includes dice, idols and cheat cards. Some of those were not made to be picked up, so expect odd results.

## Settings

In `BepInEx\config\max.invokyr.itemspawner.cfg`, created on first launch:

| Setting | Default | What it is |
|---|---|---|
| `ToggleKey` | `F6` | Key that opens the menu. F1 to F12, Insert, Home, End, Delete or Backquote. |
| `SpawnDistance` | `1.2` | How far in front of you items appear, in meters. |
| `KeepLastChanceClockOn` | `false` | Re-arms the Last Chance Clock whenever it is missing. |
| `BackupSaves` | `true` | Copies saves to `Documents\InvokyrBackups`. |
| `BackupsPerSlot` | `40` | Backups kept for each save slot. |

## Install

1. Install BepInEx 6 for Unity IL2CPP (x64) in your Invokyr folder, launch the game once, and wait for the main menu.
2. Unzip into `Invokyr\BepInEx\plugins\invokyr-tools`. The Pacmax app does this for you.
3. Host a game, load in, and press F6.

## Good to know

- In the game, the log and the config file names it still goes by Item Spawner, its earlier name.
- Host only. Items and commands go through the server, so everyone sees the result. Players who join you need nothing.
- It does nothing in a lobby someone else hosts.
- Commands were written with 6 players in mind. They work in bigger lobbies, but "Bring everyone to me" gets crowded.
- A game update can break it until the mod is rebuilt. If the menu does not open, look in `BepInEx\LogOutput.log`.

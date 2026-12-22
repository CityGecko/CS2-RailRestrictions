## Note on AI assistance
Parts of this mod were developed with the help of AI (Claude by Anthropic). All changes are reviewed and tested in the game by the author before a release. The preview image was created with Microsoft Copilot.

# Rail Restrictions (Cities: Skylines II)

Set train tracks to **Passenger only** or **Cargo only** (or **Both**, the default). One click restricts the whole
stretch up to the next junction, and trains of the other kind find another way. Keep passenger and cargo trains apart,
give the cargo terminal its own access, or reserve a fast line for passenger trains.

Same idea as the vehicle restrictions of TM:PE for Cities: Skylines, for trains only. Written from scratch for
Cities: Skylines II; no code of other mods is used.

Many thanks to LinuxFan, krzychu124, kianzarrin and aubergine18 for building and maintaining TM:PE over the years.

Download: [Paradox Mods](https://mods.paradoxplaza.com/mods/173486/Windows) · Support: [Paradox Forum](https://forum.paradoxplaza.com/forum/threads/rail-restrictions-support.1956398/)

## How it works
1. Open the window with the button at the top left (or in the game's *Universal Mods* menu, see Options) or with **Shift+T** (the shortcut also switches the track tool on).
2. Click a track. Each click switches the whole stretch: Both → Passenger only → Cargo only.
   Green = passenger only, blue = cargo only. Right click leaves the tool.
3. Trains and train lines look for a new way at once. Leave each kind a way between its stops and to a depot.

Good to know:
- **Protected track:** tracks in stations, depots and cargo terminals and the last piece at the edge of the map always
  stay open to all trains. The tool shows them in red.
- **Not destructive:** a train already on a track that becomes restricted for it drives on and is not removed.
- **Rebuilding:** track that is replaced, split by a new switch or upgraded keeps its setting.
- **Through traffic** between two outside connections respects the restrictions too.
- Trams and subways are not affected.

## Problems
Every few seconds the mod checks the train network and lists what the restrictions break:
- a train line without a way between its stops, or without a reachable depot;
- an outside connection that a kind of train can no longer use;
- a line that detours over the map edge (when detours are allowed);
- a short restricted piece that cuts a crossing track.

Only problems that would not exist without restrictions are reported. Red icons on the map mark warnings, blue icons
infos. **Jump to** moves the camera to the restricted stretch on the way that needs the fewest restrictions lifted.
The mod does not know which way you meant a train to take, so it shows that one.

## Options
- Tab *General*: mod version with a link to GitHub, shortcut, *Tool button position* (top left, the default, or in the
  game's *Universal Mods* menu at the bottom right; while the mod is active the game always shows its Universal Mods
  button), *Block detours via outside connections* (on by default:
  trains may not leave the map at one outside connection and come back at another to get around a restriction),
  *Reset all*.
- Tab *How it works*: a short help.
- Tab *Checks*: the problem list with *Jump to* and *Check now*, icons for warnings and infos on the map.
- Tab *Display & Colors*: show restricted tracks, colours, opacity and line width.
- Tab *Support*: write the status to the log, open the log folder and `RailRestrictions.log`.

## FAQ
- **What happens without the mod?** The restrictions are saved with the city. A city loads without the mod and all
  tracks are open again. If you save it without the mod, the restrictions are gone.
- **Cims walk along the tracks at an outside connection.** The base game does this too, without the mod, when a switch
  is built right at the end of the outside connection track. Move the switch a bit away from the map edge.
- **A line shows "pathfinding failed".** A restriction cuts its way. The problem list in the window names the line, and
  *Jump to* shows where.
- **Compatibility:** no Harmony. The mod only changes which track a train may use. Mods that change train pathfinding
  themselves may not respect the restrictions.

## Languages
All languages of the game. Texts are in `RailRestrictions/Translations` (English source `en-EN.csv`, one file per
language, Crowdin format). Most translations were made with the help of AI, corrections are welcome.

## Technical note
The pathfinder refuses an edge when `edge.m_RestrictedVehicles & request.m_VehicleTypes != 0`.
Two unused `CarTypes` bits mark the train kind: restricted track edges carry the bit of the refused kind,
train path requests carry their own kind.

## Status
1.0.0, not released yet. Changes in `CHANGELOG.md`.

## Build
Requires the Cities: Skylines II modding toolchain (installed from the game's options) and once `npm install` in `UI`.

    .\build.ps1

Close the game first: while it is running, the script only compiles the C# code and deploys nothing.

## License
GNU General Public License v3 or later, see LICENSE.

AI Disclaimer: With release of Rail Restrictions 1.0.0, parts of this mod have been co-authored by Anthropic Claude. All commits are reviewed, confirmed and tested by myself on my own machine/in my local environment. The preview image was created with Microsoft Copilot and adjusted with the help of Anthropic Claude.

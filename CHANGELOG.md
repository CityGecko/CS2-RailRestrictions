# Changelog

Parts of this mod were developed with the help of AI (Claude by Anthropic).

## 1.0.0 – first release (not published yet)

First public release. Train tracks can be set to Passenger only, Cargo only or Both, from junction to junction, with a track tool and a window that lists what the restrictions break. Restrictions are saved with the city. Changes since the proof of concept 0.3.0:

- Version 1.0.0, for game version 1.7.
- Options, tab General: button to the project page on GitHub. The button to Paradox Mods appears once the mod has a page there.
- Button at the top left with its own coloured icon. Option *Tool button position* in the tab General: top left (default) or in the game's Universal Mods menu, the change takes effect at once.
- On bridges, on ramps and in the open cut in front of a tunnel the marking lies on the track. Above a tunnel it shows the way on the ground.
- The white outline under the cursor runs along both sides of the track without cross lines and gaps.
- Option descriptions with line breaks in all languages; checkboxes say what happens when ticked and when not ticked. The shortcut text names the colours. "Also show info icons" is greyed out while the warning icons are off.
- Test output removed: no icon pictures in ModsData, fewer log lines. "Write status every minute" is off by default.
- Mod description with FAQ, README and this changelog for the release.

AI Disclaimer: With release of Rail Restrictions 1.0.0, parts of this mod have been co-authored by Anthropic Claude. All commits are reviewed, confirmed and tested by myself on my own machine/in my local environment. The preview image was created with Microsoft Copilot and adjusted with the help of Anthropic Claude.

## 0.3.0 – proof of concept (13.12.2026, not released)

- License changed from GPLv2 to GPLv3 or later (all code written new, no code of other mods used).
- Icons on the map at the problems the checks find: a red diamond with a white "!" for warnings, a smaller blue one with an "i" for infos (drawn at runtime from the game's own icon). Options "Show warning icons on the map" and "Also show info icons". The icons are taken off right before saving, so saves stay clean without the mod.
- The problem list in the window marks warnings and infos with a small copy of the map icon, in the same red and blue.
- When several restricted stretches lie on the best way of a train line or into an outside connection, each gets an icon and "Jump to 1/2" steps through them.
- Help section in the window: restricting track, warnings and infos, Jump to and icons.
- After loading, train line routes that still run over track restricted for them (saved before the restriction) are recalculated, so the problem shows at once.
- Icons disappear reliably when the problem is fixed.
- A click on a map icon opens the window with the problem list and marks that problem.
- Restricted track is drawn on each rail track and follows the tracks through switches and crossings (no more dots and straight stubs at junctions).
- Translations in 23 languages (same as Advanced Vehicle Options and No Big Truck evo): options page, mod window and check messages. Texts are CSV files in Translations/ (Crowdin format, crowdin.yml). The log stays English.
- The mod version is shown at the top of the options page (tab General); the log now names the right version.
- Options page: tab "How it works" after General, with a description of the mod (restricting track, problems, saving).
- Options page split into tabs: General (tool, routing, reset), Checks, Display & Colors, Support.
- Support tab: buttons to open the log folder and RailRestrictions.log.
- Line width in the options shows metres (the game's length unit).
- German wording reworked (Karl): labels start with the verb, "Personenverkehr/Güterverkehr", the jump button is "Einblenden" everywhere, "Deckkraft" for opacity.
- Fix: the track tool highlighted some roads (they carry the train track layer without a train lane) and "clicked" them without effect. Only segments with a train lane react now.
- "Jump to" for a line cut by restrictions goes to the cause: the restricted stretch on the way that needs the fewest restrictions lifted. The message says how many stretches lie on that way.
- "Jump to" for an outside connection that a kind of train can no longer use goes to the restricted stretch that cuts it off (before: the outside connection at the map edge).
- Checks know that trains of a line ending at an outside connection turn around off the map (and use detours when allowed); such lines were wrongly reported as "track layout".
- The shortcut (Shift+T) opens the window and switches the track tool on; pressed again, it closes both. The button at the top left only opens or closes the window.
- Window: "Problems" opens by itself while there are problems, "Display & Colors" starts folded. A click on the heading opens or folds a section.
- Overlay: a dot in the line colour on each node between restricted segments of the same kind closes the small gaps where segments meet at an angle.
- Mod window: a button at the top left opens a movable window with the track tool switch, the number of restricted segments, the list of problems (each with "Jump to", plus "Check now"), and the display settings (overlay on/off, colour swatches or a hex colour, opacity and line width). The options keep all settings.
- Checks (options, group Checks): every 10 seconds the mod looks for problems caused by restrictions and lists them in a dropdown. "Jump to" moves the camera there, "Check now" runs the checks at once and writes all findings to the log. Reported:
  - an outside connection that a kind of train can no longer use (no station of that kind and no other outside connection reachable);
  - a train line without a reachable depot or outside connection for its kind;
  - a line section without a route (the game's "pathfinding failed");
  - a line section that detours via the outside world (only when detours are allowed);
  - a short restricted piece between two junctions that cuts a crossing track.
- Only problems that would not exist without restrictions are reported. Direction of travel is not considered yet.
- Fix: "Block detours" also blocked the short off-map link between the tracks of one outside connection, where the base game lets trains of a line ending there turn around. Lines to an outside connection failed even without any restricted track. Links whose ends are less than 200 m apart are never blocked and do not count as detours.
- After loading, train lines saved with a failed route recalculate it once (saves from the broken turnaround version kept their "pathfinding failed" until a track nearby changed).
- Checks wait until the city is loaded and handle stops at outside connections.
- Checks search the way with the direction of travel, like the pathfinder, and point to the first refused piece.
- Line findings say why: stops not connected by track inside the city at all, restricted track cuts the way, or a way exists (possibly against the direction of travel). A detour is only a warning when restrictions cause it. Lines are named by number (plus custom name), outside connections by the town name.

## 0.2.1 – proof of concept (13.12.2026, not released)

- Rebuilt track keeps its setting: when a restricted segment is replaced, split by a new switch or junction, or combined with its neighbour, the new segments on the same spot take over the restriction. Upgrades that keep the segment (e.g. catenary) already kept it.
- Carry-over checks 5 points with 3 m tolerance and goes by majority (a merged segment lost its colour in the test).
- New track inserted into a restricted stretch without a switch (e.g. a rebuilt piece or a detour) takes over the setting when the stretch is restricted the same way on both sides. Track branching off at a new switch stays Both.
- A short piece (up to 60 m) with a switch or crossing at both ends does not take over a restriction when rebuilt. Two tracks crossing at two nodes close together left the crossing piece restricted and cut the crossing track.

## 0.2.0 – proof of concept (13.12.2026, not released)

- Restrictions are saved with the city and restored on load. Without the mod the city loads as in the base game (all tracks for all trains).

## 0.1.9 – proof of concept (13.12.2026, not released)

- New option "Block detours via outside connections" (Routing, default on): trains and train lines may no longer leave the map at one outside connection and come back at another to get around restricted tracks. A line without an allowed way then shows the game's "pathfinding failed" warning. Lines that stop at an outside connection and through traffic are not affected. Off = base game behaviour.

## 0.1.8 – proof of concept (13.12.2026, not released)

- Not destructive: a train standing on track that becomes refused for it keeps its path and drives on; its next path search is not restricted, so it can get out. Before, it found no path and the game removed it.
- Only trains whose own kind is refused on their way look for a new path.
- Train lines over changed track now really recalculate their route (the game only recalculates when the stops change). A line with no allowed way shows the game's own warning at the stop.

## 0.1.7 – proof of concept (13.12.2026, not released)

- New options under Display: colour for passenger only and cargo only (preset list or a custom hex colour), opacity per kind (10–100 %) and line width. A low opacity gives a subtle tint, no extra track texture needed.
- Protected tracks (red) stay as before: only under the cursor while the track tool is on, never in the permanent overlay.

## 0.1.6 – proof of concept (13.12.2026, not released)

- Only the outside connection track itself is protected again, like station tracks. The stretch behind it can be set, so you can build a "cargo only" and a "passenger only" entrance (0.1.4 protected it too; deleting or building switches then left colours that could not be changed).
- A restriction is lifted only when its own segment becomes protected later (e.g. it becomes the outside connection track).

## 0.1.5 – proof of concept (13.12.2026, not released)

- Fix: through trains between two outside connections ignored the restrictions (a cargo train drove over Passenger only track). The game finds their path before it decides at random whether a cargo or a passenger train drives it. New path guard: every new train whose path runs over track refused for its kind looks for a new path, which is then tagged correctly. With no allowed way the game removes the through train.
- Status log: through traffic requests and path guard corrections are counted.

## 0.1.4 – proof of concept (13.12.2026, not released)

- The stretches right behind an outside connection (from the first junction after the outside connection track) are protected too: red in the tool, cannot be changed. Trains from outside always get in and out; separate tracks start at the next junction.

## 0.1.3 – proof of concept (13.12.2026, not released)

- After a change, only trains whose planned way runs over the newly restricted track look for a new path (before: every train, on every click).
- Train lines are no longer marked for recalculation after a change. It did not recalculate the line, but waiting and riding passengers lost their way (citizens walking along the tracks).
- Lines over restricted tracks are projected onto the ground, so every segment has the same width (some looked thinner).
- build.ps1: while the game is running it only compiles and does not deploy (the deploy deleted the mod DLL).

## 0.1.2 – proof of concept (13.12.2026, not released)

- **Fix: the restriction did not reach the trains.** Train and depot-search path requests are started right after they are built; 0.1.1 looked for them too late, so no train got its kind (log: "path requests tagged: 0"). The kind is now set right after the game builds the requests and again after the simulation.
- Hover in the track tool shows the **current** setting of the stretch (white outline, filled grey = Both, green = Passenger only, blue = Cargo only, red = cannot be changed). A click changes the colour at once. 0.1.1 showed the next setting, which was confusing.
- Status log: also shows how often the tagging ran and how many requests it saw.

## 0.1.1 – proof of concept (13.12.2026, not released)

- Own **track tool**: the game's selection cannot pick tracks. Shortcut **Shift+T** (can be changed in the options) or the button "Open track tool".
- In the tool: hovering shows the whole stretch in the colour it gets on click (white = Both, green = Passenger only, blue = Cargo only, red = station/outside connection, cannot be changed). Left click switches Both -> Passenger only -> Cargo only -> Both. Right click or the shortcut leaves the tool.
- While the tool is on, restricted tracks are always shown.
- Removed: the three buttons for the selected track in the options.

## 0.1.0 – proof of concept (12.12.2026, not released)

- Train tracks can be set to **Passenger only**, **Cargo only** or **Both**, always for the whole stretch from junction to junction (a junction = a node with more or fewer than two train track segments; a level crossing with a road does not end the stretch).
- Hard restriction in the pathfinder: trains of the refused kind do not use the track at all (no cost penalty, a real block). Train lines are routed around it too.
- After a change, all trains look for a new path and train lines recalculate their route.
- Display: green line = passenger only, blue line = cargo only (option "Show restricted tracks").
- Tracks of stations, depots, cargo terminals and outside connections cannot be changed; they also end a stretch.
- When a line asks for a new train, only depots that reach the line over allowed track are considered. If there is none, no train is sent.
- **Reset all** button (with confirmation).
- Test tools: status in `RailRestrictions.log` (button and once a minute): restricted segments, tagged path requests, number of trains, trains without path.
- Not yet: saving with the city, info panel section, keeping the setting when a segment is replaced or split.

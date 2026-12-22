# Compatibility of our CS2 mods

Shared note, identical in all five repositories:

- Advanced Vehicle Options evo (AVO evo)
- Service Vehicle Selector evo (SVS evo)
- No Big Truck evo (NBT evo)
- Rail Restrictions (RR)
- Disaster & Event Restrictions (DER)

If you change it, change it in all five.

**State:** 21 December 2026. **Method:** read in code, not tested in the game unless stated. Vehicle Controller was only
read as far as its settings class, type names, data files and log (clean-room rule for AVO evo, its system code was not
read). Mods checked: the active playset with 32 code mods from Paradox Mods, plus our five. Asset mods were not checked.

## Our mods among each other

They get along. Where two of them touch the same vehicles, one of them takes the other into account on purpose:

| Pair | How they work together | Where |
|---|---|---|
| SVS evo and AVO evo | SVS never offers or uses a vehicle that AVO has switched off: AVO's spawn block (requirement group 65000 in `ObjectRequirementElement`) counts as not available. Speed, colours and capacity from AVO stay, because they belong to the vehicle type and SVS only changes which type drives. | SVS `ServiceFleets.IsAvailable`, AVO `VehicleValueSystem` |
| SVS evo and NBT evo | SVS finds NBT by its assembly name `NoBigTruck`. While NBT is active, SVS never turns a small truck into a semi-trailer; a semi-trailer may still get another tractor, then NBT applies its rule as usual. | SVS `VehicleSwapSystem.Trucks.cs`, `KeepSmallTrucks` |
| NBT evo and AVO evo | NBT takes its replacement truck from the game's truck list (`DeliveryTruckSelectData`) and reads it again every 1024 frames. When AVO changes the capacity, goods or spawn of a truck, it marks the prefab `Updated`, so the game rebuilds the list and NBT sees the new values. | NBT `TripSplitSystem.RefreshChoice`, AVO `MarkTrucksUpdated` |
| DER and RR with the others | DER only changes events (weather, fires, accidents), RR only tracks and lines. Neither touches vehicle values or vehicle choice. | |

Keep these names stable, the other mods look for them: assemblies `AdvancedVehicleOptions`, `ServiceVehicleSelector`,
`NoBigTruck`, type `NoBigTruck.Rules.SemiSwapSystem`.

## Conflicts with workshop mods

### Vehicle Controller: real conflict with AVO evo and SVS evo

- **SVS evo:** Vehicle Controller also exchanges the vehicles of service buildings («Enable change vehicles», on by
  default, its own section in the info panel). With a choice for the same building in both mods, they keep swapping
  its vehicles.
- **AVO evo:** both write spawn probability, driving values and suspension of the same prefabs. Vehicle Controller
  applies its «Default» pack in the main menu (motorbike 25 %, scooter 50 %). AVO captures its originals only when the
  city loads, so AVO's «game default» then means the Vehicle Controller values. «Apply» in Vehicle Controller during a
  city overwrites AVO. No crash risk.
- **What our mods do (since 21 December 2026, tested in the game):** AVO evo and SVS evo each detect Vehicle Controller
  themselves (game mod manager, assembly `VehicleController`, loaded). Each puts its own entry with a warning sign into
  the game's notification list once per game start; a click opens a box that explains the conflict and recommends
  using only one: Vehicle Controller, or AVO evo with SVS evo. The options page of each shows a short hint while
  Vehicle Controller is active. Code: `Systems/VehicleControllerNotice.cs`, `UI/src/mods/vc-notice.tsx`.
- AVO evo together with SVS evo covers what Vehicle Controller does, except speed limits on roads and counting
  vehicles.

### Vehicle Variation Packs: minor, AVO evo colours

Vehicle Variation Packs writes the vehicle colours once in the main menu (and when the pack is changed). AVO takes them
as its default, which is fine. Changing the pack while a city is loaded overwrites the colours set in AVO. Change packs
only in the main menu.

### Clear the Way: note, SVS evo

With the Clear the Way option for a real tow truck only, a different model chosen in SVS for a maintenance depot does
not tow.

## No conflict in code

| Mod | Checked against | Why it is fine |
|---|---|---|
| Realistic Trips (Time2Work) | NBT evo, DER | Replaces the buying system of companies, but creates normal orders (`ResourceBuyer`), so NBT's order limit still applies. Does not touch warehouse transfers. Only changes illnesses, not DER's events. |
| Traffic | RR | Replaces the game's lane system. RR still puts its restriction on every new track lane; RR does not restrict connections inside nodes anyway. |
| Move It, Network Tools, Anarchy, Node Controller | RR | Rebuilt tracks take over their restriction by position (tested in the game on 13 December 2026). |
| Time & Weather Anarchy | DER | Controls time and weather, does not change event prefabs. |
| Clear the Way | DER | Only clears accidents away. |
| Articulated Buses, Concurrent Bus Boarding | AVO evo | Read AVO's values only; the trailer colour follows the front car. |

Other code mods in the playset, no overlap with our mods: Achievement Fixer, Advanced Building Control, Asset Icon
Library, Better Bulldozer, C2VM Traffic Lights Enhancement, Custom Chirps, Detailed Descriptions, Extended Tooltip,
Extra Landscaping Tools, Find It, FPS Limiter, 529 Tiles, I18N Everywhere, Legacy Decal Patch, Simple Mod Checker Plus,
Skyve, Tree Controller, Unified Icon Library, Write Everywhere, Zone Color Changer (plus their libraries).

The game log of 21 December 2026 shows no errors from our five mods.

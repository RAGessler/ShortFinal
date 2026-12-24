# Short Final - ILS Landing HUD

An ILS-style landing HUD for Nuclear Option. Pick any friendly airfield and get a heading to fly, a centreline and a glide slope, including for VTOL aircraft and for short strips where the game gives you no landing guidance.

It only gives guidance. It does not fly the aircraft.

![A C-75 on final to Opal Airport, with the runway outlined and both diamonds centred](images/hud.jpg)

*On final to Opal Airport, on the centreline and the glide slope.*

## Requirements

- Nuclear Option with BepInEx 5
- The game's 3D HUD. Nothing is drawn on the classic HUD or in external views.

## Install

Put `ShortFinal.dll` in `BepInEx/plugins/ShortFinal/`.

## Keys

| Key | Action |
| --- | --- |
| F6 | Next airfield, nearest first |
| Shift+F6 | Previous airfield |
| F7 | Next runway direction or landing pad at that field. Helicopters start with the pads, everything else with the runways |
| Shift+F7 | Next approach style: relaxed, normal, aggressive or combat |
| F10 | Guidance off |

Or open the full-size map and click a runway near the end you want to land over, a landing pad, or a friendly ship. Friendly runways are outlined, fainter where they are short for your aircraft, and the one under the cursor shows its name. Pads can only be clicked in aircraft that land vertically. Set `ClickOnMap` to `false` to turn this off.

Guidance also switches itself off once you have landed and slowed down.

Turn it off yourself and it remembers the airfield and runway: F6 or the landing page take you back to them. After a landing, or in a new aircraft, it starts with the nearest airfield again.

## What it shows

- **Compass marker:** the heading to fly to line up. It leads you round turns your aircraft can make at its weight and speed, so a loaded transport is sent wider and lined up further out than a light jet. It looks for a way round or over hills that leaves room to come down after them. How hard you turn and how far out you join final depend on the [approach style](#approach-styles). Close in, that can mean flying away from the runway first.
- **Runway or pad outline**, around where you are going to land.
- **Lead circle**, on final: keep the flight path marker on it. It takes the place of the game's own, whose circle closes in on you near the runway and asks for ever sharper corrections. This one agrees with the scales and leads you through the flare too. Set `ShowLeadCircle` to `false` to hide it.
- **Two scales with diamonds**, for centreline and glide slope. Fly toward the diamonds. They appear on final, within 10 km of a runway or 4 km of a pad, and stay on until you land, go around or turn away. Lower the landing gear to bring them up earlier. They stay hidden during `LINE UP`.
- **`FLARE`:** on land runways, in aircraft that don't land vertically, the word appears in the centre of the HUD a second before it is time to flare. The glide slope scale then loses its dots and its diamond shows your sink rate instead: up means you are sinking too fast, so ease the nose up toward it. Below the centre means you are floating.
- **TGT speed** above your airspeed: the fastest you can go and still slow down in time. It is worked out from your aircraft's own airbrakes, drag, idle thrust and weight, with some in hand, to reach landing speed for the last kilometre, and it drops for turns so that they don't get too wide. Close the throttle completely when you are above it: that is what opens the airbrakes. A nearly empty C-75 needs reverse thrust as well. On NO Map Overhaul's pattern, and in helicopters, it is up to 1.6 times landing speed instead, or twice for helicopters in combat style. Landing vertically on a ship's deck, it is always enough to catch up with the ship. It turns to the warning colour when you are more than 5% below landing speed itself. Not shown for pads. All the TGT figures wait until you are within 20 km, or on the traffic pattern.
- **Ships under way:** the compass marker allows for the way the deck slides from under you, angled decks included. Ski jumps and other lanes that are only for taking off are not offered.
- **Arresting wire warnings**, on ships: `NO ARREST WIRES`, or `NO TAILHOOK` when the ship has them but your loadout has no hook. Nothing is shown when you have both, or in aircraft that land vertically.
- **TGT sink rate** above your climb rate, once there is a slope to come down. On a runway it eases off over the last metres as a cue to flare: follow it down to about 1.5 m/s. This matters most in heavy aircraft, whose gear can break if you hold the approach sink rate to the ground.
- **TGT altitude** directly above your altitude, until you are on the glide path: 1,500 ft above the field until the glide path comes down to meet you, or lower while you are being steered to line up. If there are hills ahead it is higher, enough to clear them with an easy climb. Your climb rate moves up a line to make room.
- **Field, runway, course and distance**, to the right of the compass, with `LINE UP` and `SHORT FIELD` when they apply. `GLIDE` and a number of degrees means that the glide path is steeper than usual here. `TERRAIN`, with the TGT altitude in the warning colour, means that you are too low to climb over what is ahead: turn away or climb as hard as you can.

The target readouts follow your view when you look around.

![The flare: the word FLARE appears, then the diamond and the lead circle guide the nose up until touchdown](images/flare.gif)

*Flaring a loaded C-75: the diamond and the lead circle show how much to ease the nose up.*

The landing display stays off on the ground and through the take-off, even with a field selected.

The map and minimap outline the selected runway, with its number at the landing end and a dashed approach line marked every kilometre or nautical mile. Arrows show which way you land. Zoomed out, the marks thin out to keep it readable. It works in any view and with either HUD.

![The map with the selected runway outlined and the approach line leading to it](images/map.jpg)

The game's own landing clearance keeps running, so it may announce a different runway from the one you picked.

## The landing page

Open the full-size map and press `LAND` among the buttons beside it. No other mod is needed. The page has:

- the airfield between arrows, guidance on and off, approach style and terrain
- a landing checklist with fixed numbers to read beforehand: where to be lined up and how high, speed for the turn onto final, gear, glide path and sink rate, landing speed at this weight and from where, and the height of the field. What to do at the moment stays on the HUD
- the approach from the side, with the runway on the right: the highest ground and buildings under it, water in blue, the glide path over them and where you should be lined up. What the glide path has to be steeper for is in the warning colour. For ships it shows the coast from where the ship is now; the glide path to a deck stays at 3.4 degrees, so look for hills that reach it
- every runway direction and pad at that airfield, with length and course. Click one to be guided there

It works in any view, and shows the nearest airfield until you pick one, or the last one after you turn guidance off. It uses one of the free buttons there; if other mods have taken them all, the log says so. Set `MapPanel` to `false` to leave it out.

## Approach styles

Press Shift+F7 to change how hard the way in is flown, also in flight. The setting `Style` keeps the last one.

| Style | Turns | Fighters join final at least | Above hills | Meant for |
| --- | --- | --- | --- | --- |
| Relaxed | up to 45 degrees of bank | 4 km out | 200 m | a damaged aircraft, or getting to know one |
| Normal | up to 52 | 3.2 km | 150 m | everyday flying |
| Aggressive (default) | up to 60 | 2.5 km | 100 m | getting down quickly |
| Combat | up to 70 | 1.8 km | 70 m | getting down before somebody shoots |

These are for light fighters. Heavier aircraft, and full ones, get gentler turns and more room in every style: a loaded C-75 goes from 30 degrees in relaxed to 40 in combat, and joins final about 3.4 to 4 km out. Combat also has you brake later, down to landing speed for the last 600 m instead of the last kilometre.

## Hills

The mod looks at the ground and buildings of the map you are on, a little at a time, so give it a few seconds after picking a runway.

- **Glide path:** the usual 3.4 degrees, or as steep as it takes to clear what is under the last kilometres, up to 7 degrees. Hills beyond the point where you join final don't count, so on some runways joining close in gives you a shallower path than coming straight in from far out. Pads work the same way, from the direction you come from.
- **Way in and TGT altitude**, as above, also round NO Map Overhaul's pattern.

NO Map Overhaul's own pattern keeps its shape in every style, only the heights and the glide path change. Trees, ships and enemies are not seen. It is guidance, so keep looking out of the window. Set `Terrain` to `false` to turn all of this off.

## With NO Map Overhaul

If [NO Map Overhaul](https://github.com/baanish/NO-Map-Overhaul) is installed, the two work together:

- **One target runway.** Click a runway end with its Runway tool to get guidance there. F6 and F7 move its target too. Clearing either one clears both, including when NO Map Overhaul resets its target after you rearm, refuel or respawn.
- **Its Runway tool in place of ours.** This mod's own outlines and map clicks are off while the two are linked.
- **One set of drawings.** Its map lines, runway label and runway numbers replace this mod's. Landing pads, and runways it does not list, keep this mod's marker.
- **Guidance round the pattern.** The compass marker follows the way in it draws, then downwind, base and final, using your Flip and Slot choices. The HUD names the leg and shows the altitude to fly, from joining the pattern onwards. On crosswind, downwind and base, with the landing gear down, the scales show how far you are from the leg and its height.
- **A clear view on final.** Its pattern leaves the cockpit view once you are lined up within 10 km. The map keeps it. To hide the lines between its turn points the rest of the time too, set `HidePatternLines` to `true`. The points and their labels stay.

A carrier's Orbit is not followed: with it on you get the usual guidance.

Heights are measured from the runway. NO Map Overhaul 0.7.6 measures from the ground below you, so its cockpit pattern can sit higher or lower than the scales over hills.

Tested against the code of 0.7.6. If a later version changes too much, the log says so and the two mods work separately. To turn this off, set `Link` to `false` in the settings file and restart.

## With Tactical Map MFD

If [Tactical Map MFD](https://github.com/oguzdeler/TacticalMapMFD) is installed, the two work together:

- **The landing page takes the place of its NAV panel**, under the same `NAV` button and in the look of its other pages.
- **Or keep its NAV panel:** set `ReplaceItsNavPanel` to `false` and restart. The two then share one airfield: the panel shows the field and runway you are being guided to, its arrows move the guidance to the next field, and `AUTO NEAREST` ends it. Two buttons are added to it: `SHORT FINAL` starts or ends guidance to the airfield the panel shows, and `NEXT RWY/PAD` does the same as F7.
- **One landing display, this one.** Its own landing display, `GEAR UP` reminder included, stays hidden in every view. Pick an airfield to get guidance. To have it back while this mod is not guiding you, set `ReplaceItsLandingDisplay` to `false`. With the classic HUD, where this mod has no display, it always stays.
- **Map clicks stay where they belong.** Runways cannot be clicked through its panels, or while its targeting pod, `MAP PICK` or box selection is in use.
- **Its units.** Readouts and the marks along the approach line follow the units chosen on its HUD panel.

Tested with 1.2.0, and with a copy of it that has no NAV panel. Each of these works without the others, so if a later version changes something, the log says what is missing and the rest goes on working. To turn this off, set `Link` under `Tactical Map MFD` to `false` in the settings file and restart.

## Settings

Keys, pad glide slope, line-up distance, approach style, whether to allow for hills, the map and minimap markers, clicking on the map, the lead circle, whether the scales follow your view, and the links with NO Map Overhaul and Tactical Map MFD are in `BepInEx/config/ragessler.shortfinal.cfg`, created the first time the mod runs.

## Build

On Windows, with the game and BepInEx installed:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

Pass `-Game "D:\path\to\Nuclear Option"` if the game is not in the default Steam folder. No SDK is needed. The script runs the tests, checks that the private game fields the mod uses still exist, and builds `ShortFinal.dll`.

## AI assistance

This mod was written with substantial AI assistance (Claude).

## License

[MIT](LICENSE). Not affiliated with Shockfront Studios.

The pattern's shape and the choice of way in follow NO Map Overhaul (MIT, (c) 2026 Aanish Bhirud).

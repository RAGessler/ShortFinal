# Short Final - ILS Landing HUD

An ILS-style landing HUD for Nuclear Option. Pick any friendly airfield and get a heading to fly, a centreline and a glide slope, including for VTOL aircraft and for short strips where the game gives you no landing guidance.

It only gives guidance. It does not fly the aircraft; [Autoland](#with-autoland) can.

![On final to runway 19, with the runway outlined and the amber diamonds on their scales](images/final.jpg)

*One kilometre out, on the centreline. The upper diamond is above the middle of its scale: ease the nose up a little.*

## Requirements

- Nuclear Option with BepInEx 5
- The game's 3D HUD. Nothing is drawn on the classic HUD or in external views.

## Install

Put `ShortFinal.dll` in `BepInEx/plugins/ShortFinal/`.

## Keys

| Key | Action |
| --- | --- |
| F6 | Next airfield, nearest first. Helibases and pads are only offered to aircraft that can land vertically |
| Shift+F6 | Previous airfield |
| F7 | Next runway direction or landing pad at that field. Helicopters start with the pads, everything else with the runways |
| Shift+F7 | Next approach style: relaxed, normal, aggressive or combat |
| F10 | Guidance off |

Or open the full-size map and point at a friendly airfield, runway, landing pad or ship. The approach a click would take shows as a thin dashed line, with the airfield and runway or pad named, and goes again when you move away. Point anywhere along the last 5 km of a runway's final approach, at the runway itself, or close to a pad. Move towards the end you want to land over, or towards a pad, to have that one. It is fainter where the runway is short for your aircraft. Set `ClickOnMap` to `false` to turn this off. A controller can do the same with [Gamepad Overhaul](https://github.com/RAGessler/GamepadOverhaul), in an update after its 0.12.0: point the map crosshair, which needs to be less exact than the mouse, and press A.

Guidance also switches itself off once you have landed and slowed down.

Turn it off yourself and it remembers the airfield and runway: F6 or the landing page take you back to them. After a landing, or in a new aircraft, it starts with the nearest airfield again.

## What it shows

- **Heading band**, a flat bracket over the compass: anywhere within it will do, 15 degrees to either side. Turn until you are in it and hold that. It stays on the compass and stands still there until it moves over for the next turn. If the turn goes further round than the compass shows, an arrow at that edge says which way. Most approaches take about three of these: coming from the wrong side, first to a corner beside the final, like the base turn of a traffic pattern, then towards the line-up point (from anywhere in front of the runway, straight there), and last one steady heading to meet the centreline with, usually about 30 degrees to it. From the moment the centreline diamond moves the band is gone and the ILS shows the rest. Fast and close in, as in combat, there may be one more just before that, for the turn onto the centreline. The places are areas to fly through, not points to hit: the way in is planned on from wherever you are, and the last turn is timed by how hard you have been turning. `LINE UP` shows how far the next one is. A loaded transport is lined up further out than a light jet, and hills are flown round or over with room to come down after them. How far out you join final depends on the [approach style](#approach-styles). Close in, that can mean flying away from the runway first. A side wind is allowed for. It is back if you drift far off the centreline.
- **Compass marker**, for landing pads and round NO Map Overhaul's traffic pattern: a chevron at the heading to fly.
- **Runway or pad outline** in the cockpit view, around where you are going to land.
- **Lead circle**, on final, off unless you set `ShowLeadCircle` to `true`: keep the flight path marker on it. It takes the place of the game's own, whose circle closes in on you near the runway and asks for ever sharper corrections. This one leads you along the same glide path as the scales, and through the flare too.
- **Two scales with diamonds**, for centreline and glide slope, like an ILS. Fly toward the diamonds, which are amber like the game's brake symbol to stand out from the rest. The centreline scale comes on within 10 km of a runway or 4 km of a pad, as soon as you close in on the centreline and are within 5 degrees of it. The glide slope joins it when the glide path is about to come down to you; until then there is the TGT altitude to fly. They stay on until you land, go around or turn away. Each diamond shows where the centreline or the glide path is and nothing else, so it moves calmly: turn, climb or descend toward it, and less the nearer it gets to the middle. The ends of the scales are 5 degrees to the side and 2.5 degrees up and down, wider than on a real ILS, whose needles are at their stops at about 2.5 and 0.7 degrees. Lowering the landing gear brings both up earlier once you are lined up. `LINE UP` stays until you are near the centreline and about along it.
- **`GEAR`:** in the centre of the HUD when the landing gear is still up and slowing down is about to count on its drag, with the game's own voice. Set `GearVoice` to `false` to leave the voice out. In a FS-20 it comes later, once you are slow enough: there the wheels take the nozzle down with them.
- **`FLARE`:** on land runways, in aircraft that don't land vertically, the word appears in the centre of the HUD a second before it is time to flare. The glide slope scale then loses its dots and its diamond shows your sink rate instead: up means you are sinking too fast, so ease the nose up toward it. Below the centre means you are floating.
- **TGT speed** above your airspeed. It holds still while you line up and only ever comes down: one speed until the turn onto final (in aggressive and combat there is a faster one before that), then a single slowing down on final to landing speed. All of them keep the wing well clear of a stall at your weight, also where the listed landing speed does not. Final is made long enough to slow down on, worked out from your aircraft's own airbrakes, drag, wheels and idle thrust, so put the landing gear down when `GEAR` appears, and close the throttle completely when you are above the target: that is what opens the airbrakes. A nearly empty C-75 needs reverse thrust as well. Landing vertically on a ship's deck, it is always enough to catch up with the ship. It turns to the warning colour when you are more than 5% below landing speed. Not shown for pads. All the TGT figures wait until you are within 20 km, or on the traffic pattern.
- **Ships under way:** the heading band allows for the way the deck slides from under you, angled decks included. Ski jumps and other lanes that are only for taking off are not offered. Nor are the few strips on land that the game marks as not for landing, such as those at Maris Heliport and The Farm.
- **Arresting wire warnings**, on ships: `NO ARREST WIRES`, or `NO TAILHOOK` when the ship has them but your loadout has no hook. Nothing is shown when you have both, or in aircraft that land vertically.
- **TGT sink rate** above your climb rate, once there is a slope to come down. On a runway it eases off over the last metres as a cue to flare: follow it down to touchdown. How firm that is depends on the approach style and on what your landing gear takes at this weight: about 1 m/s in relaxed, up to 4.5 m/s in combat. Hold the approach sink rate all the way to the ground and the gear can break.
- **TGT altitude** directly above your altitude, until you are on the glide path: 1,500 ft above the field until the glide path comes down to meet you, or lower while you are being steered to line up. It keeps to one height until the glide slope diamond comes on. If there are hills ahead it is higher, enough to clear them with an easy climb. Your climb rate moves up a line to make room.
- **Field, runway, course and distance**, to the right of the compass, with `LINE UP` and `SHORT FIELD` when they apply. `GLIDE` and a number of degrees means that the glide path is steeper than usual here. `TERRAIN`, with the TGT altitude in the warning colour, means that you are too low to climb over what is ahead: turn away or climb as hard as you can.

The target readouts follow your view when you look around.

![The flare: the word FLARE appears, then the diamond guides the nose up until touchdown](images/flare.gif)

*Flaring a loaded C-75: the diamond shows how much to ease the nose up. This older picture also has the lead circle, and green diamonds.*

The landing display stays off on the ground and through the take-off, even with a field selected.

The map and minimap outline the selected runway, with its number at the landing end and a dashed approach line marked every kilometre or nautical mile. Arrows show which way you land. Zoomed out, the marks thin out to keep it readable. It works in any view and with either HUD.

![The map with the selected runway outlined and the approach line leading to it](images/map.jpg)

The game's own landing clearance keeps running, so it may announce a different runway from the one you picked.

## The landing page

![The landing page beside the map: airfield, style, checklist, the approach from the side and the runways](images/landing-page.jpg)

Open the full-size map and press `LAND` among the buttons beside it. No other mod is needed. The page has:

- the airfield between arrows, guidance on and off, approach style and terrain
- a landing checklist with fixed numbers to read beforehand: where to be lined up and how high, speed for the turn onto final, gear, glide path and sink rate, landing speed at this weight and from where, and the height of the field. What to do at the moment stays on the HUD
- the approach from the side, with the runway on the right: the highest ground and buildings under it, water in blue, the glide path over them and where you should be lined up. What the glide path has to be steeper for is in the warning colour. For ships it shows the coast from where the ship is now; the glide path to a deck stays at 3.4 degrees, so look for hills that reach it
- every runway direction and pad at that airfield, with length and course. Click one to be guided there

It works in any view, and shows the nearest airfield until you pick one, or the last one after you turn guidance off. It uses one of the free buttons there; if other mods have taken them all, the log says so. Set `MapPanel` to `false` to leave it out.

## Approach styles

Press Shift+F7 to change how hard the way in is flown, also in flight. The setting `Style` keeps the last one.

In short: how soon do you want to be on the ground, and what are you willing to risk for it? This is what they come to for a KR-67 at full weight:

| Style | Speed before the turn, and in it | Turn | Lined up | Glide path | Over the threshold | Touchdown | Above hills |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Relaxed | 380 km/h | 1.2 g | 6 km out | 3 degrees | 285 km/h | 1 m/s | 200 m |
| Normal | 410 km/h | 1.5 g | 4.4 km | 3.4 | 290 km/h | 1.5 m/s | 150 m |
| Aggressive | 570, then 455 km/h | 2 g | 3.9 km | 4 | 305 km/h | 2 m/s | 100 m |
| Combat | 685, then 455 km/h | 2.7 g | 2.1 km | 4.5 | 330 km/h | 4.4 m/s | 70 m |

- **Relaxed:** gentle turns, a long final, a long and soft flare. For a damaged aircraft, or getting to know one.
- **Normal:** everyday flying.
- **Aggressive** (default): firm turns and a short final.
- **Combat:** hard turns, a very short final, steep, fast and down with a bump. It is planned as tight as the aircraft can be flown, with nothing in hand. Turn late or gently and you will overshoot and be sent round again, with a little more room the next time.

Every figure is worked out for your aircraft at its weight. Light fighters turn harder and join closer in, heavy aircraft get gentler turns and more room in every style. The speed over the threshold is lowered again on runways too short to stop on from it, touchdowns stay below what your landing gear takes, and aircraft that would not slow down on a steeper glide path keep the usual one. To a ship's deck the glide path is 3.4 degrees in every style.

## Hills

The mod looks at the ground and buildings of the map you are on, a little at a time, so give it a few seconds after picking a runway.

- **Glide path:** that of the approach style, or as steep as it takes to clear what is under the last kilometres, up to 7 degrees. Hills beyond the point where you join final don't count, so on some runways joining close in gives you a shallower path than coming straight in from far out. Pads work the same way, from the direction you come from.
- **Way in and TGT altitude**, as above, also round NO Map Overhaul's pattern.

NO Map Overhaul's own pattern keeps its shape in every style. Speeds, heights, the glide path and the touchdown change. Trees, ships and enemies are not seen. It is guidance, so keep looking out of the window. Set `Terrain` to `false` to turn all of this off.

## With Autoland

If [Autoland](https://github.com/RAGessler/Autoland) 0.9.0 or later is installed (not released yet), the two work together:

- **One runway for both.** Press F5 and Autoland lands where you are being guided to. With nothing selected it picks a runway itself, and this display shows that one. Choose another runway or airfield on the way, here or with Autoland's own key, and both go there.
- **What it is doing is on this display:** `AUTOLAND` with `ON THE WAY`, `ON FINAL`, `FLARE` and so on, in place of its line at the top of the screen. The heading band, the marker, the TGT figures, `GEAR` and `FLARE` are off meanwhile, as there is nothing for you to do. The scales stay on final, with the glide path Autoland is flying, so you can see how it is getting on.
- **Take over any time** by moving the stick or pressing F5: the heading band or the scales lead you on to the same runway from where you are.
- **`AUTOLAND`** on the landing page switches it on and off.

On open ground, where Autoland can take a helicopter, there is nothing to guide to and it keeps its own line on the screen. Autoland is for single-player only. To turn this off, set `Link` under `Autoland` to `false` in the settings file and restart; Autoland then still goes where you are guided to.

## With NO Map Overhaul

If [NO Map Overhaul](https://github.com/baanish/NO-Map-Overhaul) is installed, the two work together:

- **One target runway.** Click a runway end with its Runway tool to get guidance there. F6 and F7 move its target too. Clearing either one clears both, including when NO Map Overhaul resets its target after you rearm, refuel or respawn.
- **Its Runway tool in place of ours.** This mod's own outlines and map clicks are off while the two are linked.
- **One set of drawings.** Its map lines, runway label and runway numbers replace this mod's. Landing pads, and runways it does not list, keep this mod's marker.
- **Guidance round the pattern.** The compass marker follows the way in it draws, then downwind, base and final, using your Flip and Slot choices. The HUD names the leg and shows the altitude to fly, from joining the pattern onwards. On crosswind, downwind and base, with the landing gear down, the scales show how far you are from the leg and its height.
- **A clear view on final.** Its pattern leaves the cockpit view once you are lined up within 10 km. The map keeps it. To hide the lines between its turn points the rest of the time too, set `HidePatternLines` to `true`. The points and their labels stay.

A carrier's Orbit is not followed: with it on you get the usual guidance.

Heights are measured from the runway. NO Map Overhaul does the same from 0.7.7 on. Before that it measured from the ground below you, so its cockpit pattern could sit higher or lower than the scales over hills.

Checked against the code of 0.7.8. If a later version changes too much, the log says so and the two mods work separately. To turn this off, set `Link` to `false` in the settings file and restart.

## With Tactical Map MFD

If [Tactical Map MFD](https://github.com/oguzdeler/TacticalMapMFD) is installed, the two work together:

- **The landing page takes the place of its NAV panel**, under the same `NAV` button and in the look of its other pages.
- **Or keep its NAV panel:** set `ReplaceItsNavPanel` to `false` and restart. The two then share one airfield: the panel shows the field and runway you are being guided to, its arrows move the guidance to the next field, and `AUTO NEAREST` ends it. Two buttons are added to it: `SHORT FINAL` starts or ends guidance to the airfield the panel shows, and `NEXT RWY/PAD` does the same as F7.
- **One landing display, this one.** Its own landing display, `GEAR UP` reminder included, stays hidden in every view. Pick an airfield to get guidance. To have it back while this mod is not guiding you, set `ReplaceItsLandingDisplay` to `false`. With the classic HUD, where this mod has no display, it always stays.
- **Map clicks stay where they belong.** Runways cannot be clicked through its panels, or while its targeting pod, `MAP PICK` or box selection is in use.
- **Its units.** Readouts and the marks along the approach line follow the units chosen on its HUD panel.

Tested with 1.2.0, and with a copy of it that has no NAV panel. Each of these works without the others, so if a later version changes something, the log says what is missing and the rest goes on working. To turn this off, set `Link` under `Tactical Map MFD` to `false` in the settings file and restart.

## Settings

Keys, pad glide slope, line-up distance, approach style, whether to allow for hills, the map and minimap markers, clicking on the map, the gear voice, the lead circle, whether the scales follow your view, and the links with Autoland, NO Map Overhaul and Tactical Map MFD are in `BepInEx/config/ragessler.shortfinal.cfg`, created the first time the mod runs.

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

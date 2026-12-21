# Short Final - ILS Landing HUD

An ILS-style landing HUD for Nuclear Option. Pick any friendly airfield and get a heading to fly, a centreline and a glide slope, including for VTOL aircraft and for short strips where the game gives you no landing guidance.

It only gives guidance. It does not fly the aircraft.

![Approach to Tyrzo Airbase in cloud, with the landing guidance circled in red](images/hud.jpg)

*Lining up in cloud. The guidance is circled in red.*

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
| F7 | Next runway direction or landing pad at that field |
| F10 | Guidance off |

Guidance also switches itself off once you have landed and slowed down.

## What it shows

- **Compass marker:** the heading to fly to line up.
- **Runway outline and glide slope line**, for runways and VTOL pads.
- **Two scales with diamonds**, for centreline and glide slope. Fly toward the diamonds. They appear once you are roughly lined up.
- **TGT speed** above your airspeed: landing speed for your current weight. It turns to the warning colour when you are more than 5% too slow. Not shown for pads.
- **TGT sink rate** above your climb rate.
- **Field, runway, distance and course** (these follow your view when you look around), with `LINE UP`, `GEAR UP` and `SHORT FIELD` when they apply.

![Looking out of the side window, with the airfield details and target readouts still in view](images/look-around.jpg)

*The airfield details and target readouts follow your view when you look around.*

The map and minimap mark the selected runway, with arrows along the approach showing which way you land. It works in any view and with either HUD.

![The map with the selected runway and approach arrows circled in red](images/map.jpg)

The game's own landing clearance keeps running, so it may announce a different runway from the one you picked.

## Settings

Keys, pad glide slope, line-up distance, the map and minimap markers, and whether the scales follow your view are in `BepInEx/config/ragessler.shortfinal.cfg`, created the first time the mod runs.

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

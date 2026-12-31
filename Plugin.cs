using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

[assembly: AssemblyTitle("Short Final")]
[assembly: AssemblyVersion(ShortFinal.Plugin.Version)]
[assembly: AssemblyFileVersion(ShortFinal.Plugin.Version)]

namespace ShortFinal
{
    [BepInPlugin(Id, "Short Final", Version)]
    [BepInDependency(MapLink.Id, BepInDependency.DependencyFlags.SoftDependency)] // only so that they load first
    [BepInDependency(TacticalLink.Id, BepInDependency.DependencyFlags.SoftDependency)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Id = "ragessler.shortfinal";
        public const string Version = "1.3.0";

        private void Awake()
        {
            Selector.Log = Logger;
            Selector.NextField = Config.Bind("Keys", "NextField", KeyCode.F6, "Next airfield, nearest first. Shift reverses. After turning guidance off it starts with the last one again.");
            Selector.NextEnd = Config.Bind("Keys", "NextRunway", KeyCode.F7, "Next runway direction or landing pad at that field. Shift changes the approach style.");
            Selector.Off = Config.Bind("Keys", "Off", KeyCode.F10, "Turn guidance off.");
            Selector.PadAngle = Config.Bind("Approach", "PadGlideDegrees", 6f, "Glide slope to vertical landing pads.");
            Selector.FixDistance = Config.Bind("Approach", "ApproachFixMetres", 4000f, "How far out you are lined up with the runway in the normal style, about. Relaxed makes it half as long again, aggressive a quarter shorter and combat as short as the aircraft can be flown. Aircraft that need more to turn or to slow down get more.");
            Selector.Style = Config.Bind("Approach", "Style", ApproachStyle.Aggressive, "How soon to be on the ground; Shift+F7 changes it in flight. Relaxed: gentle turns, a long final and a soft touchdown. Normal: everyday flying. Aggressive: firm turns and a short final. Combat: hard turns, a very short and steep final, fast and down with a bump, with nothing in hand for mistakes.");
            Selector.Terrain = Config.Bind("Approach", "Terrain", true, "Allow for hills and tall buildings: a steeper glide path where the usual one is not clear, a way onto final that leaves room to come down, and a target altitude that keeps you above what is ahead.");
            Selector.ScalesFollowView = Config.Bind("Display", "ScalesFollowView", false, "Centreline and glide slope scales follow your view like the speed and altitude readouts. Off keeps them fixed to the nose, like a real HUD.");
            Selector.ShowLead = Config.Bind("Display", "ShowLeadCircle", false, "On final, show a circle to keep the flight path marker on. It takes the place of the game's own and agrees with the scales and the flare.");
            Selector.GearVoice = Config.Bind("Display", "GearVoice", true, "Say \"lower gear\" with the game's own voice when GEAR appears.");
            Selector.ShowOnMap = Config.Bind("Display", "ShowOnMap", true, "Mark the selected runway or pad and its approach direction on the full-size map.");
            Selector.ShowOnMinimap = Config.Bind("Display", "ShowOnMinimap", true, "The same on the minimap, without the text.");
            Selector.MapPanel = Config.Bind("Display", "MapPanel", true, "Add a LAND page to the buttons beside the full-size map: airfield, runways and pads to choose from, a landing checklist and the approach from the side. Uses one of the free buttons. With Tactical Map MFD installed see its section too. Takes effect after a restart.");
            Selector.ClickOnMap = Config.Bind("Display", "ClickOnMap", true, "Point at a friendly airfield, runway or pad on the full-size map to see the approach to it, and click to land there. NO Map Overhaul's Runway tool does this instead when linked.");
            Selector.LinkMap = Config.Bind("NO Map Overhaul", "Link", true, "With NO Map Overhaul installed: share one target runway, use its map drawings and runway label, and guide round its traffic pattern. Takes effect after a restart.");
            Selector.HideLines = Config.Bind("NO Map Overhaul", "HidePatternLines", false, "Hide the lines NO Map Overhaul draws in the cockpit view between its approach and turn points. The points, their labels and the map stay. Needs Link.");

            Selector.LinkTactical = Config.Bind("Tactical Map MFD", "Link", true, "With Tactical Map MFD installed: show the landing page among its panels, or share one airfield with its NAV panel, leave the mouse to its panels and tools, and replace its landing display. Takes effect after a restart.");

            Selector.ReplaceDisplay = Config.Bind("Tactical Map MFD", "ReplaceItsLandingDisplay", true, "Never show Tactical Map MFD's own landing display, so that this mod's is the only one. Off: it shows while this mod is not guiding you anywhere. Either way it stays with the classic HUD, where this mod has no display. Needs Link.");
            Selector.ReplacePanel = Config.Bind("Tactical Map MFD", "ReplaceItsNavPanel", true, "Put this mod's landing page in the place of Tactical Map MFD's NAV panel. Off: its NAV panel stays, with two buttons for this mod on it. Needs Link and MapPanel. Takes effect after a restart.");

            Selector.LinkAutoland = Config.Bind("Autoland", "Link", true, "With Autoland installed: show on the landing display what it is doing, always have the same runway in both, and an AUTOLAND button on the landing page. Off: Autoland still goes where this mod guides to, by its own setting. Takes effect after a restart.");

            Harmony harmony = new Harmony(Id);
            try
            {
                // Fails here, once, if a game update moved something this mod relies on.
                RuntimeHelpers.RunClassConstructor(typeof(LandingHud).TypeHandle);
                harmony.PatchAll(typeof(OverlayPatch));
            }
            catch (Exception ex)
            {
                Logger.LogError("Not compatible with this game version, staying off: " + ex);
                return;
            }
            MapLink.Start(harmony);
            TacticalLink.Start(harmony);

            // Own hidden object, so a scene change cannot remove the key handling.
            GameObject go = new GameObject("ShortFinal");
            go.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(go);
            go.AddComponent<Selector>();
            Logger.LogInfo("Short Final loaded");
        }
    }

    // The game's own 3D landing overlay. While a field is selected we draw instead of it.
    [HarmonyPatch(typeof(PhysicalAirbaseOverlay), "LateUpdate")]
    internal static class OverlayPatch
    {
        private static bool Prefix(PhysicalAirbaseOverlay __instance)
        {
            try
            {
                return !LandingHud.Draw(__instance);
            }
            catch (Exception ex)
            {
                Selector.Log.LogError("Landing HUD stopped: " + ex);
                Selector.Clear();
                return true;
            }
        }

        // After every other mod's: NO Map Overhaul moves the same line to the next turn of its pattern.
        [HarmonyPriority(Priority.Last)]
        private static void Postfix(PhysicalAirbaseOverlay __instance)
        {
            if (LandingHud.HideGlidePath) __instance.HideGlideslope();
        }
    }

    internal class Target
    {
        public string Name;
        public Airbase.Runway Runway; // null for a pad
        public bool Reverse;
        public Airbase.VerticalLandingPoint Pad;

        public bool Alive
        {
            get { return Runway != null ? Runway.Start != null && Runway.End != null : Pad.point != null; }
        }
    }

    // Keys and the choice of airfield, runway or pad.
    internal class Selector : MonoBehaviour
    {
        internal static ManualLogSource Log;
        internal static ConfigEntry<KeyCode> NextField, NextEnd, Off;
        internal static ConfigEntry<float> PadAngle, FixDistance;
        internal static ConfigEntry<ApproachStyle> Style;
        internal static ConfigEntry<bool> Terrain, ScalesFollowView, ShowOnMap, ShowOnMinimap, LinkMap, LinkTactical, ReplaceDisplay, ReplacePanel, MapPanel, HideLines, LinkAutoland, ClickOnMap, ShowLead, GearVoice;

        internal static Aircraft Plane;
        internal static Airbase Field;
        internal static int Version; // changes with every new selection
        private static readonly List<Target> targets = new List<Target>();
        private static int index;
        private static bool airborne;
        private static bool mapFailed;

        internal static Target Current
        {
            get { return Field != null && index < targets.Count ? targets[index] : null; }
        }

        internal static string FieldName
        {
            get { return NameOf(Field); }
        }

        internal static void Clear()
        {
            Field = null;
            targets.Clear();
            index = 0;
            airborne = false;
            Version++;
            LandingHud.Remove();
            MapMark.Remove();
            MapLink.Release();
        }

        // A runway clicked on NO Map Overhaul's map. False if there is nobody to guide or nothing to guide to.
        internal static bool SelectFromMap(Airbase.Runway r, bool reverse)
        {
            return Plane != null && r != null && r.airbase != null && Select(r.airbase, t => t.Runway == r && t.Reverse == reverse);
        }

        internal static bool Select(Airbase field, Predicate<Target> match)
        {
            List<Target> found = TargetsFor(field, Plane.transform.position);
            int i = found.FindIndex(match);
            if (i < 0) return false;
            Field = field;
            targets.Clear();
            targets.AddRange(found);
            index = i;
            Announce();
            return true;
        }

        internal static void ClearFromMap()
        {
            if (Field == null) return;
            Clear();
            Say("Landing guidance off");
        }

        internal static void Say(string message)
        {
            AircraftActionsReport report = SceneSingleton<AircraftActionsReport>.i;
            if (report != null) report.ReportText(message, 4f);
        }

        private void Update()
        {
            CombatHUD hud = SceneSingleton<CombatHUD>.i;
            Aircraft now = hud != null ? hud.aircraft : null;
            if (now != Plane)
            {
                Plane = now;
                Clear(); // new or lost aircraft: drop the old selection
                Forget();
            }
            MapLink.Update();
            AutolandLink.Update();
            Ground.Work();
            if (Plane == null || ReferenceEquals(Field, null)) return;

            Target t = Current;
            if (Field == null || Field.disabled || t == null || !t.Alive)
            {
                Clear();
                Forget();
                Say("Airfield no longer available");
                return;
            }
            // Hand back to the normal HUD once down and slow.
            if (Plane.radarAlt > 5f) airborne = true;
            else if (airborne && Plane.radarAlt < 1f && Plane.rb != null)
            {
                Vector3 ground = t.Runway != null ? t.Runway.GetVelocity() : t.Pad.GetVelocity();
                if ((Plane.rb.linearVelocity - ground).magnitude < (t.Runway != null ? 15f : 2f))
                {
                    Clear();
                    Forget();
                }
            }
        }

        // Runs whatever the camera view or HUD style, as the map is shared by all of them.
        private void LateUpdate()
        {
            TacticalPage.Update();
            if (mapFailed) return;
            try
            {
                MapPick.Update(Plane);
                MapMark.Draw(Plane, Current);
            }
            catch (Exception ex)
            {
                Log.LogError("Map marker stopped: " + ex);
                mapFailed = true;
                MapMark.Remove();
            }
        }

        private void OnGUI()
        {
            Event e = Event.current;
            if (Plane == null || e.type != EventType.KeyDown) return;
            try
            {
                if (e.keyCode == Off.Value)
                {
                    if (Field == null) return;
                    Clear();
                    Say("Landing guidance off");
                }
                else if (e.keyCode == NextField.Value) SelectField(e.shift ? -1 : 1);
                else if (e.keyCode == NextEnd.Value && e.shift)
                    NextStyle();
                else if (e.keyCode == NextEnd.Value) NextTarget();
            }
            catch (Exception ex)
            {
                Log.LogError(ex.ToString());
                Clear();
            }
        }

        // The next runway direction or pad at the same field.
        internal static void NextTarget(int step = 1)
        {
            if (Current == null) return;
            index = (index + step + targets.Count) % targets.Count;
            Announce();
        }

        // The list to choose from at the airfield selected, in the order F7 has them.
        internal static List<Target> Targets { get { return targets; } }

        internal static void Choose(Target t)
        {
            int i = targets.IndexOf(t);
            if (i < 0 || i == index) return;
            index = i;
            Announce();
        }

        internal static Airbase Nearest()
        {
            Airbase best = null;
            foreach (Airbase a in Fields())
                if (best == null || (a.center.position - Plane.transform.position).sqrMagnitude < (best.center.position - Plane.transform.position).sqrMagnitude) best = a;
            return best;
        }

        internal static string NameOf(Airbase field)
        {
            return field.SavedAirbase != null && !string.IsNullOrEmpty(field.SavedAirbase.DisplayName) ? field.SavedAirbase.DisplayName : field.name;
        }

        internal static void NextStyle()
        {
            Style.Value = (ApproachStyle)(((int)Style.Value + 1) % 4); // saved with the settings
            string what = "";
            if (Plane != null && Plane.rb != null)
            {
                Handling able = Airframe.Of(Plane);
                what = ", final from " + UnitConverter.DistanceReading(Join.LineUpDistance(able.Nearest))
                    + (able.Vertical ? "" : ", land at " + UnitConverter.SpeedReading(able.Land));
            }
            Say("Approach style: " + Style.Value.ToString().ToLowerInvariant() + what);
        }

        // What was selected when guidance was turned off, to come back to. Forgotten after a landing and with a new aircraft.
        private static Airbase lastField;
        private static Target lastTarget;

        // Null when there is none, or it is no longer one of ours to land at.
        internal static Airbase Last
        {
            get { return lastField != null && Plane != null && Fields().Contains(lastField) ? lastField : null; }
        }

        internal static void Forget()
        {
            lastField = null;
            lastTarget = null;
        }

        // Back to the last airfield, and to the same runway or pad if it is still there.
        internal static bool Resume()
        {
            Airbase field = Last;
            if (field == null) return false;
            Target was = lastTarget;
            return Select(field, t => t.Runway == was.Runway && t.Reverse == was.Reverse && t.Pad == was.Pad) || SelectField(field);
        }

        // The best way to land at this field. False if it is not one of ours, or has nothing to land on.
        internal static bool SelectField(Airbase field)
        {
            return Plane != null && field != null && Fields().Contains(field) && Select(field, t => true);
        }

        private static void Announce()
        {
            Version++;
            lastField = Field;
            lastTarget = Current;
            MapLink.Push(Current);
            if (LandingHud.CanShow(Plane, Current)) return; // the landing display says all of this itself
            HUDModeManager mode = SceneSingleton<HUDModeManager>.i;
            string deck = LandingHud.Deck(Plane, Current);
            Say("Approach: " + FieldName + ", " + Current.Name + (!string.IsNullOrEmpty(deck) ? ", " + deck.ToLowerInvariant() : "")
                + (mode != null && !mode.IsPhysical3D ? " (needs the 3D HUD)" : ""));
        }

        // Every friendly field with anything this aircraft can land on. The game's own takeoff-length filter is deliberately not applied.
        internal static void SelectField(int step)
        {
            if (Plane.NetworkHQ == null) { Say("No faction, no airfields"); return; }
            if (Field == null && Resume()) return;
            Vector3 here = Plane.transform.position;
            List<Airbase> fields = Fields();
            if (fields.Count == 0) { Say("No friendly airfield found"); return; }
            fields.Sort((a, b) => (a.center.position - here).sqrMagnitude.CompareTo((b.center.position - here).sqrMagnitude));

            int i = Field == null ? -1 : fields.IndexOf(Field);
            i = i < 0 ? 0 : (i + step + fields.Count) % fields.Count;
            Field = fields[i];
            targets.Clear();
            targets.AddRange(TargetsFor(Field, here));
            index = 0;
            Announce();
        }

        internal static List<Airbase> Fields()
        {
            List<Airbase> fields = new List<Airbase>();
            if (Plane == null || Plane.NetworkHQ == null) return fields;
            foreach (Airbase a in Plane.NetworkHQ.GetAirbases())
                if (a != null && !a.disabled && a.center != null && TargetsFor(a, Plane.transform.position).Count > 0) fields.Add(a);
            return fields;
        }

        // The only ones the game gives no take-off speed.
        internal static bool Helicopter(Aircraft plane)
        {
            AircraftParameters p = plane.GetAircraftParameters();
            return p.verticalLanding && p.takeoffSpeed <= 0f;
        }

        // Runways first, the direction needing the least turning to line up first, then pads. For helicopters pads come first.
        // Whoever cannot land vertically is offered no pads, and so no helibases either.
        internal static List<Target> TargetsFor(Airbase a, Vector3 here)
        {
            List<Target> list = new List<Target>();
            if (a.runways != null)
                foreach (Airbase.Runway r in a.runways)
                {
                    if (r == null || r.Start == null || r.End == null) continue;
                    if (!r.Landing) continue; // ski jumps on ships, and strips such as those of some heliports: only for taking off
                    list.Add(RunwayTarget(r, false));
                    if (r.Reversable) list.Add(RunwayTarget(r, true));
                }
            list.Sort((x, y) => LineUpCost(x, here).CompareTo(LineUpCost(y, here)));
            if (a.verticalLandingPoints != null && (Plane == null || Plane.GetAircraftParameters().verticalLanding))
            {
                int n = 0, at = Plane != null && Helicopter(Plane) ? 0 : list.Count;
                foreach (Airbase.VerticalLandingPoint p in a.verticalLandingPoints)
                {
                    if (p == null || p.point == null) continue;
                    Target t = new Target();
                    t.Pad = p;
                    t.Name = "PAD " + (++n);
                    list.Insert(at++, t);
                }
            }
            return list;
        }

        private static Target RunwayTarget(Airbase.Runway r, bool reverse)
        {
            Target t = new Target();
            t.Runway = r;
            t.Reverse = reverse;
            string number = MapLink.Number(r, reverse);
            t.Name = number != null ? "RWY " + number : r.GetName(reverse).Replace("Runway ", "RWY ");
            return t;
        }

        private static float LineUpCost(Target t, Vector3 here)
        {
            Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
            Vector3 to = use.GetTouchdownPoint().ToLocalPosition() - here;
            Vector3 dir = use.GetDirection();
            to.y = 0f;
            dir.y = 0f;
            return Vector3.Angle(to, dir);
        }
    }
}

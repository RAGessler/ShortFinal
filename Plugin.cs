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
    public class Plugin : BaseUnityPlugin
    {
        public const string Id = "ragessler.shortfinal";
        public const string Version = "1.0.1";

        private void Awake()
        {
            Selector.Log = Logger;
            Selector.NextField = Config.Bind("Keys", "NextField", KeyCode.F6, "Next airfield, nearest first. Shift reverses.");
            Selector.NextEnd = Config.Bind("Keys", "NextRunway", KeyCode.F7, "Next runway direction or landing pad at that field.");
            Selector.Off = Config.Bind("Keys", "Off", KeyCode.F10, "Turn guidance off.");
            Selector.PadAngle = Config.Bind("Approach", "PadGlideDegrees", 6f, "Glide slope to vertical landing pads.");
            Selector.FixDistance = Config.Bind("Approach", "ApproachFixMetres", 4000f, "How far out you are steered to line up.");
            Selector.ScalesFollowView = Config.Bind("Display", "ScalesFollowView", false, "Centreline and glide slope scales follow your view like the speed and altitude readouts. Off keeps them fixed to the nose, like a real HUD.");
            Selector.ShowOnMap = Config.Bind("Display", "ShowOnMap", true, "Mark the selected runway or pad and its approach direction on the full-size map.");
            Selector.ShowOnMinimap = Config.Bind("Display", "ShowOnMinimap", true, "The same on the minimap, without the text.");

            try
            {
                // Fails here, once, if a game update moved something this mod relies on.
                RuntimeHelpers.RunClassConstructor(typeof(LandingHud).TypeHandle);
                new Harmony(Id).PatchAll(typeof(OverlayPatch));
            }
            catch (Exception ex)
            {
                Logger.LogError("Not compatible with this game version, staying off: " + ex);
                return;
            }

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
        internal static ConfigEntry<bool> ScalesFollowView, ShowOnMap, ShowOnMinimap;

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
            get
            {
                return Field.SavedAirbase != null && !string.IsNullOrEmpty(Field.SavedAirbase.DisplayName)
                    ? Field.SavedAirbase.DisplayName : Field.name;
            }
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
        }

        private static void Say(string message)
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
            }
            if (Plane == null || ReferenceEquals(Field, null)) return;

            Target t = Current;
            if (Field == null || Field.disabled || t == null || !t.Alive)
            {
                Clear();
                Say("Airfield no longer available");
                return;
            }
            // Hand back to the normal HUD once down and slow.
            if (Plane.radarAlt > 5f) airborne = true;
            else if (airborne && Plane.radarAlt < 1f && Plane.rb != null)
            {
                Vector3 ground = t.Runway != null ? t.Runway.GetVelocity() : t.Pad.GetVelocity();
                if ((Plane.rb.linearVelocity - ground).magnitude < (t.Runway != null ? 15f : 2f)) Clear();
            }
        }

        // Runs whatever the camera view or HUD style, as the map is shared by all of them.
        private void LateUpdate()
        {
            if (mapFailed) return;
            try
            {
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
                else if (e.keyCode == NextEnd.Value && Current != null)
                {
                    index = (index + 1) % targets.Count;
                    Announce();
                }
            }
            catch (Exception ex)
            {
                Log.LogError(ex.ToString());
                Clear();
            }
        }

        private static void Announce()
        {
            Version++;
            HUDModeManager mode = SceneSingleton<HUDModeManager>.i;
            Say("Approach: " + FieldName + ", " + Current.Name
                + (mode != null && !mode.IsPhysical3D ? " (needs the 3D HUD)" : ""));
        }

        // Every friendly field with anything to land on. The game's own takeoff-length
        // and VTOL filters are deliberately not applied.
        private static void SelectField(int step)
        {
            FactionHQ hq = Plane.NetworkHQ;
            if (hq == null) { Say("No faction, no airfields"); return; }
            Vector3 here = Plane.transform.position;
            List<Airbase> fields = new List<Airbase>();
            foreach (Airbase a in hq.GetAirbases())
                if (a != null && !a.disabled && a.center != null && TargetsFor(a, here).Count > 0) fields.Add(a);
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

        // Runways first, the direction needing the least turning to line up first, then pads.
        private static List<Target> TargetsFor(Airbase a, Vector3 here)
        {
            List<Target> list = new List<Target>();
            if (a.runways != null)
                foreach (Airbase.Runway r in a.runways)
                {
                    if (r == null || r.Start == null || r.End == null) continue;
                    list.Add(RunwayTarget(r, false));
                    if (r.Reversable) list.Add(RunwayTarget(r, true));
                }
            list.Sort((x, y) => LineUpCost(x, here).CompareTo(LineUpCost(y, here)));
            if (a.verticalLandingPoints != null)
            {
                int n = 0;
                foreach (Airbase.VerticalLandingPoint p in a.verticalLandingPoints)
                {
                    if (p == null || p.point == null) continue;
                    Target t = new Target();
                    t.Pad = p;
                    t.Name = "PAD " + (++n);
                    list.Add(t);
                }
            }
            return list;
        }

        private static Target RunwayTarget(Airbase.Runway r, bool reverse)
        {
            Target t = new Target();
            t.Runway = r;
            t.Reverse = reverse;
            t.Name = r.GetName(reverse).Replace("Runway ", "RWY ");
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

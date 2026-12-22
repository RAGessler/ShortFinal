using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace ShortFinal
{
    // Optional link to NO Map Overhaul: one shared target runway, its map drawings in place of ours, and
    // guidance round the pattern it draws. It has no public interface, so everything is found by name once,
    // at the start. If anything is missing the link stays off and both mods work as if they had never met.
    internal static class MapLink
    {
        internal const string Id = "com.baanish.nuclearoption.mapoverhaul";
        private const float Mile = 1852f;
        private const BindingFlags Private = BindingFlags.Public | BindingFlags.NonPublic;

        private static BaseUnityPlugin other;
        private static object approaches; // its list of runways and the targeted one
        private static Func<Airbase.Runway.RunwayUsage?> selected;
        private static Func<IReadOnlyList<Airbase.Runway>> runways;
        private static Func<bool> toolsShown, atc, left, orbit, vtol, onShip;
        private static Func<int> slot;
        private static MethodInfo target, endNumbers;
        private static ConstructorInfo choice;
        private static Action<object> hidePattern;
        private static ConfigEntry<bool> on, showLine, showPattern, showCallout, calloutGearOnly, painted;
        private static ConfigEntry<float> offset, upwind;

        private static bool linked;  // it is targeting the runway we are guiding to
        private static bool pushing; // the target change is our own doing
        private static bool wasActive;
        private static readonly Circuit circuit = new Circuit();
        private static int circuitVersion = -1;

        internal static void Start(Harmony harmony)
        {
            PluginInfo info;
            if (!Selector.LinkMap.Value || !Chainloader.PluginInfos.TryGetValue(Id, out info) || info.Instance == null) return;
            try
            {
                Bind(info.Instance);
                Selector.Log.LogInfo("Linked with NO Map Overhaul " + info.Metadata.Version);
            }
            catch (Exception ex)
            {
                other = null;
                Selector.Log.LogWarning("Could not link with NO Map Overhaul " + info.Metadata.Version
                    + ", so the two mods will work separately: " + ex.Message);
                return;
            }

            // Only tidies the view, so the link does without it if it fails.
            try
            {
                Type overlay = Need(other.GetType().Assembly.GetType("NoMapOverhaul.Runways.PatternSlopeOverlay"), "PatternSlopeOverlay");
                MethodInfo hide = Need(AccessTools.Method(overlay, "Hide"), "Hide");
                hidePattern = delegate(object o) { hide.Invoke(o, null); };
                harmony.Patch(Need(AccessTools.Method(overlay, "Draw"), "Draw"),
                    prefix: new HarmonyMethod(typeof(MapLink).GetMethod("BeforePattern", BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception ex)
            {
                Selector.Log.LogWarning("NO Map Overhaul's cockpit pattern will stay on during final: " + ex.Message);
            }

            try
            {
                Type overlay = Need(other.GetType().Assembly.GetType("NoMapOverhaul.Runways.PatternSlopeOverlay"), "PatternSlopeOverlay");
                harmony.Patch(Need(AccessTools.Method(overlay, "Draw"), "Draw"),
                    transpiler: new HarmonyMethod(typeof(MapLink).GetMethod("LegLines", BindingFlags.Static | BindingFlags.NonPublic)));
            }
            catch (Exception ex)
            {
                Selector.Log.LogWarning("HidePatternLines will not work with this NO Map Overhaul: " + ex.Message);
            }
        }

        private static T Need<T>(T found, string name) where T : class
        {
            if (found == null) throw new MissingMemberException(name + " not found");
            return found;
        }

        private static Func<T> Getter<T>(string name)
        {
            PropertyInfo p = Need(approaches.GetType().GetProperty(name), name);
            return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), approaches, p.GetGetMethod());
        }

        private static ConfigEntry<T> Setting<T>(BaseUnityPlugin plugin, string section, string key)
        {
            ConfigEntry<T> entry;
            return plugin.Config.TryGetEntry(section, key, out entry) ? entry : null;
        }

        private static bool Is(ConfigEntry<bool> entry, bool fallback)
        {
            return entry == null ? fallback : entry.Value;
        }

        private static void Bind(BaseUnityPlugin plugin)
        {
            approaches = Need(Need(plugin.GetType().GetField("_approaches", Private | BindingFlags.Instance), "_approaches").GetValue(plugin), "runway list");
            selected = Getter<Airbase.Runway.RunwayUsage?>("SelectedRunway");
            runways = Getter<IReadOnlyList<Airbase.Runway>>("Runways");
            toolsShown = Getter<bool>("ToolsShown");
            atc = Getter<bool>("Atc");
            left = Getter<bool>("PatternLeft");
            orbit = Getter<bool>("Orbit");
            vtol = Getter<bool>("Vtol");
            onShip = Getter<bool>("TargetedOnShip");
            slot = Getter<int>("Slot");

            Assembly code = plugin.GetType().Assembly;
            choice = Need(Need(code.GetType("NoMapOverhaul.Runways.ApproachChoice"), "ApproachChoice")
                .GetConstructor(new[] { typeof(int), typeof(bool) }), "ApproachChoice(int, bool)");
            target = Need(approaches.GetType().GetMethod("Target",
                new[] { typeof(Nullable<>).MakeGenericType(choice.DeclaringType) }), "Target");
            Type map = code.GetType("NoMapOverhaul.Runways.RunwayMapOverlay");
            endNumbers = map == null ? null : map.GetMethod("EndNumbers", Private | BindingFlags.Static); // names only, fine without

            on = Setting<bool>(plugin, "General", "Enabled");
            showLine = Setting<bool>(plugin, "Map / Approach Line", "ShowLine");
            showPattern = Setting<bool>(plugin, "Map / Approach Pattern", "ShowPattern");
            offset = Setting<float>(plugin, "Map / Approach Pattern", "DownwindOffsetNm");
            upwind = Setting<float>(plugin, "Map / Approach Pattern", "UpwindNm");
            showCallout = Setting<bool>(plugin, "HUD / Runway Callout", "ShowRunwayCallout");
            calloutGearOnly = Setting<bool>(plugin, "HUD / Runway Callout", "OnlyWithGearDown");
            painted = Setting<bool>(plugin, "Map / Runways", "PaintedNumbers");

            Need(approaches.GetType().GetEvent("TargetChanged"), "TargetChanged").AddEventHandler(approaches, new Action(OnTargetChanged));
            other = plugin; // last: from here on the link counts as working
        }

        // It switches itself off after an error, and its own setting hides everything it draws.
        private static bool Active
        {
            get { return other != null && other.enabled && Is(on, true); }
        }

        // It has its own Runway tool to click with.
        internal static bool PicksRunways
        {
            get { return Active; }
        }

        // Its target is ours and is on show.
        private static bool Shared
        {
            get { return linked && Active && toolsShown() && !atc(); }
        }

        internal static bool DrawsMap
        {
            get { return Shared && (Is(showLine, true) || Is(showPattern, true)); }
        }

        internal static bool DrawsLabel(Aircraft plane)
        {
            return Shared && Is(showCallout, true) && !onShip() && (plane.gearDeployed || !Is(calloutGearOnly, false));
        }

        // Its runway changed: a click with its Runway tool, or its own reset after rearming, refuelling or respawning.
        private static void OnTargetChanged()
        {
            if (pushing || !Active) return;
            try // it runs inside the other mod's code, which must not see our errors
            {
                Airbase.Runway.RunwayUsage? now = selected();
                if (now.HasValue)
                {
                    linked = true; // before selecting, so that it is not sent straight back
                    if (!Selector.SelectFromMap(now.Value.Runway, now.Value.Reverse)) linked = false;
                }
                else if (linked)
                {
                    linked = false;
                    Selector.ClearFromMap();
                }
            }
            catch (Exception ex)
            {
                Selector.Log.LogError("NO Map Overhaul link: " + ex);
            }
        }

        // Makes our selection its target, or clears its target when it cannot have ours: a pad, or none at all.
        internal static void Push(Target t)
        {
            if (!Active) { linked = false; return; }
            pushing = true;
            try
            {
                Airbase.Runway.RunwayUsage? now = selected();
                bool same = t != null && t.Runway != null && now.HasValue && now.Value.Runway == t.Runway && now.Value.Reverse == t.Reverse;
                if (same) { linked = true; return; } // setting it again would lose its flip and slot

                int index = -1;
                if (t != null && t.Runway != null)
                {
                    IReadOnlyList<Airbase.Runway> list = runways();
                    for (int i = 0; i < list.Count && index < 0; i++) if (list[i] == t.Runway) index = i;
                }
                linked = index >= 0;
                if (linked || now.HasValue)
                    target.Invoke(approaches, new[] { linked ? choice.Invoke(new object[] { index, t.Reverse }) : null });
            }
            catch (Exception ex)
            {
                linked = false;
                Selector.Log.LogError("NO Map Overhaul link: " + ex);
            }
            finally
            {
                pushing = false;
            }
        }

        // Our guidance ended. Its target only goes with it if it was the same runway.
        internal static void Release()
        {
            if (linked) Push(null);
        }

        // Catches up when the other mod is switched back on.
        internal static void Update()
        {
            bool active = Active;
            if (active && !wasActive && Selector.Current != null) Push(Selector.Current);
            wasActive = active;
        }

        // The pattern on its map for this runway, or null when it shows none we can follow.
        internal static Circuit Pattern(Target t, float zone)
        {
            if (t.Runway == null || !Shared || !Is(showPattern, true) || (onShip() && orbit())) return null;
            if (circuitVersion != Selector.Version)
            {
                circuitVersion = Selector.Version;
                circuit.Leg = Leg.None;
            }
            // The sizes of its ApproachPattern: hovering aircraft fly a small circuit round ships.
            bool small = onShip() && vtol();
            circuit.Left = left();
            circuit.Offset = small ? Mile : (offset == null ? 2.5f : offset.Value) * Mile;
            circuit.Upwind = (upwind == null ? 0.5f : upwind.Value) * Mile;
            circuit.Beside = small ? 0.1f * Mile : 0.25f * Mile;
            circuit.Stagger = (slot() - 1) * (small ? 617.3f : 1800f);
            circuit.Radius = small ? 389f : 874f;
            circuit.Length = t.Runway.Length;
            circuit.Zone = zone;
            return circuit;
        }

        // The number it paints on its map, which can differ from the name the mission gave the runway.
        internal static string Number(Airbase.Runway r, bool reverse)
        {
            if (!Active || endNumbers == null || r.airbase == null || r.airbase.AttachedAirbase) return null; // ships name their lanes
            try
            {
                object both = endNumbers.Invoke(null, new object[] { r, Is(painted, false) });
                return both.GetType().GetField(reverse ? "Item2" : "Item1").GetValue(both) as string;
            }
            catch (Exception ex)
            {
                endNumbers = null;
                Selector.Log.LogWarning("Using the game's runway names: " + ex.Message);
                return null;
            }
        }

        // The lines between its approach and turn points are drawn in their own colour, or from 0.7.7 on as their own
        // batch on the 3D HUD. Everything else in there, such as the points and labels, is left alone.
        private static IEnumerable<CodeInstruction> LegLines(IEnumerable<CodeInstruction> code)
        {
            List<CodeInstruction> result = new List<CodeInstruction>();
            int found = 0;
            foreach (CodeInstruction c in code)
            {
                FieldInfo field = c.operand as FieldInfo;
                MethodInfo method = c.operand as MethodInfo;
                bool width = method != null && method.Name == "Add" && method.DeclaringType.Name == "PhysicalLineBatch";
                if (width) result.Add(new CodeInstruction(OpCodes.Call, Mine("LegWidth"))); // thickness is its last argument
                result.Add(c);
                bool colour = c.opcode == OpCodes.Ldsfld && field != null && field.FieldType == typeof(Color32)
                    && (field.Name == "Line" || field.Name == "CanvasLine");
                if (colour) result.Add(new CodeInstruction(OpCodes.Call, Mine("LegColour")));
                if (width || colour) found++;
            }
            if (found == 0) throw new MissingMemberException("its lines were not found");
            return result;
        }

        private static MethodInfo Mine(string name)
        {
            return typeof(MapLink).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static Color32 LegColour(Color32 normal)
        {
            return Selector.HideLines.Value ? new Color32(0, 0, 0, 0) : normal;
        }

        private static float LegWidth(float normal)
        {
            return Selector.HideLines.Value ? 0f : normal;
        }

        // Lined up on final the landing display says it all, so the pattern leaves the cockpit view. The map keeps it.
        private static bool BeforePattern(object __instance)
        {
            if (!LandingHud.Established || !Shared) return true;
            hidePattern(__instance);
            return false;
        }
    }
}

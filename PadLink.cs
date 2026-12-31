using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace ShortFinal
{
    // Optional link to Gamepad Overhaul, whose map has a crosshair in the middle for a gamepad. While it is out, it is
    // our cursor, and the button that selects things on that map also selects a runway or pad. That mod has no public
    // interface, so everything is found by name, once. If anything is missing we go by the mouse alone.
    internal static class PadLink
    {
        private const float OnIt = 0.012f; // of the screen's height

        private static bool looked;
        private static Func<bool> commands;
        private static Func<object> takes;
        private static Func<Vector3> centre;
        private static FieldInfo mode, down;
        private static PropertyInfo accept;
        private static object map; // the value of its mode while the crosshair is out

        // The crosshair is on the map: not the mouse, nor its filter wheel or the panels beside the map.
        internal static bool Aiming
        {
            get
            {
                if (!looked) Look();
                return mode != null && Equals(mode.GetValue(null), map);
            }
        }

        // What we point at, on the screen.
        internal static Vector3 Pointer
        {
            get { return Aiming ? centre() : Input.mousePosition; }
        }

        // Its select button has gone down and has nothing to do there: no airfield or unit of ours under the
        // crosshair to select, and no selected units that it would send there.
        internal static bool Pressed
        {
            get { return Aiming && !commands() && takes() == null && (bool)down.GetValue(accept.GetValue(null, null)); }
        }

        private static void Look()
        {
            looked = true;
            if (!Chainloader.PluginInfos.ContainsKey("ragessler.gamepadoverhaul")) return;
            try
            {
                Type pad = Need(AccessTools.TypeByName("GamepadOverhaul.Pad"), "Pad");
                Type mapPad = Need(AccessTools.TypeByName("GamepadOverhaul.MapPad"), "MapPad");
                accept = Need(AccessTools.Property(pad, "Accept"), "Pad.Accept");
                down = Need(AccessTools.Field(accept.PropertyType, "Down"), "Key.Down");
                commands = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), Getter(mapPad, "Commands"));
                MethodInfo take = Getter(mapPad, "Takes");
                takes = () => take.Invoke(null, null);
                centre = (Func<Vector3>)Delegate.CreateDelegate(typeof(Func<Vector3>), Getter(mapPad, "Centre"));
                FieldInfo state = Need(AccessTools.Field(mapPad, "Mode"), "MapPad.Mode");
                map = Enum.Parse(state.FieldType, "Map");
                mode = state; // this one says that all of it is there
                new Harmony("ragessler.shortfinal.pad").Patch(take, postfix: new HarmonyMethod(typeof(PadLink).GetMethod("RunwayFirst", BindingFlags.Static | BindingFlags.NonPublic)));
                Selector.Log.LogInfo("Linked with Gamepad Overhaul");
            }
            catch (Exception ex)
            {
                Selector.Log.LogWarning("The map stays with the mouse, no link with Gamepad Overhaul: " + ex.Message);
            }
        }

        // Its crosshair takes a unit from some way off, and there are always trucks about on an airfield. While a runway
        // or pad is shown, the button means that, unless the crosshair is right on the unit. Left to itself it would
        // select the truck, and send it off with the next press.
        private static void RunwayFirst(ref MapIcon __result)
        {
            if (__result is UnitMapIcon && MapPick.Hover != null && Aiming
                && ((Vector2)(__result.transform.position - centre())).magnitude > Screen.height * OnIt) __result = null;
        }

        private static T Need<T>(T found, string name) where T : class
        {
            if (found == null) throw new MissingMemberException(name + " not found");
            return found;
        }

        private static MethodInfo Getter(Type t, string name)
        {
            return Need(AccessTools.PropertyGetter(t, name), t.Name + "." + name);
        }
    }
}

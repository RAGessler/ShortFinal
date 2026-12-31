using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace ShortFinal
{
    // Optional link to Autoland, which flies the landing by itself. The two always have the same runway: it goes where we guide to, we
    // show where it goes, and choosing another runway here sends it there. While it flies, the display says what it is doing and
    // leaves out what is meant for a pilot. Taking over by moving the stick leaves you with our guidance to the same runway.
    internal static class AutolandLink
    {
        private const float Settle = 0.8f; // seconds after the last press of a key: nobody wants to go to every field on the way through the list

        private static bool looked;
        private static Func<bool> flying, reverse, follow;
        private static Func<string> state;
        private static Func<Airbase.Runway> runway;
        private static Func<Airbase.VerticalLandingPoint> pad;
        private static Func<float> glide;
        private static Action toggle, showing;

        private static bool was;                 // flying, the last time
        private static Airbase.Runway toRunway;  // where to, the last time
        private static bool toReverse;
        private static Airbase.VerticalLandingPoint toPad;
        private static int version;              // of our selection that it knows
        private static float changed = -1f;      // when that was no longer ours, -1 when it is

        internal static bool There
        {
            get
            {
                if (!looked) Look();
                return flying != null;
            }
        }

        // It has the aircraft.
        internal static bool Flying { get; private set; }
        internal static string State { get { return Flying ? state() : ""; } }
        // What it is doing, on lines of their own, without the distance: we show that already.
        internal static string Lines
        {
            get
            {
                string lines = "";
                foreach (string part in State.Split(new[] { "  " }, StringSplitOptions.RemoveEmptyEntries))
                    if (!char.IsDigit(part[0])) lines += "\n" + part;
                return lines;
            }
        }
        internal static float Glide { get { return Flying ? glide() : 0f; } }
        internal static void Toggle() { if (There) toggle(); }
        internal static void Showing() { if (Flying) showing(); }

        // Not at the start: it is loaded after us.
        private static void Look()
        {
            looked = true;
            if (!Selector.LinkAutoland.Value || !Chainloader.PluginInfos.ContainsKey("ragessler.autoland")) return;
            try
            {
                Type t = AccessTools.TypeByName("Autoland.Shared");
                if (t == null || (int)AccessTools.Field(t, "Version").GetRawConstantValue() != 1)
                {
                    Selector.Log.LogInfo("This version of Autoland can go where Short Final guides to, but not be shown on its display");
                    return;
                }
                state = Get<string>(t, "State");
                runway = Get<Airbase.Runway>(t, "Runway");
                reverse = Get<bool>(t, "Reverse");
                pad = Get<Airbase.VerticalLandingPoint>(t, "Pad");
                glide = Get<float>(t, "Glide");
                follow = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), Method(t, "Follow"));
                toggle = (Action)Delegate.CreateDelegate(typeof(Action), Method(t, "Toggle"));
                showing = (Action)Delegate.CreateDelegate(typeof(Action), Method(t, "Showing"));
                flying = Get<bool>(t, "Flying"); // last: this one says that all of it is there
                Selector.Log.LogInfo("Linked with Autoland");
            }
            catch (Exception ex) { Stop(ex); }
        }

        private static MethodInfo Method(Type t, string name)
        {
            MethodInfo m = AccessTools.Method(t, name);
            if (m == null) throw new MissingMethodException(t.FullName, name);
            return m;
        }

        private static Func<T> Get<T>(Type t, string name)
        {
            MethodInfo m = AccessTools.PropertyGetter(t, name);
            if (m == null) throw new MissingMemberException(t.FullName, name);
            return (Func<T>)Delegate.CreateDelegate(typeof(Func<T>), m);
        }

        private static void Stop(Exception ex)
        {
            flying = null;
            Flying = was = false;
            Selector.Log.LogWarning("No link with Autoland: " + ex.Message);
        }

        // Every frame.
        internal static void Update()
        {
            if (!There) return;
            try { Follow(); }
            catch (Exception ex) { Stop(ex); }
        }

        private static void Follow()
        {
            Flying = flying() && Selector.Plane != null;
            if (!Flying)
            {
                // The pilot has it, wherever that is: guidance starts afresh from here.
                if (was) LandingHud.Restart();
                was = false;
                changed = -1f;
                return;
            }
            Airbase.Runway r = runway();
            Airbase.VerticalLandingPoint p = pad();
            bool back = reverse();
            if (!was || r != toRunway || back != toReverse || p != toPad)
            {
                // It has picked something, or gone over to another field: show that one.
                toRunway = r;
                toReverse = back;
                toPad = p;
                was = true;
                changed = -1f;
                if (!Same(Selector.Current)) Show(r, back, p);
                version = Selector.Version;
                return;
            }
            // Picked something else here: it goes there. Nothing picked is no reason to turn back.
            if (Selector.Version != version)
            {
                version = Selector.Version;
                changed = Time.unscaledTime;
            }
            if (changed < 0f || Time.unscaledTime - changed < Settle) return;
            changed = -1f;
            if (Selector.Current == null || Same(Selector.Current)) return;
            if (follow()) return; // where to has changed by the next frame
            Show(r, back, p);
            version = Selector.Version;
        }

        private static bool Same(Target t)
        {
            return t != null && t.Runway == toRunway && t.Pad == toPad && (toRunway == null || t.Reverse == toReverse);
        }

        // Open ground is nothing we could guide to.
        private static void Show(Airbase.Runway r, bool back, Airbase.VerticalLandingPoint p)
        {
            Airbase field = r != null ? r.airbase : null;
            if (p != null)
                foreach (Airbase a in Selector.Fields())
                    if (a.verticalLandingPoints != null && Array.IndexOf(a.verticalLandingPoints, p) >= 0) field = a;
            if (field == null || !Selector.Select(field, t => t.Runway == r && t.Pad == p && (r == null || t.Reverse == back))) Selector.Clear();
        }
    }
}

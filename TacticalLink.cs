using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx;
using BepInEx.Bootstrap;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using UnityEngine;

namespace ShortFinal
{
    // Optional link to Tactical Map MFD: its NAV panel and our guidance share one airfield, the panel gets two buttons
    // for us, and its own landing overlay makes way while ours is showing. Its author plans to take that panel out;
    // then TacticalPage takes its place. Everything is found by name once, at the start. Each part does without the
    // others, so what is missing only costs that part.
    internal static class TacticalLink
    {
        internal const string Id = "com.nuclearoption.tacticalmapmfd";
        private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;

        private static bool ready; // we are on its NAV panel
        private static FieldInfo fields, chosen, field, runway, reverse, pad, isPad; // of its NAV panel
        private static MethodInfo addButton, setButton, writeInfo;
        private static readonly List<Func<bool>> mouse = new List<Func<bool>>(); // its panels and tools that use it
        private static FieldInfo distanceUnit;

        private static bool shared; // the panel is showing our airfield
        private static int sent = -1; // the place in its list we gave it
        private static float unitRead = -10f, unit;
        private static bool failed;

        internal static void Start(Harmony harmony)
        {
            PluginInfo info;
            if (!Selector.LinkTactical.Value || !Chainloader.PluginInfos.TryGetValue(Id, out info) || info.Instance == null) return;
            Assembly code = info.Instance.GetType().Assembly;
            List<string> missing = new List<string>();

            foreach (string name in new[] { "Core.MapInputRouter.PointerOverMfdUi", "Features.TgpPanel.IsActive", "Features.GpsPanel.IsMapPickActive",
                "Features.MapNavInput.IsBoxSelecting", "Features.RegionSelector.IsDragging" })
            {
                int dot = name.LastIndexOf('.');
                try { mouse.Add(Getter(Class(code, name.Substring(0, dot)), name.Substring(dot + 1))); }
                catch (Exception ex) { missing.Add(ex.Message); }
            }

            Type nav = code.GetType("TacticalMapMFD.Features.NavPanel");
            if (nav != null)
            {
                try { harmony.Patch(Method(nav, "DrawOverlay"), prefix: Mine("BeforeOverlay")); }
                catch (Exception ex) { missing.Add(ex.Message); }
                // Some of the hooks may be in place when one is missing. They all do nothing while we are not ready.
                try { JoinPanel(nav, harmony); }
                catch (Exception ex) { missing.Add(ex.Message); }
            }
            try { TacticalPage.Start(code, harmony); }
            catch (Exception ex) { missing.Add(ex.Message); }

            // Only the spacing of the marks on the map.
            Type units = code.GetType("TacticalMapMFD.Core.HudUnitPatch");
            distanceUnit = units == null ? null : units.GetField("DistanceUnit", Static);

            string version = "Tactical Map MFD " + info.Metadata.Version;
            if (missing.Count == 0) Selector.Log.LogInfo("Linked with " + version + (ready ? "" : ", which has no NAV panel"));
            else Selector.Log.LogWarning("Linked with " + version + " in part, as it has changed: " + string.Join("; ", missing.ToArray()));
        }

        internal static bool OnItsPanel
        {
            get { return ready; }
        }

        private static void JoinPanel(Type nav, Harmony harmony)
        {
            fields = Field(nav, "_airbases", typeof(List<Airbase>));
            chosen = Field(nav, "_selectedIndex", typeof(int));
            field = Field(nav, "_activeAirbase", typeof(Airbase));
            runway = Field(nav, "_activeRunway", typeof(Airbase.Runway));
            reverse = Field(nav, "_activeRunwayReverse", typeof(bool));
            pad = Field(nav, "_activePad", typeof(Airbase.VerticalLandingPoint));
            isPad = Field(nav, "_isPad", typeof(bool));
            writeInfo = Method(nav, "UpdateInfoText", typeof(Aircraft));
            addButton = Method(nav, "AddBtn", typeof(RectTransform), typeof(string), typeof(string), typeof(string),
                typeof(float), typeof(float), typeof(float), typeof(float), typeof(Action));
            setButton = Method(nav, "SetBtn", typeof(string), typeof(string), typeof(bool));
            MethodInfo update = Method(nav, "UpdateActiveTarget"), cycle = Method(nav, "CycleAirbase", typeof(int)), build = Method(nav, "Build", typeof(MFDScreen));
            harmony.Patch(update, prefix: Mine("BeforeTarget"), postfix: Mine("AfterTarget"));
            harmony.Patch(cycle, postfix: Mine("AfterCycle"));
            harmony.Patch(build, postfix: Mine("AfterBuild"));
            ready = true;
        }

        internal static Type Class(Assembly code, string name)
        {
            Type t = code.GetType("TacticalMapMFD." + name);
            if (t == null) throw new MissingMemberException(name + " not found");
            return t;
        }

        private static FieldInfo Field(Type type, string name, Type kind)
        {
            FieldInfo f = type.GetField(name, Static);
            if (f == null || f.FieldType != kind) throw new MissingMemberException(type.Name + "." + name + " not found");
            return f;
        }

        private static MethodInfo Method(Type type, string name, params Type[] arguments)
        {
            MethodInfo m = type.GetMethod(name, Static, null, arguments, null);
            if (m == null) throw new MissingMemberException(type.Name + "." + name + " not found");
            return m;
        }

        private static Func<bool> Getter(Type type, string name)
        {
            PropertyInfo p = type.GetProperty(name, Static);
            if (p == null || p.PropertyType != typeof(bool)) throw new MissingMemberException(type.Name + "." + name + " not found");
            return (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), p.GetGetMethod(true));
        }

        private static HarmonyMethod Mine(string name)
        {
            return new HarmonyMethod(typeof(TacticalLink).GetMethod(name, Static));
        }

        // These run inside the other mod's code, which must not see our errors.
        private static void Fail(Exception ex)
        {
            if (!failed) Selector.Log.LogError("Tactical Map MFD link stopped: " + ex);
            failed = true;
            ready = false;
        }

        // The mouse on the full-size map belongs to one of its panels or tools, not to our runways.
        internal static bool TakesMouse
        {
            get
            {
                foreach (Func<bool> uses in mouse) if (uses()) return true;
                return false;
            }
        }

        // Its distance unit replaces the game's in every readout, so the marks along our approach line follow it. Metres.
        internal static float Mark(float normal)
        {
            if (distanceUnit == null) return normal;
            if (unit <= 0f || Time.unscaledTime - unitRead > 0.5f)
            {
                unitRead = Time.unscaledTime;
                string name = distanceUnit.GetValue(null).ToString();
                unit = name == "Kilometers" ? 1000f : name == "NauticalMiles" ? 1852f : name == "Miles" ? 1609.344f : 0f;
            }
            return unit > 0f ? unit : normal;
        }

        // Two landing displays on top of each other are unreadable. Its own is drawn in every view, ours only in the cockpit,
        // so it stays away from outside views as well. It still shows with the classic HUD, where we cannot.
        private static bool BeforeOverlay()
        {
            HUDModeManager mode = SceneSingleton<HUDModeManager>.i;
            return mode == null || !mode.IsPhysical3D || (Selector.Current == null && !Selector.ReplaceDisplay.Value);
        }

        private static void BeforeTarget()
        {
            if (!ready) return;
            try
            {
                if (Selector.Current == null)
                {
                    // Stays at the last airfield, or goes back to the nearest as before we took over.
                    if (shared) chosen.SetValue(null, Selector.Last != null ? ((IList)fields.GetValue(null)).IndexOf(Selector.Last) : -1);
                    shared = false;
                    return;
                }
                // Its AUTO NEAREST button was pressed.
                if (shared && sent >= 0 && (int)chosen.GetValue(null) < 0)
                {
                    shared = false;
                    Selector.ClearFromMap();
                    Selector.Forget();
                    return;
                }
                sent = ((IList)fields.GetValue(null)).IndexOf(Selector.Field); // its list is made anew all the time
                chosen.SetValue(null, sent);
                shared = true;
            }
            catch (Exception ex) { Fail(ex); }
        }

        // By itself it takes the nearest end of a runway, which can be the wrong one to land on.
        private static void AfterTarget()
        {
            if (!ready) return;
            try
            {
                Target t = Selector.Current;
                setButton.Invoke(null, new object[] { "shortfinal", t != null ? "SHORT FINAL: ON" : "SHORT FINAL: OFF", t != null });
                setButton.Invoke(null, new object[] { "shortfinal_next", "NEXT RWY/PAD", false });
                if (t == null || !t.Alive || Selector.Plane == null) return;
                field.SetValue(null, Selector.Field);
                runway.SetValue(null, t.Runway);
                reverse.SetValue(null, t.Reverse);
                pad.SetValue(null, t.Pad);
                isPad.SetValue(null, t.Runway == null);
                writeInfo.Invoke(null, new object[] { Selector.Plane });
            }
            catch (Exception ex) { Fail(ex); }
        }

        // Its arrows move our guidance along, but do not switch it on.
        private static void AfterCycle()
        {
            if (!ready || Selector.Current == null) return;
            try
            {
                int i = (int)chosen.GetValue(null);
                List<Airbase> list = (List<Airbase>)fields.GetValue(null);
                if (i < 0 || i >= list.Count) return;
                sent = i;
                if (Selector.SelectField(list[i])) return;
                // Not one of ours to land on: the panel shows it by itself.
                shared = false;
                Selector.ClearFromMap();
                Selector.Forget();
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void AfterBuild(MFDScreen screen)
        {
            if (!ready || screen == null || screen.displayPanel == null) return;
            try
            {
                RectTransform panel = (RectTransform)screen.displayPanel.transform;
                const float edge = 12f, gap = 6f, high = 26f;
                float wide = (panel.rect.width - edge * 2f - gap) * 0.5f, top = high + edge - panel.rect.height;
                addButton.Invoke(null, new object[] { panel, "shortfinal", "SHORT FINAL: OFF", "laser", edge, top, wide, high, new Action(Toggle) });
                addButton.Invoke(null, new object[] { panel, "shortfinal_next", "NEXT RWY/PAD", "default", edge + wide + gap, top, wide, high, new Action(Next) });
            }
            catch (Exception ex) { Fail(ex); }
        }

        private static void Toggle()
        {
            if (!ready) return;
            if (Selector.Current != null) Selector.ClearFromMap();
            else Begin();
            Refresh();
        }

        // To the field the panel shows, which can be an enemy's.
        private static void Begin()
        {
            Airbase there = (Airbase)field.GetValue(null);
            if (there != null && there == Selector.Last && Selector.Resume()) return;
            if (!Selector.SelectField(there)) Selector.Say("No friendly airfield to guide to");
        }

        private static void Next()
        {
            if (!ready) return;
            if (Selector.Current == null) Begin();
            else Selector.NextTarget();
            Refresh();
        }

        // Not half a second later, when it would come round by itself.
        private static void Refresh()
        {
            BeforeTarget();
            AfterTarget();
        }
    }
}

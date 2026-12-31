using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text;
using HarmonyLib;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ShortFinal
{
    // Our own page beside the full-size map. With Tactical Map MFD it is made with that mod's page builder, so that it
    // looks like the others, and only when that mod has no NAV panel to share. Otherwise NativePanel makes it.
    // On it: the airfield, guidance on and off, the approach settings, a landing checklist, the approach from the side, and the runways
    // and pads to choose from. Only what is worth knowing beforehand: what to do now is on the HUD. Everything of the
    // other mod is found by name, once.
    internal static class TacticalPage
    {
        private const BindingFlags Static = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
        private const float Edge = 12f, Gap = 6f, High = 28f, Row = 24f, ViewHigh = 160f;

        private class Key
        {
            public GameObject All;
            public Image Frame;
            public TextMeshProUGUI Label;
            public Color On, Off; // of the text, the frame is a little fainter
        }

        private static bool theirs; // the other mod makes the page
        private static MethodInfo install, prepare, newLabel, newButton, style;
        private static FieldInfo entries, bright, normal, lit, unlit;
        private static MFDScreen page;
        private static RectTransform panel;
        private static float top, across;
        private static TextMeshProUGUI field, state, info, scaleTop, scaleFar;
        private static Key guide, manner, hills, auto;
        private static SideView view;
        private static readonly List<Key> rows = new List<Key>();
        private static readonly List<Target> offered = new List<Target>(); // everything the rows can show
        private static Airbase shown; // the airfield it is all about: the one selected, or the nearest
        private static int first;     // of those offered, in the top row
        private static float written = -10f;
        private static bool failed;

        internal static void Start(Assembly code, Harmony harmony)
        {
            Type shell = TacticalLink.Class(code, "UI.MfdMapShell"), ui = TacticalLink.Class(code, "UI.MfdUi"),
                theme = TacticalLink.Class(code, "UI.MfdTheme"), form = TacticalLink.Class(code, "Api.MfdJsonFormRenderer");
            install = Method(shell, "InstallClonedPalaPanel", 6);
            prepare = Method(ui, "PrepareNativePanel", 3);
            newLabel = Method(ui, "NativeLabel", 7);
            style = Method(theme, "GetControl", 1);
            newButton = Method(form, "CreatePresetButton", 7);
            MethodInfo others = Method(shell, "InstallExternalPages", 1);
            // Looks only, it does without them.
            entries = shell.GetField("_entries", Static);
            bright = theme.GetField("InkBright", Static);
            normal = theme.GetField("Ink", Static);
            lit = style.ReturnType.GetField("ColorEnabled");
            unlit = style.ReturnType.GetField("ColorDisabled");
            // Its pages come first and those of others last, each time it makes them.
            harmony.Patch(others, postfix: new HarmonyMethod(typeof(TacticalPage).GetMethod("AfterPages", Static)));
            theirs = true;
            if (Selector.ReplacePanel.Value && Selector.MapPanel.Value)
                harmony.Patch(install, prefix: new HarmonyMethod(typeof(TacticalPage).GetMethod("BeforePage", Static)));
        }

        private static MethodInfo Method(Type type, string name, int arguments)
        {
            foreach (MethodInfo m in type.GetMethods(Static))
                if (m.Name == name && m.GetParameters().Length == arguments) return m;
            throw new MissingMemberException(type.Name + "." + name + " not found");
        }

        // It makes each of its pages with this. Without its NAV panel ours comes in that place, as in versions that have none.
        private static bool BeforePage(string pageId)
        {
            return pageId != "nav";
        }

        // It runs inside the other mod's code, which must not see our errors.
        private static void AfterPages(VirtualMFD mfd)
        {
            try
            {
                if (!Selector.MapPanel.Value) return;
                IDictionary made = entries != null ? entries.GetValue(null) as IDictionary : null;
                bool its = made != null ? made.Contains("nav") : TacticalLink.OnItsPanel;
                if (its && TacticalLink.OnItsPanel) return; // our buttons are on that one
                install.Invoke(null, new object[] { mfd, Plugin.Id, its ? "LAND" : "NAV", "TacticalMapMFD_ShortFinal", new Action<MFDScreen>(Build), "[Short Final]" });
            }
            catch (Exception ex) { Selector.Log.LogError("No page on Tactical Map MFD: " + ex); }
        }

        private static void Build(MFDScreen screen)
        {
            object[] made = { screen, screen.displayPanel.transform, ((RectTransform)screen.displayPanel.transform).rect.size };
            if (theirs && !(bool)prepare.Invoke(null, made)) return;
            panel = (RectTransform)made[1];
            across = ((Vector2)made[2]).x - 2f * Edge;

            top = -10f;
            Text("SHORT FINAL", 14f, FontStyles.Bold, TextAlignmentOptions.Center, 0f, across, 22f, true);
            top -= 34f;
            field = Chooser("field", delegate { Selector.SelectField(-1); }, delegate { Selector.SelectField(1); });
            float half = (across - Gap) * 0.5f;
            guide = Button("guide", "laser", 0f, AutolandLink.There ? half : across, High, Toggle);
            auto = AutolandLink.There ? Button("autoland", "laser", half + Gap, half, High, AutolandLink.Toggle) : null;
            top -= High + Gap;
            manner = Button("style", "map_toggle", 0f, half, High, Selector.NextStyle);
            hills = Button("terrain", "map_toggle", half + Gap, half, High, delegate { Selector.Terrain.Value = !Selector.Terrain.Value; });
            top -= High + 10f;
            state = Text("", 13f, FontStyles.Bold, TextAlignmentOptions.Left, 0f, across, 18f, true);
            top -= 21f;
            info = Text("", 12f, FontStyles.Normal, TextAlignmentOptions.TopLeft, 0f, across, 80f, false);
            top -= 86f;

            GameObject go = new GameObject("ShortFinalSideView", typeof(RectTransform), typeof(CanvasRenderer));
            go.layer = panel.gameObject.layer;
            go.transform.SetParent(panel, false);
            view = go.AddComponent<SideView>();
            view.raycastTarget = false;
            view.Line = guide.On;
            Place(view.rectTransform, 0f, across, ViewHigh);
            top -= 3f;
            scaleTop = Text("", 10f, FontStyles.Normal, TextAlignmentOptions.TopRight, 0f, across - 5f, 14f, false);
            top -= ViewHigh - 20f;
            scaleFar = Text("", 10f, FontStyles.Normal, TextAlignmentOptions.BottomLeft, 5f, across, 14f, false);
            top -= 17f + 10f;

            rows.Clear();
            first = 0;
            float room = ((Vector2)made[2]).y - Edge + top;
            for (int i = 0; i < Mathf.FloorToInt((room + 4f) / (Row + 4f)); i++)
            {
                int row = i;
                Key k = Button("row" + i, "map_toggle", 0f, across, Row, delegate { Pick(row); });
                k.Label.alignment = TextAlignmentOptions.MidlineLeft;
                k.Label.margin = new Vector4(6f, 0f, 0f, 0f);
                rows.Add(k);
                top -= Row + 4f;
            }
            page = screen;
            written = -10f;
        }

        // A name between two arrows.
        private static TextMeshProUGUI Chooser(string id, Action back, Action on)
        {
            const float arrow = 32f;
            Button(id + "_back", "default", 0f, arrow, High, back).Label.text = "<";
            TextMeshProUGUI name = Text("", 12f, FontStyles.Bold, TextAlignmentOptions.Center, arrow + Gap, across - 2f * (arrow + Gap), High, true);
            Button(id + "_next", "default", across - arrow, arrow, High, on).Label.text = ">";
            top -= High + Gap;
            return name;
        }

        private static TextMeshProUGUI Text(string text, float size, FontStyles look, TextAlignmentOptions side, float x, float wide, float high, bool strong)
        {
            if (!theirs)
            {
                TextMeshProUGUI own = NativePanel.Label(panel, text, size, look, side);
                Place(own.rectTransform, x, wide, high);
                return own;
            }
            FieldInfo ink = strong ? bright : normal;
            TextMeshProUGUI t = (TextMeshProUGUI)newLabel.Invoke(null, new object[] { panel, "ShortFinalText", text, size, look, side, ink != null ? ink.GetValue(null) : Color.white });
            Place(t.rectTransform, x, wide, high);
            return t;
        }

        private static Key Button(string id, string preset, float x, float wide, float high, Action press)
        {
            Key k = new Key();
            Button b;
            if (theirs)
            {
                object kind = style.Invoke(null, new object[] { preset });
                object[] made = { panel, "Btn_SF_" + id, "", kind, true, null, null };
                b = (Button)newButton.Invoke(null, made);
                k.Frame = (Image)made[5];
                k.Label = (TextMeshProUGUI)made[6];
                k.On = lit != null ? (Color)lit.GetValue(kind) : k.Label.color;
                k.Off = unlit != null ? (Color)unlit.GetValue(kind) : Color.grey;
            }
            else
            {
                b = NativePanel.Button(panel, "Btn_SF_" + id, out k.Frame, out k.Label);
                k.On = k.Label.color;
                k.Off = Color.grey;
                k.Frame.color = k.On;
            }
            Place((RectTransform)b.transform, x, wide, high);
            b.onClick.AddListener(delegate
            {
                try
                {
                    if (Selector.Plane != null) press();
                    written = -10f;
                }
                catch (Exception ex) { Selector.Log.LogError(ex); }
            });
            k.All = b.gameObject;
            return k;
        }

        private static void Place(RectTransform r, float x, float wide, float high)
        {
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.anchoredPosition = new Vector2(Edge + x, top);
            r.sizeDelta = new Vector2(wide, high);
        }

        private static void Set(Key k, string text, bool on)
        {
            k.Label.text = text;
            k.Label.color = on ? k.On : k.Off;
            Color c = k.Label.color;
            c.a *= on ? 0.9f : 0.55f;
            k.Frame.color = c;
        }

        // The last row turns the page when there are more than fit.
        private static bool Paged { get { return offered.Count > rows.Count; } }

        private static void Pick(int row)
        {
            if (Paged && row == rows.Count - 1)
            {
                first += rows.Count - 1;
                if (first >= offered.Count) first = 0;
                return;
            }
            if (first + row >= offered.Count) return;
            Target t = offered[first + row];
            if (Selector.Current != null) Selector.Choose(t);
            else if (shown != null) Selector.Select(shown, x => x.Runway == t.Runway && x.Reverse == t.Reverse && x.Pad == t.Pad);
        }

        // From off it starts with the airfield on show: the last one, or the nearest.
        private static void Toggle()
        {
            if (Selector.Current != null) Selector.ClearFromMap();
            else Selector.SelectField(1);
        }

        internal static void Update()
        {
            if (failed || !DynamicMap.mapMaximized) return;
            try
            {
                if (page == null && !theirs && Selector.MapPanel.Value && Selector.Plane != null && (!TacticalLink.OnItsPanel || Selector.ReplacePanel.Value)) NativePanel.Install("LAND", Build);
                if (page == null || !page.isActive || Time.unscaledTime - written < 0.25f) return;
                written = Time.unscaledTime;
                Write();
            }
            catch (Exception ex)
            {
                failed = true;
                Selector.Log.LogError("Landing page beside the map stopped: " + ex);
            }
        }

        private static void Write()
        {
            Target t = Selector.Current;
            Aircraft plane = Selector.Plane;
            if (t != null && !t.Alive) t = null;
            Set(guide, t != null ? "GUIDANCE: ON" : "GUIDANCE: OFF", t != null);
            if (auto != null) Set(auto, AutolandLink.Flying ? "AUTOLAND: ON" : "AUTOLAND: OFF", AutolandLink.Flying);
            Set(manner, "STYLE: " + Selector.Style.Value.ToString().ToUpperInvariant(), true);
            Set(hills, Selector.Terrain.Value ? "TERRAIN: ON" : "TERRAIN: OFF", Selector.Terrain.Value);

            Airbase last = plane == null || t != null ? null : Selector.Last;
            Airbase now = plane == null ? null : t != null ? Selector.Field : last != null ? last : Selector.Nearest();
            field.text = now == null ? (plane == null ? "NO AIRCRAFT" : "NO FRIENDLY AIRFIELD") : (t != null ? "" : last != null ? "LAST: " : "NEAREST: ") + Selector.NameOf(now).ToUpperInvariant();
            Offer(now, t, plane);
            Plan(t, plane);
            Tell(t, plane);
            Draw(t);
        }

        private static void Offer(Airbase now, Target t, Aircraft plane)
        {
            if (now != shown) first = 0;
            shown = now;
            offered.Clear();
            if (now != null)
            {
                bool vertical = plane.GetAircraftParameters().verticalLanding;
                foreach (Target x in t != null ? Selector.Targets : Selector.TargetsFor(now, plane.transform.position))
                    if (x.Alive && (x.Runway != null || vertical || x == t)) offered.Add(x);
            }
            if (first >= offered.Count) first = 0;
            int places = Paged ? rows.Count - 1 : rows.Count;
            for (int i = 0; i < rows.Count; i++)
            {
                Key k = rows[i];
                bool more = Paged && i == places;
                Target x = !more && first + i < offered.Count ? offered[first + i] : null;
                if (k.All.activeSelf != (more || x != null)) k.All.SetActive(more || x != null);
                if (more) Set(k, "MORE <pos=30%>" + (first / places + 1) + " / " + ((offered.Count + places - 1) / places), false);
                else if (x != null) Set(k, Describe(x, plane), x == t);
            }
        }

        private static string Describe(Target x, Aircraft plane)
        {
            string size = "<pos=30%>" + UnitConverter.AltitudeReading(x.Runway != null ? x.Runway.Length : x.Pad.size);
            if (x.Runway == null) return x.Name + size;
            string deck = LandingHud.Deck(plane, x);
            return x.Name + size + "<pos=48%>CRS " + Course(x) + (!string.IsNullOrEmpty(deck) ? "<pos=70%>" + deck : LandingHud.ShortField(plane, x) ? "<pos=70%>SHORT FIELD" : "");
        }

        private static string Course(Target x)
        {
            Vector3 way = new Airbase.Runway.RunwayUsage(x.Runway, x.Reverse).GetDirection();
            int course = Mathf.RoundToInt(Guidance.Bearing(way.x, way.z)) % 360;
            return (course == 0 ? 360 : course).ToString("000");
        }

        // The approach as planned, in metres before and above the touchdown point.
        private static float glide, level, lineUp, sea, wheels; // degrees, height until the glide path, where to be lined up, the point's own height, and that of the altimeter there

        private static void Plan(Target t, Aircraft plane)
        {
            if (t == null || plane == null) return;
            Handling able = Airframe.Of(plane);
            LandingHud.Approach now = LandingHud.Now;
            bool live = LandingHud.Showing && LandingHud.CanShow(plane, t); // then it looks at the ground, otherwise we do
            Vector3 at, way;
            glide = LandingHud.Usual(t, able);
            level = Guidance.LevelHeight;
            if (t.Runway != null)
            {
                Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
                at = use.GetTouchdownPoint().ToLocalPosition();
                way = use.GetDirection();
                way.y = 0f;
                way.Normalize();
                lineUp = live && now.Turn > 0f ? now.Turn : LandingHud.LineUpDistance(plane);
                if (!live)
                {
                    bool ship = t.Runway.airbase != null && t.Runway.airbase.AttachedAirbase;
                    Relief relief = Ground.Runway(at, way, Mathf.Max(0f, Vector3.Dot(at - use.GetStart().position, way)), ship, able, glide);
                    if (relief != null && relief.Slopes != null)
                    {
                        glide = relief.Slopes.Glide(lineUp);
                        level = relief.Slopes.Level(lineUp);
                    }
                }
            }
            else
            {
                at = t.Pad.point.position;
                way = at - plane.transform.position;
                way.y = 0f;
                float distance = way.magnitude;
                way = distance > 1f ? way / distance : plane.transform.forward;
                if (!live) Ground.Pad(at, way, distance, plane.transform.position.y - at.y, 0f, able, glide, out glide);
            }
            if (live)
            {
                glide = now.Glide;
                if (!now.Pattern) level = now.Level;
            }
            if (t.Runway == null) lineUp = level / Mathf.Tan(glide * Mathf.Deg2Rad); // the way down starts there
            sea = at.ToGlobalPosition().y;
            wheels = sea + plane.definition.spawnOffset.y;
        }

        private static void Tell(Target t, Aircraft plane)
        {
            state.text = plane == null || shown == null ? "" : t == null ? "PICK A RUNWAY OR PAD" : "LANDING CHECKLIST";
            info.text = "";
            if (t == null || plane == null) return;
            Handling able = Airframe.Of(plane);
            StringBuilder s = new StringBuilder();
            string height = UnitConverter.AltitudeReading(wheels + Guidance.ApproachHeight(lineUp, glide, level));
            if (t.Runway != null)
            {
                Item(s, "LINE UP", UnitConverter.DistanceReading(lineUp) + " OUT AT " + height);
                if (!Selector.Helicopter(plane)) Item(s, "TURN AT", UnitConverter.SpeedReading(able.TurnSpeed));
            }
            else Item(s, "COME IN", "AT " + height + ", DOWN FROM " + UnitConverter.DistanceReading(lineUp));
            // The wheels of a FS-20 take its nozzle down with them, whatever the speed, and then it cannot keep up the speed on final.
            Item(s, "GEAR", Airframe.WheelsTurnNozzle(plane) ? "DOWN BELOW " + UnitConverter.SpeedReading(able.Slow * 1.15f) : t.Runway != null ? "DOWN BY " + UnitConverter.DistanceReading(able.WheelsBy) + " OUT" : "DOWN");
            float speed = t.Runway != null && !Selector.Helicopter(plane) ? able.Land : 0f; // those come to a hover
            string slope = glide.ToString("0.0", CultureInfo.InvariantCulture) + "°";
            Item(s, "GLIDE", speed > 0f ? slope + ", SINK " + UnitConverter.ClimbRateReading(speed * Mathf.Tan(glide * Mathf.Deg2Rad)).TrimStart('+') : slope);
            if (speed > 0f) Item(s, "LAND AT", UnitConverter.SpeedReading(speed) + ", FROM " + UnitConverter.DistanceReading(able.Settle) + " OUT");
            bool deck = t.Runway != null && t.Runway.airbase != null && t.Runway.airbase.AttachedAirbase;
            Item(s, t.Runway == null ? "PAD" : deck ? "DECK" : "FIELD", UnitConverter.AltitudeReading(wheels) + " ABOVE SEA");
            info.text = s.ToString();
        }

        private static void Item(StringBuilder s, string what, string value)
        {
            if (s.Length > 0) s.Append('\n');
            s.Append(what).Append("<pos=22%>").Append(value);
        }

        private static void Draw(Target t)
        {
            view.enabled = scaleTop.enabled = scaleFar.enabled = t != null;
            if (t == null) return;
            view.Known = Ground.Profile(t, view.Heights);
            // Far enough to see the turn onto final and what is before it.
            float range = Mathf.Min(t.Runway != null ? Slopes.Range : 4000f, t.Runway != null ? lineUp * 1.6f : 4000f);
            float normal = LandingHud.Usual(t, Airframe.Of(Selector.Plane));
            // And whatever makes the glide path this steep, which can be further out for somebody coming straight in.
            if (t.Runway != null && glide > normal + 0.15f)
                for (int i = 1; i < view.Known; i++)
                    if (Slopes.Over(view.Heights[i]) > Guidance.PathHeight(i * view.Step, glide) * 0.97f)
                    {
                        range = Mathf.Min(Slopes.Range, Mathf.Max(range, i * view.Step * 1.25f));
                        break;
                    }
            float high = Mathf.Min(level, Guidance.PathHeight(range, glide)), low = 0f;
            for (int i = 0; i < view.Known && i * view.Step <= range; i++)
            {
                high = Mathf.Max(high, view.Heights[i]);
                low = Mathf.Min(low, view.Heights[i]);
            }
            view.Range = range;
            view.Top = high * 1.15f;
            view.Bottom = Mathf.Max(low, -0.3f * high) - 0.06f * high;
            view.Glide = glide;
            view.Sea = -sea;
            view.Normal = normal;
            view.Level = level;
            view.Turn = t.Runway != null ? lineUp : 0f;
            view.Strip = t.Runway != null ? t.Runway.Length : t.Pad.size;
            view.Tick = TacticalLink.Mark(PlayerSettings.unitSystem == PlayerSettings.UnitSystem.Metric ? 1000f : 1852f);
            view.Alert = ThemeManager.Active.ColorTheme.Warning;
            view.SetVerticesDirty();
            scaleTop.text = UnitConverter.AltitudeReading(view.Top) + (Selector.Terrain.Value ? "" : "  TERRAIN OFF");
            scaleFar.text = UnitConverter.DistanceReading(range);
        }
    }
}

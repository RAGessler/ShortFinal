using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;

namespace ApproachGuide
{
    // Landing symbology for the 3D cockpit HUD, made from copies of the game's own
    // HUD lines, dots and text so it shares their material, glow, font and colour.
    internal static class LandingHud
    {
        // The slope the game draws its own runway glide path at (6% grade).
        private const float RunwayAngle = 3.434f;

        private static readonly FieldInfo LineField = Find(typeof(PhysicalAirbaseOverlay), "glideslopeLineRenderer");
        private static readonly FieldInfo DotField = Find(typeof(PhysicalAirbaseOverlay), "glideslopeAimPointRenderer");
        private static readonly FieldInfo ThicknessField = Find(typeof(PhysicalAirbaseOverlay), "glideslopeLineThickness");
        private static readonly FieldInfo DotSizeField = Find(typeof(PhysicalAirbaseOverlay), "aimPointSize");
        private static readonly FieldInfo LabelBucketField = Find(typeof(PhysicalAirbaseOverlay), "lastDistBucket");
        private static readonly FieldInfo DockField = Find(typeof(PhysicalHUDAppManager), "dockProgress");
        private static readonly FieldInfo SpeedField = Find(typeof(PhysicalSpeedGauge), "airspeedDisplay");
        private static readonly FieldInfo AltitudeField = Find(typeof(PhysicalAltitudeGauge), "absAltDisplay");
        private static readonly FieldInfo ClimbField = Find(typeof(PhysicalClimbrateGauge), "climbRateDisplay");
        private static readonly FieldInfo IndexField = Find(typeof(PhysicalHUDCenter), "compassIndexRenderer");
        private static readonly FieldInfo ReticleField = Find(typeof(CombatHUD), "weaponState");
        private static readonly FieldInfo WeaponPanelField = Find(typeof(CombatHUD), "weaponStatus");
        private static readonly FieldInfo FlaresField = Find(typeof(CombatHUD), "countermeasureBackground");

        private static GameObject root;
        private static TextMeshPro style; // the altitude readout: everything takes its colour from here
        private static TextMeshPro info, speedRef, sinkRef;
        private static MeshRenderer lineSource, dotSource;
        private static readonly List<MeshRenderer> lines = new List<MeshRenderer>(), dots = new List<MeshRenderer>();
        private static int linesUsed, dotsUsed;
        private static float thickness, dotSize, unit, textHeight;
        private static int labelVersion = -1, textVersion = -1;
        private static bool layoutLogged;

        private static readonly List<Renderer> hidden = new List<Renderer>();
        private static Object hiddenReticle;
        private static CanvasGroup hiddenPanel; // the flat weapon panel at the top right of the screen

        private static FieldInfo Find(System.Type type, string name)
        {
            FieldInfo f = AccessTools.Field(type, name);
            if (f == null) throw new System.MissingFieldException(type.Name, name);
            return f;
        }

        internal static void Remove()
        {
            ShowWeapons();
            if (root != null) Object.Destroy(root);
            if (speedRef != null) Object.Destroy(speedRef.gameObject);
            if (sinkRef != null) Object.Destroy(sinkRef.gameObject);
            root = null;
            info = speedRef = sinkRef = null;
            lines.Clear();
            dots.Clear();
        }

        private static void SetVisible(bool on)
        {
            if (root != null && root.activeSelf != on) root.SetActive(on);
            if (speedRef != null && speedRef.gameObject.activeSelf != on) speedRef.gameObject.SetActive(on);
            if (sinkRef != null && sinkRef.gameObject.activeSelf != on) sinkRef.gameObject.SetActive(on);
            if (!on) ShowWeapons();
        }

        // Returns true when it has drawn the landing display in place of the game's own.
        internal static bool Draw(PhysicalAirbaseOverlay overlay)
        {
            if (labelVersion != Selector.Version)
            {
                labelVersion = Selector.Version;
                LabelBucketField.SetValue(overlay, int.MinValue); // the label only refreshes when this changes
            }

            Target t = Selector.Current;
            Aircraft plane = Selector.Plane;
            CameraStateManager cams = SceneSingleton<CameraStateManager>.i;
            PhysicalHUDRoot hud = SceneSingleton<PhysicalHUDRoot>.i;
            HUDModeManager mode = SceneSingleton<HUDModeManager>.i;
            if (t == null || !t.Alive || plane == null || plane.disabled || plane.rb == null
                || cams == null || cams.mainCamera == null || hud == null || mode == null || !mode.IsPhysical3D
                || CameraStateManager.cameraMode != CameraMode.cockpit || cams.followingUnit != plane)
            {
                SetVisible(false);
                return false;
            }
            if ((root == null || info == null || speedRef == null || sinkRef == null) && !Build(overlay, hud)) return false;
            SetVisible(true);

            linesUsed = dotsUsed = 0;
            DrawApproach(overlay, hud, cams.mainCamera, plane, t);
            for (int i = linesUsed; i < lines.Count; i++) lines[i].enabled = false;
            for (int i = dotsUsed; i < dots.Count; i++) dots[i].enabled = false;

            if (Selector.HideWeaponInfo.Value && plane.gearDeployed && !CarriesRockets(plane)) HideWeapons();
            else ShowWeapons();
            return true;
        }

        private static void DrawApproach(PhysicalAirbaseOverlay overlay, PhysicalHUDRoot hud, Camera cam, Aircraft plane, Target t)
        {
            Vector3 pos = plane.transform.position;
            float rest = plane.definition.spawnOffset.y;
            bool toRunway = t.Runway != null;
            Vector3 velocity = plane.rb.linearVelocity - (toRunway ? t.Runway.GetVelocity() : t.Pad.GetVelocity());

            Vector3 touch, inbound; // touchdown point, level unit vector flown on final
            float angle, course, along, right = 0f, steer;
            bool lineUp = false;
            if (toRunway)
            {
                Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
                touch = use.GetTouchdownPoint().ToLocalPosition();
                inbound = use.GetDirection();
                inbound.y = 0f;
                inbound.Normalize();
                angle = RunwayAngle;
                course = Guidance.Bearing(inbound.x, inbound.z);
                Vector3 rel = pos - touch;
                along = -Vector3.Dot(rel, inbound);
                right = Vector3.Dot(rel, Vector3.Cross(Vector3.up, inbound));
                lineUp = Guidance.NeedsFix(along, right);
                if (lineUp)
                {
                    Vector3 fix = touch - inbound * Mathf.Max(500f, Selector.FixDistance.Value) - pos;
                    steer = Guidance.Bearing(fix.x, fix.z);
                }
                else steer = Guidance.InterceptHeading(course, along, right);

                overlay.DrawRunwayBorders(cam, use);
                overlay.DrawGlideslope(cam, plane, use);
            }
            else
            {
                touch = t.Pad.point.position;
                Vector3 to = touch - pos;
                to.y = 0f;
                along = to.magnitude;
                inbound = along > 1f ? to / along : plane.transform.forward;
                angle = Selector.PadAngle.Value;
                course = steer = Guidance.Bearing(inbound.x, inbound.z);

                overlay.HideRunwayBorders();
                overlay.HideGlideslope();
                DrawPad(hud, cam, t.Pad, touch, inbound, along, angle, rest);
            }
            float distance = new Vector2(touch.x - pos.x, touch.z - pos.z).magnitude;
            overlay.DrawAirbaseLabel(cam, touch, t.Name + " ", distance);

            float heading = Guidance.Bearing(plane.transform.forward.x, plane.transform.forward.z);
            float turn = Guidance.Turn(heading, steer);
            DrawSteering(hud, turn);

            if (!lineUp)
            {
                float high = pos.y - touch.y - rest - Guidance.PathHeight(along, angle); // positive = above the path
                DrawScales(toRunway ? -Guidance.Needle(right, along, 5f, 40f) : Mathf.Clamp(turn / 30f, -1f, 1f),
                    -Guidance.Needle(high, along, 1.5f, 12f));
            }

            if (PhysicalHUDRoot.CanUpdateText || textVersion != Selector.Version)
            {
                textVersion = Selector.Version;
                WriteText(plane, t, lineUp, distance, course, velocity, angle);
            }
        }

        private static void WriteText(Aircraft plane, Target t, bool lineUp, float distance, float course, Vector3 velocity, float angle)
        {
            AircraftParameters p = plane.GetAircraftParameters();
            string warn = "<color=#" + ColorUtility.ToHtmlStringRGB(ThemeManager.Active.ColorTheme.Warning) + ">";
            bool shortField = t.Runway != null && !p.verticalLanding && t.Runway.Length < p.takeoffDistance;
            int crs = Mathf.RoundToInt(course) % 360;

            StringBuilder s = new StringBuilder();
            s.Append(Selector.FieldName).Append('\n').Append(t.Name);
            s.Append('\n').Append(UnitConverter.DistanceReading(distance));
            s.Append("\nCRS ").Append((crs == 0 ? 360 : crs).ToString("000"));
            if (!plane.gearDeployed) s.Append('\n').Append(warn).Append("GEAR UP</color>"); // the game shows its own icon when down
            if (shortField) s.Append('\n').Append(warn).Append("SHORT FIELD</color>");
            if (lineUp) s.Append("\nLINE UP");
            info.text = s.ToString();

            float speed = t.Runway == null ? 0f : Guidance.LandingSpeed(p.landingSpeed, p.shortLandingSpeed, p.verticalLanding,
                plane.GetMass(), plane.definition.aircraftInfo.maxWeight);
            bool slow = plane.radarAlt > 1f && plane.speed < speed * 0.95f;
            speedRef.text = speed > 0f ? (slow ? warn : "<color=#" + ColorUtility.ToHtmlStringRGB(style.color) + ">")
                + "TGT " + UnitConverter.SpeedReading(speed) + "</color>" : "";

            float sink = new Vector2(velocity.x, velocity.z).magnitude * Mathf.Tan(angle * Mathf.Deg2Rad);
            sinkRef.text = lineUp ? "" : "TGT " + UnitConverter.ClimbRateReading(-sink);

            info.color = speedRef.color = sinkRef.color = style.color;
        }

        // Centreline scale under the nose, glide slope scale beside the altitude.
        // Both diamonds show where the path is: fly toward them.
        private static void DrawScales(float lateral, float vertical)
        {
            float half = unit * 0.36f, tick = textHeight * 0.35f;
            // Below the pitch ladder, and in the gap between the ladder and the altitude readouts.
            Vector3 across = new Vector3(0f, -unit * 0.68f, 0f), side = new Vector3(unit * 0.79f, 0f, 0f);
            Line(across - Vector3.up * tick, across + Vector3.up * tick);
            Line(side - Vector3.right * tick, side + Vector3.right * tick);
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                Dot(across + Vector3.right * (half * 0.5f * i), dotSize * 0.4f);
                Dot(side + Vector3.up * (half * 0.5f * i), dotSize * 0.4f);
            }
            Diamond(across + Vector3.right * (half * lateral));
            Diamond(side + Vector3.up * (half * vertical));
        }

        // Chevron on the compass tape at the heading to fly, held at the edge when further round.
        private static void DrawSteering(PhysicalHUDRoot hud, float turn)
        {
            MeshRenderer tape = hud.HUDCenterController.CompassTapeRenderer;
            MeshRenderer index = IndexField.GetValue(hud.HUDCenterController) as MeshRenderer;
            if (tape == null) return;
            Bounds b = tape.localBounds;
            Vector3 centre = Local(tape.transform.TransformPoint(b.center));
            float halfWidth = Mathf.Abs(Local(tape.transform.TransformPoint(b.center + Vector3.right * b.extents.x)).x - centre.x);
            float halfHeight = Mathf.Abs(Local(tape.transform.TransformPoint(b.center + Vector3.up * b.extents.y)).y - centre.y);
            // The game's heading index keeps its side of the tape; the chevron takes the other.
            float side = index != null && Local(index.transform.position).y > centre.y ? -1f : 1f;

            float size = textHeight * 0.45f;
            float x = centre.x + Mathf.Clamp(turn / 45f, -1f, 1f) * halfWidth; // the tape shows 90 degrees
            Vector3 tip = new Vector3(x, centre.y + side * (halfHeight + size * 0.3f), 0f);
            Line(tip, tip + new Vector3(-size, side * size, 0f));
            Line(tip, tip + new Vector3(size, side * size, 0f));
        }

        // The game has no pad guidance, so draw a matching outline and glide path.
        private static void DrawPad(PhysicalHUDRoot hud, Camera cam, Airbase.VerticalLandingPoint pad, Vector3 touch,
            Vector3 inbound, float along, float angle, float rest)
        {
            float half = Mathf.Max(4f, pad.size * 0.5f);
            Vector3 f = pad.point.forward * half, r = pad.point.right * half;
            WorldLine(hud, cam, touch + f - r, touch + f + r);
            WorldLine(hud, cam, touch + f + r, touch - f + r);
            WorldLine(hud, cam, touch - f + r, touch - f - r);
            WorldLine(hud, cam, touch - f - r, touch + f - r);

            float d = along * 0.9f;
            Vector3 aim = touch - inbound * d + Vector3.up * (Guidance.PathHeight(d, angle) + rest);
            Vector3 a;
            if (d > 5f && WorldLine(hud, cam, touch, aim) && Project(hud, cam, aim, out a)) Dot(a, dotSize);
        }

        private static bool Project(PhysicalHUDRoot hud, Camera cam, Vector3 world, out Vector3 local)
        {
            bool inFront;
            local = CameraHelper.WorldToCollimatedLocal(cam, root.transform, world, out inFront, hud.CollimationDistance);
            return inFront;
        }

        private static bool WorldLine(PhysicalHUDRoot hud, Camera cam, Vector3 from, Vector3 to)
        {
            Vector3 a, b;
            if (!Project(hud, cam, from, out a) || !Project(hud, cam, to, out b)) return false;
            Line(a, b);
            return true;
        }

        private static Vector3 Local(Vector3 world)
        {
            return root.transform.InverseTransformPoint(world);
        }

        private static void Line(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            Place(Next(lines, ref linesUsed, lineSource), (a + b) * 0.5f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, d.magnitude, thickness);
        }

        private static void Diamond(Vector3 at)
        {
            Place(Next(lines, ref linesUsed, lineSource), at, 45f, textHeight * 0.42f, textHeight * 0.42f);
        }

        private static void Dot(Vector3 at, float size)
        {
            Place(Next(dots, ref dotsUsed, dotSource), at, 0f, size, size);
        }

        private static void Place(MeshRenderer m, Vector3 at, float degrees, float width, float height)
        {
            m.enabled = true;
            m.transform.localPosition = at;
            m.transform.localRotation = Quaternion.Euler(0f, 0f, degrees);
            m.transform.localScale = new Vector3(width, height, 1f);
            HUDMeshRendererHelper.SetColor(m, style.color);
        }

        private static MeshRenderer Next(List<MeshRenderer> pool, ref int used, MeshRenderer source)
        {
            if (used == pool.Count)
            {
                MeshRenderer copy = Copy(source, root.transform);
                MaterialPropertyBlock block = new MaterialPropertyBlock(); // not copied by Instantiate
                source.GetPropertyBlock(block);
                copy.SetPropertyBlock(block);
                pool.Add(copy);
            }
            return pool[used++];
        }

        // Copies one visual without its children or any game scripts attached to it.
        // Built under an inactive parent so those scripts never start.
        private static T Copy<T>(T source, Transform parent) where T : Component
        {
            GameObject bench = new GameObject("ApproachGuideBench");
            bench.SetActive(false);
            T copy = Object.Instantiate(source.gameObject, bench.transform, false).GetComponent<T>();
            foreach (MonoBehaviour script in copy.GetComponents<MonoBehaviour>())
                if (script != null && !(script is TMP_Text)) Object.DestroyImmediate(script);
            for (int i = copy.transform.childCount - 1; i >= 0; i--)
                Object.DestroyImmediate(copy.transform.GetChild(i).gameObject);
            copy.transform.SetParent(parent, false);
            copy.gameObject.SetActive(true);
            Object.Destroy(bench);
            return copy;
        }

        private static TextMeshPro CopyText(TextMeshPro source, Transform parent, string name)
        {
            TextMeshPro t = Copy(source, parent);
            t.name = name;
            t.enabled = true;
            t.enableAutoSizing = false;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.overflowMode = TextOverflowModes.Overflow;
            t.richText = true;
            t.text = "";
            return t;
        }

        private static bool Build(PhysicalAirbaseOverlay overlay, PhysicalHUDRoot hud)
        {
            PhysicalHUDAppManager apps = SceneSingleton<PhysicalHUDAppManager>.i;
            // Wait until the gauges sit on the HUD rather than the visor, so positions are the real ones.
            if (apps == null || apps.Apps == null || (float)DockField.GetValue(apps) > 0f) return false;
            PhysicalSpeedGauge speedGauge = null;
            PhysicalAltitudeGauge altitudeGauge = null;
            PhysicalClimbrateGauge climbGauge = null;
            foreach (PhysicalHUDApp app in apps.Apps)
            {
                if (app is PhysicalSpeedGauge) speedGauge = (PhysicalSpeedGauge)app;
                else if (app is PhysicalAltitudeGauge) altitudeGauge = (PhysicalAltitudeGauge)app;
                else if (app is PhysicalClimbrateGauge) climbGauge = (PhysicalClimbrateGauge)app;
            }
            if (speedGauge == null || altitudeGauge == null || climbGauge == null) return false;

            Remove();
            TextMeshPro speed = (TextMeshPro)SpeedField.GetValue(speedGauge);
            TextMeshPro climb = (TextMeshPro)ClimbField.GetValue(climbGauge);
            style = (TextMeshPro)AltitudeField.GetValue(altitudeGauge);
            lineSource = (MeshRenderer)LineField.GetValue(overlay);
            dotSource = (MeshRenderer)DotField.GetValue(overlay);
            thickness = (float)ThicknessField.GetValue(overlay);
            dotSize = ((Vector2)DotSizeField.GetValue(overlay)).x;

            root = new GameObject("ApproachGuideHud");
            root.transform.SetParent(hud.HUDCenterController.transform, false);

            // Everything is placed in half-widths of the compass tape (45 degrees of heading),
            // which gives the same spacing whatever the HUD scale.
            MeshRenderer tape = hud.HUDCenterController.CompassTapeRenderer;
            unit = Mathf.Abs(Local(tape.transform.TransformPoint(tape.localBounds.max)).x - Local(tape.transform.TransformPoint(tape.localBounds.center)).x);
            float rootScale = root.transform.lossyScale.y;
            textHeight = LineHeight(style) * style.transform.lossyScale.y / rootScale;

            speedRef = CopyText(speed, speed.transform.parent, "ApproachGuideRef");
            Above(speedRef, speed);
            sinkRef = CopyText(climb, climb.transform.parent, "ApproachGuideSink");
            Above(sinkRef, climb);

            info = CopyText(style, root.transform, "ApproachGuideInfo");
            info.alignment = TextAlignmentOptions.TopLeft;
            info.rectTransform.pivot = new Vector2(0f, 1f);
            info.transform.localRotation = Quaternion.identity;
            info.transform.localScale = style.transform.lossyScale / rootScale;
            info.fontSize = style.fontSize * 0.85f;
            info.transform.localPosition = new Vector3(-unit * 1.17f, -unit * 0.4f, 0f); // under the G readout

            LogLayout(apps);
            return true;
        }

        // Once per game start: where the game's gauges sit, for tuning the layout.
        private static void LogLayout(PhysicalHUDAppManager apps)
        {
            if (layoutLogged) return;
            layoutLogged = true;
            StringBuilder s = new StringBuilder("HUD layout: unit " + unit + ", text " + textHeight + ", line " + thickness + ", dot " + dotSize);
            foreach (PhysicalHUDApp app in apps.Apps)
            {
                if (app == null) continue;
                foreach (Renderer r in app.GetComponentsInChildren<Renderer>(true))
                    s.Append("\n  ").Append(app.GetType().Name).Append('/').Append(r.name)
                        .Append(' ').Append(Local(r.transform.position).ToString("F2"))
                        .Append(r.enabled && r.gameObject.activeInHierarchy ? "" : " off");
            }
            Selector.Log.LogInfo(s.ToString());
        }

        // 3D text is a tenth of a unit high per point of font size.
        private static float LineHeight(TMP_Text t)
        {
            return t.fontSize * 0.1f * 1.15f;
        }

        // Above, because angle of attack and altitude already sit directly below.
        private static void Above(TMP_Text copy, TMP_Text readout)
        {
            copy.fontSize = readout.fontSize;
            copy.transform.localPosition = readout.transform.localPosition
                + readout.transform.localRotation * Vector3.up * (LineHeight(readout) * readout.transform.localScale.y);
        }

        // JATO and JAL rockets are fired as a weapon, so they need the weapon display to land with.
        private static bool CarriesRockets(Aircraft plane)
        {
            foreach (WeaponStation station in plane.weaponStations)
                if (station != null && station.WeaponInfo != null && station.WeaponInfo.jato) return true;
            return false;
        }

        // Uses forceRenderingOff, so the game's own show and hide logic carries on
        // undisturbed underneath and nothing has to be remembered to restore it.
        private static void HideWeapons()
        {
            CombatHUD combat = SceneSingleton<CombatHUD>.i;
            Component reticle = combat != null ? ReticleField.GetValue(combat) as Component : null;
            if ((hidden.Count > 0 || hiddenPanel != null) && hiddenReticle == reticle) return;
            ShowWeapons();
            hiddenReticle = reticle;
            if (reticle != null) hidden.AddRange(reticle.GetComponentsInChildren<Renderer>(true));
            PhysicalHUDAppManager apps = SceneSingleton<PhysicalHUDAppManager>.i;
            if (apps != null && apps.Apps != null)
                foreach (PhysicalHUDApp app in apps.Apps)
                    if (app is PhysicalWeaponIndicator) hidden.AddRange(app.GetComponentsInChildren<Renderer>(true));
            foreach (Renderer r in hidden) r.forceRenderingOff = true;

            Component panel = combat != null ? WeaponPanelField.GetValue(combat) as Component : null;
            GameObject flares = combat != null ? FlaresField.GetValue(combat) as GameObject : null;
            // Keep the flare count: only fade the panel if it does not contain it.
            if (panel != null && (flares == null || !flares.transform.IsChildOf(panel.transform)))
            {
                hiddenPanel = panel.GetComponent<CanvasGroup>();
                if (hiddenPanel == null) hiddenPanel = panel.gameObject.AddComponent<CanvasGroup>();
                hiddenPanel.alpha = 0f;
            }
        }

        private static void ShowWeapons()
        {
            foreach (Renderer r in hidden)
                if (r != null) r.forceRenderingOff = false;
            hidden.Clear();
            hiddenReticle = null;
            if (hiddenPanel != null) hiddenPanel.alpha = 1f;
            hiddenPanel = null;
        }
    }
}

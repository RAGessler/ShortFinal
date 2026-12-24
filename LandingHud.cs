using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using NuclearOption.PhysicalHUD;
using NuclearOption.UIStyleSystem;
using TMPro;
using UnityEngine;

namespace ShortFinal
{
    // Landing symbology for the 3D cockpit HUD, made from copies of the game's own
    // HUD lines, dots and text so it shares their material, glow, font and colour.
    internal static class LandingHud
    {
        // The slope the game draws its own runway glide path at (6% grade).
        internal const float RunwayAngle = 3.434f;

        private static readonly FieldInfo LineField = Find(typeof(PhysicalAirbaseOverlay), "glideslopeLineRenderer");
        private static readonly FieldInfo DotField = Find(typeof(PhysicalAirbaseOverlay), "glideslopeAimPointRenderer");
        private static readonly FieldInfo ThicknessField = Find(typeof(PhysicalAirbaseOverlay), "glideslopeLineThickness");
        private static readonly FieldInfo DotSizeField = Find(typeof(PhysicalAirbaseOverlay), "aimPointSize");
        private static readonly FieldInfo LabelBucketField = Find(typeof(PhysicalAirbaseOverlay), "lastDistBucket");
        private static readonly FieldInfo DockField = Find(typeof(PhysicalHUDAppManager), "dockProgress");
        private static readonly FieldInfo SpeedField = Find(typeof(PhysicalSpeedGauge), "airspeedDisplay");
        private static readonly FieldInfo OverspeedField = Find(typeof(PhysicalSpeedGauge), "overspeedDisplay");
        private static readonly FieldInfo AltitudeField = Find(typeof(PhysicalAltitudeGauge), "absAltDisplay");
        private static readonly FieldInfo ClimbField = Find(typeof(PhysicalClimbrateGauge), "climbRateDisplay");
        private static readonly FieldInfo IndexField = Find(typeof(PhysicalHUDCenter), "compassIndexRenderer");

        private static GameObject root; // fixed to the aircraft's nose, like a real HUD
        private static GameObject readouts; // rides on the altitude readout, so it follows the pilot's view with it
        private static Transform frame; // which of the two is being drawn on
        private static TextMeshPro overspeed;
        private static float overspeedSeen = -1f;
        private static TextMeshPro style; // the altitude readout: everything takes its colour from here
        private static TextMeshPro info, speedRef, sinkRef, altitudeRef, flareCue;
        private static TMP_Text climbText; // the game's own
        private static Vector3 climbHome;
        private static MeshRenderer lineSource, dotSource;
        private static readonly List<MeshRenderer> lines = new List<MeshRenderer>(), dots = new List<MeshRenderer>();
        private static int linesUsed, dotsUsed;
        private static float thickness, dotSize, unit, textHeight;
        private static int labelVersion = -1, textVersion = -1;
        private static bool layoutLogged;

        // Lined up on final, with the landing display showing the way down.
        internal static bool Established { get; private set; }

        // We are drawing, and it is too early for a glide path line, whoever would like to draw it.
        internal static bool HideGlidePath { get; private set; }

        // Our display is on, or a field is selected and it is waiting for the end of the take-off.
        internal static bool Showing
        {
            get { return Selector.Current != null && Time.frameCount - shownAt <= 1; }
        }
        private static int shownAt = -10; // frame

        private const float GlidePathRange = 10000f; // about 600 m up the slope
        private const float PadRange = 4000f;        // pads have no final, so this stands in for it
        private const float Relevant = 20000f;       // further out the targets are only clutter
        private static Aircraft flown;
        private static bool flying;                  // properly under way, not parked, rolling or just lifting off
        private static float lastUp, liftOff = -1f;
        private static bool onFinal; // the scales are on for final, and stay on through a wobble
        private static int finalVersion = -1;
        private static int flare; // Guidance.FlareStage
        private static float turnHeld, turnShown, turnRate; // compass marker: true turn, and as drawn
        private static int turnVersion = -1;
        private static readonly Join join = new Join();
        private static int joinVersion = -1;
        private static float asked; // the TGT speed shown last, m/s
        // What hills ask for.
        private static float glide, level, caught; // glide path as flown now, height until it, and how far out we got onto it
        private static float safe;     // lowest height for what is ahead, in steps so that it can be read
        private static bool tooLow;    // and no way to climb to it in time as things are
        private static bool joined;    // on final in the last frame
        private static float padGlide; // what the way to a pad asks for
        private static int groundVersion = -1;

        internal static FieldInfo Find(System.Type type, string name)
        {
            FieldInfo f = AccessTools.Field(type, name);
            if (f == null) throw new System.MissingFieldException(type.Name, name);
            return f;
        }

        internal static void Remove()
        {
            if (root != null) Object.Destroy(root);
            if (readouts != null) Object.Destroy(readouts);
            if (speedRef != null) Object.Destroy(speedRef.gameObject);
            if (sinkRef != null) Object.Destroy(sinkRef.gameObject);
            if (altitudeRef != null) Object.Destroy(altitudeRef.gameObject);
            ShowAltitude("");
            root = readouts = null;
            info = speedRef = sinkRef = altitudeRef = flareCue = null;
            climbText = null;
            lines.Clear();
            dots.Clear();
        }

        private static void SetVisible(bool on)
        {
            if (root != null && root.activeSelf != on) root.SetActive(on);
            if (readouts != null && readouts.activeSelf != on) readouts.SetActive(on);
            if (speedRef != null && speedRef.gameObject.activeSelf != on) speedRef.gameObject.SetActive(on);
            if (sinkRef != null && sinkRef.gameObject.activeSelf != on) sinkRef.gameObject.SetActive(on);
            if (!on) ShowAltitude("");
        }

        // Nobody taxiing or taking off wants a landing display. It comes on once the take-off is over.
        private static void TrackFlight(Aircraft plane)
        {
            if (plane == null) return;
            if (plane != flown)
            {
                flown = plane;
                flying = plane.radarAlt > 150f; // spawned in the air
                lastUp = Time.time;
                liftOff = -1f;
            }
            if (plane.radarAlt >= 1f)
            {
                lastUp = Time.time;
                if (liftOff < 0f) liftOff = Time.time;
            }
            else if (Time.time - lastUp > 1f) // not for a bounce
            {
                flying = false;
                liftOff = -1f;
            }
            if (!flying && liftOff >= 0f && (plane.radarAlt > 150f || (plane.radarAlt > 30f && !plane.gearDeployed) || Time.time - liftOff > 20f))
                flying = true;
        }

        // In flight, in the cockpit and with the 3D HUD, the only place this display is made for.
        internal static bool CanShow(Aircraft plane, Target t)
        {
            CameraStateManager cams = SceneSingleton<CameraStateManager>.i;
            HUDModeManager mode = SceneSingleton<HUDModeManager>.i;
            return t != null && t.Alive && plane != null && plane == flown && flying && !plane.disabled && plane.rb != null
                && cams != null && cams.mainCamera != null && SceneSingleton<PhysicalHUDRoot>.i != null && mode != null && mode.IsPhysical3D
                && CameraStateManager.cameraMode == CameraMode.cockpit && cams.followingUnit == plane;
        }

        // Returns true when it has drawn the landing display in place of the game's own.
        internal static bool Draw(PhysicalAirbaseOverlay overlay)
        {
            Established = HideGlidePath = false;
            if (labelVersion != Selector.Version)
            {
                labelVersion = Selector.Version;
                LabelBucketField.SetValue(overlay, int.MinValue); // the label only refreshes when this changes
            }

            Target t = Selector.Current;
            Aircraft plane = Selector.Plane;
            TrackFlight(plane);
            CameraStateManager cams = SceneSingleton<CameraStateManager>.i;
            PhysicalHUDRoot hud = SceneSingleton<PhysicalHUDRoot>.i;
            if (!CanShow(plane, t))
            {
                SetVisible(false);
                HideGlidePath = t != null && plane != null && !flying; // nor the game's line during take-off
                if (HideGlidePath) shownAt = Time.frameCount;
                return false;
            }
            if ((root == null || readouts == null || info == null || speedRef == null || sinkRef == null || altitudeRef == null || flareCue == null) && !Build(overlay, hud)) return false;
            SetVisible(true);
            shownAt = Time.frameCount;

            linesUsed = dotsUsed = 0;
            flareCue.enabled = false;
            frame = root.transform;
            // The overspeed warning flashes in the same spot, so stay clear until it has stopped.
            if (overspeed != null && overspeed.enabled) overspeedSeen = Time.time;
            speedRef.enabled = Time.time - overspeedSeen > 0.5f;
            DrawApproach(overlay, hud, cams.mainCamera, plane, t);
            for (int i = linesUsed; i < lines.Count; i++) lines[i].enabled = false;
            for (int i = dotsUsed; i < dots.Count; i++) dots[i].enabled = false;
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
            Circuit pattern = null; // set while following NO Map Overhaul's traffic pattern
            float above;
            float sails = 0f, aside = 0f; // speed of a ship's deck along the way we land, and to the right of it
            float heading = Guidance.Bearing(plane.transform.forward.x, plane.transform.forward.z);
            if (groundVersion != Selector.Version)
            {
                groundVersion = Selector.Version;
                glide = caught = 0f;
                safe = float.MinValue;
                tooLow = false;
            }
            Handling able = Airframe.Of(plane);
            Relief relief;
            bool look = Ground.Time();
            level = Guidance.LevelHeight;
            if (toRunway)
            {
                Airbase.Runway.RunwayUsage use = new Airbase.Runway.RunwayUsage(t.Runway, t.Reverse);
                touch = use.GetTouchdownPoint().ToLocalPosition();
                inbound = use.GetDirection();
                inbound.y = 0f;
                inbound.Normalize();
                course = Guidance.Bearing(inbound.x, inbound.z);
                Vector3 rel = pos - touch;
                along = -Vector3.Dot(rel, inbound);
                right = Vector3.Dot(rel, Vector3.Cross(Vector3.up, inbound));
                above = rel.y - rest;
                // Headings are flown over the deck, not over the sea: allow for the way a ship's slides from under us.
                float drift = 0f, fast = 0f;
                bool ship = t.Runway.airbase != null && t.Runway.airbase.AttachedAirbase;
                if (ship)
                {
                    Vector3 own = plane.rb.linearVelocity;
                    drift = Guidance.Drift(own.x, own.z, velocity.x, velocity.z);
                    sails = Vector3.Dot(t.Runway.GetVelocity(), inbound);
                    aside = Vector3.Dot(t.Runway.GetVelocity(), Vector3.Cross(Vector3.up, inbound));
                    own.y = 0f;
                    fast = own.magnitude;
                }
                float track = Guidance.Turn(course, heading + drift), ground = new Vector2(velocity.x, velocity.z).magnitude;
                float slope = Mathf.Tan((glide > 0f ? glide : RunwayAngle) * Mathf.Deg2Rad), zone = Vector3.Dot(touch - use.GetStart().position, inbound);
                relief = Ground.Runway(touch, inbound, Mathf.Max(0f, zone), ship, able, RunwayAngle);
                Slopes slopes = relief != null ? relief.Slopes : null;
                pattern = MapLink.Pattern(t, zone);
                if (pattern != null)
                {
                    pattern.Slope = slopes != null && glide > RunwayAngle + 0.05f ? slope : 0.06f;
                    pattern.Fly(along, right, track, ground);
                    bool turning = pattern.Leg != Leg.Final;
                    if (relief == null || !turning) Keep(float.MinValue, 0f);
                    else if (look)
                    {
                        Ground.Weigh(relief, pattern, along, right, above, ground);
                        Keep(relief.Need, relief.Short);
                    }
                    if (turning && safe > pattern.Height)
                    {
                        pattern.Height = safe;
                        pattern.Descending = false;
                    }
                    caught = turning ? pattern.Offset + pattern.Stagger + pattern.Zone : Mathf.Max(caught, along);
                    steer = Guidance.Wrap360(course + Guidance.Crab(pattern.Steer, sails, aside, fast));
                }
                else
                {
                    if (joinVersion != Selector.Version)
                    {
                        joinVersion = Selector.Version;
                        join.Reset();
                        asked = 0f;
                    }
                    join.Fly(along, right, track, ground, able.RadiusNow(ground, asked), able.TurnRadius, able.Nearest, able.TooFast(ground, along, Mathf.Max(0.06f, slope)), relief, above, look);
                    lineUp = !join.Final;
                    Keep(join.Need, join.Short);
                    caught = lineUp ? join.Out : joined ? Mathf.Max(caught, along) : along;
                    joined = !lineUp;
                    steer = Guidance.Wrap360(course + Guidance.Crab(join.Steer, sails, aside, fast));
                }

                Ease(slopes != null ? slopes.Glide(caught) : RunwayAngle);
                angle = glide;
                if (slopes != null)
                {
                    level = slopes.Level(caught);
                    tooLow |= slopes.Blocked(caught);
                }

                // Close to the centreline and facing the runway, near enough for the slope to matter.
                Established = !lineUp && (pattern == null || pattern.Leg == Leg.Final) && along < GlidePathRange && along > -t.Runway.Length
                    && Mathf.Abs(right) < Mathf.Max(150f, along * 0.18f) && Mathf.Abs(Guidance.Turn(course, heading)) < 60f;
                HideGlidePath = true; // DrawLead does it better
                overlay.DrawRunwayBorders(cam, use);
                overlay.HideGlideslope();
            }
            else
            {
                touch = t.Pad.point.position;
                Vector3 to = touch - pos;
                to.y = 0f;
                along = to.magnitude;
                inbound = along > 1f ? to / along : plane.transform.forward;
                above = pos.y - touch.y - rest;
                if (look || glide <= 0f)
                {
                    float needed;
                    relief = Ground.Pad(touch, inbound, along, above, new Vector2(velocity.x, velocity.z).magnitude, able, Selector.PadAngle.Value, out needed);
                    Keep(relief != null ? relief.Need : float.MinValue, relief != null ? relief.Short : 0f);
                    // Once on the way down it stays as steep, or passing the last building would drop the path from under us.
                    padGlide = along < PadRange && glide > 0f ? Mathf.Max(padGlide, needed) : needed;
                }
                Ease(padGlide);
                angle = glide;
                course = steer = Guidance.Bearing(inbound.x, inbound.z);

                overlay.HideRunwayBorders();
                overlay.HideGlideslope();
                DrawPad(hud, cam, t.Pad, touch);
            }
            if (finalVersion != Selector.Version)
            {
                finalVersion = Selector.Version;
                onFinal = false;
                flare = 0;
            }
            if (!toRunway) onFinal = along < PadRange;
            else if (Established) onFinal = true;
            else if (lineUp || (pattern != null && pattern.Leg != Leg.Final) || Mathf.Abs(Guidance.Turn(course, heading)) > 90f) onFinal = false;
            bool scales = onFinal || plane.gearDeployed; // lowering the gear brings them up early
            float distance = new Vector2(touch.x - pos.x, touch.z - pos.z).magnitude;
            if (MapLink.DrawsLabel(plane)) overlay.HideAirbaseLabel();
            else overlay.DrawAirbaseLabel(cam, touch, t.Name + " ", distance);

            float turn = Guidance.Turn(heading, steer);
            if (turnVersion != Selector.Version)
            {
                turnVersion = Selector.Version;
                turnHeld = turn;
                turnShown = Mathf.Clamp(turn, -45f, 45f);
                turnRate = 0f;
            }
            turnHeld = Guidance.HoldSide(turn, turnHeld);
            // SmoothDamp can divide by zero while the game is paused.
            if (Time.deltaTime > 0f) turnShown = Mathf.SmoothDamp(turnShown, Mathf.Clamp(turnHeld, -45f, 45f), ref turnRate, 0.25f);
            DrawSteering(hud, turnShown);

            float goal = pattern != null ? Guidance.PathHeight(along, angle) : Guidance.ApproachHeight(along, angle, level);
            bool over = pattern == null && !lineUp && safe > goal + 10f; // a hill beside the glide path, before we are on it
            if (over) goal = safe;
            float path = new Vector2(velocity.x, velocity.z).magnitude * Mathf.Tan(angle * Mathf.Deg2Rad); // sink rate down the slope
            flare = Flares(plane, t) && !lineUp && (pattern == null || pattern.Leg == Leg.Final) ? Guidance.FlareStage(flare, path, above, along, angle) : 0;
            if (pattern != null && pattern.Leg != Leg.Final)
            {
                if (pattern.OnPattern && scales)
                {
                    if (Selector.ScalesFollowView.Value) frame = readouts.transform;
                    DrawScales(-Mathf.Clamp(pattern.Cross / 500f, -1f, 1f), -Mathf.Clamp((above - pattern.Height) / 100f, -1f, 1f));
                    frame = root.transform;
                }
            }
            else if (!lineUp && scales)
            {
                float high = above - goal; // positive = above the path
                if (Selector.ScalesFollowView.Value) frame = readouts.transform;
                // The slope runs into the ground, so for the flare its diamond shows the sink rate instead.
                DrawScales(toRunway ? -Guidance.Needle(right, along, 5f, 40f) : Mathf.Clamp(turn / 30f, -1f, 1f),
                    flare == 2 ? Guidance.FlareNeedle(path, above, -velocity.y) : -Guidance.Needle(high, along, 1.5f, 12f),
                    flare, plane.radarAlt < 0.3f);
                frame = root.transform;
            }

            if (Selector.ShowLead.Value && !over && plane.radarAlt >= 0.3f && (toRunway ? Established || flare == 2 : onFinal))
                DrawLead(hud, cam, t, touch, inbound, velocity, along, right, above, angle, path, pattern == null ? level : float.MaxValue);

            if (PhysicalHUDRoot.CanUpdateText || textVersion != Selector.Version)
            {
                textVersion = Selector.Version;
                Now.Level = level;
                Now.Turn = lineUp ? join.Out : 0f;
                Now.Pattern = pattern != null;
                WriteText(plane, t, lineUp, pattern, pattern != null ? pattern.Remaining : lineUp ? join.Remaining : along, touch.ToGlobalPosition().y + rest, above, along, distance, course, velocity, angle, sails, able, over);
            }
        }

        // Changes of the glide path come in gently, so that the scales and the circle don't jump.
        private static void Ease(float wanted)
        {
            Now.Glide = wanted;
            glide = glide <= 0f ? wanted : Mathf.MoveTowards(glide, wanted, Time.deltaTime * 0.5f);
        }

        // Steps of 30 m, about 100 ft, up at once and down only when it is clearly less.
        private static void Keep(float need, float lacking)
        {
            tooLow = lacking > Relief.Warn;
            if (need > safe || need < safe - 45f) safe = need == float.MinValue ? need : Mathf.Ceil(need / 30f) * 30f;
        }

        private static void WriteText(Aircraft plane, Target t, bool lineUp, Circuit pattern, float remaining, float ground, float above, float along, float distance, float course, Vector3 velocity, float angle, float sails, Handling able, bool over)
        {
            AircraftParameters p = plane.GetAircraftParameters();
            string warn = "<color=#" + ColorUtility.ToHtmlStringRGB(ThemeManager.Active.ColorTheme.Warning) + ">";
            string deck = Deck(plane, t);
            bool shortField = ShortField(plane, t);
            int crs = Mathf.RoundToInt(course) % 360;

            StringBuilder s = new StringBuilder();
            s.Append(Selector.FieldName).Append('\n').Append(t.Name);
            s.Append("  CRS ").Append((crs == 0 ? 360 : crs).ToString("000"));
            s.Append('\n').Append(UnitConverter.DistanceReading(distance));
            if (shortField) s.Append('\n').Append(warn).Append("SHORT FIELD</color>");
            if (!string.IsNullOrEmpty(deck)) s.Append('\n').Append(warn).Append(deck).Append("</color>");
            if (angle > (t.Runway != null ? RunwayAngle : Selector.PadAngle.Value) + 0.15f) s.Append("\nGLIDE ").Append(angle.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            bool danger = tooLow && plane.radarAlt > 1f;
            if (danger) s.Append('\n').Append(warn).Append("TERRAIN</color>");
            if (lineUp) s.Append("\nLINE UP");
            if (pattern != null) s.Append('\n').Append(LegName(pattern.Leg));
            info.text = s.ToString();

            bool near = distance < Relevant || (pattern != null && pattern.OnPattern);
            // Until final, where the glide slope scale takes over. Reads like the altitude display, so the two can be matched.
            // Without a pattern: down to the line-up point's height, or level until the glide path.
            // Or as high as it takes for the hills ahead.
            bool flat = pattern == null && !lineUp && Guidance.PathHeight(along, angle) > level;
            float height = lineUp ? Mathf.Max(safe, Guidance.ApproachHeight(join.Out, angle, level))
                : pattern != null ? (pattern.Leg != Leg.Final ? pattern.Height : -1f)
                : over ? safe : flat || !onFinal ? Guidance.ApproachHeight(along, angle, level) : -1f;
            ShowAltitude(height < 0f || !(near || danger) ? "" : (danger ? warn : "<color=#" + ColorUtility.ToHtmlStringRGB(style.color) + ">") + "TGT " + UnitConverter.AltitudeReading(ground + height) + "</color>");

            float speed = t.Runway == null ? 0f : LandingSpeed(plane);
            bool slow = plane.radarAlt > 1f && plane.speed < speed * 0.95f; // for landing, wherever we are
            if (speed > 0f)
            {
                // As fast as it can still slow down from in time, and turn.
                if (pattern == null) speed = asked = able.Target(join.Remaining, join.ToTurn, join.Turning, above, Mathf.Max(0.06f, Mathf.Tan(angle * Mathf.Deg2Rad)));
                else
                {
                    // Faster further out. Vectored aircraft come round the pattern on the wing and slow down on final.
                    float wing = Mathf.Max(speed, WingSpeed(plane)), early = (Guidance.SpeedFactor(remaining) - 1f) / 0.6f;
                    speed = Mathf.Lerp(speed, wing * 1.6f, early);
                }
                if (sails > 0f && p.verticalLanding) speed = Guidance.CatchUp(speed, sails);
            }
            speedRef.text = speed > 0f && near ? (slow ? warn : "<color=#" + ColorUtility.ToHtmlStringRGB(style.color) + ">")
                + "TGT " + UnitConverter.SpeedReading(speed) + "</color>" : "";

            float sink = new Vector2(velocity.x, velocity.z).magnitude * Mathf.Tan(angle * Mathf.Deg2Rad);
            if (Flares(plane, t)) sink = Guidance.FlareSink(sink, above);
            // Only while there is a slope to come down.
            bool descend = pattern == null ? !lineUp && !flat && !over : pattern.Leg == Leg.Final || (pattern.OnPattern && pattern.Descending);
            sinkRef.text = !near || !descend ? "" : "TGT " + UnitConverter.ClimbRateReading(-sink);

            info.color = speedRef.color = sinkRef.color = altitudeRef.color = style.color;
        }

        // Landing speed on the wing at this weight, zero if unknown.
        private static float WingSpeed(Aircraft plane)
        {
            return Guidance.LandingSpeed(plane.GetAircraftParameters().landingSpeed, 0f, false, plane.GetMass(), plane.definition.aircraftInfo.maxWeight);
        }

        // How far out this aircraft is lined up, for the map.
        internal static float LineUpDistance(Aircraft plane)
        {
            if (plane == null || plane.rb == null) return Selector.FixDistance.Value;
            Handling able = Airframe.Of(plane);
            return Join.LineUpDistance(able.Nearest, able.TurnRadius);
        }

        // Directly above the altitude, where the game has its climb rate: that moves up a line for as long as we need the space.
        private static void ShowAltitude(string text)
        {
            if (altitudeRef != null) altitudeRef.text = text;
            if (climbText == null) return;
            climbText.transform.localPosition = climbHome + (text == "" ? Vector3.zero : LineUp(climbText));
            if (sinkRef != null) Above(sinkRef, climbText);
        }

        // Not onto a ship, where the touchdown point matters more, nor in aircraft that settle on their engines.
        private static bool Flares(Aircraft plane, Target t)
        {
            return t.Runway != null && !(t.Runway.airbase != null && t.Runway.airbase.AttachedAirbase) && !plane.GetAircraftParameters().verticalLanding;
        }

        // What is missing to stop on a ship's deck: empty when nothing is, null on land and for pads. The tailhook is part of the loadout.
        internal static string Deck(Aircraft plane, Target t)
        {
            if (t.Runway == null || t.Runway.airbase == null || !t.Runway.airbase.AttachedAirbase) return null;
            if (plane.GetAircraftParameters().verticalLanding) return "";
            if (!t.Runway.Arrestor) return "NO ARREST WIRES";
            return plane.weaponManager.HasTailHook() ? "" : "NO TAILHOOK";
        }

        // Ships say what is wrong with their wires instead, and a hook makes any runway with wires long enough.
        internal static bool ShortField(Aircraft plane, Target t)
        {
            AircraftParameters p = plane.GetAircraftParameters();
            return t.Runway != null && !p.verticalLanding && t.Runway.Length < p.takeoffDistance
                && Deck(plane, t) == null && !(t.Runway.Arrestor && plane.weaponManager.HasTailHook());
        }

        // The approach the display is leading along, for the page beside the map to agree with. Only up to date while Showing.
        internal sealed class Approach
        {
            public float Glide, Level, Turn; // degrees, height before the glide path, where the turn onto final ends or 0
            public bool Pattern;             // NO Map Overhaul's, with heights of its own
        }
        internal static readonly Approach Now = new Approach();

        // At this weight, zero if unknown.
        internal static float LandingSpeed(Aircraft plane)
        {
            AircraftParameters p = plane.GetAircraftParameters();
            return Guidance.LandingSpeed(p.landingSpeed, p.shortLandingSpeed, p.verticalLanding, plane.GetMass(), plane.definition.aircraftInfo.maxWeight);
        }

        private static string LegName(Leg leg)
        {
            switch (leg)
            {
                case Leg.Entry: return "JOIN PATTERN";
                case Leg.StraightIn: return "STRAIGHT IN";
                default: return leg.ToString().ToUpperInvariant();
            }
        }

        // Centreline scale under the nose, glide slope scale beside the altitude.
        // Both diamonds show where the path is: fly toward them.
        private static void DrawScales(float lateral, float vertical, int flare = 0, bool down = false)
        {
            float half = unit * 0.36f, tick = textHeight * 0.35f;
            // Below the pitch ladder, and in the gap between the ladder and the altitude readouts.
            Vector3 across = new Vector3(0f, -unit * 0.68f, 0f), side = new Vector3(unit * 0.79f, 0f, 0f);
            Line(across - Vector3.up * tick, across + Vector3.up * tick);
            for (int i = -2; i <= 2; i++)
            {
                if (i == 0) continue;
                Dot(across + Vector3.right * (half * 0.5f * i), dotSize * 0.4f);
                if (flare < 2) Dot(side + Vector3.up * (half * 0.5f * i), dotSize * 0.4f);
            }
            Diamond(across + Vector3.right * (half * lateral));
            if (flare == 2 && down) return; // on the wheels, nothing left to show
            Line(side - Vector3.right * tick, side + Vector3.right * tick);
            if (flare > 0)
            {
                flareCue.enabled = true;
                flareCue.color = ThemeManager.Active.ColorTheme.Warning;
            }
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
        private static void DrawPad(PhysicalHUDRoot hud, Camera cam, Airbase.VerticalLandingPoint pad, Vector3 touch)
        {
            float half = Mathf.Max(4f, pad.size * 0.5f);
            Vector3 f = pad.point.forward * half, r = pad.point.right * half;
            WorldLine(hud, cam, touch + f - r, touch + f + r);
            WorldLine(hud, cam, touch + f + r, touch - f + r);
            WorldLine(hud, cam, touch - f + r, touch - f - r);
            WorldLine(hud, cam, touch - f - r, touch + f - r);
        }

        // The circle to keep the flight path marker on. The marker shows which way we are moving, so this is a direction
        // from the pilot's eye rather than a point in the sky; the line ties it to the touchdown point.
        private static void DrawLead(PhysicalHUDRoot hud, Camera cam, Target t, Vector3 touch, Vector3 inbound, Vector3 velocity,
            float along, float right, float above, float angle, float path, float upTo)
        {
            float speed = new Vector2(velocity.x, velocity.z).magnitude;
            if (speed < 15f) return; // hovering, the marker points anywhere
            float lead = Guidance.LeadDistance(along, speed);
            if (t.Runway == null) lead = Mathf.Min(lead, along); // a pad is somewhere to stop
            if (lead < 5f) return;
            float slope = flare == 2 ? -Guidance.FlareSink(path, above) / speed : Guidance.LeadSlope(along, above, lead, angle, upTo);
            Vector3 way = inbound * lead - Vector3.Cross(Vector3.up, inbound) * right + Vector3.up * (slope * lead);
            way += (t.Runway != null ? t.Runway.GetVelocity() : t.Pad.GetVelocity()) * (lead / speed); // a ship sails on meanwhile

            Vector3 circle, ground;
            if (!Project(hud, cam, cam.transform.position + way.normalized * 1000f, out circle)) return;
            Dot(circle, dotSize);
            if (flare < 2 && Project(hud, cam, touch, out ground)) Line(ground, circle);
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
            if (m.transform.parent != frame) m.transform.SetParent(frame, false);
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
            GameObject bench = new GameObject("ShortFinalBench");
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
            overspeed = (TextMeshPro)OverspeedField.GetValue(speedGauge);
            style = (TextMeshPro)AltitudeField.GetValue(altitudeGauge);
            lineSource = (MeshRenderer)LineField.GetValue(overlay);
            dotSource = (MeshRenderer)DotField.GetValue(overlay);
            thickness = (float)ThicknessField.GetValue(overlay);
            dotSize = ((Vector2)DotSizeField.GetValue(overlay)).x;

            root = new GameObject("ShortFinalHud");
            root.transform.SetParent(hud.HUDCenterController.transform, false);

            // Same pose as root now; from here on the game moves it along with the altitude readout.
            readouts = new GameObject("ShortFinalReadouts");
            readouts.transform.SetParent(root.transform, false);
            readouts.transform.SetParent(altitudeGauge.transform, true);

            // Everything is placed in half-widths of the compass tape (45 degrees of heading),
            // which gives the same spacing whatever the HUD scale.
            MeshRenderer tape = hud.HUDCenterController.CompassTapeRenderer;
            unit = Mathf.Abs(Local(tape.transform.TransformPoint(tape.localBounds.max)).x - Local(tape.transform.TransformPoint(tape.localBounds.center)).x);
            float rootScale = root.transform.lossyScale.y;
            textHeight = LineHeight(style) * style.transform.lossyScale.y / rootScale;

            speedRef = CopyText(speed, speed.transform.parent, "ShortFinalRef");
            Above(speedRef, speed);
            sinkRef = CopyText(climb, climb.transform.parent, "ShortFinalSink");
            Above(sinkRef, climb);
            altitudeRef = CopyText(style, style.transform.parent, "ShortFinalAltitude");
            Above(altitudeRef, style);
            climbText = climb;
            climbHome = climb.transform.localPosition;

            info = CopyText(style, root.transform, "ShortFinalInfo");
            info.alignment = TextAlignmentOptions.TopLeft;
            info.rectTransform.pivot = new Vector2(0f, 1f);
            info.transform.localRotation = Quaternion.identity;
            info.transform.localScale = style.transform.lossyScale / rootScale;
            info.fontSize = style.fontSize * 0.85f;
            // To the right of the compass, top edges level, or below the clock the game can show there.
            Vector3 middle = Local(tape.transform.TransformPoint(tape.localBounds.center)), top = Local(tape.transform.TransformPoint(tape.localBounds.max));
            float y = Mathf.Max(top.y, middle.y) + textHeight * 0.8f;
            if (PlayerSettings.hudTime > 0) y = Mathf.Min(y, unit * 1.22f);
            info.transform.localPosition = new Vector3(middle.x + unit * 1.08f, y, 0f);
            Selector.Log.LogDebug("Compass " + middle.ToString("F2") + " to " + top.ToString("F2"));

            flareCue = CopyText(style, root.transform, "ShortFinalFlare");
            flareCue.alignment = TextAlignmentOptions.Center;
            flareCue.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            flareCue.transform.localRotation = Quaternion.identity;
            flareCue.transform.localScale = info.transform.localScale;
            // Just above the nose symbol: in the pitch ladder's gap, near the runway and the lead circle, and clear of the
            // reverse thrust display that comes up beside the altitude.
            flareCue.transform.localPosition = new Vector3(0f, unit * 0.25f, 0f);
            flareCue.text = "FLARE";
            flareCue.enabled = false;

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

        private static Vector3 LineUp(TMP_Text t)
        {
            return t.transform.localRotation * Vector3.up * (LineHeight(t) * t.transform.localScale.y);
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
            copy.transform.localPosition = readout.transform.localPosition + LineUp(readout);
        }
    }
}

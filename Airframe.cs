using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEngine;

namespace ShortFinal
{
    // Reads what an aircraft is made of from the aircraft itself, loadout and damage included, and works out what it can do.
    internal static class Airframe
    {
        private static readonly FieldInfo BrakeField = LandingHud.Find(typeof(Airbrake), "dragAmount");
        private static readonly FieldInfo SplitDragField = LandingHud.Find(typeof(ControlSurface), "splitDrag");
        private static readonly FieldInfo SplitField = LandingHud.Find(typeof(ControlSurface), "maxSplit");
        private static readonly FieldInfo FoilField = LandingHud.Find(typeof(AeroPart), "airfoil");
        private static readonly FieldInfo WorksField = LandingHud.Find(typeof(AeroPart), "wingEffectiveness");
        private static readonly FieldInfo GearPartField = LandingHud.Find(typeof(LandingGear), "attachedPart");
        private static readonly FieldInfo GearOutField = LandingHud.Find(typeof(LandingGear), "extendedDrag");
        private static readonly FieldInfo GearInField = LandingHud.Find(typeof(LandingGear), "retractedDrag");
        private static readonly FieldInfo FanSpeedField = LandingHud.Find(typeof(Turbofan), "speedThrust");

        private static Aircraft measured;
        private static Handling handling;
        private static float mass, nearest, strip, breaks, spread, lookedAt;
        private static ApproachStyle style, told;
        private static bool failed;

        internal static Handling Of(Aircraft plane)
        {
            float now = plane.GetMass();
            // Ships have wires for the fast ones.
            Target t = plane == Selector.Plane ? Selector.Current : null;
            float runway = t == null || t.Runway == null || LandingHud.OnShip(t) ? 0f : t.Runway.Length;
            bool other = plane != measured;
            // Not for those that hang from their rotors: a tilting wing never stops changing, and what it lifts is not used.
            if (!other && !Selector.Helicopter(plane) && Time.unscaledTime - lookedAt > 1f)
            {
                lookedAt = Time.unscaledTime;
                float area = Spread(plane);
                if (Mathf.Abs(area - spread) > spread * 0.05f) handling = null;
            }
            // Burning fuel changes little; dropping bombs or losing a wing does.
            if (!other && handling != null && Mathf.Abs(now - mass) < mass * 0.01f && nearest == Selector.FixDistance.Value && style == Selector.Style.Value && strip == runway) return handling;
            bool reshaped = !other && handling == null;
            spread = Spread(plane);
            measured = plane;
            mass = now;
            nearest = Selector.FixDistance.Value;
            strip = runway;
            style = Selector.Style.Value;

            AircraftParameters p = plane.GetAircraftParameters();
            float most = plane.definition.aircraftInfo.maxWeight;
            float touch = Guidance.LandingSpeed(p.landingSpeed, p.shortLandingSpeed, p.verticalLanding, mass, most);
            float wing = Mathf.Max(touch, Guidance.LandingSpeed(p.landingSpeed, 0f, false, mass, most));
            if (wing <= 0f) wing = touch = 80f; // no figure to go by
            Slowing slowing = null;
            if (!failed)
            {
                try
                {
                    slowing = Measure(plane, p, wing);
                }
                catch (Exception ex)
                {
                    failed = true;
                    Selector.Log.LogError("Cannot work out how fast aircraft slow down, using a cautious guess: " + ex);
                }
            }
            breaks = 0f;
            try
            {
                breaks = Legs.Breaks(plane);
            }
            catch (Exception ex)
            {
                Selector.Log.LogWarning("Cannot tell what the landing gear takes: " + ex.Message);
            }
            if (slowing == null) slowing = new Slowing(wing, 1.6f, 0.2f, 0.8f, 1.2f, 1.8f, 2.6f);
            handling = new Handling(wing, touch, p.verticalLanding, most > 0f ? mass / most : 1f, p.aircraftGLimit, p.turningRadius,
                nearest, style, slowing, Selector.Helicopter(plane), breaks, strip);
            if (other || reshaped)
                Selector.Log.LogInfo(string.Format(CultureInfo.InvariantCulture, "{0} at {1:0.0} t: listed to land at {2:0} m/s, flies level at 11.5 degrees at {3:0}, slows by {4:0.00} m/s2 there and {5:0.00} at 1.8 times that, wheels {6:0.00}, gear breaks at {7:0.0} m/s",
                    plane.definition.unitName, mass / 1000f, wing, slowing.SpeedFor(1f, 11.5f), slowing.At(wing), slowing.At(wing * 1.8f), slowing.Gear, breaks));
            if (other || reshaped || style != told)
            {
                told = style;
                Selector.Log.LogInfo(string.Format(CultureInfo.InvariantCulture, "{0}: {1:0} m/s, {2:0} round the turn at {3:0.0} g and {4:0.0} km, lined up {5:0.0} km out, {6:0.0} degrees down, {7:0} m/s over the threshold, down at {8:0.0} m/s",
                    style, handling.Cruise, handling.TurnSpeed, handling.TurnPull, handling.TurnRadius / 1000f, Join.LineUpDistance(handling.Nearest) / 1000f, handling.Glide, handling.Land, handling.Soft));
            }
            return handling;
        }

        private static Slowing Measure(Aircraft plane, AircraftParameters p, float wing)
        {
            // By way of the parts, which are not all below the aircraft in the scene while it flies.
            HashSet<Component> found = new HashSet<Component>();
            foreach (UnitPart part in plane.partLookup)
            {
                if (part == null || part.IsDetached()) continue;
                found.Add(part);
                Collect<Airbrake>(part, found);
                Collect<ControlSurface>(part, found);
                Collect<LandingGear>(part, found);
                Collect<Turbojet>(part, found);
                Collect<Turbofan>(part, found);
            }

            float brakes = 0f, idle = 0f, gear = 0f;
            Dictionary<AeroPart, float> stowed = new Dictionary<AeroPart, float>(); // drag with the wheels up, wherever they are now
            foreach (Component c in found)
            {
                if (c is Airbrake) brakes += (float)BrakeField.GetValue(c);
                else if (c is ControlSurface) brakes += (float)SplitDragField.GetValue(c) * Mathf.Max(0f, (float)SplitField.GetValue(c)); // halves that open like a book
                else if (c is LandingGear)
                {
                    AeroPart holds = GearPartField.GetValue(c) as AeroPart;
                    if (holds == null) continue;
                    stowed[holds] = (float)GearInField.GetValue(c);
                    gear += (float)GearOutField.GetValue(c) - (float)GearInField.GetValue(c);
                }
                else if (c is Turbojet)
                {
                    Turbojet jet = (Turbojet)c;
                    idle += jet.maxThrust * Idle(jet.GetMinRPM(), jet.GetMaxRPM());
                }
                else if (c is Turbofan)
                {
                    Turbofan fan = (Turbofan)c;
                    AnimationCurve curve = (AnimationCurve)FanSpeedField.GetValue(fan);
                    idle += fan.staticThrust * (curve != null && curve.length > 0 ? curve.Evaluate(wing * 1.3f) : 1f) * Idle(fan.GetMinRPM(), fan.GetMaxRPM());
                }
            }

            Dictionary<int, float[]> lift = new Dictionary<int, float[]>(), resist = new Dictionary<int, float[]>();
            List<AirPart> parts = new List<AirPart>();
            Quaternion level = Quaternion.Inverse(plane.transform.rotation);
            // Which way the parts point: as built for whatever is only being steered with, which is never still in flight, and as
            // they are now for wings that are folded or swept.
            Dictionary<string, AeroPart> built = new Dictionary<string, AeroPart>();
            GameObject plan = plane.definition != null ? plane.definition.unitPrefab : null;
            Quaternion planLevel = plan != null ? Quaternion.Inverse(plan.transform.rotation) : level;
            if (plan != null)
                foreach (AeroPart a in plan.GetComponentsInChildren<AeroPart>(true)) built[a.name] = built.ContainsKey(a.name) ? null : a; // only names there is one of
            foreach (Component c in found)
            {
                AeroPart a = c as AeroPart;
                if (a == null) continue;
                AirPart part = new AirPart();
                if (!stowed.TryGetValue(a, out part.Drag)) part.Drag = a.dragArea;
                part.Area = a.WingArea;
                part.Works = (float)WorksField.GetValue(a);
                AeroPart still;
                if (!built.TryGetValue(a.name, out still) || still == null || Vector3.Angle(planLevel * Normal(still).up, level * Normal(a).up) > Steered
                    || Vector3.Angle(planLevel * Normal(still).forward, level * Normal(a).forward) > Steered) still = a;
                Transform t = Normal(still);
                Vector3 up = (still == a ? level : planLevel) * t.up, nose = (still == a ? level : planLevel) * t.forward;
                part.LiftUp = up.y;
                part.LiftAhead = up.z;
                part.NoseUp = nose.y;
                part.NoseAhead = nose.z;
                int foil = (int)FoilField.GetValue(a);
                if (!lift.ContainsKey(foil))
                {
                    Airfoil shape = foil >= 0 && p.airfoils != null && foil < p.airfoils.Length ? p.airfoils[foil] : null;
                    // Without one the game treats it as a flat plate.
                    lift[foil] = AirPart.Chart(x => shape != null ? shape.liftCoef.Evaluate(x) : 1.8f * Mathf.Sin(5f * x));
                    resist[foil] = AirPart.Chart(x => shape != null ? shape.dragCoef.Evaluate(x) : 1.5f * (1f - Mathf.Cos(2f * x)) + 0.02f);
                }
                part.Lift = lift[foil];
                part.Resist = resist[foil];
                parts.Add(part);
            }
            return parts.Count == 0 ? null : Slowing.Measure(parts, brakes, idle, gear, mass, wing);
        }

        private static Aircraft asked;
        private static bool swivels;

        internal static bool WheelsTurnNozzle(Aircraft plane)
        {
            if (plane == asked) return swivels;
            asked = plane;
            swivels = false;
            foreach (UnitPart part in plane.partLookup) if (part != null && part.GetComponentInChildren<SwivelDuctSystem>(true) != null) swivels = true;
            return swivels;
        }

        private const float Steered = 25f; // degrees, more than control surfaces move

        private static Transform Normal(AeroPart a)
        {
            return a.LiftNormal != null ? a.LiftNormal : a.transform;
        }

        // Wing area as seen from above. Aircraft with folding wings start with them up and spread them in the first seconds.
        private static float Spread(Aircraft plane)
        {
            float area = 0f;
            foreach (UnitPart part in plane.partLookup)
            {
                AeroPart a = part as AeroPart;
                if (a != null && !a.IsDetached()) area += a.WingArea * Mathf.Abs(Vector3.Dot(Normal(a).up, plane.transform.up));
            }
            return area;
        }

        private static void Collect<T>(UnitPart part, HashSet<Component> found) where T : Component
        {
            foreach (T c in part.GetComponentsInChildren<T>(true)) found.Add(c);
        }

        // Share of full thrust with the throttle closed.
        private static float Idle(float least, float most)
        {
            return most > least ? 0.15f * least / (most - least) : 0f;
        }
    }
}

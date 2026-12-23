using System;
using System.Collections.Generic;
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
        private static float mass, nearest;
        private static ApproachStyle style;
        private static bool failed;

        internal static Handling Of(Aircraft plane)
        {
            float now = plane.GetMass();
            bool other = plane != measured;
            // Burning fuel changes little; dropping bombs or losing a wing does.
            if (!other && handling != null && Mathf.Abs(now - mass) < mass * 0.01f && nearest == Selector.FixDistance.Value && style == Selector.Style.Value) return handling;
            measured = plane;
            mass = now;
            nearest = Selector.FixDistance.Value;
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
            if (slowing == null) slowing = new Slowing(wing, 1.6f, 0.2f, 0.8f, 1.2f, 1.8f, 2.6f);
            handling = new Handling(wing, touch, p.verticalLanding, most > 0f ? mass / most : 1f, p.aircraftGLimit, p.turningRadius,
                nearest, style == ApproachStyle.Aggressive, slowing, Selector.Helicopter(plane));
            if (other)
                Selector.Log.LogInfo(string.Format("{0} at {1:0.0} t: lands at {2:0} m/s, slows by {3:0.00} m/s2 there, {4:0.00} at 1.4 and {5:0.00} at 1.8 times that, wheels {6:0.00}, wing holds {7:0.0} g. Onto final at {8:0} m/s and {9:0} degrees, {10:0.0} km round.",
                    plane.definition.unitName, mass / 1000f, wing, slowing.At(wing), slowing.At(wing * 1.4f), slowing.At(wing * 1.8f), slowing.Gear, slowing.Load,
                    handling.TurnSpeed, handling.Bank(handling.TurnSpeed), handling.TurnRadius / 1000f));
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
            foreach (Component c in found)
            {
                AeroPart a = c as AeroPart;
                if (a == null) continue;
                AirPart part = new AirPart();
                if (!stowed.TryGetValue(a, out part.Drag)) part.Drag = a.dragArea;
                part.Area = a.WingArea;
                part.Works = (float)WorksField.GetValue(a);
                Transform t = a.LiftNormal != null ? a.LiftNormal : a.transform;
                Vector3 up = level * t.up, nose = level * t.forward;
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

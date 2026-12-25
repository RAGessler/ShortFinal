using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace ShortFinal
{
    // How hard this aircraft may touch down, as heavy as it is now. In the game every leg is a spring with a damper, and it
    // breaks when it is squeezed further than it allows. From Autoland's Gear.cs, checked there with 136 touchdowns.
    internal static class Legs
    {
        private static readonly FieldInfo Spring = LandingHud.Find(typeof(LandingGear), "springRate");
        private static readonly FieldInfo Damper = LandingHud.Find(typeof(LandingGear), "dampingRate");
        private static readonly FieldInfo Most = LandingHud.Find(typeof(LandingGear), "maxCompression");
        private static readonly FieldInfo Travel = LandingHud.Find(typeof(LandingGear), "suspensionTravel");
        private static readonly FieldInfo Cast = LandingHud.Find(typeof(LandingGear), "castPoint");

        // The sink rate in m/s at which the weakest main leg would just break, coming down level. 0 when it cannot tell.
        internal static float Breaks(Aircraft plane)
        {
            HashSet<LandingGear> found = new HashSet<LandingGear>(plane.GetComponentsInChildren<LandingGear>(true));
            foreach (UnitPart part in plane.partLookup)
                if (part != null && !part.IsDetached())
                    foreach (LandingGear g in part.GetComponentsInChildren<LandingGear>(true)) found.Add(g);
            // The nose leg is the one well ahead of the others. What is left comes down first and carries it.
            float front = float.MinValue, back = float.MaxValue;
            foreach (LandingGear g in found)
            {
                front = Mathf.Max(front, At(plane, g));
                back = Mathf.Min(back, At(plane, g));
            }
            float split = front - back < 1f ? float.MaxValue : (front + back) * 0.5f;
            int legs = 0;
            foreach (LandingGear g in found) if (At(plane, g) < split) legs++;
            bool tail = legs == 1 && found.Count >= 3; // a tail wheel: there the ones in front take it
            if (tail) legs = found.Count - 1;
            if (legs < 2) return 0f;
            float least = float.MaxValue, share = plane.GetMass() / legs;
            foreach (LandingGear g in found)
            {
                if (At(plane, g) >= split != tail) continue;
                float spring = (float)Spring.GetValue(g), damper = (float)Damper.GetValue(g), most = Mathf.Min((float)Most.GetValue(g), (float)Travel.GetValue(g));
                if (spring <= 0f || most <= 0f) return 0f;
                float low = 0f, high = 15f;
                for (int i = 0; i < 12; i++)
                {
                    float sink = (low + high) * 0.5f;
                    if (Squeeze(sink, share, spring, damper) > most) high = sink;
                    else low = sink;
                }
                least = Mathf.Min(least, low);
            }
            return least;
        }

        private static float At(Aircraft plane, LandingGear g)
        {
            Transform t = (Transform)Cast.GetValue(g);
            return Vector3.Dot((t != null ? t : g.transform).position - plane.transform.position, plane.transform.forward);
        }

        // How far a leg is pushed in, hitting at this speed with so many kg on it and the wing still holding up two thirds.
        private static float Squeeze(float sink, float mass, float spring, float damper)
        {
            const float dt = 0.004f;
            float x = 0f, most = 0f;
            for (int i = 0; i < 400 && sink > 0f; i++)
            {
                sink += (9.81f * 0.35f - Mathf.Max(0f, spring * x + damper * sink) / mass) * dt;
                x += sink * dt;
                most = Mathf.Max(most, x);
            }
            return most;
        }
    }
}

using System;

namespace ApproachGuide
{
    // Pure geometry, no Unity types, so it can be tested outside the game.
    // Frame: along = metres still to fly to the touchdown point (negative once past it),
    // right = metres right of the centreline as seen by a pilot on approach.
    public static class Guidance
    {
        public static float Wrap360(float deg)
        {
            deg %= 360f;
            return deg < 0f ? deg + 360f : deg;
        }

        // Compass bearing of a world-space offset (x = east, z = north).
        public static float Bearing(float x, float z)
        {
            return Wrap360((float)(Math.Atan2(x, z) * 180.0 / Math.PI));
        }

        // Signed turn from 'from' to 'to'; positive = turn right.
        public static float Turn(float from, float to)
        {
            float d = Wrap360(to - from);
            return d > 180f ? d - 360f : d;
        }

        public static float PathHeight(float along, float glideDeg)
        {
            return Math.Max(0f, along) * (float)Math.Tan(glideDeg * Math.PI / 180.0);
        }

        // True when the aircraft should fly to the approach fix first instead of
        // trying to capture the centreline from where it is.
        public static bool NeedsFix(float along, float right)
        {
            if (Math.Abs(right) < 60f && along > -1500f) return false; // lined up or rolling out
            return along < 300f || Math.Abs(right) > along * 0.7f;
        }

        // Heading that captures and then holds the centreline.
        public static float InterceptHeading(float course, float along, float right)
        {
            float lead = Math.Max(300f, Math.Max(0f, along) * 0.35f);
            float cut = (float)(Math.Atan2(right, lead) * 180.0 / Math.PI);
            cut = Math.Max(-45f, Math.Min(45f, cut));
            return Wrap360(course - cut);
        }

        // Touchdown speed for the current weight, by the same rules as the game's AI pilots.
        // Zero when the aircraft has no figure to give.
        public static float LandingSpeed(float normal, float vectored, bool vertical, float mass, float maxMass)
        {
            double load = maxMass > 0f && mass > 0f ? mass / maxMass : 1.0;
            return vertical ? vectored * (float)(load * load) : normal * (float)Math.Sqrt(load);
        }

        // Needle position in -1..1 for an angular error, with a minimum width in metres
        // so the needle does not become twitchy close to the ground.
        public static float Needle(float error, float along, float fullScaleDeg, float minMetres)
        {
            float full = Math.Max(minMetres, Math.Abs(along) * (float)Math.Tan(fullScaleDeg * Math.PI / 180.0));
            return Math.Max(-1f, Math.Min(1f, error / full));
        }
    }
}

using System;

namespace ShortFinal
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

        // Near a half turn either way round is as good, so keep to the side already shown instead of flipping.
        public static float HoldSide(float turn, float last)
        {
            if (Math.Abs(turn) < 120f || Math.Abs(last) < 60f || turn * last > 0f) return turn;
            return turn > 0f ? turn - 360f : turn + 360f;
        }

        public const float LevelHeight = 457.2f; // 1500 ft, as in the traffic pattern

        // Height to fly without a traffic pattern: level until the glide path comes down to meet you.
        public static float ApproachHeight(float along, float glideDeg, float level = LevelHeight)
        {
            return Math.Min(level, PathHeight(along, glideDeg));
        }

        // Metres or any other unit from a point to a line between two others.
        public static float ToLine(float px, float py, float ax, float ay, float bx, float by)
        {
            float dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
            float k = length > 0f ? Math.Max(0f, Math.Min(1f, ((px - ax) * dx + (py - ay) * dy) / length)) : 0f;
            dx = ax + dx * k - px;
            dy = ay + dy * k - py;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        // Sink rate to fly this high above the touchdown point: down the path, then easing off over the runway.
        // At a heavy transport's landing speed the path alone comes down hard enough to break its gear.
        // The ease is a straight line over the last few seconds' worth of height, so the pull is gentle and not all at the start.
        // soft: the sink rate to touch down with. ease: seconds' worth of height to get there in.
        public static float FlareSink(float path, float height, float soft = SoftSink, float ease = FlareTime)
        {
            if (path <= soft) return path;
            return soft + (path - soft) * Math.Max(0f, Math.Min(1f, height / FlareHeight(path, ease)));
        }

        private const float SoftSink = 1.5f, FlareTime = 2.5f;

        // Metres up to start it at. A little sooner still for a heavy aircraft on a glide path made steeper by hills.
        private static float FlareHeight(float path, float ease)
        {
            return (ease + 0.13f * Math.Max(0f, path - 5.4f)) * path;
        }

        // 0 before the flare, 1 for the second before it, 2 in it. Takes the last answer so a wobble doesn't switch it back.
        // Low but still well short of the runway is no flare: there the glide slope has to go on saying so.
        public static int FlareStage(int was, float path, float height, float along, float glideDeg, float soft = SoftSink, float ease = FlareTime)
        {
            float start = FlareHeight(path, ease);
            if (path <= soft || PathHeight(along, glideDeg) > start * 2f) return 0;
            if (height <= start * (was == 2 ? 1.5f : 1f)) return 2;
            return height <= start * (was > 0 ? 1.5f : 1f) + path ? 1 : 0;
        }

        // Where to put the flare diamond, -1 to 1: up when sinking too fast, so up means pull.
        public static float FlareNeedle(float path, float height, float sink, float soft = SoftSink, float ease = FlareTime)
        {
            return Math.Max(-1f, Math.Min(1f, (sink - FlareSink(path, height, soft, ease)) / Math.Max(1f, path * 0.5f)));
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

        // How far ahead to aim at the centreline: the one figure behind the heading marker, the centreline scale and the lead
        // circle, so that they cannot tell different things. Some seconds, more further out and for wide turns.
        public static float SteerLead(float along, float speed, float radius, float seconds = 5f)
        {
            along = Math.Max(0f, along);
            // Nor closer than is steady, which is less for a helicopter that comes in at a run.
            return Math.Max(Math.Min(300f, 40f + speed * 6f), Math.Max(speed * seconds, Math.Max(along * 0.2f, Math.Min(Math.Min(radius * 0.45f, speed * 12f), 300f + along * 0.3f))));
        }

        // Degrees we will have turned a moment from now, banked like this. The marker and the scale go by that: shown only what
        // has already happened, a pilot coming out of a hard turn is always late and weaves about the centreline.
        public static float Coming(float bank, float speed)
        {
            double rate = 9.81 * Math.Tan(Math.Max(-75f, Math.Min(75f, bank)) * Math.PI / 180.0) / Math.Max(20f, speed) * 180.0 / Math.PI;
            return Turned((float)rate, speed);
        }

        // The same from degrees a second.
        public static float Turned(float rate, float speed)
        {
            return rate * 0.8f * Math.Max(0f, Math.Min(1f, (speed - 20f) / 20f)); // not in a hover, where banking is sliding
        }

        // Way to go to get onto the centreline, relative to it.
        public static float Capture(float right, float lead)
        {
            return -(float)Math.Max(-45.0, Math.Min(45.0, Math.Atan2(right, lead) * 180.0 / Math.PI));
        }

        // Metres right of the centreline that going on like this leads to: nought exactly when the marker is centred.
        public static float Leads(float right, float track, float lead)
        {
            return right + lead * (float)Math.Tan(Math.Max(-60f, Math.Min(60f, track)) * Math.PI / 180.0);
        }

        // Touchdown speed for the current weight, by the same rules as the game's AI pilots.
        // Zero when the aircraft has no figure to give.
        public static float LandingSpeed(float normal, float vectored, bool vertical, float mass, float maxMass)
        {
            double load = maxMass > 0f && mass > 0f ? mass / maxMass : 1.0;
            return vertical ? vectored * (float)(load * load) : normal * (float)Math.Sqrt(load);
        }

        // Degrees between the way the nose points and the way we move over a deck that sails, by our own speed and that over the
        // deck, x and z of each. A deck built at an angle to its ship slides sideways under whoever just points at it.
        // Fades out for a hover beside it, where the way we move over it can be any.
        public static float Drift(float x, float z, float overX, float overZ)
        {
            double over = Math.Sqrt(overX * overX + overZ * overZ);
            return Turn(Bearing(x, z), Bearing(overX, overZ)) * (float)Math.Max(0.0, Math.Min(1.0, (over - 2.0) / 4.0));
        }

        // Light aircraft that land on their engines can be told to fly slower than the ship sails, and would never get there.
        public static float CatchUp(float speed, float sails)
        {
            return Math.Max(speed, sails + 10f);
        }

        // How far ahead the lead circle looks. The game's looks a tenth of the way, which close in is no time at all
        // and has you chasing it; five seconds is what a tenth comes to a few kilometres out.
        public static float LeadDistance(float along, float speed)
        {
            return Math.Max(Math.Abs(along) * 0.1f, speed * 5f);
        }

        // Climb per metre flown that brings you to the path that far ahead: the same path as the scales, carried on
        // beyond the touchdown point so that the circle doesn't close in on you. level: height flown until the path comes down.
        public static float LeadSlope(float along, float above, float lead, float glideDeg, float level)
        {
            float then = (along - lead) * (float)Math.Tan(glideDeg * Math.PI / 180.0);
            return (Math.Min(level, then) - above) / lead;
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

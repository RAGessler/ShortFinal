using System;

namespace ShortFinal
{
    // The way onto final without a traffic pattern: a turn this aircraft can fly at this weight and speed, ending on the
    // centreline far enough out to settle. Steering straight at a point on the centreline only works for something that
    // can turn on the spot: a loaded transport needs kilometres for it and goes through to the other side.
    // No Unity types. Frame as in Guidance, headings relative to the landing course.
    public sealed class Join
    {
        private const double Rad = Math.PI / 180.0;

        public bool Final;      // on or able to catch the centreline from here, else still lining up
        public float Steer;     // heading to fly
        public float Remaining; // metres still to fly to the touchdown point
        public float Out;       // where the turn onto final ends, metres before the touchdown point
        public float ToTurn;    // metres to where that turn starts, 0 in it, -1 when it is behind us
        public float Turning;   // degrees left of the turn before that
        private static readonly float[] Reach = { 1f, 1.25f, 1.5f, 2f, 2.5f }; // times the line-up distance
        private int way = -1;   // round which turns, see Path; -1 not chosen yet

        public void Reset()
        {
            Final = false;
            way = -1;
        }

        // The heavier and faster, the further out. nearest: the setting.
        public static float LineUpDistance(float nearest, float radius)
        {
            return Math.Max(Math.Max(500f, nearest), radius * 1.4f);
        }

        // fast: too fast to be landing from this far out.
        public void Fly(float along, float right, float heading, float speed, float radiusNow, float radius, float nearest, bool fast)
        {
            Out = LineUpDistance(nearest, radius);
            heading = Guidance.Turn(0f, heading);
            Final = OnFinal(along, right, heading, radiusNow, radius, fast);
            if (Final)
            {
                way = -1;
                Remaining = Math.Max(0f, along);
                ToTurn = Before(along, right, heading, radius);
                Steer = Intercept(along, right, Math.Min(radiusNow, radius));
                Turning = ToTurn > 0f ? Math.Abs(Guidance.Turn(heading, Steer)) : 0f;
                return;
            }

            // Of the ways to get there, a turn each way at both ends and joining nearer or further out, the shortest.
            // Planned afresh from wherever we are, so a turn flown wide or late only changes what is left.
            // Swap only for a clearly shorter one.
            float steer, toTurn, turning, best = Path(way, along, right, heading, speed, radiusNow, radius, out steer, out toTurn, out turning);
            float cost = best + Across(way, right, radius);
            for (int i = 0; i < 4 * Reach.Length; i++)
            {
                float other, before, round, length = Path(i, along, right, heading, speed, radiusNow, radius, out other, out before, out round), costs = length + Across(i, right, radius);
                if (costs >= cost - (way < 0 ? 0f : radius * 0.5f)) continue;
                way = i;
                cost = costs;
                best = length;
                steer = other;
                toTurn = before;
                turning = round;
            }
            if (way >= 0) Out *= Reach[way / 4];
            Steer = steer;
            Remaining = best;
            ToTurn = toTurn;
            Turning = turning;
        }

        private bool OnFinal(float along, float right, float heading, float radiusNow, float radius, bool fast)
        {
            // Over the runway or about to be: nothing may pull the pilot off it.
            if (Math.Abs(right) < 60f && along > -1500f && along < 1500f && Math.Abs(heading) < (Final ? 90f : 45f)) return true;
            if (Final ? along < 300f || Math.Abs(right) > along : Guidance.NeedsFix(along, right)) return false; // some slack once on it
            if (Math.Abs(heading) > (Final ? 120f : 100f)) return false; // pointing away: that is a turn onto final
            // No cutting in close to the line-up point or ahead of it when there is no slowing down in time from there.
            if (!Final && fast && along < Out * 1.5f && Math.Abs(heading) > 30f) return false;
            if (!Final && !CanCatch(along, right, heading, radiusNow, radius, Out * 0.45f, 0.06f)) return false;
            // Already on it: only give up when it is clearly lost, not for a wobble.
            return (Final && Math.Abs(right) < Math.Max(150f, along * 0.18f) && Math.Abs(heading) < 60f)
                || CanCatch(along, right, heading, radiusNow, radius, Out * 0.25f, 0.15f);
        }

        // On the way to the centreline: metres until it takes a turn to follow it.
        private static float Before(float along, float right, float heading, float radius)
        {
            if (Math.Abs(heading) < 15f && Math.Abs(right) < Math.Max(150f, along * 0.05f)) return -1f; // on it
            if (heading * right > 0f) return 0f; // going away from it
            double angle = Math.Abs(heading) * Rad;
            return (float)Math.Max(0.0, (Math.Abs(right) - radius * (1.0 - Math.Cos(angle))) / Math.Max(0.25, Math.Sin(angle)));
        }

        // Heading that captures and then holds the centreline, no sharper than the aircraft can follow.
        private static float Intercept(float along, float right, float radius)
        {
            // Close in there is little left to correct, so it can be done sooner whatever the radius.
            float near = 300f + Math.Max(0f, along) * 0.3f;
            float lead = Math.Max(300f, Math.Max(Math.Min(radius * 0.4f, near), along * 0.35f));
            return -(float)Math.Max(-45.0, Math.Min(45.0, Math.Atan2(right, lead) / Rad));
        }

        // Flies the intercept from here on, turning as this aircraft does. Is it near enough the centreline by then?
        // within: metres off for every metre still to go, which is what is left to correct it in.
        private static bool CanCatch(float along, float right, float heading, float radiusNow, float radius, float by, float within)
        {
            float step = Math.Max(100f, radiusNow / 40f), most = (float)(step / radiusNow / Rad);
            for (int i = 0; i < 600 && along > by; i++)
            {
                float turn = Guidance.Turn(heading, Intercept(along, right, radius));
                heading += Math.Max(-most, Math.Min(most, turn));
                along -= step * (float)Math.Cos(heading * Rad);
                right += step * (float)Math.Sin(heading * Rad);
            }
            return along <= by && Math.Abs(right) < by * within && Math.Abs(Guidance.Turn(0f, heading)) < 12f;
        }

        // Being sent over to the other side of the runway and back has to be worth it.
        private static float Across(int way, float right, float radius)
        {
            return (way & 2) != 0 == right > 0f || Math.Abs(right) < radius ? 0f : radius * 1.5f;
        }

        // A turn, a straight and a turn that ends on the centreline at Out, along it. Bit 0 of way: first turn to the right,
        // bit 1: last turn to the right, the rest: Reach. Returns the metres to the touchdown point and the heading to show for it.
        private float Path(int way, float along, float right, float heading, float speed, float radiusNow, float radius, out float steer, out float toTurn, out float turning)
        {
            steer = toTurn = turning = 0f;
            if (way < 0) return float.MaxValue;
            int first = (way & 1) != 0 ? 1 : -1, last = (way & 2) != 0 ? 1 : -1;
            float join = Out * Reach[way / 4];
            if (first == last)
            {
                double midX = along - join + last * radius * Math.Sin(heading * Rad), midY = last * radius * (1.0 - Math.Cos(heading * Rad)) - right;
                double off = Math.Sqrt(midX * midX + midY * midY);
                if (off < radius * 0.5)
                {
                    // As good as on the last turn already, early or late: follow its circle from where we are.
                    double toX = along - join, toY = last * radius - right;
                    double wide = Math.Sqrt(toX * toX + toY * toY) / radius - 1.0, round = Math.Atan2(toY, toX) / Rad - last * 90.0, rest = Arc(-last * round);
                    steer = Guidance.Turn(0f, (float)(round + last * Math.Min(rest, speed * 3.0 / radius / Rad + 60.0 * wide)));
                    return (float)(rest * Rad * radius + off) + join;
                }
            }
            // Between the middles of the two circles. x: the way we land, y: to the right.
            double x = along - join + first * radiusNow * Math.Sin(heading * Rad);
            double y = last * radius - right - first * radiusNow * Math.Cos(heading * Rad);
            double apart = Math.Sqrt(x * x + y * y), offset = first * radiusNow - last * radius;
            if (apart <= Math.Abs(offset)) return float.MaxValue; // no straight line from one onto the other
            double straight = Math.Sqrt(apart * apart - offset * offset);
            double course = (Math.Atan2(y, x) + Math.Asin(offset / apart)) / Rad;
            float turnIn = Arc(first * (course - heading)), turnOut = Arc(-last * course);
            double a = turnIn * Rad * radiusNow, b = turnOut * Rad * radius;

            // The end of the first turn, or on the straight and the last turn a few seconds ahead: about what it takes to
            // see the marker move and roll in.
            double look = speed * 3.0;
            if (first != last || straight > radius) look = Math.Max(look, a); // else it is all one turn
            if (look < a) steer = heading + first * (float)(look / radiusNow / Rad);
            else if (look <= a + straight) steer = heading + first * Math.Min(170f, turnIn);
            else steer = (float)(course + last * Math.Min(turnOut, (look - a - straight) / radius / Rad));
            steer = Guidance.Turn(0f, steer);
            toTurn = (float)(a + straight);
            turning = turnIn;
            return (float)(a + straight + b) + join;
        }

        // Degrees round in the direction of the turn. A hair short of all the way round is none at all.
        private static float Arc(double deg)
        {
            float d = Guidance.Wrap360((float)deg);
            return d > 359f ? 0f : d;
        }
    }
}

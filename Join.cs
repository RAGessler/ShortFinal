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
        private static readonly float[] Reach = { 1f, 1.25f, 1.5f, 2f, 2.5f, 3.5f, 5f }; // times the line-up distance
        private const int Usual = 5; // of those, the rest only when hills are in the way of all of them
        private int way = -1;   // round which turns, see Path; -1 not chosen yet

        // Hills, when there is a Relief to ask: what each way costs for them, looked up now and then.
        private readonly float[] fee = new float[4 * Reach.Length];
        private bool hilly;     // no usual way is free of them
        private readonly float[] pointAlong = new float[MostPoints], pointRight = new float[MostPoints];
        private const int MostPoints = 160;
        private const float Spacing = 300f; // metres between points looked at, at least
        public float Need = float.MinValue; // lowest height to fly now for what is ahead, above the touchdown point
        public float Short;     // metres that climbing as we can would leave us too low by

        // The way Path worked out last.
        private bool round;     // all one turn, its middle abeam the line-up point
        private double startAlong, startRight, startHeading, startRadius, firstTurn, straightOn, straightCourse, lastRadius, lastTurn, joinAt;
        private int firstSide, lastSide;

        public void Reset()
        {
            Final = false;
            way = -1;
            Array.Clear(fee, 0, fee.Length);
            hilly = false;
            Need = float.MinValue;
            Short = 0f;
        }

        // The heavier and faster, the further out. nearest: the setting.
        public static float LineUpDistance(float nearest, float radius)
        {
            return Math.Max(Math.Max(500f, nearest), radius * 1.4f);
        }

        // fast: too fast to be landing from this far out. relief: what the ground is like, null for flat. above: our height.
        // look: time to look at the ground again.
        public void Fly(float along, float right, float heading, float speed, float radiusNow, float radius, float nearest, bool fast,
            Relief relief = null, float above = 0f, bool look = false)
        {
            Out = LineUpDistance(nearest, radius);
            heading = Guidance.Turn(0f, heading);
            bool was = Final;
            Final = OnFinal(along, right, heading, radiusNow, radius, fast);
            if (relief == null)
            {
                Need = float.MinValue;
                Short = 0f;
                hilly = false;
                if (look) Array.Clear(fee, 0, fee.Length);
            }
            else if (Final && (look || !was))
            {
                Catch(along, right, heading, radiusNow, Math.Min(radiusNow, radius), speed, relief, above);
                // Not straight across a hill to the centreline, if that leaves no room to come down from it.
                if (!was && along > 1500f && relief.Short + relief.Over > 30f) Final = false;
            }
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
            // Swap only for a clearly shorter one. Climbing over hills, and being too high after them, counts as extra distance.
            if (relief != null && (look || way < 0)) Survey(along, right, heading, speed, radiusNow, radius, relief, above);
            int last = way;
            float unused, steer, toTurn, turning, best = Path(way, along, right, heading, speed, radiusNow, radius, out steer, out toTurn, out turning);
            float cost = best + Across(way, right, radius) + (way < 0 ? 0f : fee[way]);
            for (int i = 0; i < 4 * (hilly ? Reach.Length : Usual); i++)
            {
                float other, before, round, length = Path(i, along, right, heading, speed, radiusNow, radius, out other, out before, out round), costs = length + Across(i, right, radius) + fee[i];
                if (costs >= cost - (way < 0 ? 0f : radius * 0.5f)) continue;
                way = i;
                cost = costs;
                best = length;
                steer = other;
                toTurn = before;
                turning = round;
            }
            if (relief != null && way >= 0 && (look || way != last) && Path(way, along, right, heading, speed, radiusNow, radius, out unused, out unused, out unused) < float.MaxValue)
            {
                Weigh(best - Out * Reach[way / 4], Out * Reach[way / 4], speed, relief, above);
                Need = relief.Need;
                Short = relief.Short;
            }
            if (way >= 0) Out *= Reach[way / 4];
            Steer = steer;
            Remaining = best;
            ToTurn = toTurn;
            Turning = turning;
        }

        // Looks at the ground along every way there is.
        private void Survey(float along, float right, float heading, float speed, float radiusNow, float radius, Relief relief, float above)
        {
            float least = float.MaxValue;
            for (int i = 0; i < fee.Length; i++)
            {
                fee[i] = 0f;
                float join = Out * Reach[i / 4], steer, toTurn, turning;
                if (i == 4 * Usual)
                {
                    hilly = least > 0f;
                    if (!hilly) break;
                }
                if (i >= 4 * Usual && join > 15000f) { fee[i] = 1e9f; continue; }
                float length = Path(i, along, right, heading, speed, radiusNow, radius, out steer, out toTurn, out turning);
                if (length == float.MaxValue) continue;
                Weigh(length - join, join, speed, relief, above);
                fee[i] = relief.Cost();
                least = Math.Min(least, fee[i]);
                if (relief.Slopes == null) continue;
                // A steeper glide path is only worth a small detour, one that isn't enough a long one.
                fee[i] += (relief.Slopes.Glide(join) - relief.Slopes.Normal) * 1500f + (relief.Slopes.Blocked(join) ? 30000f : 0f);
            }
        }

        // The way Path worked out last, length metres to the line-up point.
        private void Weigh(float length, float join, float speed, Relief relief, float above)
        {
            float step = Math.Max(Spacing, length / (MostPoints - 2));
            int count = Math.Max(1, (int)(length / step) + 1);
            for (int i = 0; i < count; i++) Point(length - (count - 1 - i) * step, length, out pointAlong[i], out pointRight[i]);
            relief.Weigh(pointAlong, pointRight, count, step, above, relief.Path(join), speed * 15f, false);
        }

        // Where that way is after so many metres.
        private void Point(double done, double length, out float along, out float right)
        {
            double a = firstTurn * startRadius, x = startAlong, y = startRight, h = startHeading;
            if (!round)
            {
                double part = Math.Max(0.0, Math.Min(done, a)) / startRadius;
                x -= startRadius * firstSide * (Math.Sin(h + firstSide * part) - Math.Sin(h));
                y += startRadius * firstSide * (Math.Cos(h) - Math.Cos(h + firstSide * part));
                if (done > a)
                {
                    double on = Math.Min(done - a, straightOn);
                    x -= on * Math.Cos(straightCourse);
                    y += on * Math.Sin(straightCourse);
                }
            }
            if (round || done > a + straightOn)
            {
                // Seen from the line-up point, that much of the last turn is left.
                double left = Math.Max(0.0, Math.Min(lastTurn, (length - done) / lastRadius)), offX = 0.0, offY = 0.0;
                if (round) // we are somewhere beside that circle and close in on it on the way round
                {
                    double rest = 1.0 - Math.Max(0.0, Math.Min(1.0, done / Math.Max(1.0, length)));
                    offX = (startAlong - joinAt - lastRadius * Math.Sin(lastTurn)) * rest;
                    offY = (startRight - lastSide * lastRadius * (1.0 - Math.Cos(lastTurn))) * rest;
                }
                x = joinAt + lastRadius * Math.Sin(left) + offX;
                y = lastSide * lastRadius * (1.0 - Math.Cos(left)) + offY;
            }
            along = (float)x;
            right = (float)y;
        }

        // The ground along the intercept from here, as CanCatch flies it, and then down the centreline.
        private void Catch(float along, float right, float heading, float radiusNow, float radius, float speed, Relief relief, float above)
        {
            const int split = 3;
            float step = Spacing / split, most = (float)(step / radiusNow / Rad);
            int count = 0;
            for (int i = 0; count < MostPoints; i++)
            {
                if (i % split == 0)
                {
                    pointAlong[count] = along;
                    pointRight[count++] = right;
                    if (along < 1500f || (relief.Slopes != null && along <= Slopes.Range && Math.Abs(right) < Relief.Beside(along) && Math.Abs(heading) < 20f)) break;
                }
                heading += Math.Max(-most, Math.Min(most, Guidance.Turn(heading, Intercept(along, right, radius))));
                along -= step * (float)Math.Cos(heading * Rad);
                right += step * (float)Math.Sin(heading * Rad);
            }
            relief.Weigh(pointAlong, pointRight, count, Spacing, above, relief.Path(along), speed * 15f, true);
            Need = relief.Need;
            Short = relief.Short;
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
                    this.round = true;
                    // As good as on the last turn already, early or late: follow its circle from where we are.
                    double toX = along - join, toY = last * radius - right;
                    double wide = Math.Sqrt(toX * toX + toY * toY) / radius - 1.0, bearing = Math.Atan2(toY, toX) / Rad - last * 90.0, rest = Arc(-last * bearing);
                    steer = Guidance.Turn(0f, (float)(bearing + last * Math.Min(rest, speed * 3.0 / radius / Rad + 60.0 * wide)));
                    startAlong = along;
                    startRight = right;
                    lastTurn = rest * Rad;
                    lastRadius = radius;
                    lastSide = last;
                    joinAt = join;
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
            round = false;
            startAlong = along;
            startRight = right;
            startHeading = heading * Rad;
            startRadius = radiusNow;
            firstTurn = turnIn * Rad;
            firstSide = first;
            straightOn = straight;
            straightCourse = course * Rad;
            lastTurn = turnOut * Rad;
            lastRadius = radius;
            lastSide = last;
            joinAt = join;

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

using System;

namespace ShortFinal
{
    public enum Leg { None, Entry, StraightIn, Upwind, Crosswind, Downwind, Base, Final }

    // Steering and heights round the traffic pattern that NO Map Overhaul draws for its targeted runway.
    // No Unity types, so whole approaches can be flown in the tests.
    // The pattern's shape and the choice of way in follow NO Map Overhaul's ApproachPattern and
    // ApproachGuidance (MIT, (c) 2026 Aanish Bhirud), so the compass agrees with the lines on its map.
    // Headings are relative to the landing course: 0 = landing, positive = to the right of it.
    public sealed class Circuit
    {
        private const double Rad = Math.PI / 180.0;
        private const float LineUp = 3f * 1852f;    // a straight-in lines up at least this far out
        private const float PatternHeight = 457.2f; // 1500 ft

        // Shape, in metres.
        public bool Left;
        public float Offset;   // centreline to downwind
        public float Upwind;   // past the far end
        public float Beside;   // upwind leg to centreline
        public float Stagger;  // extra final for a later slot
        public float Length;   // runway
        public float Zone;     // threshold to touchdown point
        public float Radius;   // smallest turn to allow for
        public float Slope = 0.06f; // of the glide path, metres down per metre flown; the game's own unless hills ask for more

        // Where we are and what to fly.
        public Leg Leg;
        public float Steer;    // heading to fly
        public float Seconds = 5f; // the least of the next one, from Handling
        public float Lead;     // on final: metres ahead to aim at the centreline
        public float Cross;    // metres right of the leg's line, as flown
        public float Height;   // to fly, above the touchdown point
        public bool Descending;
        public float Remaining; // metres still to fly to the touchdown point
        public float ToX, ToY; // on an entry, the point flown to: metres before the threshold, metres to the pattern side

        // The way ahead as corners, each a distance before the threshold and to the pattern side, with the leg that
        // starts there. We steer at a point that slides along it, always at least one turn radius away, so the
        // heading to fly never jumps from one leg's to the next.
        private readonly float[] cornerX = new float[7], cornerY = new float[7];
        private readonly Leg[] legFrom = new Leg[7];
        private int corners, at;      // the point is on the line from corner 'at' to the next one,
        private float past;           // this far along it
        private float inX, inY;       // direction the first corner is flown to from
        private bool following;

        // The legs with a line and a height worth showing on the scales. Final has its own, finer ones.
        public bool OnPattern { get { return Leg == Leg.Crosswind || Leg == Leg.Downwind || Leg == Leg.Base; } }

        // along, right: as in Guidance. heading: relative to the landing course. speed: over the ground, m/s.
        public void Fly(float along, float right, float heading, float speed)
        {
            int k = Left ? -1 : 1;
            float side = k * right, before = along - Zone;
            float toLanding = (float)Math.Cos(heading * Rad), toSide = k * (float)Math.Sin(heading * Rad);
            // Start each turn about one turn radius early, at 45 degrees of bank.
            float lead = Math.Min(Math.Max(speed * speed / 9.81f, Radius), Offset * 0.5f);

            float aimX, aimY;
            Follow(along, right, side, before, toLanding, toSide, lead, out aimX, out aimY);

            float final = Offset + Stagger, last = final + Zone;
            float level = Math.Max(PatternHeight, Slope * last), remaining;
            Cross = 0f;
            switch (Leg)
            {
                case Leg.Upwind:
                    Cross = right + k * Beside;
                    remaining = float.MaxValue;
                    break;
                case Leg.Downwind:
                    Cross = k * Offset - right;
                    remaining = Math.Max(0f, final - before) + Offset + last;
                    break;
                case Leg.Base:
                    Cross = -k * (before - final);
                    remaining = Math.Max(0f, side) + last;
                    break;
                case Leg.Final:
                    Cross = right;
                    remaining = Math.Max(0f, along);
                    level = float.MaxValue; // a long final keeps to the slope all the way out
                    break;
                default:
                    remaining = float.MaxValue;
                    break;
            }
            Remaining = remaining;
            if (following) Steer = (float)(Math.Atan2(k * (aimY - side), before - aimX) / Rad);
            else
            {
                Lead = Guidance.SteerLead(along, speed, lead, Seconds);
                Steer = Guidance.Capture(right, Lead);
            }
            Descending = Slope * remaining < level;
            Height = Descending ? Slope * remaining : level;
            if (Leg == Leg.StraightIn) Height = Slope * (ToX + Zone); // where it joins final, on the glide path
        }

        // The way ahead to the turn onto final as points a step apart, in the frame of Guidance. For looking at the ground there.
        public int Ahead(float along, float right, float step, float[] pointAlong, float[] pointRight)
        {
            int k = Left ? -1 : 1, count = 0;
            float x = along - Zone, y = k * right, left = 0f;
            pointAlong[count] = along;
            pointRight[count++] = right;
            if (!following) return count;
            for (int i = at; i < corners - 1; i++) // the last corner is only there to give final a direction
            {
                float toX = cornerX[i], toY = cornerY[i];
                if (i == at && past > 0f) // already sliding along this one
                {
                    float dx0 = cornerX[i + 1] - toX, dy0 = cornerY[i + 1] - toY, all = Math.Max(1f, (float)Math.Sqrt(dx0 * dx0 + dy0 * dy0));
                    toX += dx0 * past / all;
                    toY += dy0 * past / all;
                }
                float dx = toX - x, dy = toY - y, length = (float)Math.Sqrt(dx * dx + dy * dy);
                for (float done = step - left; done <= length && count < pointAlong.Length; done += step)
                {
                    pointAlong[count] = x + dx * done / length + Zone;
                    pointRight[count++] = k * (y + dy * done / length);
                }
                left = (left + length) % step;
                x = toX;
                y = toY;
            }
            return count;
        }

        private void Follow(float along, float right, float side, float before, float toLanding, float toSide, float lead,
            out float aimX, out float aimY)
        {
            float margin = Offset * 0.5f;
            aimX = aimY = 0f;

            // Over the runway or about to be: nothing may pull the pilot off it.
            bool plan = Leg == Leg.None || (!following && Leg != Leg.Final), onRunway = Math.Abs(right) < 60f && along > -1500f && along < 1500f && toLanding > 0.5f;
            if (onRunway) { Leg = Leg.Final; following = false; return; }

            if (!plan && !following) // settled on final
            {
                bool wide = Math.Abs(side) > margin && Math.Abs(side) > before * (float)Math.Tan(30.0 * Rad);
                if (before > 0f && !wide && toLanding > -0.2f && (along > 1500f || !Guidance.NeedsFix(along, right))) return;
                plan = true;
            }
            else if (!plan)
            {
                // Turning in early is fine as long as the centreline can be caught from there.
                if ((Leg == Leg.Downwind || Leg == Leg.Base) && before > 0f && toLanding > 0.5f && !Guidance.NeedsFix(along, right))
                {
                    Leg = Leg.Final;
                    following = false;
                    return;
                }
                bool away = (cornerX[0] - before) * -toLanding + (cornerY[0] - side) * toSide < 0f;
                if (at == 0 && past == 0f && (Leg == Leg.Entry || Leg == Leg.StraightIn))
                {
                    // Still on the way in, where the map keeps choosing by position, so we do too.
                    float wasX = ToX, wasY = ToY;
                    Leg was = Leg, now = Choose(along, right, side, before, toLanding, toSide, lead);
                    bool other = Math.Abs(ToX - wasX) + Math.Abs(ToY - wasY) > 1f;
                    bool next = other && Math.Abs(ToX - cornerX[1]) + Math.Abs(ToY - cornerY[1]) < 1f; // coming up anyway
                    bool joining = now == Leg.Entry || now == Leg.StraightIn;
                    // Do not swap sides over and over while flying along the runway's own line.
                    bool same = joining && other && now == Leg.Entry && was == Leg.Entry && Math.Abs(side) < 500f;
                    if (joining ? other && !next && !same : away)
                    {
                        Leg = now;
                        Plan(side, before, lead);
                    }
                    else
                    {
                        ToX = wasX;
                        ToY = wasY;
                    }
                }
                else plan = Distance(before, side) > lead + 3f * margin; // gone somewhere else
            }
            if (plan)
            {
                Leg = Choose(along, right, side, before, toLanding, toSide, lead);
                if (Leg == Leg.Final) { following = false; return; }
                Plan(side, before, lead);
            }

            // Slide the point on until it is far enough ahead again.
            while (at < corners - 1)
            {
                float dx = cornerX[at + 1] - cornerX[at], dy = cornerY[at + 1] - cornerY[at];
                float length = (float)Math.Sqrt(dx * dx + dy * dy);
                dx /= Math.Max(1f, length);
                dy /= Math.Max(1f, length);
                aimX = cornerX[at] + dx * past;
                aimY = cornerY[at] + dy * past;
                bool first = at == 0 && past == 0f;
                bool behind = (aimX - before) * (first ? inX : dx) + (aimY - side) * (first ? inY : dy) < 0f;
                if (!behind && Distance(before, side) >= lead) break;
                past += 20f;
                if (past >= length)
                {
                    at++;
                    past = 0.001f;
                }
            }
            Leg = at == 0 && past == 0f && Leg != Leg.None ? Leg : legFrom[Math.Min(at, corners - 2)];
            // Nearly on the centreline: from here the finer steering of final takes over, at the same heading.
            if (Leg == Leg.Final && Math.Abs(side) < lead * 0.45f) following = false;
        }

        private float Distance(float before, float side)
        {
            float dx = 0f, dy = 0f;
            if (at < corners - 1)
            {
                dx = cornerX[at + 1] - cornerX[at];
                dy = cornerY[at + 1] - cornerY[at];
                float length = Math.Max(1f, (float)Math.Sqrt(dx * dx + dy * dy));
                dx *= past / length;
                dy *= past / length;
            }
            dx += cornerX[at] - before;
            dy += cornerY[at] - side;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private void Corner(float x, float y, Leg from)
        {
            cornerX[corners] = x;
            cornerY[corners] = y;
            legFrom[corners++] = from;
        }

        // Lays out the rest of the way from the leg we are on.
        private void Plan(float side, float before, float lead)
        {
            float final = Offset + Stagger, end = -Length - Upwind;
            corners = at = 0;
            past = 0f;
            following = true;
            switch (Leg)
            {
                case Leg.StraightIn:
                    Corner(ToX, ToY, Leg.Final);
                    break;
                case Leg.Entry:
                    bool join = ToY == Offset; // already past the first of its two points
                    if (!join) Corner(ToX, ToY, Leg.Entry);
                    Corner(-Length * 0.5f, Offset, Leg.Downwind);
                    break;
                case Leg.Upwind:
                    Corner(before, -Beside, Leg.Upwind);
                    Corner(end, -Beside, Leg.Crosswind);
                    Corner(end, Offset, Leg.Downwind);
                    break;
                case Leg.Crosswind: // straight across from here
                    Corner(before, Math.Min(side, Offset - 1f), Leg.Crosswind);
                    Corner(before, Offset, Leg.Downwind);
                    break;
                case Leg.Downwind:
                    Corner(Math.Min(before, final - 1f), Offset, Leg.Downwind);
                    break;
                case Leg.Base:
                    Corner(final, Math.Max(side, 1f), Leg.Base);
                    break;
            }
            if (Leg != Leg.StraightIn)
            {
                if (Leg != Leg.Base) Corner(final, Offset, Leg.Base);
                Corner(final, 0f, Leg.Final);
            }
            Corner(-50000f, 0f, Leg.Final);
            inX = cornerX[0] - before;
            inY = cornerY[0] - side;
        }

        // Where to start from this position, whatever was flown before.
        private Leg Choose(float along, float right, float side, float before, float toLanding, float toSide, float lead)
        {
            float margin = Offset * 0.5f, final = Offset + Stagger, lineUp = Math.Max(LineUp, final);
            bool canCapture = !Guidance.NeedsFix(along, right);

            // Going around: fly the pattern again rather than turning straight back.
            if (Leg == Leg.Final && before < 0f && Math.Abs(side) <= margin && toLanding > 0f)
                return before > lead - Length - Upwind ? Leg.Upwind : Leg.Crosswind;

            float turnIn = final - lead;
            bool nearFinal = before > 0f && before < lineUp && Math.Abs(side) <= margin;
            bool inside = side >= 0f && side <= Offset + margin && before <= final + margin
                && before >= -(Length + Upwind + margin);
            if (nearFinal || inside)
            {
                if (before <= 0f) return side >= Offset - lead ? Leg.Downwind : Leg.Crosswind;
                if (side >= lead && before >= turnIn && !(toLanding > 0.5f && canCapture)) return Leg.Base;
                if (!canCapture || (toLanding < -0.5f && before < turnIn)) return Leg.Downwind;
                return side <= margin || toSide < -0.5f || toLanding > 0.5f ? Leg.Final : Leg.Downwind;
            }

            if (before >= lineUp && Math.Abs(side) <= before * (float)Math.Tan(30.0 * Rad))
            {
                ToX = lineUp;
                ToY = 0f;
                return Math.Abs(side) < along * 0.1f || before - lineUp < 2f * lead ? Leg.Final : Leg.StraightIn;
            }

            // Onto downwind abeam the middle of the runway: at 45 degrees from the pattern's own side,
            // straight across the field from the other.
            float middle = -Length * 0.5f, diagonal = Offset * 0.70710678f;
            float fromX, fromY, lineX, lineY;
            if (side >= 0f)
            {
                fromX = middle - diagonal;
                fromY = Offset + diagonal;
                lineX = 0.70710678f;
                lineY = -0.70710678f;
            }
            else
            {
                fromX = middle;
                fromY = -Offset;
                lineX = 0f;
                lineY = 1f;
            }
            float dx = before - fromX, dy = side - fromY;
            bool passed = dx * lineX + dy * lineY > 0f && Math.Abs(dx * lineY - dy * lineX) <= margin;
            ToX = passed ? middle : fromX;
            ToY = passed ? Offset : fromY;
            return Leg.Entry;
        }
    }
}

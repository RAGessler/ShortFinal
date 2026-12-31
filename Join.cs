using System;

namespace ShortFinal
{
    // The way onto final without a traffic pattern, in two or three straight lines: to a corner beside the final when we come from
    // the wrong side, to the line-up point on the centreline, and down the centreline. The marker always points straight at the
    // next of those places, so it stands still for whoever flies to it, and however a turn is flown it still points there.
    // Which corner and how far out: every way is flown through beforehand, turning as this aircraft can at this weight and speed.
    // No Unity types. Frame as in Guidance, headings relative to the landing course.
    public sealed class Join
    {
        private const double Rad = Math.PI / 180.0;

        public bool Final;      // on the centreline and flying down it, else still lining up
        public bool Closing;    // past the line-up point: closing in on the centreline, or on it
        public float Seconds = 5f; // the least of it, from Handling
        public float Tight;     // metres of radius it can really be turned with now, from Handling, or 0: turns are planned wider
        public float Lead;      // metres ahead to aim at the centreline, see Guidance.SteerLead
        public float Steer;     // heading to the next place, or the one to meet the centreline with
        public bool Beam;       // closing in and near enough for the centreline diamond to have come off its stop: that shows the rest
        public bool Near;       // at the next place: flying through somewhere here is good enough
        public bool Again;      // the heading was corrected just now, and that has to be seen, however little it is
        private float meet;     // the heading to meet the centreline with, 0 not chosen yet
        public int Side;        // 1 right, -1 left: turn to it that way round, away from a hill, though it is the longer one. 0 the shorter
        public string Leg { get { return Closing ? "C" : (past ? "L" : "K") + way + "."; } } // for tests
        public float Remaining; // metres still to fly to the touchdown point, about
        public float Out;       // the line-up point, metres before the touchdown point
        public float ToTurn;    // metres to where the turning onto final starts, 0 in it
        public float NextAlong, NextRight, ToNext; // where the marker points, and metres to it
        private static readonly float[] Reach = { 1f, 1.25f, 1.5f, 2f, 2.5f, 3.5f, 5f }; // times the line-up distance
        private const int Usual = 5; // of those, the rest only when hills are in the way of all of them
        private const int Ways = 3;  // straight to the line-up point, or by a corner to the left or right of it
        private int way = -1;   // Reach * Ways + which, -1 not chosen yet
        private bool past;      // the corner is behind us, or there is none
        private float needs;    // metres it takes to turn to it
        private float since;    // metres flown since it was chosen
        private float leg = float.NaN; // the heading to it, one for the whole leg, or not chosen yet
        private bool refused;   // just now the turn onto the centreline would not have worked: not that again from here
        private int missed;     // times that came to nothing
        private int failed;     // and ways given up before that
        private float sinceAlong, sinceRight; // where we last looked whether it still works

        // Hills, when there is a Relief to ask.
        private readonly float[] pointAlong = new float[MostPoints], pointRight = new float[MostPoints];
        private int points;
        private float spacing;
        private const int MostPoints = 160;
        private const float Spacing = 300f; // metres between points looked at, at least
        public float Need = float.MinValue; // lowest height to fly now for what is ahead, above the touchdown point
        public float Short;     // metres that climbing as we can would leave us too low by

        public void Reset()
        {
            Final = Closing = past = Beam = Near = false;
            meet = habit = run = 0f;
            sure = refused = false;
            stretch = -1f;
            Side = 0;
            way = -1;
            leg = float.NaN;
            missed = failed = 0;
            Need = float.MinValue;
            Short = 0f;
        }

        // nearest: from Handling, further out the heavier and faster.
        public static float LineUpDistance(float nearest)
        {
            return Math.Max(500f, nearest);
        }

        // fast: too fast to be landing from this far out. relief: what the ground is like, null for flat. above: our height.
        // look: time to look at the ground again.
        public void Fly(float along, float right, float heading, float speed, float radiusNow, float radius, float nearest, bool fast,
            Relief relief = null, float above = 0f, bool look = false)
        {
            Again = false;
            Watch(along, right, Guidance.Turn(0f, heading), speed);
            // Whoever turns wider than planned is taken at that, once there has been a real turn to see it by.
            if (sure && habit > radius)
            {
                radius = Math.Min(habit, radius * 1.8f);
                radiusNow = Math.Max(radiusNow, radius);
            }
            // Whoever didn't make it gets more room the next time.
            radius *= 1f + 0.15f * missed;
            float usual = LineUpDistance(nearest) * (1f + 0.25f * missed);
            heading = Guidance.Turn(0f, heading);
            bool was = Closing;
            Lead = Guidance.SteerLead(along, speed, Math.Min(radiusNow, radius), Seconds);
            Out = way < 0 ? usual : usual * Reach[way / Ways];
            if (relief == null)
            {
                Need = float.MinValue;
                Short = 0f;
            }

            if (!Closing && way >= 0) Pass(along, right, heading, speed, radiusNow, radius);
            bool arrived = !was && Closing;
            if (!arrived) Closing = Closes(along, right, heading, speed, radiusNow, radius, usual, fast);
            else if (!Holds(along, right, heading, speed, radiusNow, radius)) Closing = false;
            if (relief != null && Closing && (look || !was))
            {
                Catch(along, right, heading, radiusNow, Math.Min(radiusNow, radius), speed, relief, above);
                // Not straight across a hill to the centreline, if that leaves no room to come down from it.
                if (!was && !arrived && along > 1500f && relief.Short + relief.Over > 30f) Closing = false;
            }
            if (!Closing && (was || arrived))
            {
                // That came to nothing: once more, from here.
                if (missed < 4 && (arrived || Math.Abs(heading) < 120f && along > 300f)) missed++;
                way = -1;
                leg = float.NaN;
                refused = arrived;
            }
            // Final begins near the centreline and about along it: from there on the ILS shows the rest, and does until its diamond
            // is nearly at the stop.
            Final = Closing && (Math.Abs(right) < Math.Max(Final ? 60f : 40f, along * (Final ? 0.075f : 0.04f)) && Math.Abs(heading) < (Final ? 35f : 15f)
                || Math.Abs(right) < 45f && along < 1500f);
            if (Closing)
            {
                Side = 0;
                way = way < 0 ? 0 : way;
                past = true;
                leg = float.NaN;
                Remaining = Math.Max(0f, along);
                ToTurn = Before(along, right, heading, radius);
                Beam = Guidance.Alive(right, along);
                Near = false;
                // Too far out for the ILS to show: on toward the middle and then straight down it, no steering at it.
                straight = Beam && along > Shows && (straight || Math.Abs(Guidance.Localizer(right, along)) < Middle);
                Steer = straight ? 0f : Beam && along < Shows || along < 1500f ? Guidance.Capture(right, Lead) : Meet(along, right, heading, speed, Math.Min(radiusNow, radius));
                if (Beam && along < Shows || straight) meet = 0f;
                NextAlong = Math.Max(0f, along - Lead);
                NextRight = 0f;
                return;
            }

            Beam = false;
            meet = 0f;
            if (Side != 0 && way >= 0 && !float.IsNaN(leg) && Round(leg, heading, Side)) Side = 0;
            // Stay with a way for as long as it works. Look into that now and then only, and into the hills on it.
            float moved = Math.Abs(along - sinceAlong) + Math.Abs(right - sinceRight), length;
            bool choose = way < 0;
            float better = float.MaxValue; // than this it has to be to change over
            // Still turning to the heading last given: let that be finished before thinking again.
            bool turning = !float.IsNaN(leg) && Math.Abs(Guidance.Turn(leg, heading)) > Band.Wide && since < needs;
            if (!choose && (moved > 400f && !turning || relief != null && look))
            {
                sinceAlong = along;
                sinceRight = right;
                // Flown on as the pilot does now, wherever in the band that is, and turned as hard as can be or as planned: either will do.
                float mine = !float.IsNaN(leg) && Math.Abs(Guidance.Turn(leg, heading)) <= Band.Far ? heading : leg;
                choose = !turning && !Try(way, past, Side, along, right, heading, speed, Least(radiusNow), Least(radius), radius, usual, 0.065f, out length, mine)
                    && !Try(way, past, Side, along, right, heading, speed, radiusNow, radius, radius, usual, 0.065f, out length, mine);
                // Only when that comes to nothing is it another heading, to the same place if possible.
                if (choose && !float.IsNaN(leg) && (Try(way, past, Side, along, right, heading, speed, Least(radiusNow), Least(radius), radius, usual, 0.065f, out length)
                    || Try(way, past, Side, along, right, heading, speed, radiusNow, radius, radius, usual, 0.065f, out length)))
                {
                    choose = false;
                    leg = Toward(NextAlong, NextRight, along, right, heading, speed, radiusNow, Side);
                    float seen = Seen(leg, heading);
                    if (seen != leg && Try(way, past, Side, along, right, heading, speed, radiusNow, radius, radius, usual, 0.065f, out length, seen)) leg = seen;
                    Again = true;
                    needs = radiusNow * (float)(Math.Abs(Guidance.Turn(heading, leg)) * Rad) * 1.2f + speed * 10f;
                    since = 0f;
                }
                // Didn't come out of the corner as planned, or it keeps failing: more room this time, or it would end the same way again.
                if (choose && (++failed % 3 == 0 || past && way % Ways != 0) && missed < 4) missed++;
                if (!choose && relief != null)
                {
                    Try(way, past, Side, along, right, heading, speed, radiusNow, radius, radius, usual, 0.065f, out length, leg);
                    float fee = Fee(relief, speed, above, usual * Reach[way / Ways]);
                    Need = relief.Need;
                    Short = relief.Short;
                    // In the way of hills there may be a better one by now, or we did not know of them yet.
                    choose = fee > 500f;
                    if (choose) better = length + fee - radius * 0.5f;
                }
            }
            if (choose)
            {
                int before = way * 3 + Side;
                bool behind = past;
                Choose(along, right, heading, speed, radiusNow, radius, usual, relief, above, better);
                if (better == float.MaxValue || way * 3 + Side != before || past != behind) leg = float.NaN;
            }

            Out = usual * Reach[way / Ways];
            Corner(way, radius, out NextAlong, out NextRight);
            float ahead = Ahead(NextAlong, NextRight, along, right, past, radius, speed);
            float to = Away(NextAlong, NextRight, along, right);
            if (float.IsNaN(leg))
            {
                leg = Toward(NextAlong, NextRight, along, right, heading, speed, radiusNow, Side);
                since = 0f;
                needs = radiusNow * (float)(Math.Abs(Guidance.Turn(heading, leg)) * Rad) * 1.2f + speed * 10f;
            }
            Steer = leg;
            ToNext = to;
            Near = to < Math.Max(radius * 0.8f, speed * 6f);
            Remaining = to + (past ? 0f : Away(Out, 0f, NextAlong, NextRight)) + Out;
            ToTurn = past && way % Ways != 0 ? 0f : Math.Max(0f, to - ahead);
        }

        private const float Shows = 10000f; // metres out from which the ILS shows, as LandingHud has it
        private const float Middle = 0.6f; // of the diamond's scale: near enough to fly straight on until then
        private bool straight;
        // One heading to meet the centreline with, and no other until we are there.
        private float Meet(float along, float right, float heading, float speed, float radius)
        {
            float now = Angle(along, right, heading, speed, radius), before = meet;
            if (meet == 0f || meet * right > 0f || Math.Abs(meet) > Last && Math.Abs(now) > Math.Abs(meet) + 10f) meet = now;
            if (Due(right, heading, speed, radius)) return meet = -Math.Sign(right) * Last;
            // Within the band, so it is not showing, but this heading won't do: once more, and so that it shows.
            if (meet != before) since = 0f;
            else if (since > speed * 6f && Math.Abs(Guidance.Turn(meet, heading)) <= Band.Far && Math.Abs(Guidance.Turn(meet, heading)) > 3f)
            {
                since = 0f;
                if (!Catches(along, right, heading, speed, radius, heading))
                {
                    float seen = Seen(now, heading), steep = -Math.Sign(right) * Math.Min(50f, Math.Abs(heading) + Band.Wide + 3f);
                    if (Catches(along, right, heading, speed, radius, seen)) meet = seen;
                    else if (Catches(along, right, heading, speed, radius, steep)) meet = steep;
                    Again = meet != before;
                }
            }
            return meet;
        }

        private bool Catches(float along, float right, float heading, float speed, float radius, float held)
        {
            float by = Math.Max(300f, Math.Min(Out * 0.25f, along * 0.3f));
            return CanCatch(along, right, heading, speed, Least(radius), Least(radius), by, Math.Max(0.065f, 35f / by), held)
                || CanCatch(along, right, heading, speed, radius, radius, by, Math.Max(0.065f, 35f / by), held);
        }

        // A correction that would be within the band we fly in is not one anybody sees: then it is a little more than that.
        private static float Seen(float to, float heading)
        {
            float turn = Guidance.Turn(heading, to);
            return Math.Abs(turn) > Band.Wide + 3f || Math.Abs(turn) < 2f ? to : Guidance.Turn(0f, heading + Math.Sign(turn) * (Band.Wide + 3f));
        }

        // Fast and close in the beam is too narrow to turn onto the centreline within it. Then that turn starts before its diamond moves.
        private const float Last = 8f; // degrees left to it after that
        private bool Due(float right, float heading, float speed, float radius)
        {
            return heading * right < 0f && Math.Abs(heading) > Last && Math.Abs(heading) < 60f
                && Math.Abs(right) < Least(radius) * (1f - (float)Math.Cos(heading * Rad)) + speed * 1.5f * (float)Math.Sin(Math.Abs(heading) * Rad);
        }

        // 30 degrees to it. Less for those who could not turn onto it within the width of the beam, more only where it would take too long.
        // What is left to fly at it counts from the end of the turn we are in, which takes us a good part of the way there.
        private const float Stray = 8f; // degrees more than asked for that somebody may be flying at it with
        private const float Outward = 105f; // degrees off the landing course from which on nobody is told to close in
        private const float Notice = 4f; // seconds before a turn that it is asked for: to see it, think and roll
        private float Angle(float along, float right, float heading, float speed, float radius)
        {
            float angle = 30f, side = Math.Abs(right), into = heading * right < 0f ? Math.Min(120f, Math.Abs(heading)) : 0f;
            while (angle > 18f && radius * (1f - (float)Math.Cos((angle + Stray) * Rad)) + speed * 2f * (float)Math.Sin((angle + Stray) * Rad) > Math.Max(along * 0.5f, along - side / (float)Math.Tan(angle * Rad)) * 0.075f) angle -= 3f;
            float turned = Least(radius); // whoever turns harder than planned is out of it sooner
            for (; angle < 45f; angle += 3f)
            {
                float left = side, ahead = along;
                if (into > angle)
                {
                    left -= turned * (float)(Math.Cos(angle * Rad) - Math.Cos(into * Rad)) + speed * 1.5f * (float)Math.Sin(into * Rad);
                    ahead -= turned * (float)(Math.Sin(into * Rad) - Math.Sin(angle * Rad));
                }
                if (ahead - left / (float)Math.Tan(angle * Rad) > along * 0.45f) break;
            }
            return -Math.Sign(right) * Math.Min(45f, angle);
        }

        // The heading a pilot closes in with: that one, and once the centreline diamond moves toward it, less the nearer it is to the middle.
        // Low down by looking out of the window.
        // held: the heading it was given, 0 not yet.
        private float Inbound(ref float held, float along, float right, float heading, float speed, float radius)
        {
            if (along < 1500f) return Guidance.Capture(right, Guidance.SteerLead(along, speed, radius, Seconds));
            if (along > Shows && Guidance.Alive(right, along) && Math.Abs(Guidance.Localizer(right, along)) < Middle) return 0f;
            if (along <= Shows && Guidance.Alive(right, along))
            {
                held = 0f;
                return Guidance.Localizer(right, along) * 20f;
            }
            if (held == 0f || held * right > 0f) held = Angle(along, right, heading, speed, radius);
            if (Due(right, heading, speed, radius)) held = -Math.Sign(right) * Last;
            return held;
        }

        private static float Away(float toAlong, float toRight, float along, float right)
        {
            return (float)Math.Sqrt((toAlong - along) * (toAlong - along) + (toRight - right) * (toRight - right));
        }

        private static float To(float toAlong, float toRight, float along, float right)
        {
            return (float)(Math.Atan2(toRight - right, along - toAlong) / Rad);
        }

        // The heading that leads there once we have turned to it: the turn takes us some way to the side.
        private static float Toward(float toAlong, float toRight, float along, float right, float heading, float speed, float radius, int side)
        {
            float direct = To(toAlong, toRight, along, right), to = direct, still = speed * 2f;
            // Which way round is settled first, and stays that.
            int way = side != 0 && !Round(direct, heading, side) ? side : Math.Sign(Guidance.Turn(heading, direct));
            if (way == 0) return direct;
            for (int i = 0; i < 8; i++)
            {
                float turn = Guidance.Wrap360(way * (to - heading));
                if (turn > 330f) turn -= 360f; // no turn left to do
                double a = heading * Rad, b = (heading + way * turn) * Rad;
                float x = along - still * (float)Math.Cos(a) - way * radius * (float)(Math.Sin(b) - Math.Sin(a));
                float y = right + still * (float)Math.Sin(a) - way * radius * (float)(Math.Cos(b) - Math.Cos(a));
                float next = To(toAlong, toRight, x, y);
                if (Away(toAlong, toRight, x, y) < radius * 0.5f || Math.Abs(Guidance.Turn(direct, next)) > 60f || Guidance.Wrap360(way * (next - heading)) > 270f) break; // too near for that to mean anything
                to = next;
                // Any further and the heading would read as a turn the other way.
                float round = Guidance.Wrap360(way * (to - heading));
                if (side == 0 && round > 165f && round < 330f) { to = heading + way * 165f; break; }
            }
            return Guidance.Turn(0f, to);
        }

        // Turned to it that way round? A little too far is no reason to go round again.
        private static bool Round(float to, float heading, int side)
        {
            float still = Guidance.Wrap360(side * (to - heading));
            return still < 8f || still > 345f;
        }

        // The place to fly to now on that way: the corner, or the line-up point once past it.
        private void Corner(int which, float radius, out float along, out float right) { Corner(which, past, Out, radius, out along, out right); }

        private static void Corner(int which, bool past, float join, float radius, out float along, out float right)
        {
            int side = which % Ways == 0 ? 0 : which % Ways == 1 ? -1 : 1;
            along = join + (past || side == 0 ? 0f : radius + 100f); // with room to see the next turn coming, see Notice
            right = past || side == 0 ? 0f : side * (radius * 3.2f + 200f);
        }

        // Metres before a place to start turning to what comes after it: the corner is cut, as anybody would.
        private static float Ahead(float atAlong, float atRight, float along, float right, bool past, float radius, float speed)
        {
            float into = To(atAlong, atRight, along, right), after = past || atRight == 0f ? 0f : (float)(Math.Atan2(-atRight, radius + 100f) / Rad);
            double turn = Math.Min(115.0, Math.Abs(Guidance.Turn(into, after)));
            // The corner itself only half: going a little wide there leaves more room for the turn onto final.
            return radius * (float)Math.Tan(turn * 0.5 * Rad) * (after == 0f ? 1f : 0.5f) + speed * 2.5f;
        }

        // Past the corner or the line-up point?
        private void Pass(float along, float right, float heading, float speed, float radiusNow, float radius)
        {
            float x, y;
            Corner(way, radius, out x, out y);
            float turn = Math.Max(Math.Min(radiusNow, radius * 1.5f), radius);
            if (!There(x, y, along, right, heading, past, turn, speed, leg) && !(past && Meets(Out, along, right, heading, turn, speed))) return;
            if (past || way % Ways == 0) Closing = true;
            else past = true;
            leg = float.NaN;
        }

        // About to reach the centreline, if not at the line-up point then before or after it: time to turn onto it.
        private static bool Meets(float join, float along, float right, float heading, float radius, float speed)
        {
            if (heading * right >= 0f || along < join * 0.5f || Math.Abs(heading) > Outward) return false;
            return Math.Abs(right) < radius * (1f - (float)Math.Cos(heading * Rad)) + speed * Notice * (float)Math.Sin(Math.Abs(heading) * Rad);
        }

        // leg: the heading flown to it. The corner is only a place to have come past, not one to fly through: further out does no harm,
        // but nearer to the centreline there would be no room left for the turn onto it.
        internal static float Room = 25f, Inside = 0.4f, Outside = 1.5f;
        private static bool There(float x, float y, float along, float right, float heading, bool past, float radius, float speed, float leg)
        {
            if (past && Math.Abs(heading) > Outward) return false; // turn to it first, see Closes
            float inside = Math.Sign(y) * (y - right);
            if (!past && !float.IsNaN(leg) && Math.Abs(Guidance.Turn(heading, leg)) < Room && inside < radius * Inside && inside > -radius * Outside
                && (along - x) * Math.Cos(leg * Rad) + (y - right) * Math.Sin(leg * Rad) < Ahead(x, y, along, right, past, radius, speed)) return true;
            float away = Away(x, y, along, right);
            if (away > radius * 3f + speed * 3f) return false;
            float off = Math.Abs(Guidance.Turn(heading, To(x, y, along, right)));
            // Not while still turning to it, but beside or behind us and close it is as good as reached.
            return away < Ahead(x, y, along, right, past, radius, speed) && off < 60f || away < radius * 1.6f && off > 80f;
        }

        // Flies through that way from here. Does it end on the centreline in good time and without going through to the other side?
        // plan: the radius the corner is laid out for, however hard we really turn. Leaves the points it came by, up to the line-up point.
        private bool Try(int which, bool past, int turnTo, float along, float right, float heading, float speed, float radiusNow, float radius, float plan, float usual, float within, out float length, float leg = float.NaN)
        {
            float join = usual * Reach[which / Ways], by = Math.Max(400f, join * 0.4f), step = Math.Max(40f, radius / 25f), x, y, side = 0f;
            float turnSpeed = speed * (float)Math.Sqrt(Math.Min(1f, radius / radiusNow)), now = radiusNow, limit = Away(join, 0f, along, right) * 2f + radius * 12f + join * 2f;
            bool closing = false, first = true;
            float held = 0f;
            int every = Math.Max(1, (int)Math.Ceiling(Math.Max(Spacing, limit * 0.5f / (MostPoints - 2)) / step)), n = 0;
            past |= which % Ways == 0;
            points = 0;
            spacing = every * step;
            Corner(which, past, join, plan, out x, out y);
            if (which % Ways == 0 && Math.Abs(To(join, 0f, along, right)) > 95f) { length = 0f; return false; } // no turning back at the line-up point
            if (float.IsNaN(leg)) leg = Toward(x, y, along, right, heading, speed, now, turnTo);
            for (length = 0f; length < limit; length += step)
            {
                if ((!closing || along > join) && n++ % every == 0 && points < MostPoints)
                {
                    pointAlong[points] = along;
                    pointRight[points++] = right;
                }
                float wide = Math.Max(plan, Math.Min(now, plan * 1.5f));
                if (!closing && (There(x, y, along, right, heading, past, wide, speed, leg) || past && Meets(join, along, right, heading, wide, speed)))
                {
                    closing = past;
                    past = true;
                    first = false;
                    Corner(which, past, join, plan, out x, out y);
                    side = Math.Sign(right);
                    leg = Toward(x, y, along, right, heading, speed, radius, 0);
                }
                // Went by it too far off to turn in from there: no flying on and on until it works out after all.
                if (!past && Math.Abs(Guidance.Turn(heading, leg)) < Room && (along - x) * Math.Cos(leg * Rad) + (y - right) * Math.Sin(leg * Rad) < -radius) return false;
                if (!first || Away(x, y, along, right) < radius * 4f)
                {
                    now = radius;
                    speed = turnSpeed;
                }
                if (closing && along <= by) return Math.Abs(right) < by * within && Math.Abs(Guidance.Turn(0f, heading)) < within * 300f;
                if (closing && -side * right > Math.Max(150f, radius * 0.25f)) return false;
                float turn = Guidance.Turn(heading, closing ? Inbound(ref held, along, right, heading, speed, radius) : leg);
                float most = (float)(step / now / Rad);
                if (turnTo != 0 && (closing || !first || Round(leg, heading, turnTo))) turnTo = 0;
                if (turnTo != 0) turn = turnTo * 180f;
                heading = Guidance.Turn(0f, heading + Math.Max(-most, Math.Min(most, turn)));
                along -= step * (float)Math.Cos(heading * Rad);
                right += step * (float)Math.Sin(heading * Rad);
            }
            return false;
        }

        // What hills on the way tried last are worth in metres.
        private float Fee(Relief relief, float speed, float above, float join)
        {
            relief.Weigh(pointAlong, pointRight, points, spacing, above, relief.Path(join), speed * 15f, false);
            float fee = relief.Cost();
            // A steeper glide path is only worth a small detour, one that isn't enough a long one.
            if (relief.Slopes != null) fee += (relief.Slopes.Glide(join) - relief.Slopes.Normal) * 1500f + (relief.Slopes.Blocked(join) ? 30000f : 0f);
            return fee;
        }

        // The shortest way that works.
        private void Choose(float along, float right, float heading, float speed, float radiusNow, float radius, float usual, Relief relief, float above, float better)
        {
            float best = better, bestFee = 0f, length;
            int was = way, wasSide = Side, shorter = 0;
            bool hill = false;
            way = -1;
            for (int n = 0; n < Ways * Reach.Length * 2; n++)
            {
                int i = n / 2, side = 0;
                // Further out only when nearer in there is no way, or a hill in it.
                if (n % (2 * Ways) == 0 && way >= 0 && bestFee <= 0f || i >= Ways * Usual && (way >= 0 && relief == null || usual * Reach[i / Ways] > 15000f)) break;
                if (n % 2 == 0)
                {
                    // The place this way starts with, and which way round it is to there.
                    float x, y;
                    Corner(i, i % Ways == 0, usual * Reach[i / Ways], radius, out x, out y);
                    shorter = Guidance.Turn(heading, To(x, y, along, right)) > 0f ? 1 : -1;
                    hill = false;
                }
                else if (hill) side = -shorter; // the other way round, only for a hill in the way of the short one
                else continue;
                if (refused && i % Ways == 0 && Meets(usual * Reach[i / Ways], along, right, heading, radius * 1.5f, speed)) continue;
                if (!Try(i, false, side, along, right, heading, speed, radiusNow, radius, radius, usual, 0.045f, out length)) continue;
                // Over to the other side of the runway and back has to be worth it.
                if (i % Ways != 0 && (i % Ways == 1) == right > 0f && Math.Abs(right) > radius) length += radius * 1.5f;
                float fee = relief == null ? 0f : Fee(relief, speed, above, usual * Reach[i / Ways]);
                hill = fee > 500f;
                if (length + fee >= best) continue;
                best = length + fee;
                bestFee = fee;
                way = i;
                Side = side;
            }
            refused = false;
            if (way < 0 && better < float.MaxValue)
            {
                way = was;
                Side = wasSide;
                return;
            }
            // Boxed in: out to the far corner on our side, and again from there.
            if (way < 0)
            {
                way = Ways * 3 + (right > 0f ? 2 : 1);
                Side = 0;
            }
            past = way % Ways == 0;
            sinceAlong = along;
            sinceRight = right;
            if (relief == null) return;
            Try(way, past, Side, along, right, heading, speed, radiusNow, radius, radius, usual, 0.045f, out length);
            Fee(relief, speed, above, usual * Reach[way / Ways]);
            Need = relief.Need;
            Short = relief.Short;
        }

        // The ground along the intercept from here, as CanCatch flies it, and then down the centreline.
        private void Catch(float along, float right, float heading, float radiusNow, float radius, float speed, Relief relief, float above)
        {
            const int split = 3;
            float held = meet;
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
                heading = Guidance.Turn(0f, heading + Math.Max(-most, Math.Min(most, Guidance.Turn(heading, Inbound(ref held, along, right, heading, speed, radius)))));
                along -= step * (float)Math.Cos(heading * Rad);
                right += step * (float)Math.Sin(heading * Rad);
            }
            relief.Weigh(pointAlong, pointRight, count, Spacing, above, relief.Path(along), speed * 15f, true);
            Need = relief.Need;
            Short = relief.Short;
        }

        // Straight in from here, without going to the line-up point first?
        private bool Closes(float along, float right, float heading, float speed, float radiusNow, float radius, float usual, bool fast)
        {
            // Over the runway or about to be: nothing may pull the pilot off it.
            if (Math.Abs(right) < 60f && along > -1500f && along < 1500f && Math.Abs(heading) < (Closing ? 90f : 45f)) return true;
            if (Closing ? along < 300f || Math.Abs(right) > along : Guidance.NeedsFix(along, right)) return false; // some slack once on it
            if (Math.Abs(heading) > (Closing ? 120f : 100f)) return false; // pointing away
            // Already on it: only give up when there is no getting back to the runway, not for a wobble or a turn flown a little wide.
            if (Closing) return Holds(along, right, heading, speed, radiusNow, radius);
            if (past && way >= 0 && way % Ways != 0) return false; // on the way in from the corner
            // No cutting in close to the line-up point or ahead of it when there is no slowing down in time from there.
            if (fast && along < usual * 1.5f && Math.Abs(heading) > 30f) return false;
            // Nearly on final already, however short of the line-up point that is: whoever picks the runway ahead wants to land on it.
            if (along < usual && along > 600f && Math.Abs(right) < along * 0.12f && Math.Abs(heading) < 30f
                && CanCatch(along, right, heading, speed, radiusNow, radius, Math.Max(400f, along * 0.4f), 0.05f)) return true;
            // Beside the runway ahead and too near for the line-up point: that would be all the way round. A shorter final is better
            // than that, with time to slow down on it and room to settle. Only when a pilot who sees the marker late and turns lazily
            // gets there too, or it would be round again after all.
            float late = speed * 5f, by = Math.Max(600f, Math.Max(usual, along) * 0.4f);
            if (!fast && along < usual * 2f && Math.Abs(right) < along * 0.5f && Math.Abs(heading) < 45f
                && CanCatch(along, right, heading, speed, radiusNow * 1.25f, radius * 1.25f, by, 0.035f)
                && CanCatch(along - late * (float)Math.Cos(heading * Rad), right + late * (float)Math.Sin(heading * Rad), heading, speed, radiusNow * 1.25f, radius * 1.25f, by, 0.035f)) return true;
            // Further out the line-up point comes first, unless we are on the centreline already.
            if (along > usual * 1.15f && (Math.Abs(right) > Math.Max(100f, along * 0.04f) || Math.Abs(heading) > 20f)) return false;
            // On the centreline by the line-up point or soon after, not just heading that way.
            return CanCatch(along, right, heading, speed, radiusNow, radius, usual * 0.75f, 0.02f);
        }

        // Told to close in: does that still work, turned as hard as can be or as planned?
        private bool Holds(float along, float right, float heading, float speed, float radiusNow, float radius)
        {
            float by = Math.Max(300f, Math.Min(Out * 0.25f, along * 0.3f)), within = Math.Max(0.065f, 35f / by); // close in a few metres are as good
            return CanCatch(along, right, heading, speed, Least(radiusNow), Least(radius), by, within)
                || CanCatch(along, right, heading, speed, radiusNow, radius, by, within);
        }

        // On the way to the centreline: metres until it takes a turn to follow it.
        private static float Before(float along, float right, float heading, float radius)
        {
            if (Math.Abs(heading) < 15f && Math.Abs(right) < Math.Max(150f, along * 0.05f)) return -1f; // on it
            if (heading * right > 0f) return 0f; // going away from it
            double angle = Math.Abs(heading) * Rad;
            return (float)Math.Max(0.0, (Math.Abs(right) - radius * (1.0 - Math.Cos(angle))) / Math.Max(0.25, Math.Sin(angle)));
        }

        // Flies the intercept from here on, turning as this aircraft does. Is it near enough the centreline by then?
        // within: metres off for every metre still to go, which is what is left to correct it in.
        private bool CanCatch(float along, float right, float heading, float speed, float radiusNow, float radius, float by, float within, float held = float.NaN)
        {
            float step = Math.Max(100f, radiusNow / 40f), most = (float)(step / radiusNow / Rad);
            if (float.IsNaN(held)) held = Closing ? meet : 0f;
            for (int i = 0; i < 600 && along > by; i++)
            {
                float turn = Guidance.Turn(heading, Inbound(ref held, along, right, heading, speed, radius));
                heading = Guidance.Turn(0f, heading + Math.Max(-most, Math.Min(most, turn)));
                along -= step * (float)Math.Cos(heading * Rad);
                right += step * (float)Math.Sin(heading * Rad);
            }
            return along <= by && Math.Abs(right) < by * within && Math.Abs(Guidance.Turn(0f, heading)) < 12f;
        }

        private float Least(float radius)
        {
            float least = Tight > 0f ? Math.Min(radius, Math.Max(Tight, radius * 0.5f)) : radius * 0.75f; // not everybody turns as hard as possible
            return habit > least ? Math.Min(radius, habit) : least; // and this pilot has shown how hard
        }

        // The radius the pilot turns with, from the hardest turn so far, over a few hundred metres at a time. 0 while there was none.
        private bool sure;
        private float run; // degrees turned the same way without a break
        private float habit, stretch = -1f, seenAlong, seenRight, seenHeading, turnedBy;
        private void Watch(float along, float right, float heading, float speed)
        {
            if (stretch >= 0f)
            {
                since += Away(seenAlong, seenRight, along, right);
                stretch += Away(seenAlong, seenRight, along, right);
                turnedBy += Guidance.Turn(seenHeading, heading);
            }
            seenAlong = along;
            seenRight = right;
            seenHeading = heading;
            if (stretch >= 0f && stretch < speed * 4f) return;
            run = Math.Abs(turnedBy) > 4f && (run == 0f || run * turnedBy > 0f) ? run + turnedBy : 0f;
            sure |= Math.Abs(run) > 40f;
            if (Math.Abs(turnedBy) > 6f)
            {
                float radius = (float)(stretch / (Math.Abs(turnedBy) * Rad));
                habit = habit == 0f ? radius : Math.Min(habit, radius);
            }
            stretch = turnedBy = 0f;
        }
    }
}

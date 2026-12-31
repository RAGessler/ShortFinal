using System;
using System.Collections.Generic;

namespace ShortFinal
{
    // One part of the airframe as the game's flight model sees it: where its lift axis and its nose point in the
    // aircraft's own up and forward directions, and its lift and drag against angle of attack in radians.
    public sealed class AirPart
    {
        public float Area, Drag, Works = 1f; // wing area, drag area, how much of the wing is left undamaged
        public float LiftUp, LiftAhead, NoseUp, NoseAhead;
        public float[] Lift, Resist; // from Chart

        // The game doesn't use an aerofoil's curves as they are but looks them up in a table, a coarse one, and so do we.
        private const float Bin = 0.04908734f;

        public static float[] Chart(Func<float, float> curve)
        {
            float[] chart = new float[128];
            for (int i = 0; i < chart.Length; i++) chart[i] = curve((i - 64) * Bin);
            return chart;
        }

        internal static float Read(float[] chart, float angle)
        {
            float at = Math.Max(0f, Math.Min(126.999f, angle / Bin + 64f));
            int i = (int)at;
            return chart[i] + (chart[i + 1] - chart[i]) * (at - i);
        }
    }

    // How fast an aircraft slows down with the throttle closed and the airbrakes out, from the same sums the game does.
    // No Unity types, so it can be tested outside the game.
    public sealed class Slowing
    {
        private const float Air = 1.2f; // density near the ground, where this matters
        private const float Step = 0.4f;
        private readonly float landing;
        private readonly float[] rate; // m/s2 in level flight at 1, 1.4, 1.8... times landing speed
        public readonly float Gear;    // what the wheels add at landing speed, m/s2
        public readonly float Load;    // the most g the wing gives at landing speed
        public float[] Holds;          // the g it gives there at 0, 1, 2... degrees angle of attack

        public Slowing(float landing, float load, float gear, params float[] rate)
        {
            this.landing = landing;
            this.rate = rate;
            Load = load;
            Gear = gear;
        }

        // brakes: newtons per unit of density and speed squared. idle: thrust left with the throttle closed. gear: added drag area.
        public static Slowing Measure(List<AirPart> parts, float brakes, float idle, float gear, float mass, float landing)
        {
            float[] rate = new float[7];
            float lift, drag, most = 0f, pressure = Air * landing * landing;
            for (int i = 0; i < rate.Length; i++)
            {
                float speed = landing * (1f + Step * i), low = -0.1f, high = 0.35f;
                for (int n = 0; n < 16; n++) // the angle of attack that carries the weight
                {
                    float mid = (low + high) * 0.5f;
                    Forces(parts, mid, speed, out lift, out drag);
                    if (lift < mass * 9.81f) low = mid;
                    else high = mid;
                }
                Forces(parts, high, speed, out lift, out drag);
                rate[i] = (brakes * Air * speed * speed + drag - idle) / mass;
            }
            for (float angle = 0f; angle < 0.33f; angle += 0.0175f)
            {
                Forces(parts, angle, landing, out lift, out drag);
                most = Math.Max(most, lift / (mass * 9.81f));
            }
            float[] holds = new float[20];
            for (int i = 0; i < holds.Length; i++)
            {
                Forces(parts, (float)(i * Math.PI / 180.0), landing, out lift, out drag);
                holds[i] = lift / (mass * 9.81f);
            }
            Slowing s = new Slowing(landing, most, 0.25f * pressure * gear / mass, rate);
            s.Holds = holds;
            return s;
        }

        // What the wheels add at this speed.
        public float Wheels(float speed)
        {
            return Gear * speed * speed / (landing * landing);
        }

        private static void Forces(List<AirPart> parts, float angle, float speed, out float lift, out float drag)
        {
            float sin = (float)Math.Sin(angle), cos = (float)Math.Cos(angle), push = 0.5f * Air * speed * speed;
            lift = drag = 0f;
            foreach (AirPart p in parts)
            {
                drag += push * 0.5f * (p.Drag + (p.Drag + 0.1f * p.Area) * (1f - p.Works));
                if (p.Area <= 0f) continue;
                float at = (float)Math.Atan2(cos * p.LiftAhead - sin * p.LiftUp, cos * p.NoseAhead - sin * p.NoseUp);
                lift -= AirPart.Read(p.Lift, at) * push * p.Area * p.Works * p.LiftUp;
                drag += AirPart.Read(p.Resist, at) * push * p.Area * p.Works;
            }
        }

        public float At(float speed)
        {
            float at = Math.Max(0f, (speed / landing - 1f) / Step);
            int i = (int)Math.Min(at, rate.Length - 1);
            return i == rate.Length - 1 ? rate[i] : rate[i] + (rate[i + 1] - rate[i]) * (at - i);
        }

        // The g the wing holds at landing speed at that angle of attack, in degrees. The game's stall horn sounds at 15.
        public float HoldsAt(float angle)
        {
            if (Holds == null || Holds.Length < 2) return Load * Math.Min(1f, angle / 16f);
            int i = (int)Math.Max(0f, Math.Min(Holds.Length - 2, angle));
            return Math.Max(0.05f, Holds[i] + (Holds[i + 1] - Holds[i]) * Math.Min(1f, angle - i));
        }

        // The slowest that carries so many g without going past that angle of attack.
        public float SpeedFor(float g, float angle)
        {
            return landing * (float)Math.Sqrt(g / HoldsAt(angle));
        }

        // Metres it takes to get from one speed down to another, as From counts them.
        public float Distance(float from, float to, float grade, float wheels, float trust)
        {
            float speed = to, done = 0f;
            for (; speed < from && done < 30000f; done += 100f)
            {
                float rate = At(speed);
                if (done < wheels) rate += Wheels(speed);
                speed = (float)Math.Sqrt(speed * speed + 200f * Math.Max(0.1f, rate * trust - 9.81f * grade));
            }
            return done;
        }

        // The fastest to be going now, to be down to a speed that many metres on. Some of it is kept in hand.
        // grade: metres down per metre flown, which costs braking. wheels: over how much of the end of it they are out.
        // trust: how much of the braking to count on.
        public float From(float end, float metres, float grade, float wheels, float trust = 0.85f)
        {
            float speed = end;
            for (float done = 0f; done < metres; done += 100f)
            {
                float step = Math.Min(100f, metres - done), rate = At(speed);
                if (done < wheels) rate += Wheels(speed);
                speed = (float)Math.Sqrt(speed * speed + 2f * step * Math.Max(0.1f, rate * trust - 9.81f * grade));
            }
            return speed;
        }
    }

    // How soon to be on the ground, gentlest first.
    public enum ApproachStyle { Relaxed, Normal, Aggressive, Combat }

    // What this aircraft can do at this weight, and so how to plan its way in.
    //
    // There are three speeds and no more: one until the turn onto final, one for that turn, and a single slowing down on
    // final to the speed to land with. Every one keeps the wing well clear of a stall, whatever the listed landing speed:
    // some fighters hang on 13 degrees angle of attack there, with the stall horn at 15.
    public sealed class Handling
    {
        private const float Gravity = 9.81f;
        private readonly float load, limit, floor;
        private readonly bool hovers;
        private readonly ApproachStyle style;
        public ApproachStyle Style { get { return style; } }
        private readonly int kind;        // 0 heavy, 1 in between, 2 fighter
        private readonly Slowing slowing;
        private readonly float most;      // g to plan turns with
        public readonly bool Vertical;    // lands on its engines
        public readonly float Wing;       // listed landing speed on the wing
        public readonly float Slow;       // the slowest to fly on the wing with room for a flare
        public readonly float Land;       // to cross the threshold with
        public readonly float TurnSpeed;  // for the turn onto final and anything near it
        public readonly float Cruise;     // before that
        public readonly float TurnRadius; // of the turn onto final
        public readonly float Nearest;    // line up at least this far out
        public readonly float Settle;     // metres before touchdown to be down to Land
        public readonly float Clear;      // metres to keep above hills on the way in
        public readonly float Climb, Descend; // metres up and down per metre flown, to plan heights with
        public readonly float Glide;      // degrees, with no hills in the way
        public readonly float Aim;        // seconds ahead to steer at the centreline: the less, the tighter
        public readonly float Soft, Ease; // sink rate to touch down with, m/s, and over how many seconds to get there

        // By style, gentlest first.
        private static readonly float[] Angles = { 8f, 9f, 10f, 12f };           // angle of attack to turn with, degrees
        private static readonly float[] Paces = { 1.35f, 1.45f, 1.6f, 1.75f };   // times Slow, round the turns
        private static readonly float[] Rushes = { 1f, 1f, 1.25f, 1.5f };        // times that, before them
        private static readonly float[] Lands = { 1f, 1.03f, 1.08f, 1.15f };     // times Slow, over the threshold
        private static readonly float[] Finals = { 1.5f, 1.1f, 0.75f, 0.35f };   // times the setting
        private static readonly float[] Heavies = { 1.5f, 1.2f, 0.95f, 0.6f };   // the same for heavy aircraft
        private static readonly float[] Settles = { 20f, 14f, 9f, 3f };          // seconds
        private static readonly float[] Trusts = { 0.6f, 0.7f, 0.8f, 0.95f };    // share of the braking to count on
        private static readonly float[] Glides = { 3f, 3.434f, 4f, 4.5f };
        private static readonly float[] Softs = { 1f, 1.5f, 2f, 4.5f };
        private static readonly float[] Harms = { 0.4f, 0.45f, 0.55f, 0.65f };   // share of what breaks the gear
        private static readonly float[] Eases = { 4.3f, 3.3f, 3f, 2.6f };
        private static readonly float[] Aims = { 6f, 5f, 5f, 4f };
        private static readonly float[] Clears = { 200f, 150f, 100f, 70f };

        // The g to turn with, light and full: heavy, in between, fighter.
        private static readonly float[][] Pulls =
        {
            new[] { 1.2f, 1.15f, 1.2f, 1.15f, 1.3f, 1.2f },
            new[] { 1.35f, 1.2f, 1.5f, 1.3f, 1.8f, 1.5f },
            new[] { 1.5f, 1.3f, 2f, 1.6f, 2.5f, 2f },
            new[] { 1.8f, 1.5f, 2.6f, 2.1f, 3.5f, 2.8f },
        };

        // touch: speed to arrive with, lower than wing for those that land on their engines. load: share of the maximum weight.
        // limit: the most g the airframe takes. floor: the game's own turning radius. nearest: the setting.
        // hovers: a helicopter, held up by its rotors. breaks: the sink rate that breaks its gear, 0 if unknown. strip: metres of runway, 0 if unknown.
        public Handling(float wing, float touch, bool vertical, float load, float limit, float floor, float nearest, ApproachStyle style, Slowing slowing,
            bool hovers = false, float breaks = 0f, float strip = 0f)
        {
            int s = (int)style;
            Vertical = vertical;
            this.hovers = hovers;
            this.load = load;
            this.limit = limit;
            this.floor = floor;
            this.style = style;
            this.slowing = slowing;
            Wing = Math.Max(1f, wing);
            kind = limit >= 7f ? 2 : limit >= 5.5f ? 1 : 0;
            float full = Math.Max(0f, Math.Min(1f, (load - 0.6f) / 0.4f));
            most = Pulls[s][kind * 2] + (Pulls[s][kind * 2 + 1] - Pulls[s][kind * 2]) * full;
            Slow = hovers ? Math.Max(Wing, 35f) : Math.Max(Wing, Math.Min(Wing * 1.4f, slowing.SpeedFor(1f, 11.5f)));

            // Landing fast takes runway: no faster than it can still be stopped from, at 3 m/s2 after the touchdown point.
            Land = vertical ? touch : Slow * Lands[s];
            if (!vertical && strip > 0f) Land = Math.Max(Slow, Math.Min(Land, (float)Math.Sqrt(6f * Math.Max(0f, strip - 350f))));
            // Hard landings are for legs that take it, with a good margin. Big aircraft answer too slowly for a firm one on purpose.
            Soft = Math.Min(Softs[s], breaks > 0f ? breaks * Harms[s] : 2.5f);
            if (kind == 0) Soft = Math.Min(Soft, 2.2f);
            Ease = Eases[s];
            Settle = Settles[s] * Math.Max(vertical ? 5f : 20f, Land);
            Aim = Aims[s];
            Clear = Clears[s];
            Climb = kind == 2 ? 0.15f : kind == 1 || hovers ? 0.12f : 0.07f;
            Descend = style == ApproachStyle.Combat ? 0.12f : style == ApproachStyle.Aggressive ? 0.09f : 0.07f;

            // Steeper only for those that can still slow down on it.
            // A rotor with the power off takes only so much out of a helicopter: coming down steeper leaves nothing to slow down with.
            Glide = hovers ? Math.Min(3.434f, Glides[s]) : Glides[s];
            jets = Math.Min(1.8f, 0.7f + 0.3f * (slowing.At(Slow * 1.3f) + slowing.Wheels(Slow * 1.3f)));
            float trust = Trusts[s];
            float slowest = vertical ? Slow : Land;
            if (!hovers)
                while (Glide > 3.434f && (slowing.At(slowest) + slowing.Wheels(slowest)) * trust - Gravity * Grade(Glide) < 0.5f) Glide = Math.Max(3.434f, Glide - 0.1f);

            // Slow aircraft don't need as many kilometres for as many seconds.
            float usual = nearest * (kind == 0 ? Heavies[s] : Finals[s]) * Math.Max(0.6f, Math.Min(1f, Slow / 75f)), longest = usual * 1.5f;
            // Combat is as short as it can be flown at all, with nothing in hand: whoever comes out of that turn wrong goes round again.
            bool combat = style == ApproachStyle.Combat;
            usual = combat ? Math.Min(usual, Land * 10f) : Math.Max(usual, Land * 22f);
            longest = Math.Max(longest, usual);
            float least = Math.Max(Slow * 1.2f, hovers ? 0f : slowing.SpeedFor(1.15f, Angles[s]));
            float pace = Math.Max(Slow * Paces[s], hovers ? 0f : Math.Min(Slow * 1.9f, slowing.SpeedFor(most, Angles[s])));
            // One that cannot slow down in that distance gets a longer final, and only if that isn't enough a slower turn.
            while (pace > least && Settle + Slowed(pace) > longest) pace = Math.Max(least, pace - 1f);
            TurnSpeed = pace;
            TurnRadius = Radius(pace);
            Nearest = Math.Max(combat ? Math.Max(TurnRadius * 0.8f, TurnSpeed * 13f) : TurnRadius * 1.4f, Math.Max(usual, Math.Min(longest, Settle + Slowed(pace))));
            // Rushing in is only for those that can lose it again: an EW-25 hardly slows down on its wing and came round the turn far too fast.
            float rush = hovers ? pace : Math.Max(pace, Math.Min(pace * Rushes[s], 220f));
            while (rush > pace && slowing.Distance(rush, pace, 0f, 0f, 0.7f) > 4500f) rush = Math.Max(pace, rush - 2f);
            Cruise = rush;
        }

        private static float Grade(float degrees) { return (float)Math.Tan(degrees * Math.PI / 180.0); }

        // Metres of final it takes from that speed down to landing speed.
        private float Slowed(float from)
        {
            if (Vertical) return Math.Max(0f, (from * from - Land * Land) / (2f * Engines(Grade(Glide))));
            return slowing.Distance(from, Land, Grade(Glide), Wheels, Trusts[(int)style]);
        }

        // Those that land on their engines also brake with them, or by leaning back, which the drag knows nothing about. m/s2.
        // For helicopters from flying a SAH-46 down with no power: 1.5 in level flight, and the way down comes off that.
        private float Engines(float slope) { return hovers ? Math.Max(0.3f, (1.5f - Gravity * slope) * Math.Min(0.9f, Trusts[(int)style])) : jets; }
        private readonly float jets; // the same for a jump jet: nozzles turned down brake, but lift as well, so it takes some drag of its own

        // The g to plan turns with at that speed: what the style asks for, and never more than the wing has well below the stall.
        public float Pull(float speed)
        {
            float g = most;
            if (!hovers) g = Math.Min(g, slowing.HoldsAt(Angles[(int)style]) * speed * speed / (Wing * Wing));
            return Math.Max(1.1f, g);
        }

        // Of the turn onto final, for the display.
        public float TurnPull { get { return Pull(TurnSpeed); } }

        public float Bank(float speed)
        {
            return (float)(Math.Acos(1.0 / Pull(speed)) * 180.0 / Math.PI);
        }

        // Wider than that by a bit, for flying it by hand.
        public float Radius(float speed)
        {
            speed = Math.Max(Wing, speed);
            double g = Pull(speed);
            float radius = (float)(speed * speed / (Gravity * Math.Sqrt(g * g - 1.0))) * (style == ApproachStyle.Combat ? 1.08f : 1.15f);
            return Math.Max(400f, Math.Max(kind == 0 && !hovers && style != ApproachStyle.Combat ? Math.Min(floor, 4000f) : 0f, radius));
        }

        // The same as it is, without anything to spare.
        public float Tight(float speed)
        {
            speed = Math.Max(Wing, speed);
            double g = Pull(speed);
            return Math.Max(300f, (float)(speed * speed / (Gravity * Math.Sqrt(g * g - 1.0))));
        }

        // Degrees a second round that turn.
        public float Rate(float speed)
        {
            double g = Pull(speed);
            return (float)(Gravity * Math.Sqrt(g * g - 1.0) / Math.Max(20f, speed) * 180.0 / Math.PI);
        }

        // For the turn we are in. Told to speed up, we will be going faster before it is over.
        public float RadiusNow(float speed, float target)
        {
            return Radius(Math.Max(speed, Math.Min(target, speed + 20f)));
        }

        // The fastest to be going this far from the touchdown point, to be down to landing speed in time.
        public float Arrive(float remaining, float grade)
        {
            float left = Math.Max(0f, remaining - Settle);
            float engines = Vertical ? (float)Math.Sqrt(Land * Land + 2f * Engines(grade) * left) : 0f;
            return hovers ? engines : Math.Max(engines, slowing.From(Land, left, grade, Wheels, Trusts[(int)style]));
        }

        // Going too fast to be slow enough in time from this far out.
        // slope: of the glide path, metres down per metre flown.
        public bool TooFast(float speed, float along, float slope = 0.06f)
        {
            return speed > Math.Max(TurnSpeed, Arrive(along, slope)) * 1.08f && speed > Arrive(along, slope) * 1.08f;
        }

        private const float Wheels = 2000f; // metres of slowing down that count on their drag

        // Where the landing gear has to be out by, metres before touchdown: from there on slowing down counts on it.
        public float WheelsBy { get { return Settle + (Vertical ? 1200f : Wheels); } }

        // Metres to get from Cruise down to TurnSpeed in, and a few seconds to notice.
        public float SlowBy
        {
            get { return Cruise <= TurnSpeed ? 0f : Cruise * 8f + (hovers ? 0f : slowing.Distance(Cruise, TurnSpeed, 0f, 0f, 0.7f)); }
        }
    }

    // The speed to fly now. It holds still on every leg and only ever comes down, until it is a new approach.
    public sealed class Pace
    {
        private Handling able;
        private bool rushing, chosen, caught;
        private float shown;

        public void Reset() { chosen = false; }

        // final: on the centreline or closing in on it, along metres from touchdown. ahead: metres to the turn onto final otherwise,
        // 0 or less in it or without one. slope: of the glide path, metres down per metre flown. turning: not on the ILS yet, so the speed
        // for the turn still holds, unless slowing down cannot wait.
        public float Next(Handling with, bool final, float along, float ahead, float outAt, float slope, bool turning = false)
        {
            if (final) ahead = along - outAt;
            // Another aircraft, style or load, or sent round again. Burning fuel is none of those.
            if (!chosen || with.Style != able.Style || Math.Abs(with.TurnSpeed - able.TurnSpeed) > able.TurnSpeed * 0.04f || (caught && !final))
            {
                shown = float.MaxValue;
                rushing = ahead > with.SlowBy * 1.3f;
            }
            able = with;
            chosen = true;
            caught = final;
            if (ahead <= with.SlowBy) rushing = false;
            float speed = rushing ? with.Cruise : with.TurnSpeed;
            if (final)
            {
                float arrive = with.Arrive(Math.Max(0f, along), slope);
                if (!turning || arrive < with.TurnSpeed * 0.95f) speed = Math.Min(speed, arrive);
            }
            return shown = Math.Min(shown, speed);
        }
    }

    // The heading marker: a heading to turn to and hold, as a controller would give it. It stands still on the compass until the way
    // in really asks for another one. How hard to turn to it is up to the pilot.
    public sealed class Marker
    {
        private float asked, shown, held;
        private bool set;

        public const float Hold = 5f;   // degrees the way in may change by before it says so
        private const float Slide = 40f; // degrees a second to go over to another heading, so that the eye can follow

        public void Reset() { set = false; }
        public float Asked { get { return asked; } }
        public float Turn { get { return held; } } // the same as Next, however far round

        // want: compass heading the way in asks for now. way: the one we go by, the nose and what the wind makes of it.
        // side: which way round to it, when that matters, see Join.Side.
        // Returns the degrees from there to the marker.
        public float Next(float want, float way, float seconds, float hold = Hold, int side = 0)
        {
            if (!set || Math.Abs(Guidance.Turn(asked, want)) > hold)
            {
                asked = Guidance.Wrap360(want);
                if (!set) shown = asked;
                set = true;
                held = Guidance.HoldSide(Guidance.Turn(way, asked), held);
            }
            float step = Math.Max(0f, seconds) * Slide;
            shown = Guidance.Wrap360(shown + Math.Max(-step, Math.Min(step, Guidance.Turn(shown, asked))));
            held = Guidance.HoldSide(Guidance.Turn(way, shown), held);
            if (side != 0)
            {
                float round = Guidance.Wrap360(side * Guidance.Turn(way, shown));
                held = side * (round > 345f ? round - 360f : round); // a little too far is no reason to go round again
            }
            return Math.Max(-45f, Math.Min(45f, held));
        }
    }

    // Whether there is something to do: not any more once it has been followed, and again when that has clearly not been so for a while.
    public sealed class Quiet
    {
        public const float Settled = 2f, Strayed = 3f; // seconds
        public bool Asking = true;
        private float clock;

        public void Set(bool asking)
        {
            Asking = asking;
            clock = 0f;
        }

        // fine: near enough. off: clearly not, which leaves something in between for a wobble.
        public void Next(bool fine, bool off, float seconds)
        {
            clock = (Asking ? fine : off) ? clock + Math.Max(0f, seconds) : 0f;
            if (clock >= (Asking ? Settled : Strayed)) Set(!Asking);
        }
    }

    // The way to fly until the ILS takes over: roughly there, anywhere within the band will do. It is there all the way, and stands
    // still on the compass once we are in it, until the next turn.
    public sealed class Band
    {
        public const float Wide = 15f; // degrees to either side of the middle
        public const float Far = Wide + Marker.Hold; // the middle may be that much behind, see Marker
        private const float Another = 10f; // a change of the way in by this much at once is the next turn
        private const float Jump = 45f;    // further than this it is not worth watching it slide over
        private readonly Marker marker = new Marker();
        private readonly Quiet quiet = new Quiet();
        private float last;
        private bool set;

        public float Turn;  // degrees to the middle of the band, however far round
        public float Fade;  // 1 when it shows, 0 when it doesn't, in between as it comes up
        public bool Shown { get; private set; }
        public bool Asking { get { return quiet.Asking; } } // for a turn, or it is being followed already
        public float Asked { get { return marker.Asked; } } // the heading in the middle of it

        public void Reset()
        {
            marker.Reset();
            quiet.Set(true);
            set = Shown = false;
            Fade = 0f;
        }

        // Even if we are nearly there: it was corrected, and is not to be missed.
        public void Again() { quiet.Set(true); }

        // The ILS shows the way.
        public void Rest(float want)
        {
            quiet.Set(false);
            last = want;
            set = true;
            Shown = false;
            Fade = 0f;
        }

        // want, way, side: as for Marker. near: at the place it points to, where the way there swings round and means nothing.
        public void Next(float want, float way, float seconds, int side, bool near)
        {
            float off = Math.Abs(Guidance.Turn(way, want));
            if (!Shown) marker.Reset(); // it comes up with the way as it is now
            if (!set || Math.Abs(Guidance.Turn(last, want)) > Another && off > Wide) quiet.Set(true);
            float behind = Math.Abs(Guidance.Turn(marker.Asked, want));
            if (quiet.Asking && behind > Marker.Hold && (side != 0 || behind > Jump)) marker.Reset();
            // While we are in it a small change of the way in is no reason to move it: we would only be chasing it.
            bool still = Shown && !quiet.Asking && (near || behind <= Wide);
            set = Shown = true;
            last = want;
            marker.Next(still ? marker.Asked : want, way, seconds, Marker.Hold, side);
            Turn = marker.Turn;
            quiet.Next(Math.Abs(Turn) <= Wide, !near && (off > Far || side != 0 && Math.Abs(Turn) > Far), seconds);
            Fade = Math.Min(1f, Fade + seconds * 4f);
        }
    }
}

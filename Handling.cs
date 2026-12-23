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
            return new Slowing(landing, most, 0.25f * pressure * gear / mass, rate);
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

    // How hard to fly the way in, gentlest first.
    public enum ApproachStyle { Relaxed, Normal, Aggressive, Combat }

    // What this aircraft can do at this weight, and so how to plan its way in.
    public sealed class Handling
    {
        private readonly float touch, load, limit, floor;
        private readonly bool hovers;
        private readonly ApproachStyle style;
        private readonly int kind;        // 0 heavy, 1 in between, 2 fighter
        private readonly Slowing slowing;
        public readonly bool Vertical;    // lands on its engines
        public readonly float Wing;       // landing speed on the wing
        public readonly float Top;        // no point in planning faster than this
        public readonly float TurnSpeed;  // for the turn onto final
        public readonly float TurnRadius; // of that turn
        public readonly float SwingSpeed; // for any other turn
        public readonly float Nearest;    // line up at least this far out
        public readonly float Settle;     // metres before touchdown to be at landing speed
        public readonly float Clear;      // metres to keep above hills on the way in
        public readonly float Climb, Descend; // metres up and down per metre flown, to plan heights with

        // Degrees of bank with fuel and weapons light, and full: heavy, in between, fighter.
        private static readonly float[][] Banks =
        {
            new[] { 45f, 30f, 45f, 30f, 45f, 30f },
            new[] { 45f, 32f, 50f, 38f, 52f, 42f },
            new[] { 45f, 35f, 55f, 45f, 60f, 50f },
            new[] { 50f, 40f, 62f, 52f, 70f, 60f },
        };

        // Share of the line-up distance in the settings, the same way.
        private static readonly float[][] Distances =
        {
            new[] { 1f, 1f, 1f }, new[] { 1f, 1f, 0.8f }, new[] { 1f, 1f, 0.625f }, new[] { 0.85f, 0.7f, 0.45f },
        };

        // touch: speed to arrive with, lower than wing for those that land on their engines. load: share of the maximum weight.
        // limit: the most g the airframe takes. floor: the game's own turning radius. nearest: the setting.
        // hovers: a helicopter, held up by its rotors.
        public Handling(float wing, float touch, bool vertical, float load, float limit, float floor, float nearest, ApproachStyle style, Slowing slowing, bool hovers = false)
        {
            this.touch = touch;
            Vertical = vertical;
            this.hovers = hovers;
            this.load = load;
            this.limit = limit;
            this.floor = floor;
            this.style = style;
            this.slowing = slowing;
            Wing = Math.Max(1f, wing);
            Top = Math.Max(Wing * 2f, 150f);
            kind = limit >= 7f ? 2 : limit >= 5.5f ? 1 : 0;
            Nearest = nearest * Distances[(int)style][kind]; // for the usual 4 km, fighters get 2.5 when aggressive and 1.8 in combat
            bool combat = style == ApproachStyle.Combat;
            Settle = combat ? 600f : 1000f;
            Clear = style == ApproachStyle.Relaxed ? 200f : style == ApproachStyle.Normal ? 150f : combat ? 70f : 100f;
            Climb = kind == 2 ? 0.15f : kind == 1 || hovers ? 0.12f : 0.07f;
            Descend = combat ? 0.12f : style == ApproachStyle.Aggressive ? 0.09f : 0.07f;
            float quickest = combat ? 1.6f : 1.4f; // for the turn onto final, in landing speeds

            // The turn ends at the line-up point, so it is flown at what can still be lost from about half way round it.
            // How far out that is depends on the turn in return; this settles in a few goes.
            TurnSpeed = Wing * 1.1f;
            for (int i = 0; i < 4; i++)
            {
                TurnRadius = Radius(Math.Max(Wing * 1.3f, TurnSpeed)); // some room for arriving a little fast
                float from = Join.LineUpDistance(Nearest, TurnRadius) + TurnRadius * 0.8f;
                TurnSpeed = Math.Max(Wing * 1.1f, Math.Min(Wing * quickest, Arrive(from, 0.05f)));
            }
            // Going round further out can be faster, but not so fast that it takes half the map.
            SwingSpeed = TurnSpeed;
            while (SwingSpeed < Top && Radius(SwingSpeed + 2f) <= Math.Max(2000f, TurnRadius * 1.4f)) SwingSpeed += 2f;
        }

        // Degrees to plan turns with: by what the airframe is built for, less when full, and never more than the wing
        // can hold up at that speed with a fifth in hand.
        public float Bank(float speed)
        {
            float[] banks = Banks[limit > 0f ? (int)style : 0];
            float light = banks[kind * 2], full = banks[kind * 2 + 1];
            float bank = light - (light - full) * Math.Max(0f, Math.Min(1f, (load - 0.6f) / 0.4f));
            double lift = slowing.Load * 0.8 * speed * speed / (Wing * Wing);
            return Math.Max(25f, Math.Min(bank, lift > 1.0 ? (float)(Math.Acos(1.0 / lift) * 180.0 / Math.PI) : 0f));
        }

        // A tenth wider than that, for flying it by hand.
        public float Radius(float speed)
        {
            speed = Math.Max(Wing, Math.Min(Top, speed));
            float radius = (float)(speed * speed / (9.81 * Math.Tan(Bank(speed) * Math.PI / 180.0))) * 1.1f;
            // Fighters are asked for more than the game's own pilots do with them, in combat everything but the heavies is.
            bool own = kind == 2 && style >= ApproachStyle.Normal || kind == 1 && style == ApproachStyle.Combat;
            return Math.Max(style == ApproachStyle.Combat ? 450f : 600f, Math.Max(own ? 0f : Math.Min(floor, 4000f), radius));
        }

        // For the turn we are in. Told to speed up, we will be going faster before it is over.
        public float RadiusNow(float speed, float target)
        {
            return Radius(Math.Max(speed, Math.Min(target, speed + 20f)));
        }

        // The fastest to be going this far from the touchdown point, to be at landing speed in time.
        public float Arrive(float remaining, float grade)
        {
            // Those that land on their engines also brake with them, which the drag knows nothing about.
            bool combat = style == ApproachStyle.Combat; // twice landing speed until 6 km out instead of 1.6 times until 10
            float early = combat ? Math.Max(0f, Math.Min(1f, (remaining - Settle) / 5400f)) : (Guidance.SpeedFactor(remaining) - 1f) / 0.6f;
            float vectored = touch + (Wing * (combat ? 2f : 1.6f) - touch) * early;
            if (hovers) return vectored; // and a helicopter has no wings to work it out from
            float speed = slowing.From(touch, remaining - Settle, grade, 2000f, combat ? 0.93f : 0.85f);
            return Vertical ? Math.Max(speed, vectored) : speed;
        }

        // Going too fast to be slow enough in time from this far out.
        // slope: of the glide path, metres down per metre flown.
        public bool TooFast(float speed, float along, float slope = 0.06f)
        {
            return speed > Arrive(along, slope) * 1.08f;
        }

        // Speed to fly now. toTurn: metres to the turn onto final, 0 in it, less than 0 when it is behind us.
        // turning: degrees left of the turn before that.
        // height: metres above the touchdown point, still to come down.
        public float Target(float remaining, float toTurn, float turning, float height, float slope = 0.06f)
        {
            // Never steeper than the glide slope: whoever is higher than that has more to sort out than speed.
            float grade = Math.Max(0f, Math.Min(slope, height / Math.Max(1f, remaining)));
            float speed = Math.Min(Top, Arrive(remaining, grade));
            if (toTurn < 0f) return speed;
            float swing = Top - Math.Max(0f, Top - SwingSpeed) * Math.Max(0f, Math.Min(1f, (turning - 10f) / 30f)); // eases off with the turn
            return Math.Min(Math.Min(speed, swing), slowing.From(TurnSpeed, toTurn, grade, 0f));
        }
    }
}

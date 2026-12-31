using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using ShortFinal;

static class Tests
{
    static int failed;
    static string skipped = "";

    static void Check(string what, bool ok)
    {
        if (!ok) { failed++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.5f; }

    // Keep the flight path marker on the circle and nothing else, a second behind it. The game's circle for comparison.
    static void FlyCircle(float glide, float speed, float along, float high, float right, bool game, out float sink, out float missed, out float beyond, out float pull, out float swung)
    {
        const float dt = 0.02f;
        float tan = (float)Math.Tan(glide * Math.PI / 180.0), path = speed * tan;
        float above = Math.Min(Guidance.LevelHeight, along * tan) + high, climb = -path, side = 0, first = Math.Sign(right);
        int stage = 0;
        pull = swung = 0;
        while (above > 0 && along > -2000)
        {
            stage = game ? 0 : Guidance.FlareStage(stage, path, above, along, glide);
            float lead = game ? Math.Max(1f, along * 0.1f) : Guidance.LeadDistance(along, speed);
            float slope = stage == 2 ? -Guidance.FlareSink(path, above) / speed : Guidance.LeadSlope(along, above, lead, glide, game ? float.MaxValue : Guidance.LevelHeight);
            float up = Math.Max(-5f, Math.Min(5f, slope * speed - climb)), across = Math.Max(-5f, Math.Min(5f, -right / lead * speed - side));
            if (along < 1000) pull = Math.Max(pull, Math.Max(Math.Abs(up), Math.Abs(across)));
            climb += up * dt;
            side += across * dt;
            above += climb * dt;
            right += side * dt;
            along -= speed * dt;
            swung = Math.Max(swung, -first * right);
        }
        sink = -climb;
        missed = Math.Abs(right);
        beyond = -along;
    }

    static Circuit Pattern(bool left, float slot, bool vtol)
    {
        Circuit c = new Circuit();
        c.Left = left;
        c.Offset = vtol ? 1852f : 4630f;
        c.Upwind = 926f;
        c.Beside = vtol ? 185f : 463f;
        c.Stagger = slot * (vtol ? 617f : 1800f);
        c.Length = vtol ? 250f : 1500f;
        c.Zone = vtol ? 0f : 160f;
        c.Radius = vtol ? 389f : 874f;
        return c;
    }

    // Flies the guidance with limited bank until touchdown. Returns metres off the centreline there,
    // or NaN if it never gets down facing the runway.
    static float Approach(Circuit c, float along, float right, float heading, float speed, out string legs, out int flips)
    {
        legs = "";
        flips = 0;
        float shown = 0f, held = 0f;
        Leg was = Leg.None;
        const float dt = 0.25f;
        float before = along;
        for (int i = 0; i < 6000; i++)
        {
            c.Fly(along, right, heading, speed);
            if (c.Leg != was) { legs += (legs == "" ? "" : ">") + c.Leg; was = c.Leg; }
            if (float.IsNaN(c.Steer) || float.IsNaN(c.Height)) return float.NaN;
            // A fast arrival slows down for landing from the base turn on, like a pilot would.
            if (speed > 110f && (c.Leg == Leg.Base || c.Leg == Leg.Final)) speed -= 2f * dt;
            float turnRate = (float)(9.81 / speed * 180.0 / Math.PI) * 0.85f;
            float turn = Guidance.Turn(heading, c.Steer);
            held = Guidance.HoldSide(turn, held);
            float now = Math.Max(-45f, Math.Min(45f, held));
            if (i > 0 && Math.Min(Math.Abs(now), Math.Abs(shown)) > 15f && now * shown < 0f) flips++; // swung from one side to the other at once
            shown = now;
            heading = Guidance.Wrap360(heading + Math.Max(-turnRate * dt, Math.Min(turnRate * dt, turn)));
            before = along;
            along -= (float)Math.Cos(heading * Math.PI / 180.0) * speed * dt;
            right += (float)Math.Sin(heading * Math.PI / 180.0) * speed * dt;
            if (before > 0f && along <= 0f && c.Leg == Leg.Final && Math.Abs(Guidance.Turn(0f, heading)) < 20f) return right;
        }
        return float.NaN;
    }

    static void TestCircuit()
    {
        // Every mix of circuit, side, slot, speed, start and heading, spread over half the processors.
        List<Action> runs = new List<Action>();
        object gate = new object();
        int flown = 0, bad = 0, longest = 0, flipped = 0;
        foreach (bool v in new[] { false, true })
        foreach (bool l in new[] { true, false })
        for (int n = 0; n < 4; n++)
        foreach (float m in v ? new[] { 45f, 62f } : new[] { 80f, 110f, 150f })
        {
            bool vtol = v, left = l;
            int slot = n;
            float speed = m;
            runs.Add(delegate
            {
                int count = 0, missed = 0, most = 0, swung = 0;
                string first = "";
                for (int x = -24000; x <= 24000; x += 3000)
                for (int y = -24000; y <= 24000; y += 3000)
                for (int h = 0; h < 360; h += 90)
                {
                    string legs;
                    int flips;
                    float off = Approach(Pattern(left, slot, vtol), x + 137, y + 71, h, speed, out legs, out flips);
                    count++;
                    if (flips > 0) swung++;
                    most = Math.Max(most, legs.Split('>').Length);
                    float allowed = Math.Abs(x) + Math.Abs(y) > 8000 ? 25f : 60f; // little room to line up from close in
                    if (!(Math.Abs(off) < allowed) && missed++ == 0) first = x + "," + y + " hdg " + h + ": " + off + " " + legs;
                }
                lock (gate)
                {
                    flown += count;
                    bad += missed;
                    flipped += swung;
                    longest = Math.Max(longest, most);
                    if (missed > 0) Console.WriteLine("  " + (vtol ? "vtol " : "") + (left ? "left" : "right") + " slot " + (slot + 1) + " " + speed + " m/s: " + missed + " missed, first from " + first);
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        Console.WriteLine(flown + " approaches flown, " + bad + " missed, at most " + longest + " legs, " + flipped + " with the compass marker swinging across");
        Check("every approach reaches the runway", bad == 0);
        // The few left start on top of the pattern, where another way in really is better a moment later.
        Check("the compass marker does not swing about", flipped < flown / 100);
        Check("the leg shown does not flicker", longest <= 10); // two trips round at most

        string path;
        int swings;
        Circuit c = Pattern(true, 0, false);
        Approach(c, 760, -4630, 180, 100, out path, out swings);
        Check("downwind, base, final: " + path, path == "Downwind>Base>Final");
        c = Pattern(true, 0, false);
        c.Leg = Leg.Final;
        Approach(c, -300, 100, 0, 100, out path, out swings);
        Check("go around: " + path, path == "Upwind>Crosswind>Downwind>Base>Final");

        c = Pattern(true, 0, false);
        c.Fly(760, -4630, 180, 100);
        Check("downwind level at 1500 ft", Near(c.Height, 457.2f) && !c.Descending);
        Check("downwind steady on its line", Near(c.Cross, 0) && Near(Math.Abs(c.Steer), 180));
        c.Fly(760, -4900, 180, 100); // outside a left-hand downwind, so left of course and right of the leg
        Check("outside downwind reads right", c.Cross > 0 && Guidance.Turn(180, c.Steer) < 0);
        c = Pattern(true, 0, false);
        c.Fly(4790, -2000, 90, 100);
        Check("base descends to final", c.Leg == Leg.Base && c.Descending && Near(c.Height, 0.06f * 6790));
        c.Fly(3000, 0, 0, 100);
        Check("final height on the slope", c.Leg == Leg.Final && Near(c.Height, 180));
        c = Pattern(true, 0, false);
        c.Fly(-15000, -9000, 90, 100);
        Check("joining at pattern height", c.Leg == Leg.Entry && Near(c.Height, 457.2f));
        c = Pattern(true, 0, false);
        c.Fly(20000, 3000, 0, 100);
        Check("straight in joins on the glide path", c.Leg == Leg.StraightIn && c.ToX > 0 && Near(c.Height, 0.06f * (c.ToX + c.Zone)));
        c = Pattern(true, 0, false);
        c.Fly(-100, 20, 0, 60);
        Check("flare stays on final", c.Leg == Leg.Final);
    }

    // What a flight was like for the pilot.
    sealed class Flight
    {
        public TextWriter Trace;
        public float Rises;       // m/s the target speed went up by in all, once under way, without being sent round
        public float Lining, Stirs; // seconds with the marker, and of those with it moving on the compass
        public float Alpha;       // the highest angle of attack flown on the wing, degrees, following speed and marker
        public float Pull;        // the most g
        public float At, Off;     // metres out and off the centreline when final began
        public float Late;        // most metres off on final with 1000 m to go or less, or the last part of a shorter one
        public float Seconds, Speed; // to touchdown, and the target there
        public int Shows;         // times the band asked for a turn
        public float Following;   // seconds until that was done
        public bool Showing;
        public Random Human;      // flies by hand: stops turning anywhere within the band, wanders, is late, banks less, minds the speed roughly
        public int Asks;          // headings asked for one after the other, each more than 10 degrees from the one before
        public string Why = "";   // what each was for
        public float Asked = float.NaN;
        public int Swaps;         // times the marker went from one side right to the other
    }

    // Flies the way onto final with limited bank and a roll that lags, from a start in the frame of Guidance, keeping up with the marker.
    // plan: what the mod thinks the aircraft can do. lazy: degrees less bank than that. tightest: metres, whatever the bank.
    // arrived: speed when it should be down to landing speed, in landing speeds, less than 0 for a start that was too fast already. Returns metres off the centreline at touchdown, or NaN.
    // deck: a ship under way, or with its speed against us, wind.
    static float Lineup(float along, float right, float heading, float speed, Handling plan, Slowing slowing, float touch, float lazy, float tightest,
        out float across, out int changes, out float flown, out float arrived, Deck deck = null, bool turning = false, Hills hills = null, Flight log = null, float slop = 0f)
    {
        const float dt = 0.2f;
        Join join = new Join();
        Pace pace = new Pace();
        Band band = new Band();
        float rate = 0f, from = Math.Sign(right), height = hills != null ? hills.Start : Guidance.LevelHeight, aim = speed, slope = (float)Math.Tan(plan.Glide * Math.PI / 180.0), trackWas = 0f, shownWas = 0f, hold = heading;
        bool was = false, hopeless = false;
        Random human = log != null ? log.Human : null;
        float stop = 0f, wander = 0f, seenFor = 0f, bankPart = human != null ? 0.55f + 0.45f * (float)human.NextDouble() : 1f, pacePart = human != null ? 0.92f + 0.2f * (float)human.NextDouble() : 1f;
        across = flown = arrived = 0f;
        changes = 0;
        for (int i = 0; i < 20000 && flown < 150000f; i++)
        {
            // The mod sees speeds relative to the deck, but headings are the aircraft's own.
            float ahead = 0f, aside = 0f, ground = speed, drift = 0f;
            if (deck != null)
            {
                ahead = deck.Speed * (float)Math.Cos(deck.Angle * Math.PI / 180.0);
                aside = -deck.Speed * (float)Math.Sin(deck.Angle * Math.PI / 180.0);
                double x = speed * Math.Cos(heading * Math.PI / 180.0) - ahead, y = speed * Math.Sin(heading * Math.PI / 180.0) - aside;
                ground = (float)Math.Sqrt(x * x + y * y);
                drift = Guidance.Drift((float)Math.Sin(heading * Math.PI / 180.0), (float)Math.Cos(heading * Math.PI / 180.0), (float)y, (float)x);
            }
            float track = Guidance.Turn(0f, heading + drift);
            Relief relief = hills == null || hills.Blind ? null : hills.Relief;
            join.Seconds = plan.Aim; join.Tight = plan.Tight(ground);
            join.Fly(along, right, track, ground, plan.RadiusNow(ground, aim), plan.TurnRadius, plan.Nearest, plan.TooFast(ground, along, slope), relief, height, relief != null && i % 5 == 0);
            bool final = join.Closing;
            float before_ = aim;
            aim = pace.Next(plan, final, along, join.ToTurn, join.Out, slope, !join.Beam && !join.Final);
            float target = deck != null && plan.Vertical ? Guidance.CatchUp(aim, ahead) : aim;
            if (float.IsNaN(join.Steer) || float.IsNaN(join.Remaining) || float.IsNaN(aim)) return float.NaN;
            if (i > 0 && was && !final) changes++;
            // The band is gone as soon as the diamond moves. Until then the pilot keeps it roughly ahead, off the middle by slop. Then toward the diamond, less the nearer it is to the middle, and
            // by looking out of the window for the last bit.
            bool ils = along < 10000f && (join.Beam || join.Final);
            bool seen = band.Shown;
            if (ils) band.Rest(join.Steer);
            else
            {
                if (join.Again && Math.Abs(Guidance.Turn(track, join.Steer)) > Band.Wide) band.Again();
                band.Next(join.Steer, track, dt, join.Side, join.Near);
            }
            float shown = Math.Max(-45f, Math.Min(45f, band.Turn));
            if (log != null && !ils)
            {
                if (band.Asking && !log.Showing) log.Shows++;
                if (band.Asking) log.Following += dt;
            }
            if (log != null) log.Showing = !ils && band.Asking;
            if (log != null && !ils && band.Shown && band.Fade > 0f)
            {
                float middle = Guidance.Turn(0f, band.Asked);
                if (float.IsNaN(log.Asked) || Math.Abs(Guidance.Turn(log.Asked, middle)) > 10f)
                {
                    log.Asks++;
                    log.Why += string.Format(" {0:0}s:{1}{2:0}{3}", i * dt, join.Leg, middle, seen ? "" : "*");
                    log.Asked = middle;
                }
            }
            if (human != null)
            {
                // A new place to stop at with every cue, two seconds to notice it, and a heading that wanders by some degrees all the time.
                if (Math.Abs(band.Turn) > Band.Wide && !ils) { if (seenFor == 0f) stop = (float)(human.NextDouble() * 24.0 - 12.0); seenFor += dt; } else seenFor = 0f;
                wander += -wander * dt / 12f + (float)(human.NextDouble() - 0.5) * 3.2f;
                if (seenFor > 2f) hold = track + band.Turn + (band.Turn > 0f ? -1f : 1f) * Math.Abs(stop);
            }
            float follow = !ils ? human != null ? Math.Max(-45f, Math.Min(45f, Guidance.Turn(track, hold + wander))) : Math.Max(-45f, Math.Min(45f, band.Turn + slop)) : Guidance.Turn(track, along < 1500f ? Guidance.Capture(right, Math.Max(60f, ground * 5f)) : Math.Max(-20f, Math.Min(20f, Guidance.Localizer(right, along) * 20f)));
            if (log != null && log.Trace != null && i % 10 == 0) log.Trace.WriteLine("{0:0} s along {1:0} right {2:0} track {3:0} speed {4:0} asked {5:0}, {6}, steer {7:0} marker {8:0}, left {9:0} out {10:0} to turn {11:0}", i * dt, along, right, track, speed, aim, join.Final ? "FINAL" : join.Closing ? "closing" : "planned", join.Steer, shown, join.Remaining, join.Out, join.ToTurn);
            if (log != null)
            {
                if (i > 0 && !(was && !final)) log.Rises += Math.Max(0f, aim - before_);
                // On the compass: what is left after our own turning.
                if (!ils) log.Lining += dt;
                if (i > 0 && !ils && seen && band.Shown && Math.Abs(shown) < 45f && Math.Abs(shownWas) < 45f && Math.Abs(shown - shownWas + Guidance.Turn(trackWas, track)) / dt > 1f) log.Stirs += dt;
                if (i > 0 && !ils && seen && band.Shown && Math.Min(Math.Abs(shown), Math.Abs(shownWas)) > 10f && shown * shownWas < 0f) log.Swaps++;
                if (join.Final && log.At == 0f) { log.At = along; log.Off = Math.Abs(right); }
                if (!join.Final && final == false) log.At = 0f;
                if (join.Final && along < Math.Min(1000f, plan.Nearest * 0.4f) && along > 0f) log.Late = Math.Max(log.Late, Math.Abs(right));
                log.Seconds += dt;
                log.Speed = aim;
                double g = 1.0 / Math.Cos(Math.Min(80.0, Math.Atan(Math.Abs(rate) * Math.PI / 180.0 * speed / 9.81) * 180.0 / Math.PI) * Math.PI / 180.0);
                log.Pull = Math.Max(log.Pull, (float)g);
                for (float a = 0f; a <= 19f && !plan.Vertical; a += 0.25f)
                    if (slowing.HoldsAt(a) * speed * speed / (plan.Wing * plan.Wing) >= g || a == 19f) { log.Alpha = Math.Max(log.Alpha, a); break; }
            }
            shownWas = shown;
            trackWas = track;
            was = final;
            float down;
            if (hills == null) down = height - Guidance.ApproachHeight(final ? along : 99999f, plan.Glide);
            else down = hills.Fly(join, plan, along, right, height, speed, dt, i == 0);
            height -= down;
            // Slows no better than it can, less a tenth, and coming down the slope makes that harder.
            float brake = (slowing.At(speed) + (final && along < 3000f ? slowing.Wheels(speed) : 0f)) * 0.9f - (down > 0f ? 9.81f * slope : 0f);
            speed += Math.Max(-brake, Math.Min(1.5f, target * (ils ? 1f : pacePart) - speed)) * dt;
            float most = (float)(9.81 * Math.Tan(Math.Max(15f, plan.Bank(speed) * bankPart - lazy) * Math.PI / 180.0) / speed * 180.0 / Math.PI);
            if (tightest > 0f) most = Math.Min(most, (float)(speed / tightest * 180.0 / Math.PI));
            float want = Math.Max(-most, Math.Min(most, follow * 0.5f));
            rate += (want - rate) * dt / 1.2f; // rolls in over a few seconds
            heading = Guidance.Wrap360(heading + rate * dt);
            float before = along;
            along -= (float)Math.Cos(heading * Math.PI / 180.0) * speed * dt;
            right += (float)Math.Sin(heading * Math.PI / 180.0) * speed * dt;
            if (deck != null)
            {
                along += ahead * dt;
                right -= aside * dt;
                if (turning && i * dt > 30f && i * dt < 30f + 90f / Deck.Turn) // through 90 degrees, and our frame with it
                {
                    double by = Deck.Turn * dt * Math.PI / 180.0, x = along, y = right;
                    along = (float)(x * Math.Cos(by) - y * Math.Sin(by));
                    right = (float)(y * Math.Cos(by) + x * Math.Sin(by));
                    heading = Guidance.Wrap360(heading - Deck.Turn * dt);
                }
            }
            flown += speed * dt;
            if (i == 0 && speed > plan.Arrive(join.Remaining, slope)) hopeless = true; // no aircraft could be slow enough in time
            if (before > plan.Settle && along <= plan.Settle && final) arrived = hopeless ? -speed / touch : speed / touch;
            across = Math.Max(across, -from * right);
            if (before > 0f && along <= 0f && final && Math.Abs(Guidance.Turn(0f, heading + drift)) < 10f) return right;
        }
        return float.NaN;
    }

    // Ground to fly over, and a pilot who follows the TGT altitude as well as the aircraft climbs.
    sealed class Hills
    {
        public Relief Relief = new Relief();
        public Relief.Ground Fine; // what is really under us, where Relief has it in coarse squares
        public bool Blind;         // guided as if the ground were flat
        public float Start, Least, LeastAlong, LeastRight, Glide;
        public float Warned, Lacking; // seconds from the first warning to the lowest point, and metres too low then
        private float climb, caught, clock, since;

        public float Fly(Join join, Handling plan, float along, float right, float height, float speed, float dt, bool first)
        {
            if (first)
            {
                climb = caught = clock = Warned = Lacking = 0f;
                since = -1f;
                Least = 99999f;
            }
            clock += dt;
            if (since < 0f && !Blind && join.Short > Relief.Warn)
            {
                since = clock;
                Lacking = join.Short;
            }
            Slopes slopes = Blind ? new Slopes(plan.Glide) : Relief.Slopes;
            caught = join.Closing ? Math.Max(caught, Math.Max(1f, along)) : 0f;
            float at = join.Closing ? caught : join.Out;
            Glide = slopes.Glide(at);
            float want = Guidance.ApproachHeight(join.Closing ? along : join.Out, Glide, slopes.Level(at));
            if (!Blind && join.Need > want + (join.Closing ? 10f : 0f)) want = (float)Math.Ceiling(join.Need / 30f) * 30f;
            // Down no steeper than half as much again as planned with, up no better than the aircraft can, and 3 seconds behind.
            float to = Math.Max(-plan.Descend * 1.5f * speed, Math.Min(plan.Climb * speed, (want - height) / 4f - (join.Closing && along < 12000f && want < slopes.Level(at) - 1f ? speed * (float)Math.Tan(Glide * Math.PI / 180.0) : 0f)));
            climb += (to - climb) * dt / 3f;
            float clear = height + climb * dt - Fine(along, right);
            if (along > 1000f && clear < Least)
            {
                Least = clear;
                LeastAlong = along;
                LeastRight = right;
                Warned = since < 0f ? 0f : clock - since;
            }
            return -climb * dt;
        }

    }

    static float Ridge(float along, float right, float at, float from, float to, float high)
    {
        float wide = 600f, away = Math.Abs(along - at);
        return right < from || right > to || away > wide ? 0f : high * (1f - away / wide);
    }

    // Made-up hills, where it is clear what ought to happen.
    static void TestHills()
    {
        Slopes none = new Slopes(3.434f);
        for (int i = 0; i < none.Count; i++) none.Set(i, 0f);
        Check("flat ground leaves the glide path alone", none.Glide(12000) == 3.434f && none.Level(12000) == Guidance.LevelHeight && Near(none.Height(3000), Guidance.ApproachHeight(3000, 3.434f)));
        Slopes hill = new Slopes(3.434f);
        hill.Set(50, 400f); // 400 m high, 5 km out
        Check("a hill on the way is cleared by 50 m", hill.Glide(6000) > 5f && Guidance.PathHeight(5000, hill.Glide(6000)) >= 449f);
        Check("but not by those who join after it", hill.Glide(4000) == 3.434f);
        Check("one far out raises the level part", Near(FarHill().Level(14000), 750f) && FarHill().Level(9000) == Guidance.LevelHeight);
        hill.Set(20, 400f);
        Check("a cliff close in is owned up to", hill.Blocked(6000) && hill.Glide(6000) == Slopes.Steepest);

        // With a flat Relief everything goes as without one.
        Handling able = Array.Find(planes, p => p.Name.StartsWith("KR-67")).Able(true, ApproachStyle.Aggressive);
        Relief flat = new Relief();
        flat.Set(able);
        flat.Slopes = none;
        flat.Top = (a, r) => 0f;
        int differ = 0;
        for (int x = -15000; x <= 15000; x += 3000)
            for (int y = -15000; y <= 15000; y += 3000)
                for (int h = 0; h < 360; h += 60)
                {
                    Join plain = new Join(), other = new Join();
                    plain.Fly(x + 137, y + 71, h, 110, able.RadiusNow(110, 0), able.TurnRadius, able.Nearest, false);
                    other.Fly(x + 137, y + 71, h, 110, able.RadiusNow(110, 0), able.TurnRadius, able.Nearest, false, flat, 457f, true);
                    if (plain.Steer != other.Steer || plain.Final != other.Final || plain.Out != other.Out || other.Short > 0f) differ++;
                }
        Check("flat ground changes nothing: " + differ, differ == 0);

        // Nothing known yet is not a reason to do anything either.
        flat.Top = (a, r) => float.NaN;
        Join early = new Join();
        early.Fly(-5000, 6000, 180, 110, able.RadiusNow(110, 0), able.TurnRadius, able.Nearest, false, flat, 457f, true);
        Check("ground not looked up yet asks for no height", early.Need == float.MinValue && early.Short == 0f);

        // A wall of 1500 m on the right from the far side of the runway to 9 km out: come round the left, or over it with room to come down.
        foreach (string name in new[] { "KR-67", "C-75", "UH-90" })
        foreach (ApproachStyle style in new[] { ApproachStyle.Relaxed, ApproachStyle.Aggressive, ApproachStyle.Combat })
        foreach (bool blind in new[] { true, false })
        {
            Plane plane = Array.Find(planes, p => p.Name.StartsWith(name));
            Handling plan = plane.Able(true, style);
            Hills hills = new Hills();
            hills.Blind = blind;
            hills.Relief.Set(plan);
            Relief.Ground ground = (a, r) => Math.Max(Ridge(a, r, 7000f, -30000f, 30000f, 500f), Ridge(r, a, 3500f, -9000f, 9000f, 700f));
            hills.Fine = ground;
            hills.Relief.Top = (a, r) => Math.Max(ground(a, r), Math.Max(ground(a + 200, r), Math.Max(ground(a - 200, r), Math.Max(ground(a, r + 200), ground(a, r - 200)))));
            hills.Relief.Slopes = new Slopes(plan.Glide);
            for (int i = 5; i < hills.Relief.Slopes.Count; i++) hills.Relief.Slopes.Set(i, hills.Relief.Top(i * 100f, 0f));
            int hit = 0, missed = 0, flown = 0;
            string first = "";
            foreach (float from in new[] { 14000f, 20000f })
            for (int side = 0; side < 360; side += 30)
            for (int turned = 0; turned < 360; turned += 120)
            {
                float across, km, fast;
                int changes;
                hills.Start = 500f;
                float at = Lineup(from * (float)Math.Cos(side * Math.PI / 180.0), from * (float)Math.Sin(side * Math.PI / 180.0), turned, plan.Wing * 1.6f, plan, plane.Slows(true), plane.Touch(true), 0f, 0f, out across, out changes, out km, out fast, null, false, hills);
                flown++;
                if (!(Math.Abs(at) < 20f)) missed++;
                if (hills.Least < 0f && hit++ == 0) first = ", first from " + from + " " + side + " hdg " + turned + ": " + hills.Least + " at " + hills.LeastAlong + " " + hills.LeastRight + " warned " + hills.Warned;
            }
            Console.WriteLine("  ridges, " + plane.Name + " " + style.ToString().ToLowerInvariant() + (blind ? ", as if flat: " : ", seeing them: ") + flown + " flown, " + missed + " missed, " + hit + " into them" + first);
            if (!blind) Check(plane.Name + " gets over the ridges", hit == 0 && missed == 0);
            else Check("the ridges are in the way", hit > flown / 5);
        }

        // The way round the traffic pattern, as looked at for its heights, ends at the turn onto final.
        foreach (bool left in new[] { true, false })
        {
            Circuit c = Pattern(left, 0, false);
            c.Fly(760, left ? -4630 : 4630, 180, 100);
            float[] x = new float[160], y = new float[160];
            int n = c.Ahead(760, left ? -4630 : 4630, 300f, x, y);
            bool even = true;
            for (int i = 1; i < n; i++) even &= Math.Sqrt((x[i] - x[i - 1]) * (x[i] - x[i - 1]) + (y[i] - y[i - 1]) * (y[i] - y[i - 1])) < 301f;
            Check("points round the pattern: " + n + " to " + x[n - 1] + " " + y[n - 1], even && n > 20 && Math.Abs(x[n - 1] - 4790) < 301f && Math.Abs(y[n - 1]) < 301f);
        }
    }

    static Slopes FarHill()
    {
        Slopes far = new Slopes(3.434f);
        far.Set(120, 700f);
        return far;
    }

    // The heights of a whole map, every 50 m, and the highest in squares of 400 m as the mod looks them up.
    sealed class Map
    {
        private readonly int across, up;
        private readonly float cell, x0, z0;
        private readonly short[] fine, coarse;
        private const int Join = 8;

        public Map(string file)
        {
            using (BinaryReader r = new BinaryReader(File.OpenRead(file)))
            {
                across = r.ReadInt32();
                up = r.ReadInt32();
                cell = r.ReadSingle();
                x0 = r.ReadSingle();
                z0 = r.ReadSingle();
                fine = new short[across * up];
                Buffer.BlockCopy(r.ReadBytes(fine.Length * 2), 0, fine, 0, fine.Length * 2);
            }
            coarse = new short[across / Join * (up / Join)];
            for (int j = 0; j < up; j++)
                for (int i = 0; i < across; i++)
                {
                    int k = j / Join * (across / Join) + i / Join;
                    coarse[k] = Math.Max(coarse[k], fine[j * across + i]);
                }
        }

        public float Fine(double x, double z) { return At(fine, across, up, cell, x, z); }
        public float Coarse(double x, double z) { return At(coarse, across / Join, up / Join, cell * Join, x, z); }

        private float At(short[] from, int wide, int high, float size, double x, double z)
        {
            int i = (int)Math.Floor((x - x0) / size), j = (int)Math.Floor((z - z0) / size);
            return i < 0 || j < 0 || i >= wide || j >= high ? 0f : from[j * wide + i];
        }
    }

    sealed class Strip
    {
        public string Name;
        public Map Map;
        public double X, Z, Sin, Cos;
        public float Height;
        public Slopes Slopes = new Slopes(3.434f);

        public Strip(string name, Map map, float course, double x, double z, float height)
        {
            Name = name;
            Map = map;
            X = x;
            Z = z;
            Height = height;
            Sin = Math.Sin(course * Math.PI / 180.0);
            Cos = Math.Cos(course * Math.PI / 180.0);
            for (int i = 5; i < Slopes.Count; i++) // as Ground does in the game
            {
                float top = float.MinValue, wide = Relief.Beside(i * Slopes.Step);
                for (float along = i * Slopes.Step - 50f; along <= i * Slopes.Step + 50f; along += 25f)
                    for (float right = -wide - 50f; right <= wide + 50f; right += 25f)
                        top = Math.Max(top, Fine(along, right));
                Slopes.Set(i, top);
            }
        }

        public float Fine(float along, float right) { return Map.Fine(X - Sin * along + Cos * right, Z - Cos * along - Sin * right) - Height; }
        public float Coarse(float along, float right) { return Map.Coarse(X - Sin * along + Cos * right, Z - Cos * along - Sin * right) - Height; }
    }

    // Down to every runway of the game's maps with the real mountains in the way, if their heights are there: maps/ is not in the repository.
    static void TestMaps(string only, string setting)
    {
        string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "maps");
        if (!File.Exists(Path.Combine(folder, "runways.txt")))
        {
            skipped = ", but the real mountains were NOT tested: no map heights here";
            return;
        }
        Dictionary<string, Map> maps = new Dictionary<string, Map>();
        List<Strip> strips = new List<Strip>();
        foreach (string line in File.ReadAllLines(Path.Combine(folder, "runways.txt")))
        {
            string[] p = line.Split('|');
            System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;
            if (!maps.ContainsKey(p[0])) maps[p[0]] = new Map(Path.Combine(folder, p[0] + ".bin"));
            Strip s = new Strip(p[1] + " " + p[2], maps[p[0]], float.Parse(p[3], plain), double.Parse(p[5], plain), double.Parse(p[6], plain), float.Parse(p[7], plain));
            if (only == null || s.Name.Contains(only)) strips.Add(s);
        }
        int steep = 0;
        float most = 0f;
        foreach (Strip s in strips)
        {
            float glide = s.Slopes.Glide(12000f);
            if (glide > 3.5f) steep++;
            most = Math.Max(most, glide);
            Check(s.Name + " has a way down", !s.Slopes.Blocked(12000f));
        }
        Console.WriteLine(strips.Count + " runway ends, " + steep + " with a steeper glide path for somebody lined up 12 km out, " + most.ToString("0.0") + " degrees at most");

        object gate = new object();
        List<Action> runs = new List<Action>();
        SortedDictionary<string, int[]> tally = new SortedDictionary<string, int[]>();
        List<string> worst = new List<string>();
        int unwarned = 0;
        string[][] flown = { new[] { "KR-67", "Combat" }, new[] { "KR-67", "Aggressive" }, new[] { "A-19", "Normal" }, new[] { "C-75", "Aggressive" }, new[] { "Alkyon", "Relaxed" }, new[] { "UH-90", "Aggressive" } };
        bool quick = Environment.GetEnvironmentVariable("QUICK") != null;
        foreach (string[] f in flown)
        foreach (bool b in new[] { true, false })
        foreach (Strip s in strips)
        {
            Plane plane = Array.Find(planes, p => p.Name.Contains(f[0]));
            ApproachStyle style = (ApproachStyle)Enum.Parse(typeof(ApproachStyle), f[1]);
            if (setting != null && setting != f[1]) continue;
            if (b && !quick) continue; // how it would be without, for comparison
            Strip strip = s;
            bool blind = b;
            string key = plane.Name + " " + f[1].ToLowerInvariant() + (blind ? ", as if flat" : ", seeing hills");
            tally[key] = new int[6];
            runs.Add(delegate
            {
                Handling plan = plane.Able(true, style);
                Hills hills = new Hills();
                hills.Blind = blind;
                hills.Fine = strip.Fine;
                hills.Relief.Top = strip.Coarse;
                hills.Relief.Slopes = new Slopes(plan.Glide);
                for (int i = 0; i < strip.Slopes.Count; i++) hills.Relief.Slopes.Set(i, strip.Slopes.Highest(i));
                hills.Relief.Set(plan);
                foreach (float from in quick ? new[] { 14000f } : new[] { 8000f, 18000f })
                for (int side = 0; side < 360; side += quick ? 90 : 45)
                {
                    float along = from * (float)Math.Cos(side * Math.PI / 180.0), right = from * (float)Math.Sin(side * Math.PI / 180.0), off, across, km, fast;
                    int changes, heading = (side * 7 + 45) % 360;
                    // 300 m over whatever is within a few hundred metres, at a speed to cruise at.
                    hills.Start = Math.Max(500f, strip.Coarse(along, right) + 300f);
                    off = Lineup(along, right, heading, plan.Wing * 1.6f, plan, plane.Slows(true), plane.Touch(true), 0f, 0f, out across, out changes, out km, out fast, null, false, hills);
                    lock (gate)
                    {
                        int[] n = tally[key];
                        n[0]++;
                        if (!(Math.Abs(off) < 20f)) n[1]++;
                        if (hills.Least < 0f) n[2]++;
                        else if (hills.Least < 30f) n[3]++;
                        if (!blind && (!(Math.Abs(off) < 20f) || hills.Least < 0f && hills.Warned < 10f)) unwarned++;
                        if (changes > 0) n[4]++;
                        n[5] += (int)(km / 100f);
                        if (!blind && (!(Math.Abs(off) < 20f) || hills.Least < 0f)) worst.Add(string.Format("  {0} {1} from {2:0} km {3} hdg {4}: {5:0} m off, least {6:0} m above ground at {7:0} {8:0}, warned {9:0} s before it of being {10:0} m too low", key, strip.Name, from / 1000f, side, heading, off, hills.Least, hills.LeastAlong, hills.LeastRight, hills.Warned, hills.Lacking));
                    }
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        foreach (KeyValuePair<string, int[]> k in tally)
            Console.WriteLine("  " + k.Key.PadRight(44) + k.Value[0] + " flown, " + k.Value[1] + " missed, " + k.Value[2] + " into the ground, " + k.Value[3] + " within 30 m of it, " + k.Value[4] + " sent round again, " + (k.Value[5] / 10f / Math.Max(1, k.Value[0])).ToString("0.0") + " km on average");
        // Somebody low and heavy in front of a mountain has to be told in time to do something else.
        worst.Sort();
        for (int i = 0; i < worst.Count && i < 25; i++) Console.WriteLine(worst[i]);
        int all = 0;
        foreach (int[] n in tally.Values) all += n[0];
        Check("no mountain is flown into without a warning", unwarned == 0);
        Check("and hardly any with one: " + worst.Count + " of " + all, worst.Count * 1000 <= all);
    }

    static void TestJoin()
    {
        // The loaded C-75 in the recording this was written for: 368 of 370 t, 179 m/s, heading 251 for runway course 150.
        float across, flown, arrived;
        int changes;
        Slowing drag = Array.Find(planes, p => p.Name == "C-75 Mercator").Full;
        Handling plan = new Handling(90, 90, false, 1f, 3f, 1500f, 4000f, ApproachStyle.Aggressive, drag);
        float off = Lineup(2330, -7863, 101, 179, plan, drag, 90, 0, 0, out across, out changes, out flown, out arrived);
        Console.WriteLine("loaded C-75, turning onto it: " + off.ToString("0") + " m off at touchdown, went " + across.ToString("0") + " m through the centreline, " + (flown / 1000f).ToString("0") + " km flown, " + Math.Abs(arrived).ToString("0.00") + " times landing speed a kilometre out");
        Check("a loaded transport gets down at the first try", Math.Abs(off) < 20f && changes == 0 && flown < 35000f && Math.Abs(arrived) > 0.9f && Math.Abs(arrived) < 1.1f);
        off = Lineup(2330, -7863, 101, 126, plan, drag, 90, 0, 0, out across, out changes, out flown, out arrived);
        Check("slowed down, it stays on its side of the runway", Math.Abs(off) < 20f && across < 150f && flown < 25000f);

        int bad = 0, count = 0, lost = 0;
        object gate = new object();
        List<Action> runs = new List<Action>();
        // landing speed, load, most g of the airframe
        foreach (float[] a in new[] { new[] { 90f, 1f, 3f }, new[] { 70f, 0.6f, 9f }, new[] { 50f, 0.8f, 0f } })
        foreach (float m in new[] { 1f, 1.5f, 2f, 3f })
        {
            float[] plane = a;
            float speed = a[0] * m;
            runs.Add(delegate
            {
                int n = 0, missed = 0, again = 0;
                string first = "";
                Slowing slow = new Slowing(plane[0], 1.8f, 0.3f, 0.8f, 1.2f, 2f, 3f);
                Handling able = new Handling(plane[0], plane[0], false, plane[1], plane[2], 0f, 4000f, plane[2] > 0f ? ApproachStyle.Aggressive : ApproachStyle.Relaxed, slow);
                for (int x = -20000; x <= 20000; x += 4000)
                for (int y = -20000; y <= 20000; y += 4000)
                for (int h = 0; h < 360; h += 45)
                {
                    float over, far, fast;
                    int times;
                    float at = Lineup(x + 137, y + 71, h, speed, able, slow, plane[0], 0, 0, out over, out times, out far, out fast);
                    n++;
                    if (times > 0) again++;
                    if (!(Math.Abs(at) < 20f) && (missed++ == 0 || Environment.GetEnvironmentVariable("ALL") != null)) first += " | " + (x + 137) + "," + (y + 71) + " hdg " + h + ": " + at;
                }
                lock (gate)
                {
                    count += n;
                    bad += missed;
                    lost += again;
                    if (missed > 0) Console.WriteLine("  landing speed " + plane[0] + " at " + speed + ": " + missed + " missed, first from " + first);
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        Console.WriteLine(count + " line-ups flown, " + bad + " missed, " + lost + " sent round again");
        Check("every line-up ends on the centreline", bad == 0);
        Check("final is not lost once caught", lost < count / 100);
        Handling light = new Handling(70, 70, false, 0.6f, 3f, 0f, 4000f, ApproachStyle.Aggressive, drag), jet = new Handling(70, 70, false, 0.6f, 9f, 1500f, 4000f, ApproachStyle.Aggressive, drag);
        Check("a turn made faster is wider", plan.Radius(179) > plan.Radius(110) * 1.8f);
        Check("heavier needs a wider turn", new Handling(90, 90, false, 1f, 3f, 0f, 4000f, ApproachStyle.Aggressive, drag).Radius(140) > new Handling(90, 90, false, 0.6f, 3f, 0f, 4000f, ApproachStyle.Aggressive, drag).Radius(140) * 1.3f);
        Check("a light, slow aircraft still lines up at the set distance", Join.LineUpDistance(light.Nearest) < 6000f);
        Check("a fighter lines up closer and turns harder", Join.LineUpDistance(jet.Nearest) < Join.LineUpDistance(light.Nearest) && jet.Bank(110) > light.Bank(110));
        Handling calm = new Handling(70, 70, false, 0.6f, 9f, 1500f, 4000f, ApproachStyle.Relaxed, drag);
        Check("unless told to take it easy", calm.Nearest > jet.Nearest * 1.5f && calm.TurnPull < 1.35f);
        Pace pace = new Pace();
        float quick = pace.Next(jet, false, 0, 20000, 3000, 0.06f), still = pace.Next(jet, false, 0, 12000, 3000, 0.06f), turn = pace.Next(jet, false, 0, 100, 3000, 0.06f);
        Check("fast, then slower for the turn", quick == jet.Cruise && still == quick && turn == jet.TurnSpeed && turn < quick);
        Check("and never faster again on the way", pace.Next(jet, false, 0, 9000, 3000, 0.06f) == turn && pace.Next(jet, true, 2900, -1, 3000, 0.06f) <= turn);
        Check("down to landing speed on final", pace.Next(jet, true, jet.Settle, -1, 3000, 0.06f) == jet.Land && pace.Next(jet, true, 2000, -1, 3000, 0.06f) == jet.Land);
        Check("until it is sent round again", pace.Next(jet, false, 0, 100, 3000, 0.06f) == jet.TurnSpeed);
        foreach (Plane p in planes)
        foreach (ApproachStyle style in new[] { ApproachStyle.Relaxed, ApproachStyle.Normal, ApproachStyle.Aggressive, ApproachStyle.Combat })
        foreach (float from in new[] { 1500f, 3000f, 4500f })
        foreach (float beside in new[] { -0.04f, 0f, 0.04f })
        {
            // Picking the runway straight ahead takes you to it, not round again.
            Handling able = p.Able(true, style);
            off = Lineup(from, from * beside, -beside * 200f, able.Land * 1.1f, able, p.Slows(true), able.Land, 0f, 0f, out across, out changes, out flown, out arrived);
            Check(p.Name + " " + style + " lands straight ahead from " + from + " and " + from * beside + " beside: " + off + " m off after " + flown, Math.Abs(off) < 15f && flown < from * 1.2f);
        }
        {
            // Somebody who does not turn for two minutes is not left with the heading that was right at the start.
            Join slow = new Join(), fresh = new Join();
            float first = 0f;
            for (int t = 0; t <= 600; t++)
            {
                slow.Fly(-3000 - t * 20, 3000, 0, 100, 1500, 1500, 4000, false);
                if (t == 0) first = slow.Steer;
            }
            fresh.Fly(-15000, 3000, 0, 100, 1500, 1500, 4000, false);
            Check("flying on instead of turning gets another heading: first " + first + ", then " + slow.Steer + ", from there " + fresh.Steer, Math.Abs(Guidance.Turn(slow.Steer, fresh.Steer)) < Band.Wide && Math.Abs(Guidance.Turn(first, fresh.Steer)) > Marker.Hold);
        }
        Join join = new Join();
        join.Fly(-900, 10, 5, 60, 3000, 3000, 4000, false);
        Check("rollout stays on final", join.Final);
        join.Fly(-3000, 10, 0, 120, 3000, 3000, 4000, false);
        Check("a go-around lines up again", !join.Final);
    }

    // The game's own figures, read from its files in version 0.35 (December 2026).
    // Light and Full come from adding up the drag, wings, airbrakes and idle thrust of all their parts, as the mod does in flight.
    sealed class Plane
    {
        public string Name;
        public float Empty, Most, Landing, Short, Radius, Limit; // kg, m/s, m, g
        public bool Vertical;
        public bool Hovers { get { return Vertical && Limit <= 3.5f; } } // the helicopters
        public Slowing Light, Full;

        public Plane(string name, float empty, float most, float landing, float shortLanding, bool vertical, float radius, float limit, Slowing light, Slowing full)
        {
            Name = name;
            Empty = empty;
            Most = most;
            Landing = landing;
            Short = shortLanding;
            Vertical = vertical;
            Radius = radius;
            Limit = limit;
            Light = light;
            Full = full;
            Light.Holds = Full.Holds = lifts[name].Holds;
        }

        public float Mass(bool full) { return full ? Most : Math.Min(Most, Empty * 1.1f); }
        public float Wing(bool full) { return Guidance.LandingSpeed(Landing, 0f, false, Mass(full), Most); }
        public float Touch(bool full) { return Guidance.LandingSpeed(Landing, Short, Vertical, Mass(full), Most); }

        public Handling Able(bool full, ApproachStyle style)
        {
            return new Handling(Math.Max(Wing(full), Touch(full)), Touch(full), Vertical, Mass(full) / Most, Limit, Radius, 4000f, style, full ? Full : Light, Hovers, full ? lifts[Name].Full : lifts[Name].Light);
        }

        // How it really slows down. For helicopters the figures say little: they tilt back and let the rotor do it, here at a quarter of a g.
        public Slowing Slows(bool full) { return Hovers ? new Slowing(30f, 1f, 0f, 2.5f, 2.5f) : full ? Full : Light; }
    }

    // The g the wing holds at landing speed at 0, 1, 2... degrees angle of attack, the same light and full, and the sink rate that breaks the gear.
    sealed class Lift
    {
        public readonly float Light, Full;
        public readonly float[] Holds;
        public Lift(float light, float full, params float[] holds) { Light = light; Full = full; Holds = holds; }
    }

    static readonly Dictionary<string, Lift> lifts = new Dictionary<string, Lift>
    {
        { "CI-22 Cricket", new Lift(13.3f, 12.0f, -0.02f, 0.13f, 0.27f, 0.41f, 0.54f, 0.67f, 0.80f, 0.91f, 1.02f, 1.12f, 1.20f, 1.28f, 1.34f, 1.38f, 1.42f, 1.39f, 1.35f, 1.31f, 1.21f, 1.11f) },
        { "Q-4D Hammerhead", new Lift(3.8f, 3.8f, 0.00f, 0.07f, 0.13f, 0.20f, 0.28f, 0.36f, 0.44f, 0.53f, 0.61f, 0.69f, 0.78f, 0.86f, 0.93f, 1.00f, 1.07f, 1.12f, 1.16f, 1.20f, 1.23f, 1.26f) },
        { "T/A-30 Compass", new Lift(11.3f, 6.6f, 0.00f, 0.12f, 0.25f, 0.37f, 0.48f, 0.60f, 0.71f, 0.82f, 0.92f, 1.01f, 1.10f, 1.18f, 1.24f, 1.30f, 1.36f, 1.38f, 1.41f, 1.42f, 1.38f, 1.34f) },
        { "VT-7 Vagrant", new Lift(12.1f, 7.6f, 0.08f, 0.27f, 0.46f, 0.65f, 0.83f, 1.00f, 1.17f, 1.33f, 1.48f, 1.62f, 1.75f, 1.86f, 1.96f, 2.04f, 2.12f, 2.16f, 2.18f, 2.18f, 2.13f, 2.06f) },
        { "UH-90 Ibis", new Lift(15.0f, 10.6f, 0.01f, 0.01f, 0.02f, 0.02f, 0.02f, 0.03f, 0.03f, 0.03f, 0.03f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f) },
        { "SAH-46 Chicane", new Lift(2.6f, 2.0f, 0.03f, 0.03f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.04f, 0.03f, 0.03f, 0.03f, 0.03f, 0.03f, 0.03f, 0.03f, 0.03f) },
        { "A-19 Brawler", new Lift(11.7f, 4.3f, 0.04f, 0.15f, 0.27f, 0.38f, 0.49f, 0.60f, 0.70f, 0.81f, 0.91f, 1.01f, 1.10f, 1.19f, 1.27f, 1.34f, 1.41f, 1.47f, 1.52f, 1.56f, 1.59f, 1.61f) },
        { "FS-12 Revoker", new Lift(9.1f, 7.1f, 0.00f, 0.11f, 0.21f, 0.32f, 0.44f, 0.56f, 0.68f, 0.80f, 0.93f, 1.04f, 1.15f, 1.26f, 1.35f, 1.42f, 1.50f, 1.54f, 1.57f, 1.60f, 1.61f, 1.61f) },
        { "FS-20 Vortex", new Lift(6.7f, 5.2f, 0.03f, 0.15f, 0.26f, 0.38f, 0.52f, 0.65f, 0.79f, 0.93f, 1.07f, 1.20f, 1.32f, 1.44f, 1.54f, 1.63f, 1.72f, 1.76f, 1.80f, 1.83f, 1.84f, 1.85f) },
        { "VL-49 Tarantula", new Lift(15.0f, 7.2f, 0.02f, 0.02f, 0.03f, 0.03f, 0.04f, 0.04f, 0.05f, 0.05f, 0.06f, 0.06f, 0.07f, 0.07f, 0.07f, 0.08f, 0.08f, 0.09f, 0.09f, 0.09f, 0.09f, 0.10f) },
        { "KR-67 Ifrit", new Lift(14.9f, 6.7f, 0.00f, 0.07f, 0.14f, 0.22f, 0.30f, 0.38f, 0.47f, 0.55f, 0.64f, 0.72f, 0.80f, 0.87f, 0.94f, 0.99f, 1.05f, 1.08f, 1.10f, 1.13f, 1.13f, 1.13f) },
        { "EW-25 Medusa", new Lift(11.2f, 9.3f, 0.00f, 0.15f, 0.30f, 0.45f, 0.59f, 0.73f, 0.87f, 1.00f, 1.12f, 1.23f, 1.33f, 1.43f, 1.51f, 1.58f, 1.65f, 1.69f, 1.73f, 1.76f, 1.76f, 1.76f) },
        { "SFB-81 Darkreach", new Lift(10.8f, 8.5f, 0.00f, 0.11f, 0.23f, 0.35f, 0.51f, 0.66f, 0.82f, 0.98f, 1.15f, 1.31f, 1.46f, 1.62f, 1.74f, 1.86f, 1.98f, 2.04f, 2.10f, 2.15f, 2.12f, 2.08f) },
        { "C-75 Mercator", new Lift(15.0f, 7.1f, 0.07f, 0.23f, 0.40f, 0.56f, 0.72f, 0.88f, 1.04f, 1.18f, 1.32f, 1.45f, 1.57f, 1.68f, 1.78f, 1.85f, 1.93f, 1.97f, 1.99f, 2.01f, 1.97f, 1.93f) },
        { "Alkyon AB-4", new Lift(9.4f, 6.6f, -0.01f, 0.11f, 0.23f, 0.35f, 0.47f, 0.59f, 0.70f, 0.81f, 0.92f, 1.02f, 1.11f, 1.20f, 1.27f, 1.34f, 1.40f, 1.44f, 1.46f, 1.48f, 1.46f, 1.43f) },
    };

    static readonly Plane[] planes =
    {
        // It has the empty weight of a Revoker in the game's list.
        new Plane("Q-4D Hammerhead", 2300f, 3500f, 75f, 80f, false, 1500f, 9f,
            new Slowing(63.77f, 1.23f, 1.43f, 1.25f, 1.31f, 1.6f, 2.12f, 2.87f, 3.78f, 4.82f),
            new Slowing(75f, 1.23f, 1.43f, 1.25f, 1.31f, 1.6f, 2.12f, 2.87f, 3.78f, 4.82f)),
        new Plane("CI-22 Cricket", 3850f, 4800f, 50f, 50f, false, 1000f, 6.5f,
            new Slowing(46.97f, 1.42f, 0.46f, 1.25f, 1.02f, 1.18f, 1.58f, 2.05f, 2.61f, 3.25f),
            new Slowing(50f, 1.42f, 0.46f, 1.25f, 1.02f, 1.18f, 1.58f, 2.05f, 2.61f, 3.25f)),
        new Plane("T/A-30 Compass", 5200f, 10800f, 70f, 70f, false, 1000f, 9f,
            new Slowing(50.94f, 1.42f, 0.1f, 1.32f, 1.59f, 2.3f, 3.58f, 5.1f, 6.88f, 8.92f),
            new Slowing(70f, 1.42f, 0.1f, 1.71f, 1.98f, 2.69f, 3.97f, 5.49f, 7.27f, 9.31f)),
        new Plane("VT-7 Vagrant", 5200f, 10050f, 100f, 30f, true, 1250f, 8f,
            new Slowing(75.44f, 2.18f, 1.13f, 2.13f, 3.96f, 6.85f, 10.52f, 14.95f, 20.13f, 26.05f),
            new Slowing(100f, 2.18f, 1.13f, 2.67f, 4.5f, 7.39f, 11.06f, 15.5f, 20.67f, 26.59f)),
        new Plane("A-19 Brawler", 5200f, 19000f, 80f, 80f, false, 1000f, 7.5f,
            new Slowing(43.89f, 1.59f, 0.72f, 1.46f, 2.31f, 3.64f, 5.37f, 7.45f, 9.89f, 12.68f),
            new Slowing(80f, 1.59f, 0.72f, 1.46f, 2.31f, 3.64f, 5.37f, 7.45f, 9.89f, 12.68f)),
        new Plane("FS-12 Revoker", 10700f, 16000f, 100f, 100f, false, 1500f, 9f,
            new Slowing(85.77f, 1.61f, 0.91f, 1.65f, 2.58f, 4f, 6.02f, 8.48f, 11.36f, 14.64f),
            new Slowing(100f, 1.61f, 0.91f, 1.81f, 2.74f, 4.16f, 6.18f, 8.64f, 11.52f, 14.8f)),
        new Plane("FS-20 Vortex", 10700f, 16000f, 100f, 30f, true, 1200f, 9f,
            new Slowing(85.77f, 1.82f, 0.91f, 1.54f, 2.42f, 3.76f, 5.7f, 8.02f, 10.74f, 13.84f),
            new Slowing(100f, 1.82f, 0.91f, 1.71f, 2.59f, 3.93f, 5.86f, 8.19f, 10.91f, 14.01f)),
        new Plane("KR-67 Ifrit", 10700f, 30000f, 75f, 75f, false, 1700f, 9f,
            new Slowing(46.98f, 1.13f, 0.57f, 0.55f, 1.13f, 1.97f, 3.08f, 4.61f, 6.41f, 8.47f),
            new Slowing(75f, 1.13f, 0.57f, 1.32f, 1.91f, 2.74f, 3.85f, 5.38f, 7.19f, 9.25f)),
        new Plane("EW-25 Medusa", 19040f, 26000f, 70f, 40f, true, 1250f, 6f,
            new Slowing(62.83f, 1.76f, 0.82f, 0.32f, 0.42f, 0.79f, 1.33f, 1.98f, 2.73f, 3.59f),
            new Slowing(70f, 1.76f, 0.82f, 0.41f, 0.51f, 0.88f, 1.42f, 2.07f, 2.82f, 3.69f)),
        new Plane("Alkyon AB-4", 34000f, 62000f, 90f, 80f, false, 3000f, 5f,
            new Slowing(69.9f, 1.48f, 0.41f, 2.05f, 2.91f, 4.3f, 6.37f, 8.85f, 11.74f, 15.07f),
            new Slowing(90f, 1.48f, 0.41f, 2.19f, 3.05f, 4.45f, 6.51f, 8.99f, 11.89f, 15.22f)),
        new Plane("SFB-81 Darkreach", 70070f, 105000f, 90f, 80f, false, 1500f, 5f,
            new Slowing(77.11f, 2.15f, 0.26f, 1.8f, 2.44f, 3.39f, 4.88f, 6.68f, 8.78f, 11.18f),
            new Slowing(90f, 2.15f, 0.26f, 1.89f, 2.53f, 3.48f, 4.97f, 6.77f, 8.87f, 11.28f)),
        new Plane("C-75 Mercator", 70070f, 370000f, 90f, 80f, false, 1500f, 3f,
            new Slowing(41.08f, 2.01f, 0.15f, -0.02f, 0.43f, 1.23f, 2.24f, 3.47f, 4.91f, 6.56f),
            new Slowing(90f, 2.01f, 0.15f, 0.82f, 1.26f, 2.07f, 3.08f, 4.31f, 5.75f, 7.4f)),
        new Plane("SAH-46 Chicane", 7260f, 10500f, 30f, 30f, true, 750f, 3f,
            new Slowing(26.16f, 0.04f, 0.03f, 0.21f, 0.41f, 0.68f, 1.02f, 1.42f, 1.89f, 2.43f),
            new Slowing(30f, 0.04f, 0.03f, 0.21f, 0.41f, 0.68f, 1.02f, 1.42f, 1.89f, 2.43f)),
        new Plane("UH-90 Ibis", 7260f, 15500f, 30f, 30f, true, 750f, 3.5f,
            new Slowing(21.53f, 0.04f, 0.04f, 0.17f, 0.34f, 0.56f, 0.84f, 1.17f, 1.56f, 2f),
            new Slowing(30f, 0.04f, 0.04f, 0.17f, 0.34f, 0.56f, 0.84f, 1.17f, 1.56f, 2f)),
        // The game lists the empty weight of a Chicane for it. Half full is as light as it gets.
        new Plane("VL-49 Tarantula", 24000f, 53500f, 30f, 30f, true, 750f, 3f,
            new Slowing(21.07f, 0.09f, 0f, 0.21f, 0.4f, 0.67f, 0.99f, 1.39f, 1.85f, 2.25f),
            new Slowing(30f, 0.09f, 0f, 0.21f, 0.4f, 0.67f, 0.99f, 1.39f, 1.85f, 2.25f)),
    };

    // The three ships with a flight deck, from the game's files: speed in m/s, the way the deck points relative to the ship,
    // length and width in m, and whether there are wires.
    sealed class Deck
    {
        public const float Turn = 0.5f; // degrees a second, when it does
        public string Name;
        public float Speed, Angle, Length, Width;
        public bool Wires;

        public Deck(string name, float speed, float angle, float length, float width, bool wires)
        {
            Name = name;
            Speed = speed / 3.6f;
            Angle = angle;
            Length = length;
            Width = width;
            Wires = wires;
        }
    }

    static readonly Deck[] decks =
    {
        new Deck("Fleet Carrier", 58f, -7.5f, 136f, 20f, true),
        new Deck("Assault Carrier", 60f, 0f, 177f, 22f, false),
        new Deck("Small Carrier", 70f, 0f, 61f, 15f, false),
    };

    // Keeps the flight path marker on the lead circle down to a sailing deck, as LandingHud draws it. No flare on ships.
    static void FlyDeck(Deck deck, float speed, float along, float high, float right, out float off, out float beyond, out float sink)
    {
        const float glide = 3.434f, dt = 0.02f;
        double angle = deck.Angle * Math.PI / 180.0;
        double ahead = deck.Speed * Math.Cos(angle), aside = -deck.Speed * Math.Sin(angle), x = speed, y = 0, climb = 0;
        double above = Guidance.ApproachHeight(along, glide) + high, to = along, off2 = right;
        for (int i = 0; i < 60000 && above > 0; i++)
        {
            double over = Math.Sqrt((x - ahead) * (x - ahead) + (y - aside) * (y - aside));
            float lead = Guidance.LeadDistance((float)to, (float)over);
            double wayX = lead + ahead * lead / over, wayY = -off2 + aside * lead / over, wayUp = Guidance.LeadSlope((float)to, (float)above, lead, glide, Guidance.LevelHeight) * lead;
            double level = Math.Sqrt(wayX * wayX + wayY * wayY);
            x += Pull(speed * wayX / level - x) * dt;
            y += Pull(speed * wayY / level - y) * dt;
            climb += Pull(speed * wayUp / level - climb) * dt;
            to -= (x - ahead) * dt;
            off2 += (y - aside) * dt;
            above += climb * dt;
        }
        off = (float)off2;
        beyond = (float)-to;
        sink = (float)-climb;
    }

    // The same to a pad, slowing down gently, until it is slow enough to be left to the eye. side: where the ship sails to, seen
    // from us. Returns how far from the middle of the pad that would take us.
    static float FlyPad(float sails, float from, float high, float side)
    {
        const float glide = 6f, dt = 0.02f;
        double shipX = sails * Math.Cos(side * Math.PI / 180.0), shipY = sails * Math.Sin(side * Math.PI / 180.0);
        double padX = from, padY = 0, x = 40, y = 0, climb = 0, above = Guidance.ApproachHeight(from, glide) + high;
        for (int i = 0; i < 60000; i++)
        {
            double away = Math.Sqrt(padX * padX + padY * padY), overX = x - shipX, overY = y - shipY, over = Math.Sqrt(overX * overX + overY * overY);
            if (over < 15.0 || away < 40.0)
                return (float)Math.Max(Math.Abs(padX * overY - padY * overX) / over, Math.Abs(above + climb * away / over));
            float lead = Math.Min(Guidance.LeadDistance((float)away, (float)over), (float)away);
            double wayX = padX / away * lead + shipX * lead / over, wayY = padY / away * lead + shipY * lead / over, level = Math.Sqrt(wayX * wayX + wayY * wayY);
            double wayUp = Guidance.LeadSlope((float)away, (float)above, lead, glide, Guidance.LevelHeight) * lead;
            // Closing at up to 40 m/s, and never faster than can still be lost at 1 m/s2.
            double close = Math.Min(40.0, Math.Sqrt(2.0 * Math.Max(0.0, away)) + 2.0), scale = close / over;
            double speed = Math.Sqrt((shipX + overX * scale) * (shipX + overX * scale) + (shipY + overY * scale) * (shipY + overY * scale));
            x += Pull(speed * wayX / level - x) * dt;
            y += Pull(speed * wayY / level - y) * dt;
            climb += Pull(speed * wayUp / level - climb) * dt;
            padX -= (x - shipX) * dt;
            padY -= (y - shipY) * dt;
            above += climb * dt;
        }
        return 9999f;
    }

    // As hard as a pilot corrects, m/s2.
    static double Pull(double by) { return Math.Max(-4.0, Math.Min(4.0, by)); }

    // Only what a ship is equipped for: a tailhook (KR-67 and T/A-30 can have one) where there are wires, and whatever lands vertically.
    static void TestDecks()
    {
        object gate = new object();
        List<Action> runs = new List<Action>();
        SortedDictionary<string, string> lines = new SortedDictionary<string, string>();
        int total = 0;
        foreach (Deck d in decks)
        foreach (Plane q in planes)
        {
            bool hook = q.Name.StartsWith("KR-67") || q.Name.StartsWith("T/A-30");
            if (!q.Vertical && !(hook && d.Wires)) continue;
            foreach (bool f in new[] { false, true })
            foreach (bool u in new[] { false, true })
            {
                Deck deck = d;
                Plane p = q;
                bool full = f, turning = u;
                runs.Add(delegate
                {
                    Handling plan = p.Able(full, ApproachStyle.Aggressive);
                    int n = 0, missed = 0, again = 0;
                    float off = 0f, fastest = 0f;
                    string first = "";
                    foreach (float times in new[] { 1f, 2.5f })
                    for (int x = -20000; x <= 20000; x += 10000)
                    for (int y = -20000; y <= 20000; y += 10000)
                    for (int h = 0; h < 360; h += 90)
                    {
                        if (x == 0 && y == 0) continue; // over the ship already
                        float over, far, fast;
                        int changes;
                        float at = Lineup(x + 137, y + 71, h, plan.Wing * times, plan, p.Slows(full), p.Touch(full), 0f, 0f, out over, out changes, out far, out fast, deck, turning);
                        n++;
                        if (changes > 0) again++;
                        fastest = Math.Max(fastest, fast);
                        if (float.IsNaN(at)) { if (missed++ == 0) first = ", first " + (x + 137) + " " + (y + 71) + " " + h + " at " + plan.Wing * times; }
                        else off = Math.Max(off, Math.Abs(at));
                    }
                    lock (gate)
                    {
                        total += n;
                        lines[deck.Name + p.Name + full + turning] = "  " + deck.Name.PadRight(16) + p.Name.PadRight(17) + (full ? "full " : "light") + (turning ? " ship turning" : " ship sailing") + ": " + n + " flown, " + missed + " missed, " + again
                            + " sent round again, at most " + off.ToString("0.0") + " m off the middle of the deck, " + fastest.ToString("0.00") + "x with a kilometre to go" + first;
                        // By the heading marker alone. Behind a ship in a turn that lags, so there it is up to the eye and the lead circle.
                        Check(p.Name + " reaches the " + deck.Name, missed == 0 && off < (turning ? 50f : 5f));
                    }
                });
            }
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        foreach (string line in lines.Values) Console.WriteLine(line);
        Console.WriteLine(total + " carrier approaches flown");
        foreach (Deck d in decks)
        {
            // The last kilometres on the lead circle. Hooks at 51 to 75 m/s, those that land vertically as slow as they are told to.
            float wide = 0f, near = 9999f, far = -9999f, hard = 0f, past = 0f, beam = 0f;
            foreach (float touch in d.Wires ? new[] { 8f, 16f, 30f, 51f, 75f } : new[] { 8f, 16f, 30f })
            foreach (float from in new[] { 2500f, 6000f })
            foreach (float high in new[] { -30f, 0f, 40f })
            foreach (float right in new[] { -150f, 0f, 150f })
            {
                float off, beyond, sink;
                FlyDeck(d, touch > 40f ? touch : Guidance.CatchUp(touch, d.Speed), from, high, right, out off, out beyond, out sink);
                wide = Math.Max(wide, Math.Abs(off));
                near = Math.Min(near, beyond);
                far = Math.Max(far, beyond);
                hard = Math.Max(hard, sink);
            }
            // And to a pad, from any side of the ship.
            foreach (float from in new[] { 1500f, 4000f })
            foreach (float high in new[] { -30f, 0f, 40f })
            for (int side = 0; side < 360; side += 30)
            {
                float by = FlyPad(d.Speed, from, high, side);
                if (side <= 60 || side >= 300) past = Math.Max(past, by);
                else beam = Math.Max(beam, by);
            }
            Console.WriteLine("  " + d.Name + " on the lead circle: at most " + wide.ToString("0.0") + " m off the middle, down " + near.ToString("0") + " to " + far.ToString("0") + " m along a deck of " + d.Length + ", at up to " + hard.ToString("0.0") + " m/s; past the middle of a pad by at most " + past.ToString("0.0") + " m from astern, " + beam.ToString("0.0") + " m from elsewhere");
            Check("the circle leads onto the " + d.Name, wide < 3f && near > -10f && far < d.Length * 0.6f);
            // With the ship coming at us that is flying all but sideways by then, and takes looking out of the window.
            Check("and onto its pad", past < 5f && beam < 20f);
        }
        Check("no drift over land", Guidance.Drift(30, 60, 30, 60) == 0f);
        Check("a deck sliding right leaves us drifting left", Guidance.Drift(0, 60, -2, 44) < -2f && Guidance.Drift(0, 16, 2, 0) == 0f);
        Check("never slower than the ship", Guidance.CatchUp(12, 16) == 26f && Guidance.CatchUp(60, 16) == 60f);
    }

    // Settings to fly every aircraft at, and whether by a sluggish pilot.
    static readonly ApproachStyle[] styles = { ApproachStyle.Aggressive, ApproachStyle.Aggressive, ApproachStyle.Relaxed, ApproachStyle.Normal, ApproachStyle.Combat, ApproachStyle.Combat };
    static readonly bool[] sluggishly = { false, true, false, false, false, true };

    // Every aircraft nearly empty and at full weight, from slow to twice as fast as asked for, at every setting.
    // sluggish: 5 degrees less bank than planned for and, for those not lined up close in, never tighter than the game's own turning radius.
    static void TestPlanes(string only, string setting)
    {
        object gate = new object();
        List<Action> runs = new List<Action>();
        int cases = planes.Length * 12, grid = Environment.GetEnvironmentVariable("QUICK") != null ? 10000 : 5000;
        int[,] tally = new int[cases, 4];
        float[] fastest = new float[cases];
        string[] firsts = new string[cases];
        for (int i = 0; i < cases; i++)
        foreach (float m in new[] { 1f, 1.6f, 2.5f })
        {
            int row = i;
            float times = m;
            if (only != null && !planes[row / 12].Name.Contains(only)) continue;
            if (setting != null && styles[row % 12 / 2].ToString() != setting) continue;
            runs.Add(delegate
            {
                Plane p = planes[row / 12];
                bool full = (row & 1) != 0, sluggish = sluggishly[row % 12 / 2];
                Handling plan = p.Able(full, styles[row % 12 / 2]);
                Slowing slow = p.Slows(full);
                // Combat has nothing in hand by design: 5 s late in it may end beside the centreline and faster than planned.
                // Everybody else has to be within 20 m.
                float touch = plan.Land, most = 0f, wide = sluggish && styles[row % 12 / 2] == ApproachStyle.Combat ? 30f : 20f;
                int n = 0, missed = 0, again = 0;
                string first = null;
                for (int x = -20000; x <= 20000; x += grid)
                for (int y = -20000; y <= 20000; y += grid)
                for (int h = 0; h < 360; h += 90)
                {
                    float over, far, fast;
                    int changes;
                    float at = Lineup(x + 137, y + 71, h, plan.Wing * times, plan, slow, touch, sluggish ? 5f : 0f, sluggish && plan.TurnRadius >= p.Radius ? p.Radius : 0f, out over, out changes, out far, out fast);
                    n++;
                    if (changes > 0) again++;
                    most = Math.Max(most, fast);
                    if (!(Math.Abs(at) < wide) && missed++ == 0) first = (x + 137) + " " + (y + 71) + " " + h + " at " + plan.Wing * times + ": " + at;
                }
                lock (gate)
                {
                    tally[row, 0] += n;
                    tally[row, 1] += missed;
                    tally[row, 2] += again;
                    fastest[row] = Math.Max(fastest[row], most);
                    if (first != null) firsts[row] = first;
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        for (int row = 0; row < cases; row++)
        {
            Plane p = planes[row / 12];
            if (tally[row, 0] == 0) continue;
            bool full = (row & 1) != 0;
            ApproachStyle style = styles[row % 12 / 2];
            Handling plan = p.Able(full, style);
            Console.WriteLine("  " + p.Name.PadRight(17) + (full ? "full " : "light") + " " + (style.ToString().ToLowerInvariant() + (sluggishly[row % 12 / 2] ? " sluggish" : "")).PadRight(19) + ": " + Told(plan) + ": " + tally[row, 0] + " flown, " + tally[row, 1] + " missed, " + tally[row, 2] + " sent round again, at most " + fastest[row].ToString("0.00") + "x when down to landing speed" + (firsts[row] != null ? ", first " + firsts[row] : ""));
            Check(p.Name + " always reaches the runway", tally[row, 1] <= (style == ApproachStyle.Combat && sluggishly[row % 12 / 2] ? tally[row, 0] / 500 : 0));
            // Combat forgives nothing: turn less hard than it asks for and it takes another go, on purpose.
            Check(p.Name + " is rarely sent round again", tally[row, 2] <= tally[row, 0] / (style != ApproachStyle.Combat ? 25 : sluggishly[row % 12 / 2] ? 2 : 12));
            // Those that land on their engines slow down with them too, which is not simulated. And an empty C-75 cannot slow
            // down on the slope at all without reverse thrust: its engines push it along as hard as its brakes hold it.
            float held = ((full ? p.Full : p.Light).At(plan.Land) + (full ? p.Full : p.Light).Gear) * 0.9f - 9.81f * (float)Math.Tan(plan.Glide * Math.PI / 180.0);
            Check(p.Name + " is down to landing speed in time", p.Vertical || held < 0f || fastest[row] < (style == ApproachStyle.Combat && sluggishly[row % 12 / 2] ? 1.25f : 1.12f));
        }
    }

    static string Told(Handling h)
    {
        return h.Cruise.ToString("0") + " then " + h.TurnSpeed.ToString("0") + " m/s, turn " + h.TurnPull.ToString("0.0") + " g and " + (h.TurnRadius / 1000f).ToString("0.0") + " km, lined up "
            + (Join.LineUpDistance(h.Nearest) / 1000f).ToString("0.0") + " km out, " + h.Glide.ToString("0.0") + " deg, lands at " + h.Land.ToString("0") + " m/s and " + h.Soft.ToString("0.0") + " m/s down";
    }

    // What a pilot has to be able to count on: one speed a leg, never near the stall, on the centreline when final begins, a marker
    // that can be followed, scales that agree with it, and styles that differ. In still air and with a side wind.
    static void TestFeel(string only)
    {
        object gate = new object();
        List<Action> runs = new List<Action>();
        SortedDictionary<string, string> lines = new SortedDictionary<string, string>();
        Dictionary<string, float[]> means = new Dictionary<string, float[]>();
        foreach (Plane q in planes)
        foreach (ApproachStyle t in new[] { ApproachStyle.Relaxed, ApproachStyle.Normal, ApproachStyle.Aggressive, ApproachStyle.Combat })
        foreach (bool f in new[] { false, true })
        {
            Plane p = q;
            ApproachStyle style = t;
            bool full = f;
            if (only != null && !p.Name.Contains(only)) continue;
            runs.Add(delegate
            {
                Handling plan = p.Able(full, style);
                Flight worst = new Flight();
                int n = 0, missed = 0, again = 0, swaps = 0, late = 0;
                float seconds = 0f, km = 0f, lining = 0f, stirs = 0f;
                string first = "";
                foreach (float wind in new[] { 0f, 10f })
                for (int x = -15000; x <= 15000; x += 7500)
                for (int y = -15000; y <= 15000; y += 7500)
                for (int h = 0; h < 360; h += 90)
                {
                    float over, far, fast;
                    int changes;
                    Flight log = new Flight();
                    // Wind from the left: the ground goes by like a deck sailing into it.
                    Deck air = wind > 0f ? new Deck("wind", Math.Min(wind, plan.Land * 0.25f) * 3.6f, 90f, 0f, 0f, false) : null;
                    float at = Lineup(x + 137, y + 71, h, plan.TurnSpeed, plan, p.Slows(full), plan.Land, 0f, 0f, out over, out changes, out far, out fast, air, false, null, log);
                    n++;
                    if (float.IsNaN(at) || Math.Abs(at) > (style == ApproachStyle.Combat ? 20f : 10f)) { if (missed++ < 3) first += ", missed " + (x + 137) + " " + (y + 71) + " " + h + " wind " + wind + ": " + at.ToString("0") + " m, " + changes + " times round"; continue; }
                    if (changes > 0 && again++ == 0) first = ", first again " + (x + 137) + " " + (y + 71) + " " + h + " wind " + wind;
                    seconds += log.Seconds;
                    km += far / 1000f;
                    lining += log.Lining;
                    stirs += log.Stirs;
                    swaps += log.Swaps;
                    worst.Rises = Math.Max(worst.Rises, log.Rises);
                    worst.Alpha = Math.Max(worst.Alpha, log.Alpha);
                    worst.Pull = Math.Max(worst.Pull, log.Pull);
                    worst.Off = Math.Max(worst.Off, (float)(Math.Atan2(log.Off, log.At) * 180.0 / Math.PI));
                    worst.Late = Math.Max(worst.Late, log.Late);
                    if (log.Late > 50f || Math.Atan2(log.Off, log.At) * 180.0 / Math.PI > 4.0) late++;
                }
                lock (gate)
                {
                    string name = p.Name + (full ? " full " : " light ") + style;
                    means[name] = new[] { seconds / Math.Max(1, n - missed), km / Math.Max(1, n - missed) };
                    lines[p.Name + full + (int)style] = "  " + name.PadRight(34) + Told(plan) + " | " + (seconds / Math.Max(1, n - missed)).ToString("0") + " s, " + (km / Math.Max(1, n - missed)).ToString("0.0") + " km, target up " + worst.Rises.ToString("0.0")
                        + ", marker moves " + (100f * stirs / lining).ToString("0") + "% of the time, " + swaps + " swaps, alpha " + worst.Alpha.ToString("0.0") + ", " + worst.Pull.ToString("0.0") + " g, final from " + worst.Off.ToString("0.0") + " deg off, last km " + worst.Late.ToString("0") + " m, " + missed + " missed, " + again + " again of " + n + first;
                    Check(name + " reaches the runway", missed == 0);
                    Check(name + " is not told to speed up", worst.Rises < 0.5f);
                    Check(name + " keeps clear of the stall horn at 15 degrees", worst.Alpha < 13f);
                    // The ILS takes over from one steady heading, so in a very short final a few are only just there half a kilometre out.
                    Check(name + " is on the centreline when final begins: " + late, late <= n / 60 && worst.Late < 75f);
                    Check(name + " is given a marker that stands still: " + stirs / lining + ", " + swaps + " swaps", stirs < lining * 0.1f && swaps <= n / 25);
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        foreach (string line in lines.Values) Console.WriteLine(line);
        foreach (Plane p in planes)
        foreach (string load in new[] { " light ", " full " })
        {
            if (only != null && !p.Name.Contains(only)) continue;
            float[] calm = means[p.Name + load + "Relaxed"], hard = means[p.Name + load + "Combat"];
            Check(p.Name + load + "is down much sooner in combat: " + hard[0] + " s, relaxed " + calm[0], hard[0] < calm[0] * 0.8f && hard[1] < calm[1] * 1.05f);
            Handling a = p.Able(load == " full ", ApproachStyle.Relaxed), b = p.Able(load == " full ", ApproachStyle.Combat);
            Check(p.Name + load + "lands faster and harder in combat", p.Vertical || b.Land > a.Land * 1.1f && b.Soft > a.Soft * 1.5f);
        }
    }

    // Anywhere in the band has to do: a pilot who always rolls out near one edge of it and never corrects that until told gets there too,
    // and is told little.
    static void TestBand(string only)
    {
        object gate = new object();
        List<Action> runs = new List<Action>();
        SortedDictionary<string, string> lines = new SortedDictionary<string, string>();
        foreach (Plane q in planes)
        foreach (ApproachStyle t in new[] { ApproachStyle.Relaxed, ApproachStyle.Normal, ApproachStyle.Aggressive, ApproachStyle.Combat })
        foreach (float o in new[] { -12f, 0f, 12f })
        {
            Plane p = q;
            ApproachStyle style = t;
            float slop = o;
            if (only != null && !p.Name.Contains(only)) continue;
            runs.Add(delegate
            {
                int n = 0, missed = 0, again = 0, shows = 0;
                float lining = 0f, following = 0f, late = 0f, fastest = 0f;
                string first = "";
                foreach (bool full in new[] { false, true })
                for (int x = -15000; x <= 15000; x += 7500)
                for (int y = -15000; y <= 15000; y += 7500)
                for (int h = 0; h < 360; h += 90)
                {
                    Handling plan = p.Able(full, style);
                    float over, far, fast;
                    int changes;
                    Flight log = new Flight();
                    float at = Lineup(x + 137, y + 71, h, plan.TurnSpeed, plan, p.Slows(full), plan.Land, 0f, 0f, out over, out changes, out far, out fast, null, false, null, log, slop);
                    n++;
                    if (!(Math.Abs(at) < (style == ApproachStyle.Combat ? 30f : 20f)) && missed++ < 3) first += ", missed " + (full ? "full " : "light ") + (x + 137) + " " + (y + 71) + " " + h + ": " + at.ToString("0");
                    if (changes > 0) again++;
                    shows += log.Shows;
                    lining += log.Lining;
                    following += log.Following;
                    late = Math.Max(late, log.Late);
                    fastest = Math.Max(fastest, fast);
                }
                lock (gate)
                {
                    string name = p.Name + " " + style + " " + slop;
                    lines[p.Name + (int)style + slop] = "  " + name.PadRight(34) + ": band up " + ((float)shows / n).ToString("0.0") + " times, " + (100f * following / lining).ToString("0") + "% of the way to the ILS, " + missed + " missed, " + again + " again of " + n + ", late " + late.ToString("0") + " m, " + fastest.ToString("0.00") + "x landing speed" + first;
                    // Always 12 degrees off is as bad as it gets. In combat, with nothing in hand, now and then that ends beside the centreline.
                    Check(name + " gets there within the band: " + missed, missed <= (slop == 0f ? 0 : style == ApproachStyle.Combat ? n / 25 : n / 50));
                    Check(name + " is rarely sent round again within the band: " + again, again <= n / (slop == 0f ? 25 : 4));
                    Check(name + " is told little", shows <= n * (slop == 0f ? 3.5f : 8f) && following < lining * (slop == 0f ? 0.45f : 0.6f));
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        foreach (string line in lines.Values) Console.WriteLine(line);
    }

    // Beside the runway ahead with room to slide over to it: straight in, not all the way round onto a longer final. And whoever is
    // told to come straight in is not sent round after all.
    // By hand, as a person flies. VT-7 to K92 in Normal is where it was seen to be too much. Every heading it asks for on the way there is one more thing to do.
    static void TestHuman(string only, string runway, bool tell)
    {
        Strip strip = null;
        string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "maps");
        if (runway != null)
            foreach (string line in File.ReadAllLines(Path.Combine(folder, "runways.txt")))
            {
                string[] p = line.Split('|');
                System.Globalization.CultureInfo plain = System.Globalization.CultureInfo.InvariantCulture;
                if ((p[1] + " " + p[2]).Contains(runway)) strip = new Strip(p[1] + " " + p[2], new Map(Path.Combine(folder, p[0] + ".bin")), float.Parse(p[3], plain), double.Parse(p[5], plain), double.Parse(p[6], plain), float.Parse(p[7], plain));
            }
        object gate = new object();
        List<Action> runs = new List<Action>();
        SortedDictionary<string, string> lines = new SortedDictionary<string, string>();
        foreach (Plane q in planes)
        foreach (ApproachStyle t in new[] { ApproachStyle.Relaxed, ApproachStyle.Normal, ApproachStyle.Aggressive, ApproachStyle.Combat })
        {
            Plane p = q;
            ApproachStyle style = t;
            if (only != null && !p.Name.Contains(only)) continue;
            runs.Add(delegate
            {
                Handling plan = p.Able(false, style);
                int n = 0, missed = 0, again = 0, asks = 0, shows = 0;
                float following = 0f, lining = 0f;
                int[] many = new int[12];
                StringWriter told = new StringWriter();
                foreach (float from in new[] { 6000f, 12000f, 20000f })
                for (int side = 0; side < 360; side += 30)
                for (int h = 0; h < 360; h += 60)
                {
                    Flight log = new Flight();
                    log.Human = new Random(n * 7 + 1);
                    float along = from * (float)Math.Cos(side * Math.PI / 180.0), right = from * (float)Math.Sin(side * Math.PI / 180.0), over, far, fast;
                    int changes;
                    Hills hills = null;
                    if (strip != null)
                    {
                        hills = new Hills();
                        hills.Fine = strip.Fine;
                        hills.Relief.Top = strip.Coarse;
                        hills.Relief.Slopes = new Slopes(plan.Glide);
                        for (int i = 0; i < strip.Slopes.Count; i++) hills.Relief.Slopes.Set(i, strip.Slopes.Highest(i));
                        hills.Relief.Set(plan);
                        hills.Start = Math.Max(500f, strip.Coarse(along, right) + 300f);
                    }
                    float at = Lineup(along, right, h, plan.TurnSpeed, plan, p.Slows(false), plan.Land, 0f, 0f, out over, out changes, out far, out fast, null, false, hills, log);
                    n++;
                    bool miss = !(Math.Abs(at) < 30f);
                    if (miss) missed++;
                    if (changes > 0) again++;
                    asks += log.Asks;
                    shows += log.Shows;
                    following += log.Following;
                    lining += log.Lining;
                    many[Math.Min(11, log.Asks)]++;
                    if (tell) told.WriteLine("{0,6:0} {1,6:0} {2,3}: {3} asks {4} shows{5}{6} {7}", along, right, h, log.Asks, log.Shows, miss ? " MISSED " + at.ToString("0") : "", changes > 0 ? " AGAIN" : "", log.Why);
                }
                lock (gate)
                {
                    string name = p.Name + " " + style;
                    Check(name + " by hand gets there: " + missed, missed <= n / 50);
                    Check(name + " by hand is rarely sent round again: " + again, again <= n / (style == ApproachStyle.Combat ? 7 : 10));
                    Check(name + " by hand is given few headings: " + (float)asks / n, asks <= n * 5);
                    lines[p.Name + (int)style] = "  " + name.PadRight(28) + ": " + ((float)asks / n).ToString("0.0") + " headings, band up " + ((float)shows / n).ToString("0.0") + " times, " + (100f * following / lining).ToString("0") + "% of the way, " + missed + " missed, " + again + " again of " + n + "; by headings " + string.Join(" ", Array.ConvertAll(many, m => m.ToString())) + (tell ? "\n" + told : "");
                }
            });
        }
        ParallelOptions half = new ParallelOptions();
        half.MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2);
        Parallel.ForEach(runs, half, delegate(Action run) { run(); });
        foreach (string line in lines.Values) Console.WriteLine(line);
    }

    static void TestBeside()
    {
        foreach (Plane p in planes)
        foreach (ApproachStyle style in new[] { ApproachStyle.Relaxed, ApproachStyle.Normal, ApproachStyle.Aggressive })
        foreach (bool full in new[] { false, true })
        {
            Handling plan = p.Able(full, style);
            int round = 0, broken = 0;
            string first = "";
            foreach (float x in new[] { 1.25f, 1.4f, 1.6f, 1.8f })
            foreach (float y in new[] { -0.2f, -0.16f, 0.1f, 0.18f })
            foreach (int h in new[] { 0, 10, 20 }) // the way we go, towards the centreline
            {
                float along = x * plan.Nearest, over, far, fast;
                int changes;
                float at = Lineup(along, y * along, -Math.Sign(y) * h, plan.TurnSpeed, plan, p.Slows(full), plan.Land, 0f, 0f, out over, out changes, out far, out fast);
                if (changes > 0) broken++;
                if (!(Math.Abs(at) < 10f) || far > along * 1.6f)
                    if (round++ == 0) first = ", first " + along.ToString("0") + " " + (y * along).ToString("0") + " " + h;
            }
            Check(p.Name + (full ? " full " : " light ") + style + " comes straight in from beside the runway ahead: " + round + " of 48 sent round, " + broken + " after being told to come in" + first, round <= 5 && broken <= 2); // a few at the edge of it have no room
        }
        {
            // A light SFB-81, 6 km out and 1 km to the side: 1.2.0 sent it 4 km away from the runway and back round.
            Plane p = Array.Find(planes, q => q.Name.Contains("Darkreach"));
            Handling plan = p.Able(false, ApproachStyle.Normal);
            float over, far, fast;
            int changes;
            Lineup(6000f, 1000f, 0f, 101f, plan, p.Slows(false), plan.Land, 0f, 0f, out over, out changes, out far, out fast);
            Check("Darkreach a kilometre beside it 6 km out is not sent round: " + far + " m", far < 7000f && changes == 0);
        }
    }

    // One flight, step by step: trace KR-67 full Combat -7363 -14929 0
    static void Trace(string[] a)
    {
        Plane p = Array.Find(planes, q => q.Name.Contains(a[1]));
        Handling plan = p.Able(a[2] == "full", (ApproachStyle)Enum.Parse(typeof(ApproachStyle), a[3]));
        Flight log = new Flight();
        log.Trace = Console.Out;
        float over, far, fast;
        int changes;
        Console.WriteLine(Told(plan));
        Console.WriteLine("down " + Lineup(float.Parse(a[4]), float.Parse(a[5]), float.Parse(a[6]), a.Length > 9 ? float.Parse(a[9]) : plan.TurnSpeed, plan, p.Slows(a[2] == "full"), plan.Land, a.Length > 8 ? float.Parse(a[8]) : 0f, a.Length > 10 ? float.Parse(a[10]) : 0f, out over, out changes, out far, out fast, a.Length > 7 && a[7] != "0" ? new Deck("wind", float.Parse(a[7]) * 3.6f, 90f, 0f, 0f, false) : null, false, null, log) + " m off, " + changes + " times round");
    }

    static int Main(string[] args)
    {
        if (args.Length > 6 && args[0] == "trace") { Trace(args); return 0; }
        if (args.Length == 0 || args[0] == "feel") TestFeel(args.Length > 1 ? args[1] : null);
        if (args.Length == 0 || args[0] == "join") TestJoin();
        if (args.Length == 0 || args[0] == "beside") TestBeside();
        if (args.Length == 0 || args[0] == "band") TestBand(args.Length > 1 ? args[1] : null);
        if (args.Length == 0 || args[0] == "human") TestHuman(args.Length > 1 && args[1] != "" ? args[1] : null, args.Length > 2 && args[2] != "" ? args[2] : null, args.Length > 3);
        if (args.Length == 0 || args[0] == "planes") TestPlanes(args.Length > 1 ? args[1] : null, args.Length > 2 ? args[2] : null);
        if (args.Length == 0 || args[0] == "decks") TestDecks();
        if (args.Length == 0 || args[0] == "hills") TestHills();
        if (args.Length == 0 || args[0] == "maps") TestMaps(args.Length > 1 && args[1] != "" ? args[1] : null, args.Length > 2 ? args[2] : null);
        if (args.Length == 0 || args[0] == "circuit") TestCircuit();
        Check("bearing north", Near(Guidance.Bearing(0, 1), 0));
        Check("bearing east", Near(Guidance.Bearing(1, 0), 90));
        Check("bearing west", Near(Guidance.Bearing(-1, 0), 270));
        Check("turn right across north", Near(Guidance.Turn(350, 10), 20));
        Check("turn left across north", Near(Guidance.Turn(10, 350), -20));
        Check("3.4 deg at 1 km", Near(Guidance.PathHeight(1000, 3.4f), 59.4f));
        Check("no height past touchdown", Guidance.PathHeight(-50, 3.4f) == 0);
        Check("on final", !Guidance.NeedsFix(3000, 100));
        Check("abeam needs fix", Guidance.NeedsFix(500, 2000));
        Check("behind needs fix", Guidance.NeedsFix(-3000, 0));
        Check("rollout keeps runway", !Guidance.NeedsFix(-400, 10));
        Check("the centreline diamond is on the side of the centreline", Guidance.Localizer(100f, 3000f) < 0f && Guidance.Localizer(-100f, 3000f) > 0f && Guidance.Localizer(0f, 3000f) == 0f);
        Check("it comes off its stop within 5 degrees", !Guidance.Alive(500f, 5000f) && Guidance.Alive(400f, 5000f) && !Guidance.Alive(0f, -100f));
        Check("ten metres off hardly move it", Math.Abs(Guidance.Localizer(10f, 500f)) < 0.26f);
        Check("the glide slope diamond is on the side of the glide path", Guidance.GlideSlope(150f, 3000f, 3.434f) > 0f && Guidance.GlideSlope(210f, 3000f, 3.434f) < 0f && Math.Abs(Guidance.GlideSlope(Guidance.PathHeight(3000f, 3.434f), 3000f, 3.434f)) < 0.001f);
        Check("five metres high hardly move it", Math.Abs(Guidance.GlideSlope(Guidance.PathHeight(400f, 3.434f) + 5f, 400f, 3.434f)) < 0.21f);
        Handling jetFor = Array.Find(planes, p => p.Name.Contains("Compass")).Able(true, ApproachStyle.Normal);
        Marker mark = new Marker();
        Check("the marker shows the heading", Near(mark.Next(30f, 0f, 0.1f), 30f));
        Check("and stands still on the compass while we turn to it", Near(mark.Next(30f, 20f, 0.1f), 10f) && Near(mark.Next(33f, 20f, 0.1f), 10f) && Near(mark.Next(26f, 40f, 0.1f), -10f));
        float shown = mark.Next(50f, 30f, 0.1f);
        Check("another heading slides over, it does not jump", shown > 0f && shown < 6f);
        for (int i = 0; i < 20; i++) shown = mark.Next(50f, 30f, 0.1f);
        Check("and is there soon", Near(shown, 20f));
        mark.Reset();
        Check("a big turn waits at the edge", mark.Next(170f, 0f, 0.1f) == 45f && mark.Next(170f, -15f, 0.1f) == 45f);
        {
            Band band = new Band();
            Func<float, float, float, bool, bool> fly = delegate(float want, float way, float seconds, bool near)
            {
                for (float t = 0f; t < seconds - 0.01f; t += 0.1f) band.Next(want, way, 0.1f, 0, near);
                return band.Asking;
            };
            Check("the band shows the next turn", fly(90f, 0f, 1f, false) && Near(band.Turn, 90f) && band.Fade == 1f);
            Check("stays while we turn to it", fly(90f, 60f, 5f, false));
            Check("is content once roughly there, not at once", fly(90f, 78f, 1.5f, false) && !fly(90f, 78f, 1f, false));
            Check("and stays on the compass", !fly(90f, 78f, 60f, false) && band.Shown && band.Fade == 1f && Near(band.Turn, 12f));
            Check("and does not mind a wobble", !fly(90f, 65f, 2f, false) && !fly(90f, 80f, 2f, false) && !fly(90f, 72f, 10f, false));
            Check("it asks again when we stray", fly(90f, 65f, 3.5f, false) && Near(band.Turn, 25f));
            Check("the next turn is there at once", !fly(90f, 90f, 3f, false) && fly(30f, 90f, 0.1f, false) && Near(band.Turn, -60f));
            Check("the next turn that is flown already is not", !fly(30f, 30f, 3f, false) && !fly(42f, 30f, 5f, false));
            Check("nor does the band move for that, only for more", !fly(38f, 30f, 5f, false) && Near(band.Asked, 30f) && !fly(47f, 34f, 5f, false) && Near(band.Asked, 47f));
            band.Rest(60f);
            Check("no word while passing the place", !fly(60f, 30f, 5f, true) && fly(60f, 30f, 3.5f, false));
            band.Rest(10f);
            Check("on the ILS it is gone", !band.Shown && band.Fade == 0f);
            Pace hold = new Pace();
            hold.Next(jetFor, false, 0f, 0f, 3000f, 0.06f);
            Check("the speed for the turn holds until the ILS", hold.Next(jetFor, true, jetFor.Nearest, 0f, jetFor.Nearest, 0.06f, true) == jetFor.TurnSpeed);
            Check("unless slowing down cannot wait", hold.Next(jetFor, true, jetFor.Settle, 0f, jetFor.Nearest, 0.06f, true) == jetFor.Land);
        }
        {
            float[] asked = { 222f, 240f, 270f, 300f, 330f, 300f, 240f, 222f };
            string told = "";
            float figure = -1f;
            foreach (float a in asked) { float next = Guidance.Steady(figure, a, false); if (next != figure) told += next + " "; figure = next; }
            Check("the height to hold changes only when it matters: " + told, told == "222 270 300 330 240 ");
            Check("but it is the right one to meet the glide path at", Guidance.Steady(240f, 209f, true) == 209f && Guidance.Steady(240f, 238f, true) == 240f);
        }
        Check("needle clamps", Guidance.Needle(1000, 1000, 1.5f, 12) == 1);
        Check("needle minimum width", Near(Guidance.Needle(6, 0, 1.5f, 12) * 10, 5));
        Check("full weight keeps book speed", Near(Guidance.LandingSpeed(90, 40, false, 100, 100), 90));
        Check("lighter lands slower", Near(Guidance.LandingSpeed(90, 40, false, 64, 100), 72));
        Check("turn keeps its side near a half turn", Near(Guidance.HoldSide(-175, 170), 185) && Near(Guidance.HoldSide(175, -170), -185));
        Check("small turns change side freely", Near(Guidance.HoldSide(-20, 30), -20));
        Check("level until the glide path", Near(Guidance.ApproachHeight(20000, 3.434f), 457.2f));
        Check("then down it", Near(Guidance.ApproachHeight(3000, 3.434f), 180));
        Check("distance beside a line", Near(Guidance.ToLine(5, 3, 0, 0, 10, 0), 3));
        Check("distance beyond its end", Near(Guidance.ToLine(13, 4, 0, 0, 10, 0), 5));
        Check("sink follows the path until the flare", Near(Guidance.FlareSink(5.4f, 60) * 100, 540));
        Check("flare eases the sink off", Near(Guidance.FlareSink(5.4f, 13.5f) * 100, 540) && Near(Guidance.FlareSink(5.4f, 6.75f) * 100, 345) && Near(Guidance.FlareSink(5.4f, 0) * 100, 150));
        foreach (float glide in new[] { 3.434f, 4.5f, 5.5f })
        foreach (float speed in new[] { 47f, 62f, 90f })
            foreach (float from in new[] { 2500f, 5000f, 9500f })
                foreach (float high in new[] { -40f, 0f, 60f })
                    foreach (float right in new[] { -200f, 0f, 200f })
                    {
                        float sink, missed, beyond, pull, swung;
                        FlyCircle(glide, speed, from, high, right, false, out sink, out missed, out beyond, out pull, out swung);
                        Check("circle leads to a soft landing on the runway: " + glide + " " + speed + " " + from + " " + high + " " + right + ": sink " + sink + " off " + missed + " beyond " + beyond + " pull " + pull + " swung " + swung,
                            sink < 2.6f && missed < 5f && beyond > -50f && beyond < 150f && pull < 2.5f && swung < 5f);
                    }
        {
            float sink, missed, beyond, pull, swung;
            FlyCircle(3.434f, 90, 800, 0, 10, false, out sink, out missed, out beyond, out pull, out swung);
            Console.WriteLine("our circle: down at " + sink.ToString("0.0") + " m/s, hardest correction from 10 m off at 800 m " + pull.ToString("0.0") + " m/s2, swung " + swung.ToString("0") + " m past the centreline");
            FlyCircle(3.434f, 90, 800, 0, 10, true, out sink, out missed, out beyond, out pull, out swung);
            Console.WriteLine("the game's: down at " + sink.ToString("0.0") + " m/s, hardest correction from 10 m off at 800 m " + pull.ToString("0.0") + " m/s2, swung " + swung.ToString("0") + " m past the centreline");
        }
        foreach (float high in new[] { -30f, 0f, 30f })
        {
            // Relative to the slope itself, circle and diamond are on the same side.
            float slope = Guidance.LeadSlope(3000, Guidance.PathHeight(3000, 3.434f) + high, Guidance.LeadDistance(3000, 80), 3.434f, Guidance.LevelHeight) + 0.06f;
            Check("circle agrees with the glide slope diamond", high == 0 ? Math.Abs(slope) < 0.001f : Math.Sign(slope) == Math.Sign(-Guidance.Needle(high, 3000, 1.5f, 12f)));
        }
        Check("no flare on the slope", Guidance.FlareStage(0, 5.4f, 60, 1000, 3.434f) == 0);
        Check("no flare when low and short of the runway", Guidance.FlareStage(0, 5.4f, 10, 1000, 3.434f) == 0);
        Check("no flare for a slow approach", Guidance.FlareStage(0, 1.2f, 1, 0, 3.434f) == 0);
        Check("a wobble does not end the flare", Guidance.FlareStage(2, 5.4f, 16, 200, 3.434f) == 2);
        Check("a go-around does", Guidance.FlareStage(2, 5.4f, 40, 0, 3.434f) == 0);
        foreach (float path in new[] { 2.8f, 3.7f, 5.4f })
        {
            int stage = 0, warned = 0, back = 0;
            for (float h = 80; h > 0; h -= path * 0.01f)
            {
                int next = Guidance.FlareStage(stage, path, h, h / 0.06f, 3.434f);
                if (next < stage) back++;
                if (next == 1) warned++;
                stage = next;
            }
            Check("warned a second before the flare", stage == 2 && back == 0 && warned >= 98 && warned <= 102);
        }
        Check("flare diamond up when sinking too fast", Guidance.FlareNeedle(5.4f, 0, 5.4f) > 0.8f);
        Check("centred on the target", Near(Guidance.FlareNeedle(5.4f, 6.75f, 3.45f) * 100, 0));
        Check("down when floating", Guidance.FlareNeedle(5.4f, 6.75f, 1f) < -0.5f);
        Check("a slow approach is not told to sink faster", Near(Guidance.FlareSink(1.2f, 0) * 100, 120));
        Check("vectored landing", Near(Guidance.LandingSpeed(90, 40, true, 50, 100), 10));
        Check("no weight limit known", Near(Guidance.LandingSpeed(90, 40, false, 50, 0), 90));
        Console.WriteLine((failed == 0 ? "all tests passed" : failed + " failed") + skipped);
        return failed;
    }
}

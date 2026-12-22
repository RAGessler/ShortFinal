using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ShortFinal;

static class Tests
{
    static int failed;

    static void Check(string what, bool ok)
    {
        if (!ok) { failed++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.5f; }

    // Keep the flight path marker on the circle and nothing else, a second behind it. The game's circle for comparison.
    static void FlyCircle(float speed, float along, float high, float right, bool game, out float sink, out float missed, out float beyond, out float pull, out float swung)
    {
        const float glide = 3.434f, dt = 0.02f;
        float tan = (float)Math.Tan(glide * Math.PI / 180.0), path = speed * tan;
        float above = Math.Min(Guidance.LevelHeight, along * tan) + high, climb = -path, side = 0, first = Math.Sign(right);
        int stage = 0;
        pull = swung = 0;
        while (above > 0 && along > -2000)
        {
            stage = game ? 0 : Guidance.FlareStage(stage, path, above, along, glide);
            float lead = game ? Math.Max(1f, along * 0.1f) : Guidance.LeadDistance(along, speed);
            float slope = stage == 2 ? -Guidance.FlareSink(path, above) / speed : Guidance.LeadSlope(along, above, lead, glide, !game);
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

    static int Main()
    {
        TestCircuit();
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
        Check("right of line steers left", Guidance.Turn(90, Guidance.InterceptHeading(90, 2000, 200)) < 0);
        Check("left of line steers right", Guidance.Turn(90, Guidance.InterceptHeading(90, 2000, -200)) > 0);
        Check("intercept capped", Near(Guidance.InterceptHeading(90, 400, 5000), 45));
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
        foreach (float speed in new[] { 47f, 62f, 90f })
            foreach (float from in new[] { 2500f, 5000f, 9500f })
                foreach (float high in new[] { -40f, 0f, 60f })
                    foreach (float right in new[] { -200f, 0f, 200f })
                    {
                        float sink, missed, beyond, pull, swung;
                        FlyCircle(speed, from, high, right, false, out sink, out missed, out beyond, out pull, out swung);
                        Check("circle leads to a soft landing on the runway: " + speed + " " + from + " " + high + " " + right + ": sink " + sink + " off " + missed + " beyond " + beyond + " pull " + pull + " swung " + swung,
                            sink < 2.6f && missed < 5f && beyond > -50f && beyond < 150f && pull < 2.5f && swung < 5f);
                    }
        {
            float sink, missed, beyond, pull, swung;
            FlyCircle(90, 800, 0, 10, false, out sink, out missed, out beyond, out pull, out swung);
            Console.WriteLine("our circle: down at " + sink.ToString("0.0") + " m/s, hardest correction from 10 m off at 800 m " + pull.ToString("0.0") + " m/s2, swung " + swung.ToString("0") + " m past the centreline");
            FlyCircle(90, 800, 0, 10, true, out sink, out missed, out beyond, out pull, out swung);
            Console.WriteLine("the game's: down at " + sink.ToString("0.0") + " m/s, hardest correction from 10 m off at 800 m " + pull.ToString("0.0") + " m/s2, swung " + swung.ToString("0") + " m past the centreline");
        }
        foreach (float high in new[] { -30f, 0f, 30f })
        {
            // Relative to the slope itself, circle and diamond are on the same side.
            float slope = Guidance.LeadSlope(3000, Guidance.PathHeight(3000, 3.434f) + high, Guidance.LeadDistance(3000, 80), 3.434f, true) + 0.06f;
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
        Check("flare diamond up when sinking too fast", Guidance.FlareNeedle(5.4f, 0, 5.4f) == 1f);
        Check("centred on the target", Near(Guidance.FlareNeedle(5.4f, 6.75f, 3.45f) * 100, 0));
        Check("down when floating", Guidance.FlareNeedle(5.4f, 6.75f, 1f) < -0.5f);
        Check("a slow approach is not told to sink faster", Near(Guidance.FlareSink(1.2f, 0) * 100, 120));
        Check("touchdown speed at the end", Guidance.SpeedFactor(500) == 1f);
        Check("fast on downwind, slowing on base", Near(Guidance.SpeedFactor(14000) * 100, 160) && Guidance.SpeedFactor(7000) < 1.6f);
        Check("vectored landing", Near(Guidance.LandingSpeed(90, 40, true, 50, 100), 10));
        Check("no weight limit known", Near(Guidance.LandingSpeed(90, 40, false, 50, 0), 90));
        Console.WriteLine(failed == 0 ? "all tests passed" : failed + " failed");
        return failed;
    }
}

using System;
using ApproachGuide;

static class Tests
{
    static int failed;

    static void Check(string what, bool ok)
    {
        if (!ok) { failed++; Console.WriteLine("FAIL " + what); }
    }

    static bool Near(float a, float b) { return Math.Abs(a - b) < 0.5f; }

    static int Main()
    {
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
        Check("vectored landing", Near(Guidance.LandingSpeed(90, 40, true, 50, 100), 10));
        Check("no weight limit known", Near(Guidance.LandingSpeed(90, 40, false, 50, 0), 90));
        Console.WriteLine(failed == 0 ? "all tests passed" : failed + " failed");
        return failed;
    }
}
